using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zetsukae.Launcher.Core;

// The parts of GitHub's release JSON we use.
public sealed class Release
{
    [JsonPropertyName("tag_name")] public string Tag { get; set; } = "";
    [JsonPropertyName("assets")] public List<ReleaseFile> Files { get; set; } = new();
}

public sealed class ReleaseFile
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("browser_download_url")] public string Address { get; set; } = "";
}

public enum UpdateStage
{
    // Up to date, or no answer.
    Quiet,
    Downloading,
    // Downloaded and verified, installs on restart.
    Ready,
    // Update available but the install folder is read-only.
    ByHand,
    Failed,
}

// Self-update from GitHub releases.
// The new version is downloaded, checked against SHA256SUMS.txt and started from the download folder.
// It waits for the old one to close, replaces it and restarts it. A build that can't start never replaces a working one.
public sealed class SelfUpdate
{
    public const string Latest = "https://api.github.com/repos/Zetsukae/zetsukae.com/releases/latest";
    // Downloads from anywhere else are rejected.
    public const string Downloads = "https://github.com/Zetsukae/zetsukae.com/releases/download/";
    public const string SumsName = "SHA256SUMS.txt";
    // Followed by the old exe's path and process ID.
    public const string FinishFlag = "--finish-update";
    // Passed to the old version when replacing it failed.
    public const string StillOldFlag = "--update-failed";

    private const string TagStart = "launcher-v";
    private const long Largest = 500_000_000;

    private readonly HttpClient _http;
    private readonly string _version, _folder, _target;
    private readonly string? _fileName;
    private readonly Func<string, string[], bool> _start;
    private bool _working;
    private string _ready = "", _readyHash = "";

    public SelfUpdate(HttpClient http, string version, string folder, string target, string? fileName, Func<string, string[], bool>? start = null)
    {
        (_http, _version, _folder, _target, _fileName) = (http, version, folder, target, fileName);
        _start = start ?? Start;
    }

    public static HttpClient Client(string version, HttpMessageHandler? handler = null)
    {
        HttpClient http = handler is null ? new HttpClient() : new HttpClient(handler);
        http.Timeout = Timeout.InfiniteTimeSpan;   // set per request instead
        http.MaxResponseContentBufferSize = 4_000_000;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ZetsukaeLauncher/" + version);
        return http;
    }

    public UpdateStage Stage { get; private set; }
    public string Newer { get; private set; } = "";
    public string Trouble { get; private set; } = "";
    // The checked download, once Ready. Android installs it itself instead of HandOverAsync.
    public string ReadyFile => Stage == UpdateStage.Ready ? _ready : "";
    // 0 to 1.
    public double Done { get; private set; }
    public event Action? Changed;

    // Null for releases that aren't the launcher.
    public static string? VersionOf(string tag) =>
        tag.StartsWith(TagStart, StringComparison.Ordinal) && Numbers(tag[TagStart.Length..]) is not null ? tag[TagStart.Length..] : null;

    public static bool IsNewer(string version, string than) =>
        Numbers(version) is { } a && Numbers(than) is { } b && a.CompareTo(b) > 0;

