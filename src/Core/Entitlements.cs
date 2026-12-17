using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zetsukae.Launcher.Core;

// Times are Unix seconds.
public sealed record Entitlement(string Subject, string Game, long IssuedAt, long ExpiresAt, string Store);

// Signed licence answer. Only the server can create one, the launcher checks it offline with the public key.
public static class Entitlements
{
    // itch.io tokens are longer than typed keys.
    public const int LongestKey = 600;

    // Also accepts a full itch.io download page URL.
    public static string NormaliseKey(string typed)
    {
        string key = typed.Trim();
        if (Uri.TryCreate(key, UriKind.Absolute, out Uri? address) && address.Scheme is "http" or "https"
            && address.Host.EndsWith(".itch.io", StringComparison.OrdinalIgnoreCase))
        {
            string[] parts = address.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            int at = Array.LastIndexOf(parts, "download");
            if (at >= 0 && at + 1 < parts.Length)
                return parts[at + 1];
        }
        return key;
    }

    public static string Fingerprint(string key) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    public static string Sign(Entitlement entitlement, ECDsa key)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(entitlement, Shapes.Default.Entitlement);
        return Base64Url.EncodeToString(body) + "." +
               Base64Url.EncodeToString(key.SignData(body, HashAlgorithmName.SHA256));
    }

    // Null if the signature doesn't match.
    public static Entitlement? Read(string token, string publicKeyPem)
    {
        string[] parts = token.Split('.');
        if (parts.Length != 2 || publicKeyPem.Length == 0)
            return null;
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKeyPem);
            byte[] body = Base64Url.DecodeFromChars(parts[0]);
            return key.VerifyData(body, Base64Url.DecodeFromChars(parts[1]), HashAlgorithmName.SHA256)
                ? JsonSerializer.Deserialize(body, Shapes.Default.Entitlement)
                : null;
        }
        catch (Exception error) when (error is FormatException or CryptographicException or ArgumentException or JsonException)
        {
            return null;
        }
    }
}
