# GameLauncher v1

Status: ready-for-agent

## Problem Statement

A PC player's games are spread across store clients and standalone executables. The unified launchers that
exist today each fall short of what the author wants: none of them looks and behaves like a native
Windows 11 application, they slow down or stutter with large libraries, and one bad integration can take the
whole program down. The author also wants a codebase small and testable enough to maintain alone and later
open to contributors.

The player wants one place for all their games that feels like part of Windows 11, opens instantly, never
loses the library or the hours played, and keeps working when a store integration breaks.

## Solution

GameLauncher is a Windows 11 desktop application built on native Fluent Design (WinUI 3). It opens into a
cover grid of the player's library with a left navigation pane. Installed Steam games appear on their own;
any other game is added by pointing at its executable. A double-click starts a game, the launcher steps out
of the way, and the time played is recorded. The library can be searched, sorted, filtered by source, and
organized with favorites and hidden games. The interface ships in English and Russian and follows the system
theme and accent colour.

The product is open source under MIT, working name `GameLauncher`, built first for the author's own daily use.

## User Stories

### Opening the library

1. As a player, I want the launcher to open straight into my library, so that I can start a game without extra steps.
2. As a player, I want the window to appear within one second and never later than two, so that opening the launcher never feels like a wait.
3. As a player with thousands of games, I want scrolling through the library to stay smooth, so that a large collection is not a penalty.
4. As a player, I want my library shown as a grid of covers with each game's name and time played, so that I can recognize games at a glance.
5. As a player, I want the launcher to show the library as it was last time immediately and refresh it in the background, so that I never stare at a loading screen.
6. As a player, I want to see how many games the current view contains, so that I know the size of what I am looking at.
7. As a new player with an empty library, I want the empty screen to tell me how to add a game and whether Steam was found, so that I know what to do next.

### Steam games

8. As a Steam player, I want my installed Steam games to appear without signing in or entering keys, so that setup costs me nothing.
9. As a Steam player, I want games from every Steam library folder on every drive to be found, so that nothing installed is missing.
10. As a Steam player, I do not want Steam tools and redistributables listed as games, so that my library stays clean.
11. As a Steam player, I want the Steam library rescanned on every start, so that newly installed games show up on their own.
12. As a Steam player, I want a Refresh button, so that I can pick up a game I installed while the launcher was open.
13. As a Steam player, I want a game I uninstalled to stay in my library marked as not installed, so that its hours and favorite status are not lost.
14. As a Steam player, I want not-installed games hidden by default with a way to show them, so that the default view is what I can play right now.
15. As a Steam player, I want a game I reinstall to become playable again with its history intact, so that uninstalling is never destructive.
16. As a Steam player, I want the hours I already played in Steam imported once as a starting value, so that my totals are not reset to zero.
17. As a Steam player, I want to set the Steam folder myself when it is not detected, so that an unusual installation still works.
18. As a player without Steam, I want the launcher to work normally, so that Steam is never a requirement.

### Manually added games

19. As a player, I want to add any game by choosing its executable in a file dialog, so that games from any source can live in the library.
20. As a player, I want the game's name prefilled from the executable, so that adding a game takes one confirmation.
21. As a player, I want to set launch arguments, so that games needing switches start correctly.
22. As a player, I want to set the working folder, defaulting to the executable's folder, so that games that depend on it run.
23. As a player, I want to choose a cover image for a manually added game, so that it looks at home in the grid.
24. As a player, I want the executable's icon used as the cover when I choose no image, so that the game is never a blank tile.
25. As a player, I want to edit a manually added game later, so that I can fix its name, path, arguments or cover.
26. As a player, I want to remove a manually added game from the library after confirming, without touching its files, so that mistakes are reversible and nothing on disk is deleted.
27. As a player, I want a clear message when a manually added game's executable no longer exists, so that I know why it did not start.

### Launching and time played

