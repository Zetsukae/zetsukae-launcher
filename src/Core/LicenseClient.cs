using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Zetsukae.Launcher.Core;

public enum Standing
{
    // No key stored.
    None,
    // Valid, playable offline.
    Good,
    // Has to be checked online again.
    Stale,
}

public enum CheckKind { Accepted, Refused, Unreachable }

public sealed record CheckOutcome(CheckKind Kind, string Message);

public sealed class LicenseClient(HttpClient http, ServiceInfo service, string configFolder, string launcherVersion,
    string game, TimeProvider? clock = null)
{
    // Further back than this counts as changing the clock on purpose.
    private static readonly TimeSpan SetBack = TimeSpan.FromDays(2);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly string _path = Path.Combine(configFolder, "user_license.json");

    public StoredLicense? Stored => Files.Read(_path, Shapes.Default.StoredLicense);

    // Offline check.
    public (Standing Standing, Entitlement? Entitlement) Look()
    {
        if (Stored is not { Key.Length: > 0 } kept)
            return (Standing.None, null);
        Entitlement? entitlement = Entitlements.Read(kept.Token, service.PublicKey);
        if (entitlement is null || entitlement.Game != game
            || entitlement.Subject != Entitlements.Fingerprint(kept.Key))
            return (Standing.Stale, null);

        DateTimeOffset now = _clock.GetUtcNow();
        if (now < kept.LastSeen - SetBack || now >= DateTimeOffset.FromUnixTimeSeconds(entitlement.ExpiresAt))
            return (Standing.Stale, entitlement);
        if (now > kept.LastSeen + TimeSpan.FromMinutes(1))
        {
            kept.LastSeen = now;
            Keep(kept);
        }
        return (Standing.Good, entitlement);
    }

    public string Token => Stored?.Token ?? "";

    public void Forget() => File.Delete(_path);

    public async Task<CheckOutcome> VerifyAsync(string typed, CancellationToken cancel = default)
    {
        string key = Entitlements.NormaliseKey(typed);
        if (key.Length is < 8 or > Entitlements.LongestKey)
            return new CheckOutcome(CheckKind.Refused, "That does not look like a key. Paste the whole of it.");
        if (service.Server.Length == 0 || service.PublicKey.Length == 0)
            return new CheckOutcome(CheckKind.Unreachable, "This build of the launcher has no licence server set.");

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            using HttpResponseMessage response = await http.PostAsJsonAsync(
                service.Server.TrimEnd('/') + "/v1/verify",
                new VerifyRequest(key, Platform.Os, Platform.Arch, launcherVersion, game, Device.Id),
                Shapes.Default.VerifyRequest, limit.Token);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return new CheckOutcome(CheckKind.Unreachable, "Too many tries. Wait a minute, then try again.");
            if ((int)response.StatusCode >= 500)
                return new CheckOutcome(CheckKind.Unreachable, "The licence server is having trouble. Try again later.");

            VerifyResponse? answer = await response.Content.ReadFromJsonAsync(Shapes.Default.VerifyResponse, limit.Token);
            if (response.StatusCode == HttpStatusCode.Forbidden || answer is { Ok: false })
            {
                // Revoked key.
                if (Stored?.Key == key)
                    Forget();
                return new CheckOutcome(CheckKind.Refused, answer?.Message ?? "That key was not accepted.");
            }
            if (!response.IsSuccessStatusCode || answer?.Token is not { } token || !Take(key, token, answer.Until))
                return new CheckOutcome(CheckKind.Unreachable, "The server's answer could not be trusted.");
            return new CheckOutcome(CheckKind.Accepted, key.StartsWith(ItchSignIn.Prefix, StringComparison.Ordinal) ? "Signed in. Your itch.io account owns the game."
                : answer.Message is { Length: > 0 and < 200 } said ? said : "Key accepted.");
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new CheckOutcome(CheckKind.Unreachable, "The licence server did not answer in time.");
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or UriFormatException)
        {
            return new CheckOutcome(CheckKind.Unreachable, "The licence server cannot be reached.");
        }
    }

    // Saves a licence from the server. False if it isn't for this key and game.
    public bool Take(string key, string token, long? until)
    {
        if (Entitlements.Read(token, service.PublicKey) is not { } entitlement
            || entitlement.Subject != Entitlements.Fingerprint(key) || entitlement.Game != game)
            return false;
        DateTimeOffset now = _clock.GetUtcNow();
        Keep(new StoredLicense
        {
            Key = key, Token = token, VerifiedAt = now, LastSeen = now,
            Until = until is > 0 and < 32_503_680_000 ? DateTimeOffset.FromUnixTimeSeconds(until.Value) : null,
        });
        return true;
    }

    private void Keep(StoredLicense license) =>
        Files.Write(_path, license, Shapes.Default.StoredLicense, ownerOnly: true);
}
