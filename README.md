# GameLauncher

A native Windows 11 library for all your PC games. It finds your installed Steam games on its own, takes any other game by its `.exe`, starts them, and counts the hours you play.

**[Download for Windows 11](https://github.com/eldiablo-1226/windows-game-launcher/releases/latest)** (x64, nothing else to install)

![The library: a grid of covers with each game's name and hours, views on the left, search in the title bar](docs/images/library.webp)

*The games in these pictures are made up, and so are their covers.*

## What it does

- **Steam games appear by themselves.** They are read from Steam's files on your disk, with no sign-in and no key. The hours Steam has recorded are taken over once, as a starting point.
- **Any other game can be added.** Choose its `.exe`, or drag the file or a shortcut to it into the window. You can give it a cover, launch arguments and a working folder.
- **Your hours are counted** for every game started from the launcher. Steam games start through Steam, so the overlay, cloud saves and updates keep working.
- **Search knows how players type.** "gta 5" finds Grand Theft Auto V, "cs2" finds Counter-Strike 2, and "вщщь" finds DOOM, typed with the Russian keyboard layout on. Start typing anywhere in the library.
- **A big collection stays in order** with favorites, hidden games, genres and three sort orders. You can select several games at once, and undo hiding them or changing favorites.
- **Every game has a page** with its artwork, the hours of the last twelve weeks, a description, genres, developer and release date.
- **It looks like part of Windows 11**: native controls, Mica, your light or dark theme and your accent color. The interface is in English and Russian.
- **It is fast with thousands of games.** With 5,000 in the library, the window is up in about half a second on the author's PC, and scrolling stays smooth.

![A game's page: wide artwork, the cover, Play with the hours played, the hours by week, and the description](docs/images/game-page.webp)

## Install

1. Download the `.zip` from the [latest release](https://github.com/eldiablo-1226/windows-game-launcher/releases/latest) and extract it.
2. Run `GameLauncher.exe`.

The program is not signed, so Windows may say "Windows protected your PC" at the first start. Choose **More info**, then **Run anyway**.

To update, close GameLauncher and replace its folder with the new version. Your library is kept apart from the program, in `%LOCALAPPDATA%\GameLauncher`.

## Covers and descriptions

| Source | What it gives | Key |
|---|---|---|
| Steam | Descriptions of Steam games, and covers and artwork that are not on your disk yet | Not needed |
| [SteamGridDB](https://www.steamgriddb.com) | Covers and background art for games that have none | Your own, free |
| [RAWG](https://rawg.io) | Descriptions, genres, developers and release dates of games you added yourself | Your own, free |

The keys are optional. Settings has a field for each and a link to where you get one. They are stored encrypted for your Windows account, and without a key nothing is sent to that service.

There is no account and no telemetry. The library, the hours and the logs stay on your PC.

![The library in the light theme, with the interface in Russian](docs/images/library-light.webp)

## What it does not do

Steam is the only store it reads so far. There are no achievements, no cloud sync, no controller mode, and it does not update itself.

## Build it yourself

The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) is enough; Visual Studio is not needed.

```powershell
dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64
dotnet publish GameLauncher.slnx -c Release -p:Platform=x64
```

The launcher is then in `src/GameLauncher.App/bin/Release/net10.0-windows10.0.22621.0/win-x64/publish`.

`src/GameLauncher.Core` holds all the behavior, and the tests cover it without a window. `src/GameLauncher.App` is the WinUI 3 interface. To try a build without touching your own library, start it with `--data-folder C:\some\folder`.

## License

[MIT](LICENSE). The download also contains .NET, the Windows App SDK and SQLite, each under its own license: the texts are in its `licenses` folder.
