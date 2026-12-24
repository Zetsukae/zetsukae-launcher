using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher.Mobile;

// The games the server lists, and the ones a key opened. No accounts on phones.
public sealed class PhoneShelf
{
    private readonly HttpClient _http;
    private readonly GamesClient _client;
    private readonly ServiceInfo _service;
    private readonly string _home;
    private readonly IPhone _phone;
    private List<string> _signed = new();

    public PhoneShelf(ServiceInfo service, string home, string version, IPhone phone)
    {
        (_service, _home, _phone, Version) = (service, home, phone, version);
        _http = SelfUpdate.Client(version);
        _client = new GamesClient(_http, service, version);
        if (Files.Read(GamesFile, Shapes.Default.GamesResponse) is { Games: { } last })
            Stock(last);
    }

    public string Version { get; }
    public IReadOnlyList<PhoneGame> Games { get; private set; } = Array.Empty<PhoneGame>();
    public bool HasServer => _service.Server.Length > 0;
    public bool Loading { get; private set; }
    public string Trouble { get; private set; } = "";
    public event Action? Changed;

    private string GamesFile => Path.Combine(_home, "games.json");
    private string GamesFolder => Path.Combine(_home, "games");
    private string PicturesFolder => Path.Combine(_home, "pictures");

    // Null if it hasn't been downloaded.
    public string? Picture(string hash) =>
        Listing.IsHash(hash) && Path.Combine(PicturesFolder, hash) is var file && File.Exists(file) ? file : null;

    public async Task StartAsync()
    {
        await LoadAsync();
        await Task.WhenAll(Games.ToList().Select(game => game.CheckAsync()));
    }

    public void Look()
    {
        foreach (PhoneGame game in Games)
            game.Look();
    }

    // The server knows which game a key is for, and refuses keys of games that are not on Android.
    public async Task<(PhoneGame? Game, string Said)> RedeemAsync(string typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
            return (null, "Type or paste the key first.");
        if (!HasServer)
            return (null, "This build of the launcher has no server set.");
        string key = Entitlements.NormaliseKey(typed);
        (List<Unlocked> given, string said) = await _client.UnlockAsync(key);
        var opened = new List<string>();
        foreach (Unlocked one in given.Where(one => Listing.IsId(one.Game)))
            if (LicenceOf(one.Game).Take(key, one.Token, one.Until))
            {
                opened.Add(one.Game);
                said = one.Message ?? said;
            }
        if (opened.Count == 0)
            return (null, said.Length > 0 ? said : "That key was not accepted.");
        // The key may open a hidden game, or one that everyone else still waits for.
        await LoadAsync();
        PhoneGame? game = Games.FirstOrDefault(one => opened.Contains(one.Game.Id));
        if (game is null)
            return (null, "The key was accepted, but its game could not be loaded. Try again.");
        await game.CheckAsync();
        return (game, said.Length > 0 ? said : "Key accepted.");
    }

    private LicenseClient LicenceOf(string id) => new(_http, _service, Path.Combine(GamesFolder, id), Version, id);

    private async Task LoadAsync()
    {
        if (!HasServer || Loading)
            return;
        (Loading, Trouble) = (true, "");
        Changed?.Invoke();
        try
        {
            List<string> licences = !Directory.Exists(GamesFolder) ? new()
                : Directory.GetDirectories(GamesFolder).Select(folder => LicenceOf(Path.GetFileName(folder)).Token).Where(token => token.Length > 0).ToList();
            if (await _client.ListAsync(licences) is not { } signed)
            {
                Trouble = "The games could not be loaded. Check your connection, then try again.";
                return;
            }
            List<Game> games = signed.Select(entry => Listing.Read(entry, _service.PublicKey)).OfType<Game>().ToList();
            if (games.Count < signed.Count)
            {
                Trouble = "The server's list of games could not be trusted.";
                return;
            }
            string[] pictures = games.SelectMany(Pictures).Distinct().ToArray();
            await Task.WhenAll(pictures.Select(hash => _client.PictureAsync(hash, PicturesFolder)));
            Stock(signed);
            Keep(pictures);
        }
        finally
        {
            Loading = false;
            Changed?.Invoke();
        }
    }

    private static IEnumerable<string> Pictures(Game game) =>
        new[] { game.Background, game.Tall, game.Logo, game.Icon }.Where(hash => hash.Length > 0);

    private void Stock(List<string> signed)
    {
        var games = new List<PhoneGame>();
        foreach (Game game in signed.Select(entry => Listing.Read(entry, _service.PublicKey)).OfType<Game>()
                     .Where(game => !game.Unannounced || LicenceOf(game.Id).Stored is not null).DistinctBy(game => game.Id))
        {
            PhoneGame? one = Games.FirstOrDefault(known => known.Game.Id == game.Id);
            if (one is null)
            {
                one = new PhoneGame(game, _service, _http, Path.Combine(GamesFolder, game.Id), Version, _phone);
                one.Changed += () => Changed?.Invoke();
            }
            one.Game = game;
            games.Add(one);
        }
        (_signed, Games) = (signed, games);
    }

    // For offline starts. Pictures nothing uses any more go.
    private void Keep(string[] pictures)
    {
        try
        {
            Files.Write(GamesFile, new GamesResponse(_signed), Shapes.Default.GamesResponse);
            foreach (string file in Directory.Exists(PicturesFolder) ? Directory.GetFiles(PicturesFolder) : Array.Empty<string>())
                if (!pictures.Contains(Path.GetFileName(file)))
                    File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Downloaded again next time.
        }
    }
}
