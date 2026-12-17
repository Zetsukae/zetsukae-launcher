# Zetsukae Launcher

Installs, updates and starts my games on Windows and Linux. C# and Avalonia.

Download: https://zetsukae.com/launcher.html

This repository is only the launcher. The games, their pictures and the server are not in it, so a build made
from here starts with an empty window.

## Build

Needs the .NET 10 SDK.

```powershell
dotnet run --project src/App    # no server, no games
.\publish.ps1                   # single-file builds for Windows and Linux, in build\
```

## Folders

| Folder | Content |
| --- | --- |
| `src/App` | UI |
| `src/Core` | game list, licence, download, install and self-update |
| `flatpak` | Flatpak packaging |

## How it works

The server sends the list of games, signed. The launcher checks the signature, downloads the pictures by their
SHA-256 and keeps both for offline starts.

Paid games are bought on itch.io, the launcher never handles payments. It sends your itch.io sign-in or key to
the server, which checks ownership and returns a signed licence. With it the game can be downloaded, and played
offline until the licence has to be checked again.

Updates of the launcher come from GitHub releases and are checked against their SHA-256. The Flatpak updates
through `flatpak update`.

The Flatpak files were written with AI help. Flathub doesn't accept that, so don't submit them there.

## License

Not open source. You can fork it and change it for private use, with credit, but you can't publish it or share
builds. See [LICENSE.md](LICENSE.md).
