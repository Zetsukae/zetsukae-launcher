using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher;

// The games the server lists plus the itch.io account. Games without a build have no controller.
public sealed class Shelf
{
    private readonly Dictionary<string, LauncherController> _managed = new();
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private ItchSignIn _itch = null!;
    private CancellationTokenSource? _signing;
    private Account? _account;
    private GamesClient _client = null!;
    private List<string> _signed = new();

    // Replaced as a whole when the list changes.
    public IReadOnlyList<Game> Games { get; private set; } = Array.Empty<Game>();

    // False in builds without a server, there is nothing to show then.
    public bool HasServer => Service.Server.Length > 0;

    public bool Loading { get; private set; }

    // Why the list could not be loaded.
    public string Trouble { get; private set; } = "";

    public ServiceInfo Service { get; private init; } = new();
    public string Home { get; private init; } = "";

    public event Action? Changed;

    // True when the licence server is localhost.
    public bool TestMode => Uri.TryCreate(Service.Server, UriKind.Absolute, out Uri? server) && server.IsLoopback;

    public bool CanSignIn => _itch.Offered;

    public bool SignedIn => _account is not null;

    public bool SigningIn => _signing is not null;

    public string AccountName => _account?.Name ?? "";

    public string? AccountPicture => _account is not null && File.Exists(PictureFile) ? PictureFile : null;

    // Exists when transparency is off.
    private string SolidFile => Path.Combine(Home, "solid-window");

