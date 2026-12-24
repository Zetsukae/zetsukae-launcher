using System.Text.Json.Serialization;

namespace Zetsukae.Launcher;

// account.json
public sealed class Account
{
    public string Token { get; set; } = "";
    public string Name { get; set; } = "";

    // Original URL, the image is saved next to this file.
    public string Picture { get; set; } = "";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Account))]
public partial class AccountShapes : JsonSerializerContext;
