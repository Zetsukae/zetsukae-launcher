namespace Zetsukae.Launcher.Core;

// The licence a game gets when the launcher starts it: the token the server signed, unchanged.
// A game installed by the launcher and started without one opens the launcher instead (launcher.json says how).
public static class Ticket
{
    public const string Variable = "ZETSUKAE_LAUNCHER_TICKET";
    public const string CommandFile = "launcher.json";

    // Sent by a game whose ticket did not hold, so the launcher does not just start it again.
    public const string RefusedFlag = "--licence-refused";

    public static void WriteCommand(string gameFolder)
    {
        var command = new LauncherCommand();
        if (Platform.Sandboxed)
            command.Command.AddRange(["flatpak", "run", "com.zetsukae.Launcher"]);
        else if (Environment.ProcessPath is { Length: > 0 } self)
            command.Command.Add(self);
        foreach (string name in new[] { "ZETSUKAE_SERVICE", "ZETSUKAE_HOME" })
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } set)
                command.Environment[name] = set;
        try
        {
            Files.Write(Path.Combine(gameFolder, CommandFile), command, Shapes.Default.LauncherCommand);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The game then only says to open the launcher.
        }
    }
}
