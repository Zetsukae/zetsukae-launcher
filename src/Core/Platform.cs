using System.Runtime.InteropServices;

namespace Zetsukae.Launcher.Core;

public static class Platform
{
    public static string Os => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    // Running as a Flatpak: no self-update, no shortcuts, only our own data folder persists.
    public static bool Sandboxed { get; } = OperatingSystem.IsLinux() && File.Exists("/.flatpak-info");

    public static string Arch => RuntimeInformation.OSArchitecture switch
    {
        Architecture.Arm64 => "arm64",
        Architecture.X86 => "x86",
        _ => "x86_64",
    };

    public static string ConfigFolder()
    {
        if (OperatingSystem.IsWindows())
            return Path.Combine(Folder(Environment.SpecialFolder.ApplicationData), "ZetsukaeLauncher");
        if (OperatingSystem.IsMacOS())
            return Path.Combine(Home, "Library", "Application Support", "ZetsukaeLauncher");
        return Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "zetsukae-launcher");
    }

    private static string Home => Folder(Environment.SpecialFolder.UserProfile);

    private static string Folder(Environment.SpecialFolder which) => Environment.GetFolderPath(which);

    private static string Xdg(string variable, string otherwise) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } set ? set : Path.Combine(Home, otherwise);
}
