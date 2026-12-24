using System.Diagnostics;
using Microsoft.Win32;

namespace Zetsukae.Launcher;

public enum SetupTask { Install, Remove }

// The launcher is its own installer: it installs when the file is named "...Setup.exe" and uninstalls with --uninstall.
// Everything is per user, no admin rights needed.
public static class Setup
{
    public const string RemoveFlag = "--uninstall";
    // Asks a running launcher to close.
    public const string QuitFlag = "--quit";
    public const string Name = "Zetsukae Launcher";
    public const string Program = "ZetsukaeLauncher.exe";
    private const string Listing = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ZetsukaeLauncher";

    // Listed: show up in Installed apps. Tests turn it off. Home: the launcher's own folder, with the games' settings.
    public sealed record Places(string Desktop, string Menu, bool Listed, string? Home = null)
    {
        public static Places Real => new(Shortcuts.DesktopFolder, Shortcuts.MenuFolder, true, App.Home());
    }

    // The install folders of the games on this PC, and their size.
    public static (List<string> Folders, long Bytes) InstalledGames(string? home)
    {
        var folders = new List<string>();
        long bytes = 0;
        string settings = home is null ? "" : Path.Combine(home, "settings");
        if (!Directory.Exists(settings))
            return (folders, 0);
        foreach (string game in Directory.EnumerateDirectories(settings))
        {
            string install = Zetsukae.Launcher.Core.Files.Read(Path.Combine(game, "config.json"),
                Zetsukae.Launcher.Core.Shapes.Default.LauncherConfig)?.InstallDir ?? Path.Combine(game, "install");
            if (Zetsukae.Launcher.Core.Installer.Read(install) is null)
                continue;
            folders.Add(install);
            try
            {
                bytes += new DirectoryInfo(Zetsukae.Launcher.Core.Installer.GameFolder(install))
                    .EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
        return (folders, bytes);
    }

    public static SetupTask? Asked(string[] args, string? program)
    {
        if (!OperatingSystem.IsWindows())
            return null;
        if (args.Contains(RemoveFlag))
            return SetupTask.Remove;
        return program is not null && Path.GetFileNameWithoutExtension(program).Contains("setup", StringComparison.OrdinalIgnoreCase)
            ? SetupTask.Install : null;
    }

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);

    // Returns an error message, or null.
    public static string? Install(string from, string folder, bool desktop, bool menu, Places places, string version)
    {
        string target;
        try
        {
            if (folder.Length == 0 || !Path.IsPathFullyQualified(folder))
                throw new ArgumentException("not a whole path");
            folder = Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
            target = Path.Combine(folder, Program);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return "That folder cannot be used. Give a whole path, such as " + DefaultFolder;
        }
        try
        {
            if (!string.Equals(Path.GetFullPath(from), target, StringComparison.OrdinalIgnoreCase))
                File.Copy(from, target, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return File.Exists(target)
                ? "The launcher is open. Close it, then press Install again."
                : "The launcher could not be put there: " + error.Message;
        }
        // Also removes a shortcut that wasn't ticked this time.
        foreach ((string place, bool wanted) in new[] { (places.Desktop, desktop), (places.Menu, menu) })
        {
            if (wanted)
                Shortcuts.MakeOwn(place, Name, target);
            else
                Shortcuts.RemoveOwn(place, Name, target);
        }
        if (places.Listed && OperatingSystem.IsWindows())
        {
            try
            {
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(Listing);
                key.SetValue("DisplayName", Name);
                key.SetValue("DisplayVersion", version);
                key.SetValue("Publisher", "Zetsukae");
                key.SetValue("DisplayIcon", target);
                key.SetValue("InstallLocation", folder);
                key.SetValue("UninstallString", "\"" + target + "\" " + RemoveFlag);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", (int)(new FileInfo(target).Length / 1024), RegistryValueKind.DWord);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Works anyway, it's just missing from Installed apps.
            }
        }
        return null;
    }

    // Updates the version in Installed apps after a self-update.
    public static void NoteVersion(string target, string version, string listing = Listing)
    {
        if (!OperatingSystem.IsWindows())
            return;
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(listing, true);
            if (key?.GetValue("InstallLocation") is not string folder
                || !string.Equals(Path.Combine(folder, Program), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                return;
            key.SetValue("DisplayVersion", version);
            key.SetValue("EstimatedSize", (int)(new FileInfo(target).Length / 1024), RegistryValueKind.DWord);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            // Only the displayed version is outdated.
        }
    }

    // Keeps saves, keys, play time and achievements, and the games unless told otherwise. Game shortcuts always go:
    // they start the launcher. The running exe is handled by RemoveSelfLater. Returns games that could not be deleted.
    public static int Remove(string folder, Places places, string? running, bool games = false)
    {
        string target = Path.Combine(folder, Program);
        Shortcuts.RemoveOwn(places.Desktop, Name, target);
        Shortcuts.RemoveOwn(places.Menu, Name, target);
        Shortcuts.RemoveGames(places.Desktop, Program);
        Shortcuts.RemoveGames(places.Menu, Program);
        int left = 0;
        if (games)
            foreach (string install in InstalledGames(places.Home).Folders)
            {
                try
                {
                    Zetsukae.Launcher.Core.Installer.Uninstall(install);
                }
                catch (Zetsukae.Launcher.Core.InstallException)
                {
                    left++;
                }
            }
        if (places.Listed && OperatingSystem.IsWindows())
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(Listing, false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
            }
        }
        if (running is not null && string.Equals(Path.GetFullPath(running), target, StringComparison.OrdinalIgnoreCase))
            return left;
        try
        {
            File.Delete(target);
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        return left;
    }

    // A running exe can't delete itself, so a hidden cmd does it a moment later.
    public static void RemoveSelfLater(string program)
    {
        string? folder = Path.GetDirectoryName(program);
        // cmd still expands % and " inside quotes, so skip paths containing them.
        if (!OperatingSystem.IsWindows() || folder is null || program.Contains('%') || program.Contains('"'))
            return;
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe")
            {
                Arguments = $"/c ping -n 4 127.0.0.1 >nul & del /q \"{program}\" & rmdir \"{folder}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System),
            })?.Dispose();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
        }
    }
}
