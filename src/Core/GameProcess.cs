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
}