28. As a player, I want a double-click on a cover to start the game, so that launching is fast but not accidental.
29. As a player, I want a single click to select a cover without launching, so that I can act on a game safely.
30. As a keyboard user, I want arrow keys to move the selection and Enter to launch, so that I can use the library without a mouse.
31. As a player, I want a right-click menu on a cover with Play, favorite, hide and, for manual games, edit and remove, so that every action is one gesture away.
32. As a player, I want the launcher window to minimize when a game starts, so that it is out of the way while I play.
33. As a Steam player, I want Steam games started through Steam, so that the overlay, cloud saves and updates keep working.
34. As a player, I want the time I play counted for every game I start from the launcher, so that I can see where my time goes.
35. As a player, I want the total time played shown on each cover, so that I do not need to open anything to see it.
36. As a player, I want to lose at most the last minute of a session if the launcher is closed or crashes while I play, so that long sessions are never wiped out.
37. As a player, I want a session interrupted by a crash to be closed cleanly at its last recorded minute on the next start, so that totals stay correct.
38. As a player, I want a clear message when a game fails to start, so that failure is never silent.

### Finding and organizing

39. As a player, I want to search by name as I type, so that I can find a game in a large library in seconds.
40. As a player, I want to sort by name, by last played and by time played, so that I can view the library the way I need at the moment.
41. As a player, I want to filter by source from the navigation pane, so that I can see only Steam games or only games I added.
42. As a player, I want to mark games as favorites and open a Favorites view, so that the games I play most are one click away.
43. As a player, I want a Recent view, so that I can jump back into what I played last.
44. As a player, I want to hide games and reach a Hidden view where I can unhide them, so that clutter is out of sight but never lost.

### Look and feel

45. As a Windows 11 user, I want the launcher to use Mica and standard system controls, so that it feels like part of the operating system.
46. As a Windows 11 user, I want the launcher to follow my light or dark theme and accent colour, so that it matches everything else.
47. As a player, I want the interface in English or Russian, so that I can use it in my language.
48. As a player, I want to choose the interface language in settings regardless of the Windows display language, so that an English Windows does not force an English launcher.
49. As a player using assistive technology, I want controls to have accessible names and full keyboard reach, so that the launcher is usable without a mouse or with a screen reader.

### Stability and trust

50. As a player, I want a broken integration to show a notice with the reason while everything else keeps working, so that one failure never costs me the whole library.
51. As a player, I want my library, favorites and hours to survive a crash or power loss, so that I never have to rebuild them.
52. As a player, I want the launcher to tell me on the next start that it crashed last time and where the log is, so that problems are visible and reportable.
53. As a player, I want no telemetry and logs kept only on my machine, so that the launcher is private by default.
54. As a player, I want starting the launcher a second time to bring up the window that is already open, so that two copies never fight over my data.
55. As a player, I want to unpack the launcher and run it with nothing else to install, so that it works on any Windows 11 machine.

### Contributors

56. As a contributor, I want to build and test with only the .NET SDK, so that Visual Studio is not a prerequisite.
57. As a contributor, I want all behaviour testable without starting the interface, so that tests are fast and reliable.
58. As a contributor, I want a new store integration to mean implementing one internal contract, so that adding Epic, GOG or Xbox later does not touch the rest of the code.
59. As a maintainer, I want a built-in switch that measures start time and scroll frame times against a generated 5,000-game library, so that the performance promises can be checked on any build.

## Implementation Decisions

### Vocabulary

- **Library** — everything the launcher knows about, across sources.
- **Game** — one entry in the library.
- **Source** — where a game comes from. In v1: `Steam` or `Manual`.
- **Integration** — the built-in component that discovers the games of one source.
- **Session** — one continuous run of a game started from the launcher; the unit of time played.
- **Cover** — the portrait image shown for a game.
- **Favorite**, **Hidden** — per-game flags set by the player.
- **Installed** — whether a game can be started now; a Steam game that is uninstalled stays in the library as not installed.

### Platform and build

