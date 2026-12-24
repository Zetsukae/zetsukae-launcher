using System.Text.Json.Serialization;
using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher.Mobile;

public enum PhoneStage { Quiet, Checking, Downloading, Installing }

public enum PhoneAction { Nothing, Look, Install, Update, Play }

// installed.json: which build of the server is on the phone.
public sealed class PhoneRecord
{
    public string Package { get; set; } = "";
    public string Version { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Updated { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(PhoneRecord))]
public partial class PhoneShapes : JsonSerializerContext;

// One game on the phone. Call from one thread.
public sealed class PhoneGame
{
    private readonly IPhone _phone;
    private readonly ServiceInfo _service;
    private readonly HttpClient _http;
    private readonly LicenseClient _licence;
    private readonly Downloader _downloader;
    private readonly string _folder;
    private CancellationTokenSource? _cancel;
    private PhoneRecord? _record;
    private Manifest? _manifest;

    public PhoneGame(Game game, ServiceInfo service, HttpClient http, string folder, string version, IPhone phone)
    {
        (Game, _phone, _folder, _service, _http) = (game, phone, folder, service, http);
        _licence = new LicenseClient(http, service, folder, version, game.Id);
        _downloader = new Downloader(http);
        _record = Files.Read(RecordFile, PhoneShapes.Default.PhoneRecord);
        Look();
    }

    public Game Game { get; internal set; }
    public PhoneStage Stage { get; private set; }
    public string Status { get; private set; } = "";
    public bool Trouble { get; private set; }
    public DownloadProgress? Progress { get; private set; }
    public InstalledApp? Installed { get; private set; }
    public event Action? Changed;

    public BuildInfo? Offered => _manifest?.Builds.GetValueOrDefault("android");
    public string NewVersion => Offered is null ? "" : _manifest!.Version;

    // The server answered and has no Android build.
    public bool NotForPhones => _manifest is not null && Offered is null;

    // Without a key there is nothing to install or play.
    public bool NeedsKey => Game.Paid && _licence.Look().Standing != Standing.Good;

    // Also an old one: the server then shows the game, but hands out nothing.
    public string Licence => _licence.Token;
    public DateTimeOffset? Until => Game.Paid ? _licence.Stored?.Until : null;

    public bool Busy => Stage != PhoneStage.Quiet;

    private string RecordFile => Path.Combine(_folder, "installed.json");
    private string Package => Offered?.Executable ?? _record?.Package ?? "";

    public PhoneAction Action =>
        Game.Soon is not null || NeedsKey ? PhoneAction.Nothing
        : Installed is null ? Offered is not null ? PhoneAction.Install : NotForPhones ? PhoneAction.Nothing : PhoneAction.Look
        : Outdated ? PhoneAction.Update : PhoneAction.Play;

    // A game installed from elsewhere has no hash to compare, only its version.
    private bool Outdated => Installed is { } app && Offered is { } build
        && (_record is { } record && record.Updated == app.Updated
            ? !record.Sha256.Equals(build.Sha256, StringComparison.OrdinalIgnoreCase)
            : app.Version != _manifest!.Version);

    // Also after coming back to the launcher: the player may have removed the game.
    public void Look()
    {
        bool had = Installed is not null;
        Installed = Package.Length > 0 ? _phone.Installed(Package) : null;
        // "Version 1.0 is installed." no longer holds.
        if (had && Installed is null && !Busy && !Trouble)
            Status = "";
        Changed?.Invoke();
    }

    public async Task CheckAsync()
    {
        if (Busy || Game.Soon is not null || (Game.Paid && _licence.Stored is null))
            return;
        Go(PhoneStage.Checking, "");
        try
        {
            if (await RenewAsync() is { } refused)
            {
                _manifest = null;
                Go(PhoneStage.Quiet, refused, trouble: true);
                Look();
                return;
            }
            (_manifest, _) = await FetchAsync();
            Go(PhoneStage.Quiet, "");
        }
        catch (Exception error) when (Expected(error))
        {
            _manifest = null;
            Look();
            Go(PhoneStage.Quiet, error is not HttpRequestException and not OperationCanceledException ? error.Message
                : Installed is null ? "The server cannot be reached." : "Offline. You can play the version you have.", trouble: Installed is null);
        }
        Look();
    }

