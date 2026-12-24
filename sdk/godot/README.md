# Achievements from a game

When the launcher starts a game, it sets `ZETSUKAE_LAUNCHER_ACHIEVEMENTS` to the path of a text file. To unlock an
achievement, the game adds a line with its id, for example `FIRST_STEP`. Ids use capital letters, digits and
underscores, up to 64 characters. The launcher reads the file while the game runs and once more after it closes.

Without the variable the game was not started by the launcher, and it should do nothing.

- `zetsukae_launcher.gd`: GDScript autoload, `ZetsukaeLauncher.unlock("ID")`
- `ZetsukaeLauncher.cs`: C#, `ZetsukaeLauncher.Unlock("ID")`
- `zetsukae_licence.gd` and `ZetsukaeLicence.cs`: licence check for paid games, see the top of each file

The names, descriptions and pictures of the achievements are not part of the game. The launcher gets them with the
rest of the game's page.
