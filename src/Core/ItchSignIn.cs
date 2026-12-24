using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zetsukae.Launcher.Core;

// The message is shown to the player.
public sealed class SignInException(string message) : Exception(message);

// itch.io OAuth with PKCE in the player's browser: https://itch.io/docs/api/oauth
// The token can only read the profile and check ownership.
public sealed class ItchSignIn(HttpClient http, ServiceInfo service)
{
    // Marks a stored key as an itch.io token.
    public const string Prefix = "itch-oauth:";

    public const string Scope = "profile:me game:view:ownership";

    private const string CallbackPath = "/itch/callback";

    public bool Offered => service.ItchClientId.Length > 0 && service.Server.Length > 0;

    public async Task<string> AskAsync(Func<string, bool> open, CancellationToken cancel)
    {
        if (!Offered)
            throw new SignInException("This build of the launcher cannot sign in with itch.io.");
        string verifier = Url64(RandomNumberGenerator.GetBytes(48));
        string challenge = Url64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string state = Url64(RandomNumberGenerator.GetBytes(18));

        // itch.io allows any port for loopback redirects.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        string redirect = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}{CallbackPath}";
        string ask = service.ItchSite.TrimEnd('/') + "/user/oauth"
            + "?client_id=" + Uri.EscapeDataString(service.ItchClientId)
            + "&scope=" + Uri.EscapeDataString(Scope)
            + "&response_type=code"
            + "&redirect_uri=" + Uri.EscapeDataString(redirect)
            + "&state=" + state
            + "&code_challenge=" + challenge
            + "&code_challenge_method=S256";
        if (!open(ask))
            throw new SignInException("The browser could not be opened.");

        string code = await WaitAsync(listener, state, cancel);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = verifier,
                ["redirect_uri"] = redirect,
                ["client_id"] = service.ItchClientId,
            });
            using HttpResponseMessage response = await http.PostAsync(service.ItchApi.TrimEnd('/') + "/oauth/token", form, limit.Token);
            using JsonDocument answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));
            if (response.IsSuccessStatusCode && answer.RootElement.TryGetProperty("access_token", out JsonElement token)
                && token.GetString() is { Length: > 0 } got)
                return got;
            throw new SignInException("itch.io did not finish the sign-in. Try again.");
        }
        catch (Exception error) when (error is HttpRequestException or JsonException
            || (error is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            throw new SignInException("itch.io could not be reached to finish the sign-in.");
        }
    }

    public async Task<string?> NameAsync(string token, CancellationToken cancel = default) =>
        (await ProfileAsync(token, cancel))?.Name;

    // Null if itch.io doesn't answer. Picture is empty if there is none.
    public async Task<(string Name, string Picture)?> ProfileAsync(string token, CancellationToken cancel = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, service.ItchApi.TrimEnd('/') + "/profile");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage response = await http.SendAsync(request, limit.Token);
            using JsonDocument answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));
            if (!response.IsSuccessStatusCode || !answer.RootElement.TryGetProperty("user", out JsonElement user)
                || !user.TryGetProperty("username", out JsonElement name) || name.GetString() is not { } called)
                return null;
            string picture = user.TryGetProperty("cover_url", out JsonElement cover) && cover.ValueKind == JsonValueKind.String
                ? cover.GetString() ?? "" : "";
            return (called, picture);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or OperationCanceledException)
        {
            return null;
        }
    }

    private static async Task<string> WaitAsync(TcpListener listener, string state, CancellationToken cancel)
    {
        while (true)
        {
            using TcpClient browser = await listener.AcceptTcpClientAsync(cancel);
            await using NetworkStream stream = browser.GetStream();
            string? line = await FirstLineAsync(stream, cancel);
            string[] parts = (line ?? "").Split(' ');
            if (parts.Length < 2 || parts[0] != "GET" || !Uri.TryCreate("http://127.0.0.1" + parts[1], UriKind.Absolute, out Uri? asked)
                || asked.AbsolutePath != CallbackPath)
            {
                await AnswerAsync(stream, 404, "Not found.", cancel);
                continue;   // favicon or something else
            }
            Dictionary<string, string> query = asked.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => pair.Split('=', 2)).Where(pair => pair.Length == 2)
                .GroupBy(pair => pair[0]).ToDictionary(group => group.Key, group => Uri.UnescapeDataString(group.First()[1]));
            if (query.GetValueOrDefault("state") != state)
            {
                await AnswerAsync(stream, 400, "This sign-in was not started by the launcher.", cancel);
                continue;
            }
            if (query.GetValueOrDefault("code") is { Length: > 0 } code)
            {
                await AnswerAsync(stream, 200, "Signed in. You can close this tab and go back to the launcher.", cancel);
                return code;
            }
            await AnswerAsync(stream, 200, "The sign-in was not allowed. You can close this tab.", cancel);
            throw new SignInException("The sign-in was not allowed on itch.io.");
        }
    }

    private static async Task<string?> FirstLineAsync(NetworkStream stream, CancellationToken cancel)
    {
        var buffer = new byte[4096];
        int held = 0;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            while (held < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(held), limit.Token);
                if (read == 0)
                    break;
                held += read;
                int end = Array.IndexOf(buffer, (byte)'\n', 0, held);
                if (end >= 0)
                    return Encoding.ASCII.GetString(buffer, 0, end).TrimEnd('\r');
            }
        }
        catch (Exception error) when (error is IOException || (error is OperationCanceledException && !cancel.IsCancellationRequested))
        {
        }
        return null;
    }

    private static async Task AnswerAsync(NetworkStream stream, int status, string words, CancellationToken cancel)
    {
        byte[] body = Encoding.UTF8.GetBytes(
            "<!doctype html><meta charset=utf-8><title>Zetsukae Launcher</title>" +
            "<body style=\"font:16px system-ui;background:#14141a;color:#eee;display:grid;place-items:center;height:100vh;margin:0\">" +
            "<p>" + WebUtility.HtmlEncode(words) + "</p>");
        byte[] head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Error")}\r\nContent-Type: text/html; charset=utf-8\r\n" +
            $"Content-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
        try
        {
            await stream.WriteAsync(head, cancel);
            await stream.WriteAsync(body, cancel);
        }
        catch (IOException)
        {
        }
    }

    private static string Url64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
