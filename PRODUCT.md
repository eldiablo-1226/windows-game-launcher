# Product

<!-- impeccable:product-schema 1 -->

## Platform

windows

## Stack

A native Windows 11 desktop application: WinUI 3 (Windows App SDK 2.7.x) with C# on .NET 10 LTS, unpackaged, self-contained, x64. The author chose this stack and a prototype validated it (branch `prototype/winui-shell`).

Impeccable 4.1.3 recognizes only `web`, `ios`, `android` and `adaptive`. `windows` is recorded because it is true; the tool falls back to its web guidance, which applies here only where it fits WinUI.

## Users

The primary user is the author: a PC player on Windows 11 with a large library — hundreds to thousands of games across several stores plus standalone executables — sitting at a desktop with mouse and keyboard. Their job is to find a game and be playing it within seconds, to see how much they have played, and to keep a large collection in order.

Once the project is public, the same product serves other PC players with similar libraries, and its code serves open-source contributors.

## Product Purpose

GameLauncher is one library for all of a player's PC games on Windows 11. It finds installed Steam games on its own, accepts any other game by its executable, starts games, and records the time played.

Success is measured, not felt:

- the window is on screen within 1 second, and never later than 2, with 5,000 games in the library;
- scrolling that library never stutters;
- a failing store integration shows a notice and leaves everything else working;
- the library, favorites and hours survive a crash or power loss.

## Positioning

The author's reference points are Playnite and One Game Launcher. GameLauncher sets out to differ from them in three ways, in this order:

1. **Native Fluent.** It is built on WinUI 3 and is meant to look and behave like part of Windows 11. The author named this the main thing.
2. **Stability by construction.** Integrations are built in and each runs behind an error boundary; there are no third-party plugins running inside the application; storage is transactional.
3. **A small, open codebase.** MIT-licensed, all behaviour testable without the interface, few dependencies.

## Operating Context

- Windows 11 desktop, mouse and keyboard. No controller or fullscreen mode.
- The player opens the launcher, finds a game by search, sort or a view, and double-clicks it, or opens its page with a single click; the launcher minimizes and stays out of the way until the game ends.
- Steam games are started through the Steam client, so the overlay, cloud saves and updates keep working.
- Libraries run to thousands of games.
- The interface is in English or Russian, chosen in settings independently of the Windows display language.
- Everything is local: no account, no telemetry, data under the user's local application data folder. The network is used for: a missing Steam cover or hero art, and a Steam game's description, from Valve's servers, which need no key; and, only with keys the player brings, artwork from SteamGridDB and, for games added by hand, information from RAWG, which are sent nothing without them.

## Capabilities and Constraints

Version 1, specified in `.scratch/launcher-v1/spec.md`:

- Sources: installed Steam games, read from local files, and manually added executables.
- A cover grid with a compact navigation rail on the left that never widens into a pane, labels under its icons and Hidden and Settings at its foot; search in the title bar; in a narrow window the rail folds behind a menu button and the search into an icon button. Three sort orders, one filter beside them (a genre, and whether the games that are not installed are shown), a count that says what a search and the filter leave out, and views for favorites, recent, hidden and each source. A letter typed anywhere in the library begins a search. The order, whether games that are not installed are shown, and the window's size and place are remembered between runs.
- Favorites and hidden games, one at a time or several at once, with Undo; uninstalled Steam games stay in the library as not installed, and can be handed to Steam to install from their page or their tile.
- Time played, counted for games started from the launcher, from when the game opens, however late Steam opens it. Until it exits, its tile and its page say that it is starting or running; one that has not opened within two minutes is named in a notice.
- A single click on a cover opens the game's page; double-click, Enter and the Play that a hovered cover shows start the game; right-click opens the actions menu.
- A game page, specified after v1 in `.scratch/game-page/spec.md` and restyled in `.scratch/store-ux/spec.md`: a header of the game's hero art faded into the page — Steam's, or else SteamGridDB's, so that games added by hand have it too — or of its cover enlarged and blurred; the cover, the name, the time played, when and for how long it was last played, the hours of the latest twelve weeks in a small chart, Play, favorite, hide and, for a game added by hand, remove. Below it, folded into a line each: the description, genres, developer and release date when they are known, and the details of a game added by hand, changed in place.
- Game information and online sources, specified after v1 in `.scratch/external-sources/spec.md`: a Steam game's genres, developer and release date come from Steam's own files, and its description, in the interface's language, from the Steam store, with no key. With keys the player brings and enters in Settings, SteamGridDB gives a cover and hero art to games that have none, and RAWG gives a game added by hand its description, genres, developer and release date: each is linked once to one RAWG entry, which the player can correct on the game's page. Data is fetched once and kept, and never replaces a name or cover the player chose.

Constraints:

- Windows 11 only, x64 only, one instance at a time, no tray icon, no start with Windows.
- No public plugin interface, no custom themes, no scripting.
- Other stores, achievements, cloud sync, installers and auto-update are out of scope for v1.

Terminology: Library, Game, Source, Integration, Session, Cover, Favorite, Hidden, Installed — defined in the spec.

Undecided:

- The public product name.
- Whether hours already played in Steam can be imported from local files.
- The order of stores after v1 is planned as Epic, GOG, Xbox, but not committed.

## Brand Commitments

- **Name.** `GameLauncher` is a working name; the public name is undecided.
- **Identity.** The icon, given by the author on 2026-12-19: three game cards fanned out, with Play on the front one, in cyan, indigo and magenta. It is `src/GameLauncher.App/Assets/GameLauncher.ico`, made from a picture of an image generator; nothing else of an identity exists.
- **Voice.** Interface text is neutral and brief, in the manner of Windows system applications.
- **Binding visual constraint, stated by the author.** Pure Windows Fluent Design: native controls, the Mica backdrop, the system's light or dark theme and accent colour, and no custom themes. One exception, as in the Microsoft Store, decided by the author on 2026-12-13: colour sampled from a game's cover may paint the game page's Play, the page header's gradient and the tile's glow. Text on that colour keeps a contrast of at least 4.5:1, and high contrast drops it. Everything else stays on the system accent.

## Evidence on Hand

- A throwaway prototype with three main-screen layouts and their screenshots, on branch `prototype/winui-shell` under `prototype/winui-shell/shots/`. The author chose variant A: left navigation and a cover grid.
- Measurements from that prototype on the author's machine: 260–310 ms to first frame on warm starts, no frame over 33 ms in a fast-scroll test of a 5,000-cover library.
- The v1 spec and fifteen implementation tickets under `.scratch/launcher-v1/`.
- The README's pictures in `docs/images/`, of 28 made-up games whose covers are drawn by `.scratch/readme/covers.html`; `.scratch/readme/library.py` makes the library they were taken of.

Not on hand, and not to be invented: users other than the author, testimonials, comparisons or benchmarks against other launchers, a logo beyond that icon, and real cover art in the repository — the prototype's covers are generated placeholders.

## Product Principles

1. **Part of Windows, not a skin on it.** Where a native control or system behaviour exists, use it rather than invent one.
2. **The library is never at risk.** No feature may endanger the player's games, favorites or hours, and a failure in one part stays in that part.
3. **Fast at five thousand.** Every decision is judged at the size of a large library, not a demo.
4. **Out of the way.** The job is to get the player into a game; the launcher asks for as few steps and as little attention as it can.
5. **Small enough to maintain alone.** Fewer features and fewer dependencies win; what v1 does not need waits.

## Accessibility & Inclusion

Every action is reachable by keyboard, and every control has a name a screen reader can announce. No formal standard has been set. The interface ships in English and Russian.
