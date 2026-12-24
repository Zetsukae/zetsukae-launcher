using System.Reflection;
using System.Text;
using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher;

// Shortcuts start the launcher with --play, so licence and updates are checked first.
public static class Shortcuts
{
    public const string PlayFlag = "--play";

    public static bool Offered => OperatingSystem.IsWindows() || (OperatingSystem.IsLinux() && !Platform.Sandboxed);

    public static string MenuName => OperatingSystem.IsWindows() ? "Start menu" : "applications menu";

    public static string DesktopFolder => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public static string MenuFolder => OperatingSystem.IsWindows()
        ? Environment.GetFolderPath(Environment.SpecialFolder.Programs)
        : Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } data ? data
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share"), "applications");

    // icon: an exe or .ico on Windows, a .png on Linux. Returns null on failure.
    public static string? Make(string folder, Game game, string launcher, string icon)
    {
        if (folder.Length == 0 || launcher.Length == 0)
            return null;
        try
        {
            Directory.CreateDirectory(folder);
            return OperatingSystem.IsWindows() ? Link(folder, game.Name, launcher, PlayFlag + " " + game.Id, "Play " + game.Name, icon)
                : OperatingSystem.IsLinux() ? Entry(folder, game, launcher, icon)
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or TargetInvocationException
            or System.Runtime.InteropServices.COMException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    // Leaves shortcuts alone that have the same name but don't start our launcher.
    public static bool Remove(string folder, Game game)
    {
        try
        {
            if (OperatingSystem.IsLinux())
            {
                string entry = Path.Combine(folder, "zetsukae-" + game.Id + ".desktop");
                if (!File.Exists(entry))
                    return false;
                File.Delete(entry);
                return true;
            }
            string path = Path.Combine(folder, FileName(game.Name) + ".lnk");
            if (!OperatingSystem.IsWindows() || !File.Exists(path) || Type.GetTypeFromProgID("WScript.Shell") is not { } kind
                || Activator.CreateInstance(kind) is not { } shell)
                return false;
            object link = kind.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path })!;
            if (link.GetType().InvokeMember("Arguments", BindingFlags.GetProperty, null, link, null) as string != PlayFlag + " " + game.Id)
                return false;
            File.Delete(path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or TargetInvocationException
            or System.Runtime.InteropServices.COMException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    // Every game shortcut in the folder that starts a launcher, wherever that launcher is.
    public static int RemoveGames(string folder, string launcherFile)
    {
        if (!OperatingSystem.IsWindows() || !Directory.Exists(folder) || Type.GetTypeFromProgID("WScript.Shell") is not { } kind
            || Activator.CreateInstance(kind) is not { } shell)
            return 0;
        int removed = 0;
        foreach (string path in Directory.EnumerateFiles(folder, "*.lnk"))
        {
            try
            {
                object link = kind.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path })!;
                string target = link.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null) as string ?? "";
                string arguments = link.GetType().InvokeMember("Arguments", BindingFlags.GetProperty, null, link, null) as string ?? "";
                if (!arguments.StartsWith(PlayFlag + " ") || !Path.GetFileName(target).Equals(launcherFile, StringComparison.OrdinalIgnoreCase))
                    continue;
                File.Delete(path);
                removed++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or TargetInvocationException
                or System.Runtime.InteropServices.COMException or ArgumentException or NotSupportedException)
            {
            }
        }
        return removed;
    }

    public static string FileName(string name)
    {
        char[] bad = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };
        string kept = new string(name.Where(c => !bad.Contains(c) && !char.IsControl(c)).ToArray()).Trim().TrimEnd('.');
        return kept.Length > 0 ? kept : "Game";
    }

    public static string? MakeOwn(string folder, string name, string launcher)
    {
        if (folder.Length == 0 || launcher.Length == 0)
            return null;
        try
        {
            Directory.CreateDirectory(folder);
            return Link(folder, name, launcher, "", name, launcher);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or TargetInvocationException
            or System.Runtime.InteropServices.COMException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public static bool RemoveOwn(string folder, string name, string launcher)
    {
        try
        {
            string path = Path.Combine(folder, FileName(name) + ".lnk");
            if (!OperatingSystem.IsWindows() || !File.Exists(path) || Type.GetTypeFromProgID("WScript.Shell") is not { } kind
                || Activator.CreateInstance(kind) is not { } shell)
                return false;
            object link = kind.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path })!;
            string? target = link.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null) as string;
            if (!string.Equals(target, launcher, StringComparison.OrdinalIgnoreCase))
                return false;
            File.Delete(path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or TargetInvocationException
            or System.Runtime.InteropServices.COMException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static string? Link(string folder, string name, string launcher, string arguments, string says, string icon)
    {
        if (!OperatingSystem.IsWindows() || Type.GetTypeFromProgID("WScript.Shell") is not { } kind
            || Activator.CreateInstance(kind) is not { } shell)
            return null;
        string path = Path.Combine(folder, FileName(name) + ".lnk");
        object link = kind.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path })!;
        void Set(string property, string value) =>
            link.GetType().InvokeMember(property, BindingFlags.SetProperty, null, link, new object[] { value });
        Set("TargetPath", launcher);
        Set("Arguments", arguments);
        Set("WorkingDirectory", Path.GetDirectoryName(launcher) ?? "");
        Set("Description", says);
        if (File.Exists(icon))
            Set("IconLocation", icon + ",0");
        link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        return path;
    }

    private static string Entry(string folder, Game game, string launcher, string icon)
    {
        string path = Path.Combine(folder, "zetsukae-" + game.Id + ".desktop");
        // Desktop entry spec: escape backslashes, quote Exec arguments.
        static string Plain(string text) => text.Replace("\\", "\\\\").Replace("\n", " ");
        static string Quoted(string text) => "\"" + text.Replace("\\", "\\\\\\\\").Replace("\"", "\\\\\"").Replace("$", "\\\\$").Replace("`", "\\\\`") + "\"";
        var text = new StringBuilder("[Desktop Entry]\n")
            .Append("Type=Application\n")
            .Append("Name=").Append(Plain(game.Name)).Append('\n')
            .Append("Comment=").Append(Plain("Play " + game.Name)).Append('\n')
            .Append("Exec=").Append(Quoted(launcher)).Append(' ').Append(PlayFlag).Append(' ').Append(game.Id).Append('\n')
            .Append("Terminal=false\n")
            .Append("Categories=Game;\n");
        if (File.Exists(icon))
            text.Append("Icon=").Append(Plain(icon)).Append('\n');
        File.WriteAllText(path, text.ToString());
        if (!OperatingSystem.IsWindows())   // desktops ignore entries that aren't executable
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        return path;
    }
}
