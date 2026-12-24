using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Zetsukae.Launcher.Core;

public sealed class LicenseRefusedException() : Exception("The licence has to be checked again.");

public sealed class ManifestClient(HttpClient http, ServiceInfo service, string game, bool free = false)
{
    // Source is the base for relative URLs in the manifest.
    public async Task<(Manifest Manifest, Uri Source)> FetchAsync(string? own, string token, CancellationToken cancel = default)
    {
        Uri source;
        string text;
        if (!string.IsNullOrWhiteSpace(own))
        {
            source = Uri.TryCreate(own, UriKind.Absolute, out Uri? address) && address.Scheme is "http" or "https"
                ? address
                : new Uri(Path.GetFullPath(own));
            // Never send the token to a custom manifest URL.
            text = source.IsFile
                ? await File.ReadAllTextAsync(source.LocalPath, cancel)
                : await http.GetStringAsync(source, cancel);
        }
        else
        {
            if (service.Server.Length == 0)
                throw new HttpRequestException("This build of the launcher has no server set.");
            source = new Uri(service.Server.TrimEnd('/') + (free
                ? "/v1/free/" + Uri.EscapeDataString(game) + "/manifest"
                : "/v1/manifest?game=" + Uri.EscapeDataString(game)));
            using var request = new HttpRequestMessage(HttpMethod.Get, source);
            if (!free)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(12));
            using HttpResponseMessage response = await http.SendAsync(request, limit.Token);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new LicenseRefusedException();
            response.EnsureSuccessStatusCode();
            text = await response.Content.ReadAsStringAsync(limit.Token);
        }
        return (Parse(text, game), source);
    }

    public static Manifest Parse(string text, string game)
    {
        Manifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(text, Shapes.Default.Manifest);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("The manifest is not readable.");
        }
        if (manifest is null || manifest.Game != game || manifest.Version.Length == 0)
            throw new InvalidDataException("The manifest is not this game's.");
        foreach (var (os, build) in manifest.Builds)
        {
            if (build.Url.Length == 0 || build.Size <= 0 || build.Sha256.Length != 64 || !build.Sha256.All(Uri.IsHexDigit)
                || !Installer.Inside(build.Executable))
                throw new InvalidDataException($"The manifest's {os} build is not filled in properly.");
        }
        return manifest;
    }
}
