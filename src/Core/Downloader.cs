using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Zetsukae.Launcher.Core;

public sealed record DownloadProgress(long Received, long Total, double BytesPerSecond);

// Downloads a build and checks its size and SHA-256. Resumes interrupted downloads.
public sealed class Downloader(HttpClient http)
{
    private static readonly TimeSpan Stall = TimeSpan.FromSeconds(30);

    public async Task<string> FetchAsync(Uri from, BuildInfo build, string folder, IProgress<DownloadProgress>? progress,
        CancellationToken cancel = default)
    {
        Directory.CreateDirectory(folder);
        string name = build.Sha256[..16].ToLowerInvariant();
        string part = Path.Combine(folder, name + ".part"), done = Path.Combine(folder, name + ".zip");
        // Leftover partial downloads of other versions.
        foreach (string other in Directory.GetFiles(folder))
        {
            if (other != part && other != done && other.EndsWith(".part", StringComparison.Ordinal))
                File.Delete(other);
        }
        if (File.Exists(done) && await MatchesAsync(done, build, cancel))
            return done;

        long have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (have > build.Size)
        {
            File.Delete(part);
            have = 0;
        }
        if (have < build.Size)
            await CopyAsync(from, build, part, have, progress, cancel);

        long size = new FileInfo(part).Length;
        if (size < build.Size)
            throw new IOException("The download stopped early. Press the button again to carry on.");
        if (size > build.Size || !await MatchesAsync(part, build, cancel))
        {
            File.Delete(part);
            throw new InvalidDataException("The download did not match its checksum and was thrown away. Try again.");
        }
        File.Move(part, done, overwrite: true);
        return done;
    }

    private async Task CopyAsync(Uri from, BuildInfo build, string part, long have, IProgress<DownloadProgress>? progress,
        CancellationToken cancel)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stall.CancelAfter(Stall);
        HttpResponseMessage? response = null;
        Stream source;
        try
        {
            if (from.IsFile)
            {
                source = File.OpenRead(from.LocalPath);
                source.Seek(have, SeekOrigin.Begin);
            }
            else
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, from);
                if (have > 0)
                    request.Headers.Range = new RangeHeaderValue(have, null);
                response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token);
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    throw new IOException("The download link ran out. Press the button again.");
                response.EnsureSuccessStatusCode();
                if (response.StatusCode != HttpStatusCode.PartialContent)
                    have = 0;   // server ignored the range request
                source = await response.Content.ReadAsStreamAsync(stall.Token);
            }

            await using (source)
            await using (var target = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create,
                             FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 16];
                long received = have, atLast = have;
                var watch = Stopwatch.StartNew();
                double speed = 0;
                while (true)
                {
                    stall.CancelAfter(Stall);
                    int read = await source.ReadAsync(buffer, stall.Token);
                    if (read == 0)
                        break;
                    await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                    received += read;
                    if (received > build.Size)
                        break;   // bigger than announced, the hash check will reject it
                    if (watch.ElapsedMilliseconds >= 100 || received == build.Size)
                    {
                        double now = (received - atLast) / Math.Max(watch.Elapsed.TotalSeconds, 0.001);
                        speed = speed <= 0 ? now : speed * 0.8 + now * 0.2;
                        atLast = received;
                        watch.Restart();
                        progress?.Report(new DownloadProgress(received, build.Size, speed));
                    }
                }
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new IOException("The download stalled. Press the button again to carry on.");
        }
        finally
        {
            response?.Dispose();
        }
    }

    private static async Task<bool> MatchesAsync(string path, BuildInfo build, CancellationToken cancel)
    {
        await using FileStream file = File.OpenRead(path);
        if (file.Length != build.Size)
            return false;
        byte[] hash = await SHA256.HashDataAsync(file, cancel);
        return Convert.ToHexString(hash).Equals(build.Sha256, StringComparison.OrdinalIgnoreCase);
    }
}