- Windows 11 only, x64 only, desktop mode only.
- WinUI 3 (Windows App SDK 2.7.x) with C# on .NET 10 LTS. The choice was validated by a prototype (see Further Notes).
- Unpackaged (no MSIX) and self-contained: the published folder runs with no installed runtime.
- Built and published with the `dotnet` CLI alone; the repository pins nuget.org in a repo-local NuGet config.
- Project properties that carry these decisions, taken from the prototype:

  ```xml
  <TargetFramework>net10.0-windows10.0.22621.0</TargetFramework>
  <TargetPlatformMinVersion>10.0.22000.0</TargetPlatformMinVersion>
  <RuntimeIdentifier>win-x64</RuntimeIdentifier>
  <UseWinUI>true</UseWinUI>
  <WindowsPackageType>None</WindowsPackageType>
  <WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>
  <SelfContained>true</SelfContained>
  <EnableMsixTooling>true</EnableMsixTooling>
  <PublishReadyToRun>true</PublishReadyToRun>
  ```

  The CLI build needs `-p:Platform=x64`.

### Solution structure

- **Core** — all behaviour: library, integrations, launching, sessions, storage, settings, logging. No dependency on the interface framework. Windows-only target, so it may use the registry and process APIs directly.
- **App** — the WinUI 3 interface with CommunityToolkit.Mvvm. View models are thin: they call Core and expose its results; they hold no business rules.
- **Tests** — xUnit tests against Core.

### Core interface (the single test seam)

App talks to Core through one library interface. Everything below is reachable through it and nothing else is public:

- Open a library from a data folder; closing it releases the database.
- Query games by search text, sort order (name, last played, time played) and view (all, favorites, recent, hidden, one source), with a flag for including not-installed games. Hidden games appear only in the hidden view.
- Add, edit and remove a manual game (executable, name, arguments, working folder, cover).
- Set and clear the favorite and hidden flags.
- Refresh integrations; the result reports, per integration, success or a failure reason. Refresh never throws for an integration failure.
- Launch a game; the result is success or a failure reason. Session tracking then runs inside Core.
- Read and write settings (Steam folder override, interface language; since 2026-12-19 also how the library was last shown: see Further Notes).
- Report whether the previous run ended in a crash.
- A change notification so the interface can update when a refresh or a session changes the library.

Three things behind the interface are substitutable, and only these three: the **process adapter** (start a process or a protocol link, list running processes, observe exit), the clock (the standard `TimeProvider`), and the **cover fetch** (get the bytes at a network address — the only network access in v1).

### Storage

- One SQLite database in `%LOCALAPPDATA%\GameLauncher`, accessed with Microsoft.Data.Sqlite and hand-written SQL, no ORM.
- Write-ahead logging; every change runs in a transaction.
- The schema version lives in the database's user-version field; migrations are forward-only, and the database file is copied aside before a migration runs.
- Tables, in prose:
  - **games**: identity, source, source key (Steam app id or executable path), name, executable, arguments, working folder, install folder, installed flag, favorite flag, hidden flag, cover file, imported baseline minutes, imported last-played time, date added.
  - **sessions**: game, start time, last-seen time, closed flag.
  - **settings**: key and value.
- Time played for a game is its imported baseline plus the sum of its sessions. Last played is the latest session start, or the imported value when there are no sessions.

### Integrations

- An integration is an internal contract: given its configuration, return the games it currently sees. There is no public plugin interface.
- Each integration runs behind an error boundary: an exception or a timeout (provisionally 30 seconds) marks that integration as failed for this refresh with a reason, is logged, and leaves the rest of the library untouched. Out-of-process isolation is reserved for third-party plugins, should they ever exist.
- Refresh runs in the background at start and on demand. Reconciliation rule: a game seen is inserted or updated and marked installed; a previously known game of that source not seen is marked not installed and never deleted. Where the integration could not look (no Steam found, a library folder that is not there, a game Steam is updating, a manifest that cannot be read) a game keeps its state instead: the exceptions are recorded in the Comments of `issues/05-keep-uninstalled-steam-games.md`.

**Steam integration**

- Reads local files only; no account, network or key is needed for discovery.
- Steam's folder comes from the settings override, otherwise from the registry. Library folders come from Steam's library-folders file; each app manifest yields the app id, name, install folder and install state. Only fully installed apps count as installed.
- Known non-game entries (redistributables, runtimes, compatibility tools) are skipped.
- Valve's key-value text format is parsed by a small parser inside Core; no dependency is added for it.
- The first time a Steam game is discovered, the hours and last-played time Steam recorded locally are stored as the game's baseline. The import happens once per game.

