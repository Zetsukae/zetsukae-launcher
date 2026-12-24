using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace Zetsukae.Launcher;

// Single instance through a per-user named pipe. Unlike a lock file, nothing is left behind after a crash.
public static class SingleInstance
{
    // Includes the settings folder so a test copy can run next to the real one.
    public static string NameFor(string home) => "ZetsukaeLauncher-" +
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName + "|" + Path.GetFullPath(home))))[..16];

    // False if no launcher is running.
    public static bool Send(string name, string[] args)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(400);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false));
            foreach (string arg in args.Take(16))
                writer.WriteLine(arg.ReplaceLineEndings(" "));
            writer.Flush();
            return true;
        }
        catch (Exception error) when (error is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // False if another launcher is already listening.
    public static bool Listen(string name, Action<string[]> asked, CancellationToken until = default)
    {
        NamedPipeServerStream first;
        try
        {
            first = Open(name);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        _ = Task.Run(async () =>
        {
            NamedPipeServerStream? pipe = first;
            while (!until.IsCancellationRequested)
            {
                try
                {
                    pipe ??= Open(name);
                    await pipe.WaitForConnectionAsync(until);
                    using var reader = new StreamReader(pipe, Encoding.UTF8);
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(until);
                    limit.CancelAfter(TimeSpan.FromSeconds(3));
                    var args = new List<string>();
                    while (args.Count < 16 && await reader.ReadLineAsync(limit.Token) is { } line)
                        args.Add(line.Length > 200 ? line[..200] : line);
                    asked(args.ToArray());
                }
                catch (OperationCanceledException) when (until.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception error) when (error is IOException or OperationCanceledException or UnauthorizedAccessException)
                {
                    await Task.Delay(200, CancellationToken.None);
                }
                finally
                {
                    pipe?.Dispose();
                    pipe = null;
                }
            }
        }, CancellationToken.None);
        return true;
    }

    private static NamedPipeServerStream Open(string name) =>
        new(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
}