    public Task PressAsync()
    {
        switch (Action)
        {
            case PhoneAction.Play:
                if (!_phone.Open(Package))
                    Go(PhoneStage.Quiet, "The game could not be opened.", trouble: true);
                return Task.CompletedTask;
            case PhoneAction.Install or PhoneAction.Update:
                return InstallAsync();
            case PhoneAction.Look:
                return CheckAsync();
            default:
                return Task.CompletedTask;
        }
    }

    internal void Tell(string what) => Go(PhoneStage.Quiet, what);

    public void Cancel() => _cancel?.Cancel();

    public void Uninstall()
    {
        if (!Busy && Installed is not null)
            _phone.Uninstall(Package);
    }

    // The server only hands out builds for a licence it has seen today. Returns why it refuses.
    private async Task<string?> RenewAsync(CancellationToken cancel = default)
    {
        if (!Game.Paid || _licence.Stored is not { } kept || kept.VerifiedAt > DateTimeOffset.UtcNow.AddHours(-20) && _licence.Look().Standing == Standing.Good)
            return null;
        CheckOutcome answer = await _licence.VerifyAsync(kept.Key, cancel);
        return answer.Kind == CheckKind.Refused ? answer.Message
            : answer.Kind == CheckKind.Unreachable ? throw new HttpRequestException(answer.Message) : null;
    }

    private Task<(Manifest Manifest, Uri Source)> FetchAsync(CancellationToken cancel = default) =>
        new ManifestClient(_http, _service, Game.Id, free: !Game.Paid).FetchAsync(null, Licence, cancel);

    private async Task InstallAsync()
    {
        if (Busy)
            return;
        if (!_phone.MayInstall)
        {
            Go(PhoneStage.Quiet, "Allow the launcher to install apps, then come back and press again.");
            _phone.AskMayInstall();
            return;
        }
        using var cancel = _cancel = new CancellationTokenSource();
        Go(PhoneStage.Downloading, "Getting ready...");
        _phone.KeepAwake(true);
        try
        {
            if (await RenewAsync(cancel.Token) is { } refused)
                throw new InstallException(refused);
            // Download links expire, so get new ones.
            (Manifest manifest, Uri source) = await FetchAsync(cancel.Token);
            _manifest = manifest;
            BuildInfo build = Offered ?? throw new InstallException("There is no Android version yet.");
            // The phone keeps its own copy while installing.
            long need = build.Size * 2 + 50_000_000;
            Directory.CreateDirectory(_folder);
            if (Installer.Room(_folder) is { } room && room < need)
                throw new InstallException($"Not enough room: about {need / 1_000_000} MB are needed.");

            Go(PhoneStage.Downloading, "Downloading...");
            var progress = new Progress<DownloadProgress>(now =>
            {
                if (Stage != PhoneStage.Downloading)
                    return;
                Progress = now;
                Changed?.Invoke();
            });
            string file = await _downloader.FetchAsync(new Uri(source, build.Url), build, Path.Combine(_folder, "download"), progress, cancel.Token);

            Progress = null;
            Go(PhoneStage.Installing, "Confirm on your phone.");
            (InstallEnd end, string why) = await _phone.InstallAsync(file, build.Executable, cancel.Token);
            if (end == InstallEnd.Failed)
                throw new InstallException(why);
            if (end == InstallEnd.Stopped)
            {
                Go(PhoneStage.Quiet, "Not installed. The download is kept.");
                return;
            }
            if (_phone.Installed(build.Executable) is { } app)
            {
                _record = new PhoneRecord { Package = build.Executable, Version = manifest.Version, Sha256 = build.Sha256, Updated = app.Updated };
                Files.Write(RecordFile, _record, PhoneShapes.Default.PhoneRecord);
            }
            File.Delete(file);
            Go(PhoneStage.Quiet, $"Version {manifest.Version} is installed.");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Go(PhoneStage.Quiet, "Stopped. What was downloaded is kept.");
        }
        catch (Exception error) when (Expected(error))
        {
            Go(PhoneStage.Quiet, error is HttpRequestException or OperationCanceledException
                ? "The connection was lost. Press the button again to carry on." : error.Message, trouble: true);
        }
        finally
        {
            _phone.KeepAwake(false);
            (_cancel, Progress) = (null, null);
            Look();
        }
    }

    private static bool Expected(Exception error) => error is HttpRequestException or OperationCanceledException or IOException
        or InvalidDataException or InstallException or UnauthorizedAccessException or LicenseRefusedException;

    private void Go(PhoneStage stage, string status, bool trouble = false)
    {
        (Stage, Status, Trouble) = (stage, status, trouble);
        Changed?.Invoke();
    }
}
