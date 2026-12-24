using System.Text;

namespace Zetsukae.Launcher.Core;

// played.json, one per game
public sealed class PlayRecord
{
    public long Seconds { get; set; }
    public DateTimeOffset? LastPlayed { get; set; }

    // Achievement id and when the launcher first saw it.
    public Dictionary<string, DateTimeOffset> Unlocked { get; set; } = new();
}

// Play time and achievements of one game. The game reports achievements by adding lines to Inbox, see sdk/godot.
public sealed class PlayLog
{
    public const string Variable = "ZETSUKAE_LAUNCHER_ACHIEVEMENTS";
    private const int LargestInbox = 1_000_000;

    private readonly string _file;
    private long _read;

    public PlayLog(string folder)
    {
        _file = Path.Combine(folder, "played.json");
        Inbox = Path.Combine(folder, "achievements.txt");
        Record = Files.Read(_file, Shapes.Default.PlayRecord) ?? new PlayRecord();
    }

    public string Inbox { get; }
    public PlayRecord Record { get; }

    public static bool IsId(string id) =>
        id.Length is > 0 and <= 64 && id.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_');

    // Reads the lines the game added since last time. Returns the achievements that are new.
    public List<string> Collect(DateTimeOffset now)
    {
        var fresh = new List<string>();
        try
        {
            if (!File.Exists(Inbox))
                return fresh;
            using var file = new FileStream(Inbox, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length < _read)
                _read = 0;   // started over
            long until = Math.Min(file.Length, _read + LargestInbox);
            byte[] bytes = new byte[until - _read];
            file.Position = _read;
            file.ReadExactly(bytes);
            // A line the game is still writing stays for next time.
            int end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            _read += end == 0 && bytes.Length == LargestInbox ? bytes.Length : end;
            foreach (string line in Encoding.ASCII.GetString(bytes, 0, end).Split('\n'))
            {
                string id = line.Trim();
                if (IsId(id) && Record.Unlocked.TryAdd(id, now))
                    fresh.Add(id);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return fresh;
        }
        if (fresh.Count > 0)
            Save();
        return fresh;
    }

    // Collects what is left and starts a new, empty inbox.
    public List<string> Finish(DateTimeOffset now)
    {
        List<string> fresh = Collect(now);
        try
        {
            File.Delete(Inbox);
            _read = 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The game still holds it. Collect skips what was read already.
        }
        return fresh;
    }

    public void AddTime(TimeSpan played, DateTimeOffset now)
    {
        if (played <= TimeSpan.Zero)
            return;
        Record.Seconds += (long)played.TotalSeconds;
        Record.LastPlayed = now;
        Save();
    }

    // From the console.
    public bool Unlock(string id, DateTimeOffset now)
    {
        bool fresh = IsId(id) && Record.Unlocked.TryAdd(id, now);
        if (fresh)
            Save();
        return fresh;
    }

    public bool Lock(string id)
    {
        bool had = Record.Unlocked.Remove(id);
        if (had)
            Save();
        return had;
    }

    public int LockAll()
    {
        int had = Record.Unlocked.Count;
        Record.Unlocked.Clear();
        Save();
        return had;
    }

    public void ResetTime()
    {
        Record.Seconds = 0;
        Record.LastPlayed = null;
        Save();
    }

    private void Save()
    {
        try
        {
            Files.Write(_file, Record, Shapes.Default.PlayRecord);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Tried again at the next change.
        }
    }
}
