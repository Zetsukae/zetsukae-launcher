using System.ComponentModel;

namespace Zetsukae.Launcher.Core;

public enum Stage { NeedsKey, Idle, Checking, Downloading, Installing, Running }

public enum Primary { Nothing, Install, Update, Play }

// Launcher logic for one game, without UI so the tests can drive it.
// Call from one thread. Changed can fire on any thread.
public sealed class LauncherController
{
    private readonly LicenseClient _license;
    private readonly ManifestClient _manifests;
    private readonly Downloader _downloader;
    private readonly ItchSignIn _itch;
    private readonly string _configFile, _otherwise;
    private CancellationTokenSource? _cancel;
    private Standing _standing;

    public LauncherController(ServiceInfo service, string configFolder, string launcherVersion, string game, bool free = false,
        TimeProvider? clock = null)
    {
        Game = game;
        Free = free;
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };   // set per request instead
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"ZetsukaeLauncher/{launcherVersion}");
        _license = new LicenseClient(http, service, configFolder, launcherVersion, game, clock);
        _manifests = new ManifestClient(http, service, game, free);
        _downloader = new Downloader(http);
        _itch = new ItchSignIn(http, service);
        _configFile = Path.Combine(configFolder, "config.json");
        _otherwise = Path.Combine(configFolder, "install");
        Config = Files.Read(_configFile, Shapes.Default.LauncherConfig) ?? new LauncherConfig();
        _clock = clock ?? TimeProvider.System;
        Played = new PlayLog(configFolder);
        // Unlocks from a run the launcher did not see the end of.
        Played.Collect(_clock.GetUtcNow());
    }

    private readonly TimeProvider _clock;
    private System.Diagnostics.Stopwatch? _playing;
    private TimeSpan _counted;

    public event Action? Changed;

    // The game started and the launcher should go to the tray, and back when it closed.
    public event Action? HideRequested;
    public event Action? ShowRequested;

    // Ids of achievements the game just unlocked.
    public event Action<IReadOnlyList<string>>? Unlocked;

    public PlayLog Played { get; }

    public event Action? Accepted;

    public string Game { get; }
    public bool Free { get; }
    public LauncherConfig Config { get; }
    public Stage Stage { get; private set; } = Stage.Idle;
    public string Status { get; private set; } = "";

    // Status is an error.
    public bool Trouble { get; private set; }

    public Manifest? Manifest { get; private set; }
    public InstalledBuild? Installed { get; private set; }
    public DownloadProgress? Progress { get; private set; }
    public string InstallFolder => Config.InstallDir ?? _otherwise;
    public bool Busy => Stage is Stage.Checking or Stage.Downloading or Stage.Installing;

    public string KeyHint => _license.Stored is { Key.Length: > 4 } kept ? SignedIn ? "itch.io" : "****" + kept.Key[^4..] : "";

    // Only tester keys expire.
    public DateTimeOffset? KeyEnds => SignedIn ? null : _license.Stored?.Until;

    // Also true when the same version was rebuilt (different hash).
    private bool Outdated => Installed is not null && Offered is { } build && Manifest is not null
        && (Manifest.Version != Installed.Version
            || !string.Equals(build.Sha256, Installed.Sha256, StringComparison.OrdinalIgnoreCase));

    // True even if the licence needs to be checked again.
    public bool HasLicence => !Free && _license.Stored is { Key.Length: > 0 };

    public bool CanSignIn => _itch.Offered;

    public bool SignedIn => _license.Stored is { } kept && kept.Key.StartsWith(ItchSignIn.Prefix, StringComparison.Ordinal);

    public bool SigningIn { get; private set; }

    // Offline play ends here.
    public DateTimeOffset? GoodUntil => _license.Look().Entitlement is { } entitlement
        ? DateTimeOffset.FromUnixTimeSeconds(entitlement.ExpiresAt)
        : null;

    public BuildInfo? Offered => Manifest?.Builds.GetValueOrDefault(Platform.Os);

    public Primary Primary
    {
        get
        {
            if (!Free && (Stage == Stage.NeedsKey || _standing != Standing.Good))
                return Primary.Nothing;
            if (Installed is null)
                return Offered is null ? Primary.Nothing : Primary.Install;
            return Outdated ? Primary.Update : Primary.Play;
        }
    }

    public async Task StartAsync()
    {
        Installed = Installer.Read(InstallFolder);
        _standing = Free ? Standing.Good : _license.Look().Standing;
        if (_standing == Standing.None)
        {
            Go(Stage.NeedsKey, "");
            return;
        }
        if (Stage == Stage.NeedsKey)
            Go(Stage.Idle, "");
        await CheckAsync();
    }

    public async Task ActivateAsync(string typed)
    {
        if (Busy || Free)
            return;
        Go(Stage.Checking, typed.StartsWith(ItchSignIn.Prefix, StringComparison.Ordinal) ? "Asking itch.io whether your account owns the game..." : "Checking the key...");
        CheckOutcome outcome = await _license.VerifyAsync(typed);
        _standing = _license.Look().Standing;
        if (outcome.Kind != CheckKind.Accepted)
        {
            // A wrong new key doesn't remove a valid old one.
            Go(_standing == Standing.None ? Stage.NeedsKey : Stage.Idle, outcome.Message, trouble: true);
            return;
        }
        Go(Stage.Idle, outcome.Message);
        Accepted?.Invoke();
        await CheckAsync();
    }

    public async Task SignInAsync(Func<string, bool> open)
    {
        if (Busy || Free || Stage == Stage.Running || !CanSignIn)
            return;
        Stage back = Stage;
        string token;
        using (var cancel = _cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
        {
            SigningIn = true;
            Go(Stage.Checking, "Waiting for itch.io in your browser...");
            try
            {
                token = await _itch.AskAsync(open, cancel.Token);
            }
            catch (OperationCanceledException)
            {
                Go(back, "The sign-in was stopped.");
                return;
            }
            catch (SignInException error)
            {
                Go(back, error.Message, trouble: true);
                return;
            }
            finally
            {
                SigningIn = false;
                _cancel = null;
            }
        }
        Go(back, "");
        await ActivateAsync(ItchSignIn.Prefix + token);
    }

    public void ForgetKey()
    {
        if (Busy || Free)
            return;
        _license.Forget();
        _standing = Standing.None;
        Manifest = null;
        Go(Stage.NeedsKey, "The key was removed from this computer.");
    }

    public async Task CheckAsync()
    {
        if (Busy || Stage == Stage.NeedsKey || (!Free && _license.Stored is null))
            return;
        Installed = Installer.Read(InstallFolder);
        Go(Stage.Checking, "Looking for a new version...");
        CheckOutcome outcome = Free ? new CheckOutcome(CheckKind.Accepted, "") : await _license.VerifyAsync(_license.Stored!.Key);
        _standing = Free ? Standing.Good : _license.Look().Standing;
        if (outcome.Kind == CheckKind.Refused)
        {
            Manifest = null;
            Go(Stage.NeedsKey, outcome.Message, trouble: true);
            return;
        }
        if (_standing != Standing.Good)
        {
            Manifest = null;
            Go(Stage.Idle, outcome.Message + " Your licence has to be checked before you can play.", trouble: true);
            return;
        }
        try
        {
            (Manifest, _) = await _manifests.FetchAsync(Config.Manifest, _license.Token);
            if (Offered is null)
                Go(Stage.Idle, $"There is no {Platform.Os} build yet.", trouble: true);
            else if (Installed is null)
                Go(Stage.Idle, $"Version {Manifest.Version} is ready to install.");
            else if (Installed.Version != Manifest.Version)
                Go(Stage.Idle, $"Version {Manifest.Version} is out. You have {Installed.Version}.");
            else if (Outdated)
                Go(Stage.Idle, $"Version {Manifest.Version} was built again. Update to get it.");
            else
                Go(Stage.Idle, "Up to date.");
        }
        catch (Exception error) when (Expected(error))
        {
            Manifest = null;
            bool away = error is HttpRequestException or OperationCanceledException;
            Go(Stage.Idle, !away ? error.Message
                : Installed is null ? "The server cannot be reached, so there is nothing to install yet."
                : "Offline. You can play the version you have.", trouble: !away || Installed is null);
        }
    }

    public Task PressAsync() => Primary switch
    {
        Primary.Play => PlayAsync(),
        Primary.Install or Primary.Update => InstallAsync(),
        _ => CheckAsync(),
    };

    public void Cancel() => _cancel?.Cancel();

    public void SetCloseOnStart(bool close)
    {
        Config.CloseOnStart = close;
        SaveConfig();
    }

    public void SetInstallFolder(string folder)
    {
        if (Busy || Stage == Stage.Running)
            return;
        Config.InstallDir = Path.GetFullPath(folder);
        SaveConfig();
        Installed = Installer.Read(InstallFolder);
        Changed?.Invoke();
    }

    public async Task InstallAsync()
    {
        if (Busy || Stage is Stage.NeedsKey or Stage.Running || (!Free && _license.Stored is null))
            return;
        using var cancel = _cancel = new CancellationTokenSource();
        Go(Stage.Downloading, "Getting ready...");
        try
        {
            Directory.CreateDirectory(InstallFolder);
            using var alone = new FileStream(Path.Combine(InstallFolder, ".lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

            // Download links expire, so get new ones.
            if (!Free)
            {
                CheckOutcome outcome = await _license.VerifyAsync(_license.Stored!.Key, cancel.Token);
                _standing = _license.Look().Standing;
                if (outcome.Kind != CheckKind.Accepted)
                    throw new InstallException(outcome.Message);
            }
            (Manifest manifest, Uri source) = await _manifests.FetchAsync(Config.Manifest, _license.Token, cancel.Token);
            Manifest = manifest;
            BuildInfo build = Offered ?? throw new InstallException($"There is no {Platform.Os} build yet.");
            NeedRoom(build);

            Go(Stage.Downloading, $"Downloading version {manifest.Version}...");
            var progress = new Progress<DownloadProgress>(now =>
            {
                if (Stage != Stage.Downloading)
                    return;
                Progress = now;
                Changed?.Invoke();
            });
            string zip = await _downloader.FetchAsync(new Uri(source, build.Url), build,
                Path.Combine(InstallFolder, ".download"), progress, cancel.Token);

            Progress = null;
            Go(Stage.Installing, "Unpacking...");
            await Task.Run(() => Installer.Install(zip, InstallFolder, build, manifest.Version, Game, cancel.Token), cancel.Token);
            File.Delete(zip);
            Installed = Installer.Read(InstallFolder);
            Go(Stage.Idle, $"Version {manifest.Version} is installed.");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Go(Stage.Idle, "Stopped. What was downloaded is kept.");
        }
        catch (Exception error) when (Expected(error))
        {
            Go(Stage.Idle, error is HttpRequestException or OperationCanceledException
                ? "The connection was lost. Press the button again to carry on."
                : error.Message, trouble: true);
        }
        finally
        {
            _cancel = null;
            Progress = null;
            Installed = Installer.Read(InstallFolder);
            Changed?.Invoke();
        }
    }

    public bool Moving { get; private set; }

    public async Task MoveAsync(string folder)
    {
        if (Busy || Stage == Stage.Running || Installed is null)
            return;
        string from = InstallFolder, to = Path.GetFullPath(folder);
        if (Path.TrimEndingDirectorySeparator(from) == Path.TrimEndingDirectorySeparator(to))
            return;
        Stage back = Stage;
        Moving = true;
        Go(Stage.Installing, "Moving the game...");
        try
        {
            await Task.Run(() => Installer.Move(from, to, () =>
            {
                Config.InstallDir = to;
                SaveConfig();
            }));
            (Moving, Installed) = (false, Installer.Read(InstallFolder));
            Go(back, "Moved to " + to);
        }
        catch (Exception error) when (Expected(error))
        {
            (Moving, Installed) = (false, Installer.Read(InstallFolder));
            Go(back, error.Message, trouble: true);
        }
    }

    // Keeps the licence and saved games.
    public void Uninstall()
    {
        if (Busy || Stage == Stage.Running || Installed is null)
            return;
        try
        {
            Installer.Uninstall(InstallFolder);
            Installed = Installer.Read(InstallFolder);
            Go(Stage, "Uninstalled.");
        }
        catch (InstallException error)
        {
            Installed = Installer.Read(InstallFolder);
            Go(Stage, error.Message, trouble: true);
        }
    }

    private async Task PlayAsync()
    {
        if (Stage != Stage.Idle || Installed is null)
            return;
        try
        {
            Played.Finish(_clock.GetUtcNow());
            var environment = new Dictionary<string, string> { [PlayLog.Variable] = Played.Inbox };
            // Games that check their licence refuse to start without it, see sdk/godot.
            if (!Free && _license.Token.Length > 0)
                environment[Ticket.Variable] = _license.Token;
            Ticket.WriteCommand(Installer.GameFolder(InstallFolder));
            InstalledBuild playing = Installed;
            DateTime since = DateTime.Now.AddSeconds(-1);   // Linux rounds start times
            System.Diagnostics.Process game = GameProcess.Start(InstallFolder, playing, environment);
            (_playing, _counted) = (System.Diagnostics.Stopwatch.StartNew(), TimeSpan.Zero);
            Go(Stage.Running, "Starting...");
            Task ended = game.WaitForExitAsync();
            bool hidden = false;
            while (true)
            {
                if (await Task.WhenAny(ended, Task.Delay(1000)) == ended)
                {
                    if (GameProcess.Successor(InstallFolder, playing, since) is not { } next)
                        break;
                    game.Dispose();
                    game = next;
                    ended = game.WaitForExitAsync();
                    continue;
                }
                // Not before, so a crash right at startup can still be seen.
                if (!hidden && _playing.Elapsed > TimeSpan.FromSeconds(2.5))
                {
                    hidden = true;
                    Go(Stage.Running, "The game is running.");
                    if (Config.CloseOnStart)
                        HideRequested?.Invoke();
                }
                Heard(Played.Collect(_clock.GetUtcNow()));
                if (_playing.Elapsed - _counted >= TimeSpan.FromMinutes(1))
                    CountTime();
            }
            CountTime();
            _playing = null;
            Heard(Played.Finish(_clock.GetUtcNow()));
            if (hidden && Config.CloseOnStart)
                ShowRequested?.Invoke();
            int code = GameProcess.ExitCode(game);
            game.Dispose();
            Go(Stage.Idle, code == 0 ? "" : $"The game closed with code {code}.", trouble: code != 0);
        }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Go(Stage.Idle, "The game could not be started: " + error.Message, trouble: true);
        }
    }

    // Saves the time played so far, for when the launcher quits during a game.
    public void CountTime()
    {
        if (_playing is null)
            return;
        TimeSpan now = _playing.Elapsed;
        Played.AddTime(now - _counted, _clock.GetUtcNow());
        _counted = now;
        Changed?.Invoke();
    }

    private void Heard(List<string> fresh)
    {
        if (fresh.Count == 0)
            return;
        Unlocked?.Invoke(fresh);
        Changed?.Invoke();
    }

    private void NeedRoom(BuildInfo build)
    {
        // Zip, new copy and old copy exist at the same time.
        if (Installer.Room(InstallFolder) is { } free && free < build.Size * 4)
            throw new InstallException($"Not enough room: about {build.Size * 4 / 1_000_000} MB are needed there.");
    }

    private static bool Expected(Exception error) =>
        error is IOException or InvalidDataException or InstallException or HttpRequestException
            or UnauthorizedAccessException or LicenseRefusedException or OperationCanceledException or UriFormatException;

    private void SaveConfig() => Files.Write(_configFile, Config, Shapes.Default.LauncherConfig);

    private void Go(Stage stage, string status, bool trouble = false)
    {
        (Stage, Status, Trouble) = (stage, status, trouble);
        Changed?.Invoke();
    }
}
