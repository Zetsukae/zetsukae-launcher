// Licence check for games sold through the Zetsukae Launcher, for Godot C# or any other .NET game.
//
// The launcher starts a paid game with its licence: the ticket the server signed. A copy installed by the launcher
// (it has the launcher's build.json beside it) and started without a valid ticket opens the launcher instead, which
// checks the key and starts the game properly. Steam copies, zips and the editor are never stopped.
//
// Call it first thing, before the game shows anything:
//   string verdict = ZetsukaeLicence.Verdict("my-game", PublicKey);
//   if (verdict.Length > 0) { ZetsukaeLicence.Reopen("my-game", verdict, OS.GetUserDataDir()); GetTree().Quit(); return; }
//
// PublicKey is the server's public key (the "publicKey" the launcher is built with). It is not secret.
// Anyone who changes the game's files can remove this check: it keeps honest players honest.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

public static class ZetsukaeLicence
{
    public const string TicketVariable = "ZETSUKAE_LAUNCHER_TICKET";

    // "" if the game may start. "play" when it should be started from the launcher, "refused" when its ticket did not hold.
    public static string Verdict(string gameId, string publicKey)
    {
        string folder = AppContext.BaseDirectory;
        if (Environment.ProcessPath is { Length: > 0 } self)
            folder = Path.GetDirectoryName(self) ?? folder;
        if (!File.Exists(Path.Combine(folder, "build.json")))
            return "";
        string ticket = Environment.GetEnvironmentVariable(TicketVariable) ?? "";
        if (ticket.Length == 0)
            return "play";
        return IsValid(ticket, gameId, publicKey, DateTimeOffset.UtcNow) ? "" : "refused";
    }

    // The ticket is base64url(body) "." base64url(signature): ECDSA P-256 with SHA-256.
    public static bool IsValid(string ticket, string gameId, string publicKey, DateTimeOffset now)
    {
        string[] parts = ticket.Split('.');
        if (parts.Length != 2)
            return false;
        try
        {
            byte[] body = FromBase64Url(parts[0]);
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKey);
            if (!key.VerifyData(body, FromBase64Url(parts[1]), HashAlgorithmName.SHA256))
                return false;
            using JsonDocument read = JsonDocument.Parse(body);
            JsonElement root = read.RootElement;
            return root.TryGetProperty("game", out JsonElement game) && game.GetString() == gameId
                && root.TryGetProperty("expiresAt", out JsonElement expires) && expires.GetInt64() > now.ToUnixTimeSeconds();
        }
        catch (Exception error) when (error is FormatException or CryptographicException or ArgumentException or JsonException
            or InvalidOperationException)
        {
            return false;
        }
    }

    // Opens the launcher on this game. A launcher too old to hand over the ticket would start the game again and again:
    // the second time within 30 seconds this returns false, and the game should ask for a newer launcher instead.
    // dataFolder is any folder of the game's own, such as OS.GetUserDataDir().
    public static bool Reopen(string gameId, string verdict, string dataFolder)
    {
        string last = Path.Combine(dataFolder, "zetsukae_launcher_reopened");
        double now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        try
        {
            if (File.Exists(last) && double.TryParse(File.ReadAllText(last), NumberStyles.Float, CultureInfo.InvariantCulture, out double before)
                && now - before < 30)
            {
                File.Delete(last);
                return false;
            }
            Directory.CreateDirectory(dataFolder);
            File.WriteAllText(last, now.ToString(CultureInfo.InvariantCulture));
            string folder = Path.GetDirectoryName(Environment.ProcessPath ?? "") ?? "";
            using JsonDocument note = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "launcher.json")));
            List<string> command = note.RootElement.GetProperty("command").EnumerateArray().Select(part => part.GetString() ?? "").ToList();
            if (command.Count == 0)
                return false;
            var start = new ProcessStartInfo(command[0]) { UseShellExecute = false };
            foreach (string part in command.Skip(1))
                start.ArgumentList.Add(part);
            start.ArgumentList.Add(verdict == "refused" ? "--licence-refused" : "--play");
            start.ArgumentList.Add(gameId);
            if (note.RootElement.TryGetProperty("environment", out JsonElement environment))
                foreach (JsonProperty set in environment.EnumerateObject())
                    start.Environment[set.Name] = set.Value.GetString() ?? "";
            return Process.Start(start) is not null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException
            or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static byte[] FromBase64Url(string text)
    {
        string plain = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(plain.PadRight(plain.Length + (4 - plain.Length % 4) % 4, '='));
    }
}