    public bool Transparent
    {
        get => !File.Exists(SolidFile);
        set
        {
            try
            {
                if (value)
                    File.Delete(SolidFile);
                else
                {
                    Directory.CreateDirectory(Home);
                    File.WriteAllText(SolidFile, "");
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Not saved, still applies until restart.
            }
        }
    }

    private string AccountFile => Path.Combine(Home, "account.json");
    private string PictureFile => Path.Combine(Home, "account-picture");
    private string GamesFile => Path.Combine(Home, "games.json");
    private string PicturesFolder => Path.Combine(Home, "pictures");
    private string SettingsOf(string id) => Path.Combine(Home, "settings", id);

    // Null if it hasn't been downloaded.
    public string? Picture(string hash) =>
        Listing.IsHash(hash) && Path.Combine(PicturesFolder, hash) is var file && File.Exists(file) ? file : null;

    public static Shelf Open(ServiceInfo service, string home)
    {
        var shelf = new Shelf { Service = service, Home = home };
        shelf._itch = new ItchSignIn(shelf._http, service);
        shelf._client = new GamesClient(shelf._http, service, App.Version);
        shelf._account = Files.Read(shelf.AccountFile, AccountShapes.Default.Account) is { Token.Length: > 0 } kept ? kept : null;
        if (shelf.HasServer && Files.Read(shelf.GamesFile, Shapes.Default.GamesResponse) is { Games: { } last })
            shelf.Stock(last);
        return shelf;
    }

    // Returns the controllers of games that weren't there before.
    private List<LauncherController> Stock(List<string> signed)
    {
        var fresh = new List<LauncherController>();
        List<Game> games = signed.Select(entry => Listing.Read(entry, Service.PublicKey)).OfType<Game>().DistinctBy(game => game.Id).ToList();
        foreach (Game game in games.Where(game => game.Soon is null))
        {
            if (_managed.TryGetValue(game.Id, out LauncherController? known) && known.Free != game.Paid)
                continue;
            var controller = new LauncherController(Service, SettingsOf(game.Id), App.Version, game.Id, free: !game.Paid);
            if (controller.Config.InstallDir is null)
                controller.SetInstallFolder(Path.Combine(Home, "games", game.Id));
            _managed[game.Id] = controller;
            fresh.Add(controller);
        }
        (_signed, Games) = (signed, games);
        return fresh;
    }

    // Gets the current list, including the hidden games this computer has a licence for.
    public async Task ReloadAsync()
    {
        if (!HasServer || Loading)
            return;
        Loading = true;
        Trouble = "";
        Changed?.Invoke();
        try
        {
            string settings = Path.Combine(Home, "settings");
            List<string> licences = !Directory.Exists(settings) ? new()
                : Directory.GetDirectories(settings).Select(folder => LicenceOf(Path.GetFileName(folder)).Token).Where(token => token.Length > 0).ToList();
            if (await _client.ListAsync(licences) is not { } signed)
            {
                Trouble = "The games could not be loaded. Check your connection, then try again.";
                return;
            }
            List<Game> games = signed.Select(entry => Listing.Read(entry, Service.PublicKey)).OfType<Game>().ToList();
            if (games.Count < signed.Count)
            {
                Trouble = "The server's list of games could not be trusted.";
                return;
            }
            string[] pictures = games.SelectMany(game => new[] { game.Background, game.Logo, game.Icon }.Concat(game.Achievements.SelectMany(one => new[] { one.Icon, one.Locked }))).Where(hash => hash.Length > 0).Distinct().ToArray();
            int had = pictures.Count(hash => Picture(hash) is not null);
            await Task.WhenAll(pictures.Select(hash => _client.PictureAsync(hash, PicturesFolder)));
            // ECDSA signatures differ every time, so compare what was signed.
            bool same = signed.Select(Body).SequenceEqual(_signed.Select(Body)) && had == pictures.Count(hash => Picture(hash) is not null);
            if (same)
                return;
            List<LauncherController> fresh = Stock(signed);
            Keep(pictures);
            Changed?.Invoke();
            await Task.WhenAll(fresh.Select(controller => controller.StartAsync()));
        }
        finally
        {
            Loading = false;
            Changed?.Invoke();
        }
    }

    private static string Body(string signed) => signed.Split('.')[0];

    // Saves the list for offline starts and deletes pictures nothing uses any more.
    private void Keep(IReadOnlyCollection<string> pictures)
    {
        try
        {
            Files.Write(GamesFile, new GamesResponse(_signed), Shapes.Default.GamesResponse);
            if (Directory.Exists(PicturesFolder))
                foreach (string file in Directory.GetFiles(PicturesFolder).Where(file => !pictures.Contains(Path.GetFileName(file))))
                    File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Downloaded again next time.
        }
    }

    private LicenseClient LicenceOf(string id) => new(_http, Service, SettingsOf(id), App.Version, id);

    public LauncherController? Of(Game game) => _managed.GetValueOrDefault(game.Id);

    public IEnumerable<LauncherController> Managed => _managed.Values;

    // Unannounced games only show up for people who own them.
    public bool Shows(Game game) => !game.Unannounced || Of(game) is { Free: false, HasLicence: true };

    public async Task StartAsync()
    {
        // All at once, so one slow answer doesn't hold up the other games.
        await Task.WhenAll(_managed.Values.ToList().Select(controller => controller.StartAsync()));
        await ReloadAsync();
        if (_account is { } signedIn)
            await UnlockAsync(ItchSignIn.Prefix + signedIn.Token);
        if (_account is { } kept && await _itch.ProfileAsync(kept.Token) is { } now)
        {
            if (now.Name != kept.Name || now.Picture != kept.Picture || AccountPicture is null)
            {
                bool other = now.Picture != kept.Picture || AccountPicture is null;
                (kept.Name, kept.Picture) = now;
                Files.Write(AccountFile, kept, AccountShapes.Default.Account, ownerOnly: true);
                if (other)
                    await FetchPictureAsync(now.Picture);
                Changed?.Invoke();
            }
        }
    }

    // The URL comes from the network: only itch.io hosts, https and small files.
    private async Task FetchPictureAsync(string address, CancellationToken cancel = default)
    {
        File.Delete(PictureFile);
        bool test = TestMode && Uri.TryCreate(address, UriKind.Absolute, out Uri? local) && local.IsLoopback;
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? from)
            || !(test || (from.Scheme == Uri.UriSchemeHttps && (from.Host == "itch.io" || from.Host.EndsWith(".itch.io", StringComparison.Ordinal)
                || from.Host.EndsWith(".itch.zone", StringComparison.Ordinal)))))
            return;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using HttpResponseMessage response = await _http.GetAsync(from, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is > 3_000_000)
                return;
            await using Stream body = await response.Content.ReadAsStreamAsync(limit.Token);
            using var kept = new MemoryStream();
            var buffer = new byte[65536];
            for (int read; (read = await body.ReadAsync(buffer, limit.Token)) > 0;)
            {
                kept.Write(buffer, 0, read);
                if (kept.Length > 3_000_000)
                    return;
            }
            await File.WriteAllBytesAsync(PictureFile, kept.ToArray(), limit.Token);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException)
        {
        }
    }

    // Returns an error message, or null.
    public async Task<string?> SignInAsync(Func<string, bool> open)
    {
        if (!CanSignIn || SigningIn)
            return null;
        using var cancel = _signing = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        Changed?.Invoke();
        try
        {
            string token = await _itch.AskAsync(open, cancel.Token);
            (string Name, string Picture) who = await _itch.ProfileAsync(token, cancel.Token) ?? ("", "");
            _account = new Account { Token = token, Name = who.Name, Picture = who.Picture };
            Files.Write(AccountFile, _account, AccountShapes.Default.Account, ownerOnly: true);
            await FetchPictureAsync(who.Picture, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            return "The sign-in was stopped.";
        }
        catch (SignInException error)
        {
            return error.Message;
        }
        finally
        {
            _signing = null;
            Changed?.Invoke();
        }
        if (_account is { } signedIn)
            await UnlockAsync(ItchSignIn.Prefix + signedIn.Token);
        return null;
    }

    public void CancelSignIn() => _signing?.Cancel();

    // The server knows which game a key is for.
    public async Task<(Game? Game, string Said)> UseKeyAsync(string typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
            return (null, "Paste the key first.");
        if (!HasServer)
            return (null, "This build of the launcher has no server set.");
        (List<string> opened, string said) = await UnlockAsync(Entitlements.NormaliseKey(typed));
        Game? game = Games.FirstOrDefault(game => opened.Contains(game.Id));
        return (game, game is null && opened.Count > 0 ? "The key was accepted, but its game could not be loaded. Try again." : said);
    }

    // For games bought since the last check.
    public async Task RecheckAsync()
    {
        if (_account is { } signedIn)
            await UnlockAsync(ItchSignIn.Prefix + signedIn.Token);
    }

    // Saves the licences a key or account gives, and loads games that were hidden until now.
    private async Task<(List<string> Opened, string Said)> UnlockAsync(string key)
    {
        bool account = key.StartsWith(ItchSignIn.Prefix, StringComparison.Ordinal);
        (List<Unlocked> games, string said) = await _client.UnlockAsync(key);
        var opened = new List<string>();
        foreach (Unlocked game in games)
        {
            if (!Listing.IsId(game.Game) || _managed.GetValueOrDefault(game.Game) is { } busy && (busy.Busy || busy.Stage == Stage.Running))
                continue;
            LicenseClient licence = LicenceOf(game.Game);
            // An account doesn't replace a typed key.
            if (account && licence.Stored is { Key.Length: > 0 } stored && !stored.Key.StartsWith(ItchSignIn.Prefix, StringComparison.Ordinal))
                continue;
            if (!licence.Take(key, game.Token, game.Until))
                continue;
            opened.Add(game.Game);
            said = game.Message ?? said;
        }
        // Also a game that was only listed as coming soon: testers get an installable one.
        if (opened.Any(id => !_managed.ContainsKey(id)))
            await ReloadAsync();
        foreach (string id in opened)
            if (_managed.GetValueOrDefault(id) is { Stage: Stage.NeedsKey } waiting)
                await waiting.StartAsync();
        Changed?.Invoke();
        return (opened, said);
    }

    // Installed games stay.
    public void SignOut()
    {
        CancelSignIn();
        _account = null;
        File.Delete(AccountFile);
        File.Delete(PictureFile);
        foreach (LauncherController controller in _managed.Values.Where(controller => controller.SignedIn))
            controller.ForgetKey();
        Changed?.Invoke();
    }
}
