using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Zetsukae.Launcher;

// The achievement sound. Windows plays it from memory; Linux hands a copy of the file to the first sound player found.
public static class Chime
{
    private static IntPtr _sound;
    private static string? _file;

    // Test runs set ZETSUKAE_QUIET: they must never make a sound.
    public static bool Quiet { get; set; } = Environment.GetEnvironmentVariable("ZETSUKAE_QUIET") is { Length: > 0 };

    public static void Play(string home)
    {
        if (Quiet)
            return;
        try
        {
            if (OperatingSystem.IsWindows())
                PlayFromMemory();
            else if (OperatingSystem.IsLinux())
                PlayWithPlayer(home);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
            or DllNotFoundException or EntryPointNotFoundException)
        {
            // No sound then; the popup still shows.
        }
    }

    private static byte[] Bytes()
    {
        using Stream asset = AssetLoader.Open(new Uri("avares://ZetsukaeLauncher/Assets/unlock.wav"));
        using var copy = new MemoryStream();
        asset.CopyTo(copy);
        return copy.ToArray();
    }

    [DllImport("winmm.dll", SetLastError = true)]
    private static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);

    private static void PlayFromMemory()
    {
        // Kept for the whole run: an asynchronous sound reads it while it plays.
        if (_sound == IntPtr.Zero)
        {
            byte[] bytes = Bytes();
            _sound = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, _sound, bytes.Length);
        }
        const uint Async = 0x0001, NoDefault = 0x0002, Memory = 0x0004;
        PlaySound(_sound, IntPtr.Zero, Async | NoDefault | Memory);
    }

    private static void PlayWithPlayer(string home)
    {
        if (_file is null)
        {
            string file = Path.Combine(home, "unlock.wav");
            byte[] bytes = Bytes();
            if (!File.Exists(file) || new FileInfo(file).Length != bytes.Length)
            {
                Directory.CreateDirectory(home);
                File.WriteAllBytes(file, bytes);
            }
            _file = file;
        }
        string sound = _file;
        // In the background: a player that starts but can't reach the sound server fails, and the next is tried.
        // The Flatpak only reaches PulseAudio (PipeWire answers it too), so paplay comes first.
        Task.Run(() =>
        {
            foreach (string player in new[] { "paplay", "pw-play", "aplay" })
            {
                try
                {
                    using Process? started = Process.Start(new ProcessStartInfo(player, [sound])
                    {
                        UseShellExecute = false, CreateNoWindow = true,
                    });
                    if (started is null)
                        continue;
                    if (!started.WaitForExit(15000) || started.ExitCode == 0)
                        return;
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // Not installed, try the next one.
                }
            }
        });
    }
}
