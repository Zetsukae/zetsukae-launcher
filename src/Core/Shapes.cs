using System.Text.Json.Serialization;

namespace Zetsukae.Launcher.Core;

// config.json
public sealed class LauncherConfig
{
    public string? InstallDir { get; set; }
    // Hide in the tray while a game runs. The name is from when the launcher closed instead.
    public bool CloseOnStart { get; set; } = true;

    // Custom manifest path or URL, for testing.
    public string? Manifest { get; set; }
}

// user_license.json
public sealed class StoredLicense
{
    public string Key { get; set; } = "";
    public string Token { get; set; } = "";
    public DateTimeOffset VerifiedAt { get; set; }

    // Latest time seen, to detect a clock that was set back.
    public DateTimeOffset LastSeen { get; set; }

    // Tester keys only.
    public DateTimeOffset? Until { get; set; }
}

// Safe to ship, neither value is secret.
public sealed class ServiceInfo
{
    public string Server { get; set; } = "";
    public string PublicKey { get; set; } = "";

    // OAuth client ID. Empty means keys only.
    public string ItchClientId { get; set; } = "";

    public string ItchSite { get; set; } = "https://itch.io";
    public string ItchApi { get; set; } = "https://api.itch.io";
}

// Game and Device are missing in requests from old launchers.
public sealed record VerifyRequest(string Key, string Os, string Arch, string Launcher, string? Game = null, string? Device = null);

// Until is for display only, the token is what counts.
public sealed record VerifyResponse(bool Ok, string? Token = null, string? Reason = null, string? Message = null, long? Until = null);

// manifest.json
public sealed class Manifest
{
    public string Game { get; set; } = "";
    public string Version { get; set; } = "";
    public string? Released { get; set; }
    public List<string> Notes { get; set; } = new();

    // Keys: windows, linux, macos, android.
    public Dictionary<string, BuildInfo> Builds { get; set; } = new();
}

public sealed class BuildInfo
{
    // Can be relative to the manifest.
    public string Url { get; set; } = "";

    public long Size { get; set; }
    public string Sha256 { get; set; } = "";

    // Path inside the zip. For android, where the download is the .apk itself, its package name.
    public string Executable { get; set; } = "";
}

// game/launcher.json, written before each start: how a game started on its own opens the launcher again.
public sealed class LauncherCommand
{
    public List<string> Command { get; set; } = new();

    // Only test builds set any, so a test game finds its test launcher.
    public Dictionary<string, string> Environment { get; set; } = new();
}

// game/build.json. Also marks the folder as ours.
public sealed class InstalledBuild
{
    public string Game { get; set; } = "";
    public string Version { get; set; } = "";
    public string Executable { get; set; } = "";
    public string Sha256 { get; set; } = "";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
    WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LauncherConfig))]
[JsonSerializable(typeof(StoredLicense))]
[JsonSerializable(typeof(ServiceInfo))]
[JsonSerializable(typeof(VerifyRequest))]
[JsonSerializable(typeof(VerifyResponse))]
[JsonSerializable(typeof(Manifest))]
[JsonSerializable(typeof(InstalledBuild))]
[JsonSerializable(typeof(Entitlement))]
[JsonSerializable(typeof(Game))]
[JsonSerializable(typeof(Catalog))]
[JsonSerializable(typeof(GamesRequest))]
[JsonSerializable(typeof(GamesResponse))]
[JsonSerializable(typeof(UnlockRequest))]
[JsonSerializable(typeof(UnlockResponse))]
[JsonSerializable(typeof(PlayRecord))]
[JsonSerializable(typeof(LauncherCommand))]
public partial class Shapes : JsonSerializerContext;