**Manual integration**

- Manual games are created by the player and stored directly; they are always installed as far as the library is concerned. A missing executable is detected at launch and reported.

### Launching and sessions

- Manual game: Core starts the executable with its arguments and working folder. The session lasts while that process lives.
- Steam game: Core opens Steam's run-game protocol link for the app id. The session starts when a process whose executable is inside the game's install folder appears (provisional wait: two minutes) and ends when no such process remains (provisional grace period: ten seconds, to tolerate a launcher handing off to the game). If no process appears, no session is recorded and no error is shown.
- While a session is open, its last-seen time is written every 60 seconds, so at most the last minute is lost.
- At start, any session left open is closed at its last-seen time.
- Only launches made from the launcher create sessions.
- On a successful launch the interface minimizes the window to the taskbar. There is no tray icon and no start with Windows.

### Covers

- Covers are copied into the data folder so they survive changes to their origin.
- Steam: the cover Steam already has in its local library cache; when that file is missing, the cover is downloaded from Steam's public image CDN.
- Manual: the image the player chose; otherwise the executable's icon; otherwise a neutral placeholder showing the game's name.
- The interface creates one bitmap per realized grid item and decodes it at display size, a technique taken from the prototype:

  ```csharp
  var bmp = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = logicalWidth };
  bmp.UriSource = new Uri(path); // decode size must be set before the source
  ```

### Interface