    // 0.3 equals 0.3.0. Pre-releases are ignored.
    private static Version? Numbers(string text)
    {
        string[] parts = text.Split('.');
        if (parts.Length is < 2 or > 4)
            return null;
        var numbers = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || !parts[i].All(char.IsAsciiDigit) || !int.TryParse(parts[i], out numbers[i]))
                return null;
        }
        return new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    public static string? FileFor(string os, Architecture arch) => (os, arch) switch
    {
        ("windows", Architecture.X64) => "ZetsukaeLauncherSetup.exe",
        ("linux", Architecture.X64) => "ZetsukaeLauncher-linux-x64",
        _ => null,
    };

    public static ReleaseFile? Pick(Release release, string name) =>
        release.Files.FirstOrDefault(file => file.Name == name && file.Size is > 0 and <= Largest
            && file.Address == Downloads + release.Tag + "/" + name);

    // Null if missing, malformed or listed twice with different hashes.
    public static string? HashIn(string sums, string name)
    {
        string? found = null;
        foreach (string line in sums.TrimStart('﻿').Split('\n'))
        {
            string[] parts = line.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            // sha256sum marks binary files with a star.
            if (parts.Length != 2 || (parts[1] != name && parts[1] != "*" + name))
                continue;
            string hash = parts[0].ToLowerInvariant();
            if (hash.Length != 64 || !hash.All(char.IsAsciiHexDigit) || (found is not null && found != hash))
                return null;
            found = hash;
        }
        return found;
    }

    // Never throws.
    public async Task CheckAsync(CancellationToken cancel = default)
    {
        if (_fileName is null || _working || Stage == UpdateStage.Ready)
            return;
        _working = true;
        try
        {
            Release? release = JsonSerializer.Deserialize(await AskAsync(Latest, cancel), ReleaseShapes.Default.Release);
            if (release is null || VersionOf(release.Tag) is not { } version || !IsNewer(version, _version))
            {
                // Remove the last update's download.
                if (release is not null)
                    Clean();
                Say(UpdateStage.Quiet);
                return;
            }
            // Release is still uploading, or has no build for this OS.
            if (Pick(release, _fileName) is not { } file || Pick(release, SumsName) is not { } sums)
            {
                Say(UpdateStage.Quiet);
                return;
            }
            Newer = version;
            if (!CanWriteBeside(_target))
            {
                Say(UpdateStage.ByHand);
                return;
            }
            if (HashIn(await AskAsync(sums.Address, cancel), _fileName) is not { } hash)
            {
                Say(UpdateStage.Failed, "Version " + version + " has no checksum, so it was not installed.");
                return;
            }
            Done = 0;
            Say(UpdateStage.Downloading);
            var progress = new Telling(now =>
            {
                Done = Math.Clamp(now.Received / (double)now.Total, 0, 1);
                Changed?.Invoke();
            });
            _ready = await new Downloader(_http).FetchAsync(new Uri(file.Address), new BuildInfo { Size = file.Size, Sha256 = hash }, _folder, progress, cancel);
            _readyHash = hash;
            Say(UpdateStage.Ready);
        }
        catch (InvalidDataException)
        {
            // The downloader already deleted it.
            Say(UpdateStage.Failed, "Version " + Newer + " did not match its checksum, so it was not installed.");
        }
        catch (Exception)
        {
            // Offline, rate limited, disk full: try again next time.
            Say(UpdateStage.Quiet);
        }
        finally
        {
            _working = false;
        }
    }

    // Returns true if the launcher should close now.
    public async Task<bool> HandOverAsync()
    {
        if (Stage != UpdateStage.Ready || _working)
            return false;
        _working = true;
        try
        {
            // Check again, it may have been sitting there for hours.
            if (!await MatchesAsync(_ready, _readyHash))
            {
                File.Delete(_ready);
                Say(UpdateStage.Failed, "Version " + Newer + " did not match its checksum, so it was not installed.");
                return false;
            }
            string program = Path.Combine(_folder, "ZetsukaeLauncher-" + Newer + (OperatingSystem.IsWindows() ? ".exe" : ""));
            File.Move(_ready, program, overwrite: true);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if (_start(program, new[] { FinishFlag, _target, Environment.ProcessId.ToString() }))
                return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        finally
        {
            _working = false;
        }
        Say(UpdateStage.Failed, NotPlaced);
        return false;
    }

    public const string NotPlaced = "The launcher could not be updated. It goes on as it was.";

    public void SayStillOld() => Say(UpdateStage.Failed, NotPlaced);

    // Runs in the new version (FinishFlag). Restarts the old one if it can't be replaced.
    public static bool Finish(string fresh, string target, int old, Action? placed = null, Func<string, string[], bool>? start = null,
        int tries = 20, int wait = 30_000)
    {
        if (!HasEnded(old, wait))
            return false;   // old version is still running
        bool done = Replace(fresh, target, tries);
        if (done)
            placed?.Invoke();
        (start ?? Start)(target, done ? Array.Empty<string>() : new[] { StillOldFlag });
        return done;
    }

    // Atomic, so there is never a half-written exe.
    public static bool Replace(string fresh, string target, int tries)
    {
        string beside = target + ".new";
        for (; tries > 0; tries--)
        {
            try
            {
                if (!File.Exists(target))
                    return false;   // uninstalled in the meantime
                File.Copy(fresh, beside, true);
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(beside, File.GetUnixFileMode(target) | UnixFileMode.UserRead | UnixFileMode.UserExecute);
                File.Move(beside, target, true);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Windows or antivirus can lock the file a bit longer.
                if (tries > 1)
                    Thread.Sleep(300);
            }
        }
        try { File.Delete(beside); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return false;
    }

    private static bool HasEnded(int process, int wait)
    {
        try
        {
            using Process old = Process.GetProcessById(process);
            return old.WaitForExit(wait);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static bool Start(string program, string[] args)
    {
        try
        {
            using Process? started = Process.Start(new ProcessStartInfo(program, args) { UseShellExecute = false });
            return started is not null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return false;
        }
    }

    private async Task<string> AskAsync(string address, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        return await _http.GetStringAsync(address, limit.Token);
    }

    private static async Task<bool> MatchesAsync(string path, string hash)
    {
        await using FileStream file = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file)) == hash;
    }

    private static bool CanWriteBeside(string target)
    {
        try
        {
            using var probe = new FileStream(target + ".new", FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void Clean()
    {
        try
        {
            if (Directory.Exists(_folder))
                Directory.Delete(_folder, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Still in use, cleaned up next time.
        }
    }

    private void Say(UpdateStage stage, string trouble = "")
    {
        (Stage, Trouble) = (stage, trouble);
        Changed?.Invoke();
    }

    // Progress<T> posts asynchronously and could report after Ready.
    private sealed class Telling(Action<DownloadProgress> told) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => told(value);
    }
}

[JsonSerializable(typeof(Release))]
public partial class ReleaseShapes : JsonSerializerContext;
