using System.Diagnostics;

namespace Zetsukae.Launcher.Core;

public static class GameProcess
{
    public static Process Start(string install, InstalledBuild build, IReadOnlyDictionary<string, string>? environment = null)
    {
        string folder = Path.GetFullPath(Installer.GameFolder(install));
        string program = Path.GetFullPath(Path.Combine(folder, build.Executable));
        if (!Installer.Inside(build.Executable) || !program.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("The installed build names a program outside its folder.");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(program, File.GetUnixFileMode(program) | UnixFileMode.UserExecute);
        var start = new ProcessStartInfo(program) { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true };
        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
            start.Environment[name] = value;
        return Process.Start(start) ?? throw new InvalidOperationException("The system did not start it.");
    }

    // The copy a game started of itself before it closed (Bandrift does for frame generation), null if there is none.
    public static Process? Successor(string install, InstalledBuild build, DateTime since)
    {
        string program = Path.GetFullPath(Path.Combine(Installer.GameFolder(install), build.Executable));
        string name = OperatingSystem.IsWindows() ? Path.GetFileNameWithoutExtension(program) : Path.GetFileName(program);
        StringComparison same = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        Process? found = null;
        foreach (Process one in Process.GetProcessesByName(name))
        {
            try
            {
                if (found is null && !one.HasExited && one.StartTime >= since && string.Equals(one.MainModule?.FileName, program, same))
                {
                    found = one;
                    continue;
                }
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // Closed in the meantime, or not ours to look at.
            }
            one.Dispose();
        }
        return found;
    }

    // 0 where the system only tells it to the program that started the game.
    public static int ExitCode(Process game)
    {
        try
        {
            return game.ExitCode;
        }
        catch (InvalidOperationException)
        {
            return 0;
        }
    }
}
