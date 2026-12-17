using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Zetsukae.Launcher.Core;

// Writes go through a temp file so a crash can't leave a half-written one.
public static class Files
{
    public static T? Read<T>(string path, JsonTypeInfo<T> shape) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), shape) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static void Write<T>(string path, T value, JsonTypeInfo<T> shape, bool ownerOnly = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string fresh = path + ".tmp";
        File.WriteAllText(fresh, JsonSerializer.Serialize(value, shape));
        if (ownerOnly && !OperatingSystem.IsWindows())
            File.SetUnixFileMode(fresh, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(fresh, path, overwrite: true);
    }
}