- Main screen follows prototype variant A: a left navigation pane and a cover grid.
- Navigation pane: search box; Library, Favorites, Recent; a Sources group with Steam and Added manually; Hidden; Settings in the footer.
- Content area: view title with game count on a line of its own; under it a command bar with Add game, Refresh, a Sort button whose menu offers name, last played and time played, and a "Show not installed" toggle button that is off by default (commands that do not fit the width move into the bar's overflow menu); below it the grid. Each grid item is a 2:3 cover with the name on one line and the time played beneath.
- Grid: virtualized grid view with compiled bindings and phased loading (text first, cover next), as in the prototype.
- Interaction: single click selects, double-click launches, Enter launches the selection, right-click opens a context menu (Play, favorite, hide, and for manual games edit and remove). There is no separate game page in v1.
- Adding and editing a manual game happen in a dialog.
- Integration failures and launch failures appear as an information bar with the reason. A crash in the previous run appears as an information bar with a link to the log folder.
- Settings page: Steam folder (detected value and override), interface language (system, English, Russian), a link to the log folder, the version.
- Theme and accent colour come from the system; Mica is the window backdrop; there is no theme switch and no custom themes.
- All interface strings live in resource files for English and Russian from the first screen on. Core returns data and reason codes, never display text.
- One instance only: a second start activates the existing window and exits.

### Reliability

- Unhandled exceptions are written to a crash log and a crash marker is set for the next start.
- Logs are plain text files under the data folder with a bounded number kept. No external logging library, no telemetry.

## Testing Decisions

- **One seam.** Every behaviour test goes through the Core library interface. Internal classes are not tested directly and are never mocked.
- **Real dependencies inside the seam.** Tests use a real SQLite database in a temporary folder and real Steam folder trees written to disk as fixtures. Only the process adapter and the cover fetch are faked, and time is driven through a fake `TimeProvider` (the test-only package from Microsoft).
- **What a good test looks like.** It states behaviour a player would recognize and survives any internal refactor. For example: add a manual game, launch it, advance the clock ninety minutes, end the process, and the game's time played is ninety minutes; reopen the library from the same folder and it still is.
- **Behaviours that must have tests:** manual game add, edit and remove; Steam discovery across several library folders; skipping non-game entries; reconciliation (installed, not installed, reinstalled) with history kept; one-time baseline import; querying with search, each sort order, each view and the not-installed flag; favorite and hidden flags; session recording for both launch styles including the wait and grace periods; periodic last-seen writes; recovery of a session left open (reopen without closing, as a crash would); a corrupt Steam fixture failing only the Steam integration; an integration timeout; a missing executable at launch; persistence of everything across reopen; migration from an older schema version.
- **App.** No automated interface tests in v1. The interface is checked by hand against the user stories, and performance by the built-in benchmark switch: with a generated 5,000-game library it measures time to first frame and interface-thread frame intervals during a fixed-speed scroll. Acceptance: first frame within 1 second as the target and 2 seconds as the limit; no frame longer than 33 ms in the scroll test.
- **Prior art.** None on the main branch. The prototype's benchmark mode is the model for the benchmark switch.
- Work proceeds test-first, one red-green slice at a time.

## Out of Scope

- Other stores (Epic, GOG, Xbox, EA, Ubisoft, Battle.net) and emulators. Planned order after v1: Epic, GOG, Xbox.
- Owned-but-not-installed Steam games and anything needing the Steam Web API or a Steam sign-in.
- A public plugin interface, third-party plugins, custom themes and scripting.
- A separate game details page.
- Fullscreen or controller mode.
- Tray icon, start with Windows, running in the background without a window.
- Counting time for games started outside the launcher.
- Tags, collections and categories.
- External metadata services (SteamGridDB, IGDB), descriptions, genres, screenshots. (superseded by `.scratch/external-sources/spec.md`)
- Installing, updating or uninstalling games. (since 2026-12-19 a game can be handed to Steam to install: see Further Notes)
- Achievements and cloud sync of the library.
- Auto-update, an installer, MSIX and the Microsoft Store.
- ARM64 builds, Windows 10 support.
- Continuous integration, until the public release.
- A portable mode that keeps data next to the executable.
- Importing a library from another launcher.

## Further Notes

**Prototype.** Branch `prototype/winui-shell` (commit `da4fccb`) holds the throwaway prototype and its screenshots. It answered two questions: WinUI 3 holds a 5,000-cover library, and the main screen is variant A. Measured on the development machine (Release, self-contained, ReadyToRun): 260–310 ms from process start to first frame on warm starts and 571 ms on the first run after a build; in an 8-second scroll at 4,000 px/s the longest interface-thread frame was 13 ms with none over 33 ms; 180–220 MB working set after the scroll test; 279 MB published size without trimming. Nothing from the prototype is to be merged; its code was written without tests or error handling.

**Agreed priority.** Native Fluent matters more than start time. Up to 2 seconds is acceptable on WinUI 3; a move to WPF is justified only by crashes or scroll stutter that cannot be fixed.

**Not yet verified — check when the relevant slice is built:**

- A true cold start after a reboot has not been measured.
- The Steam session heuristics (wait and grace periods, matching by install folder) against real games, including ones with their own launchers or anti-cheat wrappers.

**Verified since this spec was written:**

- The rule for recognizing non-game Steam entries, checked against a real installation on 2026-12-11: a fully installed app is skipped when its id is 228980 (Steamworks Common Redistributables) or when Steam's app cache gives its type as tool, config, music, video or dlc; everything else is listed. The rule and what it rests on are in the Comments of ticket 04 (`.scratch/launcher-v1/issues/04-steam-discovery.md`).
- The layout of Steam's local cover cache, checked against a real installation on 2026-12-11: a game's vertical cover is the file `<Steam>\appcache\librarycache\<app id>\<path>`, where the path is the one Steam's app cache gives for the app's library capsule — a plain name (`library_600x900.jpg`) or a name inside a folder named by a hash (`<40 hex digits>/library_capsule.jpg`). The picture is 300 by 450 pixels. What it rests on is in the Comments of ticket 09 (`.scratch/launcher-v1/issues/09-steam-covers.md`).
- The address scheme of Steam's image CDN, checked against Valve's public store interface and the CDN itself on 2026-12-11: the same path under the same app id, `https://shared.steamstatic.com/store_item_assets/steam/apps/<app id>/<path>`. An address with no picture behind it answers 404. Details in the Comments of ticket 09.
- Steam's local record of play, checked against a real installation on 2026-12-12: per account, `<Steam>\userdata\<account id>\config\localconfig.vdf` holds per app id `Playtime` (minutes, all time) and `LastPlayed` (Unix seconds) under `UserLocalConfigStore/Software/Valve/Steam/apps`. The account to read is the one with the latest `timestamp` in `<Steam>\config\loginusers.vdf`; its account id is the low 32 bits of the 64-bit id listed there. Steam writes the file when it chooses (it was seen written at the end of its run), so a running Steam may hold more than the file. The baseline is imported. What it rests on, and the import's rules, are in the Comments of ticket 07 (`.scratch/launcher-v1/issues/07-import-steam-hours.md`).
- The warm start and scroll promises, measured on the published build by the benchmark switch on 2026-12-12 (5,000 generated games with covers, window 2400 × 1350 pixels at 150 %, a fast desktop): first frame 347 ms median and 409 ms worst over 12 warm runs; in the 8-second scroll at 4,000 px/s the longest interface-thread frame was 14.8 ms at worst, none over 33 ms. A first start with 5,000 Steam games and no covers showed its first frame at 325 ms and all 5,000 at 456 ms (medians). Figures, conditions and the cold-start instructions are in the Comments of ticket 14 (`.scratch/launcher-v1/issues/14-performance-benchmark.md`).
- Trimming is not safe with this stack as it is, tried on 2026-12-12: it cuts the published size from 282 MiB to 155 MiB, but the trimmed build cannot hand the grid its collection (CsWinRT throws when the compiled binding sets `ItemsSource`), so the grid stays empty. The builds stay untrimmed. Details in the Comments of ticket 14.

**Superseded by the game page.** The game page spec (`.scratch/game-page/spec.md`, approved and built on 2026-12-12) replaces the interface section's "There is no separate game page in v1" and the Out of Scope line "A separate game details page": a single click on a cover now opens the game's page, where a game added by hand is also edited; double-click and Enter still launch, and the context menu has no Edit. The v1 text above is left as the record of v1.

**Superseded by the Microsoft Store's UI experience.** The spec in `.scratch/store-ux/spec.md` (approved on 2026-12-13) replaces what the interface section says of the navigation pane and the grid item. The pane becomes an always-compact rail with labels under its icons, with no Sources group and with Hidden and Settings at its foot, and the search box moves into the title bar. A grid item carries the game's name on a strip over its cover, with nothing under it; the time played shows on that strip on hover and is always part of the name a screen reader reads. The v1 text above is left as the record of v1.

**Superseded by the critique of the interface.** The critique of 2026-12-19 (`.impeccable/critique/2026-12-19T09-09-50Z__src-gamelauncher-app-mainwindow-xaml.md`) and the author's answers to it replace what is said above of these. A Steam game that shows no process within two minutes is no longer given up in silence: the library and the game's page say that it has not opened and that no time is being counted, and it is looked for, every 30 seconds, for as long as the launcher is open; once it opens, its session starts. A game says that it is starting, and then that it is running, on its tile and on its page's Play, until it exits; launching it again meanwhile is answered as news and not as an error. The result of a refresh names, per integration, the games that came and the ones that are no longer installed, hidden games aside, and the library shows them; a refresh asked for that changed nothing says so beside the count. A key is removed by Remove alone: Save is there only for a key that was typed. A Steam game that is not installed is handed to Steam to install, from its page or its tile (`steam://install/<app id>`): what to install, and where, stays between the player and Steam, and the launcher looks for the game each time the player comes back to the window, until it is there. Beside the two settings, the order of the games, whether the ones that are not installed are shown, and the window's size and place are remembered between runs. A letter typed anywhere in the library begins a search. While the grid is in the order of the time played, or of the day the games were last played, as the recent view always is, a tile says it under its name. The tiles fill the row: as many of them as fit at no less than 136 wide, and a cover is half as high again as it is wide. The button that changes the order says which one is in force. Another order, or another genre, starts the grid from its top, and the keyboard with it. A name that does not fit on its tile is told whole: in a tooltip under the pointer, and on the tile itself for the keyboard. A game with neither a cover nor an icon has a sign on its card, and not its name, which the tile's strip and the page's heading have already. Esc leads back from a game's page, as Alt+Left does. The settings say which keys there are, and that the time played is taken from Steam once. The name suggested for a game added by hand is the first that says which game it is, of the file's product name, its description, its own name and those of the folders it is in: what Windows, an engine or a runtime puts there says nothing of the game. It is selected when the dialog opens, and the game's page opens once it is added, whatever the view has. The dialog shows the icon that will be the cover, and keeps the arguments and the working folder folded away unless a shortcut brought some. It has one width, whatever is typed in it, and scrolls in a window too small for it. Files dropped into the window bring the launcher to the front. The v1 text above is left as the record of v1.

**Superseded by the critique of the interface, repeated.** The second critique of 2026-12-19 (`.impeccable/critique/2026-12-19T15-27-56Z__src-gamelauncher-app-mainwindow-xaml.md`) and the author's answers to it replace what is said above of these. The search finds a game by the ways players write its name: a number for a Roman numeral and the other way round, with or without a space before it, and the first letters of the words ("gta 5" for Grand Theft Auto V, "cs2" for Counter-Strike 2). What no name in the library has as it was typed is taken for the same keys with the other keyboard layout on, Russian or English ("вщщь" for DOOM, "dtlmvfr" for Ведьмак). While there is a search, the names nearest to it come first: those that begin with it or have it for their initials, then those with words that begin with it, then the rest, each lot in the order in force; Enter leads to the first. One command, Filter, stands in place of the "Show not installed" switch and of the Genre button: its menu has the switch and then the genres, and while a genre is chosen the command says which ("Filter: RPG"), in the accent's colour. The count beside the title says what is left out: "23 of 80" while a search or a genre narrows the view, with Clear beside it, which lifts both; and how many more games there are that are not installed, while those are left out. What the player chooses with the switch is remembered; a link that leads to games that are not installed shows them for that run only. Where the window has no room for all the commands, Refresh goes into the overflow menu first, then Add game, then the order, and the filter last; in a narrow window the count stands under the title. A failed start says what to do: the message has a button, "Choose the file" where the executable is missing or Windows could not run it, "Choose the folder" where the working folder is missing; it opens the game's page and the picker, and once another is saved the keyboard is on Play. A game that is starting already, and one that has not opened yet, have "Open Steam". Every refresh looks for the executables of the games added by hand, as does every launch: a game whose executable is gone is marked on its tile ("File missing"), its page says so, with the same button, and the mark goes once the file is back or another is chosen. A game that is starting has a turning ring on its tile and on Play, one that is running a dot, and Play keeps its colour. Hiding a game and making it a favorite, and the other way round, can be taken back. Where such a change takes games out of the view, a message over the foot of the grid says so for ten seconds, with Undo; Ctrl+Z takes back the last such change at any time later. Removing a game added by hand still asks first, and cannot be taken back. Several games are chosen at once with the command Select, with a click while Ctrl or Shift is held, or with Ctrl+A: every tile has a box then, the commands above the grid are the ones for the games chosen (Hide, Add to favorites, Select all, Cancel), and the count says how many are chosen, with no Clear beside it, which would read as if it cleared them. A search and a refresh leave the choice as it is; a command carried out, another view and Esc end it. F5 refreshes the library from anywhere in the window. On a game added by hand Delete removes it, after its question, and F2, or Rename in its menu, opens its page with its name selected. The language chosen in the settings leaves the days as Windows writes them for the player. A favorite has the same filled star on its page as on its tile, and a game with neither a cover nor an icon a sign of its own, not the Steam view's. Whole hours are told without minutes.

**Known ceiling.** A manual game whose executable starts another process and exits will record a short session. The upgrade path is to track by folder, as for Steam games.

**Decided while writing this spec, not in the interview — veto freely:** one instance only; a language choice in settings; the Hidden view and the "show not installed" toggle; editing and removing manual games; Enter to launch; a Windows-only target for Core; a hand-written parser for Valve's format; copying the database before a migration; settings stored in the same database; a CDN fallback for Steam covers; no external logging library; the placeholder cover.

**Order of work.** The first slice goes through every layer: add a manual game, see its cover in the grid, launch it, have the time recorded, and find everything in place after a restart. The second slice is Steam discovery. The rest follows in the order that keeps each slice demonstrable.

**Repository.** The repository is to be private on GitHub until the first public release; an MIT licence file must be added before it goes public.
