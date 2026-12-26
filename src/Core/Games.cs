using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zetsukae.Launcher.Core;

public sealed class Game
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string About { get; set; } = "";
    public string Price { get; set; } = "Free";
    public bool Paid { get; set; }

    // Only sent to launchers that have a licence for it.
    public bool Unannounced { get; set; }

    // From then on the server lists an unannounced game for everyone. Never sent to launchers.
    public DateTimeOffset? Announce { get; set; }

    // Free text: a date, "Out now" or "To be announced".
    public string Release { get; set; } = "";

    public string Systems { get; set; } = "";

    // Shown while there is no build yet.
    public string? Soon { get; set; }

    // From then on the server lists the game without "soon", and gives out its build if it is free. Never sent to launchers.
    public DateTimeOffset? Opens { get; set; }

    public string Accent { get; set; } = "#ffffff";
    public string Ink { get; set; } = "#000000";

    public string Store { get; set; } = "";
    public string StoreName { get; set; } = "";
    public string? StoreAction { get; set; }

    // SHA-256 of the pictures, also their name on the server.
    public string Background { get; set; } = "";

    // Upright background for phones, optional.
    public string Tall { get; set; } = "";
    public string Logo { get; set; } = "";
    public string Icon { get; set; } = "";

    public List<Achievement> Achievements { get; set; } = new();
}

public sealed class Achievement
{
    // As the game reports it, see PlayLog.
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string About { get; set; } = "";

    // Shown as a spoiler until unlocked.
    public bool Hidden { get; set; }

    // SHA-256 of the pictures, unlocked and locked. Empty when there is none.
    public string Icon { get; set; } = "";
    public string Locked { get; set; } = "";
}

public sealed class Catalog
{
    public List<Game> Games { get; set; } = new();
}

public sealed record GamesRequest(List<string> Licences);

// One signed entry per game, see Listing.
public sealed record GamesResponse(List<string> Games);

public sealed record UnlockRequest(string Key, string Os, string Arch, string Launcher, string Device);

public sealed record Unlocked(string Game, string Token, long? Until = null, string? Message = null);

public sealed record UnlockResponse(bool Ok, List<Unlocked>? Games = null, string? Message = null);

// Signed with the same key as licences. The prefix keeps one from being passed off as the other.
public static class Listing
{
    private static byte[] Marked(byte[] body) => [.. Encoding.ASCII.GetBytes("game\n"), .. body];

    // Ids become folder names.
    public static bool IsId(string id) =>
        id.Length is > 0 and <= 64 && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');

    public static bool IsHash(string hash) => hash.Length == 64 && hash.All(char.IsAsciiHexDigitLower);

    public static string Sign(Game game, ECDsa key)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(game, Shapes.Default.Game);
        return Base64Url.EncodeToString(body) + "." +
               Base64Url.EncodeToString(key.SignData(Marked(body), HashAlgorithmName.SHA256));
    }

    public static Game? Read(string signed, string publicKeyPem)
    {
        string[] parts = signed.Split('.');
        if (parts.Length != 2 || publicKeyPem.Length == 0)
            return null;
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKeyPem);
            byte[] body = Base64Url.DecodeFromChars(parts[0]);
            return key.VerifyData(Marked(body), Base64Url.DecodeFromChars(parts[1]), HashAlgorithmName.SHA256)
                && JsonSerializer.Deserialize(body, Shapes.Default.Game) is { } game && IsId(game.Id) ? game : null;
        }
        catch (Exception error) when (error is FormatException or CryptographicException or ArgumentException or JsonException)
        {
            return null;
        }
    }
}

public sealed class GamesClient(HttpClient http, ServiceInfo service, string launcherVersion)
{
    private const int LargestPicture = 8_000_000;

    private string Address(string path) => service.Server.TrimEnd('/') + path;

    // Null if the server can't be reached.
    public async Task<List<string>?> ListAsync(List<string> licences, CancellationToken cancel = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            using HttpResponseMessage response = await http.PostAsJsonAsync(Address("/v1/games"), new GamesRequest(licences),
                Shapes.Default.GamesRequest, limit.Token);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync(Shapes.Default.GamesResponse, limit.Token))?.Games;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or UriFormatException)
        {
            return null;
        }
    }

    // Asks which games a key or an itch.io account opens.
    public async Task<(List<Unlocked> Games, string Message)> UnlockAsync(string key, CancellationToken cancel = default)
    {
        var none = new List<Unlocked>();
        if (key.Length is < 8 or > Entitlements.LongestKey)
            return (none, "That does not look like a key. Paste the whole of it.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using HttpResponseMessage response = await http.PostAsJsonAsync(Address("/v1/unlock"),
                new UnlockRequest(key, Platform.Os, Platform.Arch, launcherVersion, Device.Id), Shapes.Default.UnlockRequest, limit.Token);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return (none, "Too many tries. Wait a minute, then try again.");
            if ((int)response.StatusCode >= 500)
                return (none, "The licence server is having trouble. Try again later.");
            UnlockResponse? answer = await response.Content.ReadFromJsonAsync(Shapes.Default.UnlockResponse, limit.Token);
            return (answer is { Ok: true, Games: { } games } ? games : none, answer?.Message ?? "");
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return (none, "The licence server did not answer in time.");
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or UriFormatException)
        {
            return (none, "The licence server cannot be reached.");
        }
    }

    // Downloads a picture unless it is there already. False if that fails.
    public async Task<bool> PictureAsync(string hash, string folder, CancellationToken cancel = default)
    {
        if (!Listing.IsHash(hash))
            return false;
        string file = Path.Combine(folder, hash);
        if (File.Exists(file))
            return true;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using HttpResponseMessage response = await http.GetAsync(Address("/v1/pictures/" + hash), HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is not (> 0 and <= LargestPicture))
                return false;
            byte[] picture = await response.Content.ReadAsByteArrayAsync(limit.Token);
            if (Convert.ToHexStringLower(SHA256.HashData(picture)) != hash)
                return false;
            Directory.CreateDirectory(folder);
            await File.WriteAllBytesAsync(file + ".tmp", picture, limit.Token);
            File.Move(file + ".tmp", file, overwrite: true);
            return true;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or UriFormatException)
        {
            return false;
        }
    }
}
