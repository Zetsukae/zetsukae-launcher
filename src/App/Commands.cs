using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher;

// What the console understands. Kept apart from its window so the tests can type into it.
public sealed class Commands(Shelf shelf, Action<Game, Achievement> popup, Action changed)
{
    private string _confirming = "";

    public static readonly string[] Help =
    [
        "help                              this list",
        "games                             the games and their ids",
        "achievements <game>               what is unlocked and what is not",
        "unlock <game> <ID>                unlocks one, with its popup",
        "lock <game> <ID>                  locks one again",
        "nuke-achievements <game>          locks every achievement of the game",
        "popup <game> <ID>                 shows the popup without unlocking",
        "playtime <game>                   time played",
        "playtime <game> reset             back to nothing",
        "clear                             empties this window",
        "",
        "<game> is the id or the start of the name. Only this computer changes: a game that keeps its own",
        "achievements sends them again the next time it starts.",
    ];

    // Lines to show. "clear" gives null.
    public List<string>? Run(string typed)
    {
        string[] words = typed.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return new();
        string verb = words[0].ToLowerInvariant();
        string line = string.Join(' ', words).ToLowerInvariant();
        bool confirmed = line == _confirming;
        _confirming = "";
        switch (verb)
        {
            case "help" or "?":
                return Help.ToList();
            case "clear" or "cls":
                return null;
            case "games":
                return shelf.Games.Select(game => $"{game.Id,-22} {game.Name}{(shelf.Of(game) is null ? "  (not on this computer)" : "")}"
                    + (game.Achievements.Count > 0 ? $"  {game.Achievements.Count} achievements" : "")).DefaultIfEmpty("No games yet.").ToList();
        }
        if (verb is not ("achievements" or "unlock" or "lock" or "nuke-achievements" or "popup" or "playtime"))
            return [$"'{words[0]}' is not a command. Type help for the list."];
        if (words.Length < 2)
            return [$"Which game? For example: {verb} {shelf.Games.FirstOrDefault()?.Id ?? "<game>"}"];
        if (Find(words[1]) is not { } game)
            return [$"No game matches '{words[1]}'. Type games for the list."];
        LauncherController? controller = shelf.Of(game);
        PlayLog? played = controller?.Played;

        switch (verb)
        {
            case "achievements":
                if (game.Achievements.Count == 0)
                    return [$"{game.Name} has no achievements."];
                var list = new List<string>();
                foreach (Achievement one in game.Achievements)
                {
                    bool has = played?.Record.Unlocked.ContainsKey(one.Id) == true;
                    list.Add($"{(has ? "[x]" : "[ ]")} {one.Id,-18} {one.Name}{(one.Hidden ? "  (hidden)" : "")}");
                }
                list.Add($"{game.Achievements.Count(one => played?.Record.Unlocked.ContainsKey(one.Id) == true)} of {game.Achievements.Count} unlocked.");
                return list;

            case "playtime":
                if (played is null)
                    return [$"{game.Name} is not on this computer yet."];
                if (words.Length > 2 && words[2].Equals("reset", StringComparison.OrdinalIgnoreCase))
                {
                    if (controller!.Stage == Stage.Running)
                        return ["Close the game first."];
                    played.ResetTime();
                    changed();
                    return [$"Play time of {game.Name} is back to nothing."];
                }
                return [played.Record.Seconds < 60 ? $"{game.Name}: under a minute." : $"{game.Name}: {MainWindow.PlayedText(played.Record.Seconds)}"
                    + (played.Record.LastPlayed is { } last ? $", last played {last.ToLocalTime():d MMMM yyyy HH:mm}." : ".")];

            case "nuke-achievements":
                if (played is null)
                    return [$"{game.Name} is not on this computer yet."];
                int count = played.Record.Unlocked.Count;
                if (count == 0)
                    return [$"{game.Name} has nothing unlocked."];
                if (!confirmed)
                {
                    _confirming = line;
                    return [$"This locks all {count} unlocked achievements of {game.Name} on this computer.", "Type the same command again to do it."];
                }
                played.LockAll();
                changed();
                return [$"Locked {count} achievements of {game.Name}."];
        }

        // unlock, lock, popup
        if (words.Length < 3)
            return [$"Which achievement? Type achievements {game.Id} for the ids."];
        if (game.Achievements.FirstOrDefault(one => one.Id.Equals(words[2], StringComparison.OrdinalIgnoreCase)) is not { } chosen)
            return [$"{game.Name} has no achievement '{words[2]}'."];
        if (verb == "popup")
        {
            popup(game, chosen);
            return [$"Showing {chosen.Name}."];
        }
        if (played is null)
            return [$"{game.Name} is not on this computer yet."];
        if (verb == "unlock")
        {
            if (!played.Unlock(chosen.Id, DateTimeOffset.UtcNow))
                return [$"{chosen.Name} was already unlocked."];
            popup(game, chosen);
            changed();
            return [$"Unlocked {chosen.Name}."];
        }
        if (!played.Lock(chosen.Id))
            return [$"{chosen.Name} was not unlocked."];
        changed();
        return [$"Locked {chosen.Name}."];
    }

    private Game? Find(string typed) =>
        shelf.Games.FirstOrDefault(game => game.Id.Equals(typed, StringComparison.OrdinalIgnoreCase))
        ?? shelf.Games.FirstOrDefault(game => game.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
            || game.Id.StartsWith(typed, StringComparison.OrdinalIgnoreCase));
}
