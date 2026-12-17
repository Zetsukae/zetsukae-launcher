using System.IO.Compression;

namespace Zetsukae.Launcher.Core;

// The message is shown to the player.
public sealed class InstallException(string message) : Exception(message);

// Unpacks next to the old version and swaps at the end. Never touches folders without our build.json.
public static class Installer
{
    private const string Marker = "build.json";

    public static string GameFolder(string install) => Path.Combine(install, "game");

    public static InstalledBuild? Read(string install)
    {
        InstalledBuild? build = Files.Read(Path.Combine(GameFolder(install), Marker), Shapes.Default.InstalledBuild);
        return build is { Game.Length: > 0, Version.Length: > 0 } && Inside(build.Executable)
               && File.Exists(Path.Combine(GameFolder(install), build.Executable))
            ? build
            : null;
    }

    // Blocks path traversal.
    public static bool Inside(string path) =>
        path.Length > 0 && !Path.IsPathRooted(path) && !path.Contains(':')
        && !path.Split('/', '\\').Any(part => part is "..");

    public static void Install(string zip, string install, BuildInfo build, string version, string of,
        CancellationToken cancel = default)
    {
        string game = GameFolder(install), fresh = game + ".new", old = game + ".old";
        foreach (string folder in new[] { game, fresh, old })
            Guard(folder);
        Remove(fresh);
        Remove(old);

        Directory.CreateDirectory(fresh);
        var mark = new InstalledBuild { Game = of };
        // Write the marker first so a half-unpacked folder can be cleaned up later.
        Files.Write(Path.Combine(fresh, Marker), mark, Shapes.Default.InstalledBuild);
        Unpack(zip, fresh, cancel);

        string program = Path.Combine(fresh, build.Executable);
        if (!Inside(build.Executable) || !File.Exists(program))
            throw new InstallException($"The download has no {build.Executable} in it.");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(program, File.GetUnixFileMode(program) | UnixFileMode.UserExecute);
        (mark.Version, mark.Executable, mark.Sha256) = (version, build.Executable, build.Sha256.ToLowerInvariant());
        Files.Write(Path.Combine(fresh, Marker), mark, Shapes.Default.InstalledBuild);

        bool had = Directory.Exists(game);
        try
        {
            if (had)
                Directory.Move(game, old);
            Directory.Move(fresh, game);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (had && !Directory.Exists(game) && Directory.Exists(old))
                Directory.Move(old, game);
            throw new InstallException("The game's folder is in use. Close the game, then try again.");
        }
        try
        {
            Remove(old);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Retried on the next install.
        }
    }

    // Removes only folders we marked. The install folder itself goes only if it ends up empty.
    public static void Uninstall(string install)
    {
        string game = GameFolder(install);
        try
        {
            foreach (string folder in new[] { game, game + ".new", game + ".old" })
            {
                Guard(folder);
                Remove(folder);
            }
            foreach (string left in new[] { ".download", ".lock" })
            {
                string path = Path.Combine(install, left);
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
                else
                    File.Delete(path);
            }
            if (Directory.Exists(install) && !Directory.EnumerateFileSystemEntries(install).Any())
                Directory.Delete(install);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new InstallException("The game's folder is in use. Close the game, then try again.");
        }
    }

    // Renames on the same disk, copies to another one. The old copy is deleted last.
    public static void Move(string from, string to, Action placed)
    {
        string old = GameFolder(from), game = GameFolder(to), fresh = game + ".new";
        string inside = Path.GetFullPath(old) + Path.DirectorySeparatorChar;
        if ((Path.GetFullPath(to) + Path.DirectorySeparatorChar).StartsWith(inside,
                OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
            throw new InstallException("That folder is inside the game itself. Choose another one.");
        if (Directory.Exists(game) && Directory.EnumerateFileSystemEntries(game).Any())
            throw new InstallException($"There is something in {game} already. Choose another folder.");
        Guard(fresh);
        try
        {
            // Windows can't rename a running game's folder, so find out before copying.
            Directory.Move(old, old + ".moving");
            Directory.Move(old + ".moving", old);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new InstallException("The game's folder is in use. Close the game, then try again.");
        }
        Directory.CreateDirectory(to);
        if (Directory.Exists(game))
            Directory.Delete(game);
        try
        {
            Directory.Move(old, game);
        }
        catch (IOException)
        {
            // Different disk.
            Remove(fresh);
            try
            {
                var files = new DirectoryInfo(old).EnumerateFiles("*", SearchOption.AllDirectories).ToList();
                long size = files.Sum(file => file.Length);
                if (Room(to) is { } room && room < size + 50_000_000)
                    throw new InstallException($"Not enough room: about {(size + 50_000_000) / 1_000_000} MB are needed there.");
                Directory.CreateDirectory(fresh);
                // Marker first, same reason as in Install.
                File.Copy(Path.Combine(old, Marker), Path.Combine(fresh, Marker));
                foreach (FileInfo file in files)
                {
                    string copy = Path.Combine(fresh, Path.GetRelativePath(old, file.FullName));
                    Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                    file.CopyTo(copy, overwrite: true);
                }
                Directory.Move(fresh, game);
            }
            catch
            {
                try { Remove(fresh); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                throw;
            }
        }
        placed();
        try
        {
            Uninstall(from);
        }
        catch (InstallException)
        {
            // The move itself worked, some old files are just left behind.
        }
    }

    // Null if unknown, e.g. on a network folder.
    public static long? Room(string folder)
    {
        try
        {
            folder = Path.GetFullPath(folder);
            return new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(folder)! : folder).AvailableFreeSpace;
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void Unpack(string zip, string into, CancellationToken cancel)
    {
        string root = Path.GetFullPath(into) + Path.DirectorySeparatorChar;
        using ZipArchive archive = ZipFile.OpenRead(zip);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            cancel.ThrowIfCancellationRequested();
            string path = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!path.StartsWith(root, StringComparison.Ordinal))
                throw new InstallException("The download tries to write outside the game's folder. It was not installed.");
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(path);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, overwrite: true);
            // Restore Unix permissions from the zip.
            int mode = (entry.ExternalAttributes >> 16) & 0x1FF;
            if (!OperatingSystem.IsWindows() && mode != 0)
                File.SetUnixFileMode(path, (UnixFileMode)mode | UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static bool Ours(string folder) =>
        Files.Read(Path.Combine(folder, Marker), Shapes.Default.InstalledBuild) is { Game.Length: > 0 };

    private static void Guard(string folder)
    {
        if (Directory.Exists(folder) && !Ours(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new InstallException($"{folder} holds files this launcher did not put there. Choose another install folder.");
    }

    private static void Remove(string folder)
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }
}
