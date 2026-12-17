using System.Security.Cryptography;
using System.Text;

namespace Zetsukae.Launcher.Core;

// Hashed machine ID, for keys locked to one PC. The server never sees the raw ID.
public static class Device
{
    // For tests.
    public static string? Override { get; set; }

    private static string? _id;

    public static string Id => Override ?? (_id ??= Make());

    private static string Make()
    {
        string own = "";
        try
        {
            if (OperatingSystem.IsWindows())
                own = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string ?? "";
            else
                own = new[] { "/etc/machine-id", "/var/lib/dbus/machine-id" }.Where(File.Exists).Select(File.ReadAllText).FirstOrDefault() ?? "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
        }
        own = own.Trim();
        if (own.Length < 8)
            own = Kept();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("zetsukae-launcher-device|" + own)))[..40];
    }

    // No readable machine ID: make a random one and save it.
    private static string Kept()
    {
        string file = Path.Combine(Platform.ConfigFolder(), "device");
        try
        {
            if (File.Exists(file) && File.ReadAllText(file).Trim() is { Length: >= 32 } kept)
                return kept;
            string fresh = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, fresh);
            return fresh;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Environment.MachineName + "|" + Environment.UserName;
        }
    }
}
