// Achievements for games started by the Zetsukae Launcher, for Godot C# or any other .NET game.
//
//   ZetsukaeLauncher.Unlock("FIRST_STEP");
//
// Outside the launcher (Steam, the editor, a zip) nothing happens, so it is safe to call next to Steam's own unlock.
// Unlocking the same achievement again does no harm.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class ZetsukaeLauncher
{
    private static readonly string Inbox = Environment.GetEnvironmentVariable("ZETSUKAE_LAUNCHER_ACHIEVEMENTS") ?? "";
    private static readonly HashSet<string> Sent = new();

    // True when the launcher started the game.
    public static bool IsActive => Inbox.Length > 0;

    // Ids use capital letters, digits and underscores, up to 64 characters.
    public static void Unlock(string id)
    {
        if (Inbox.Length == 0 || id.Length is 0 or > 64 || !id.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_'))
            return;
        lock (Sent)
        {
            if (Sent.Contains(id))
                return;
            try
            {
                File.AppendAllText(Inbox, id + "\n");
                Sent.Add(id);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Tried again on the next unlock call.
            }
        }
    }
}
