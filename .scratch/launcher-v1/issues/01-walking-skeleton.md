# 01 — Walking skeleton: add a manual game and see it after a restart

Status: done
Blocked by: none
Spec: `.scratch/launcher-v1/spec.md` — user stories 1, 4, 19, 20, 45, 46, 51, 55, 56, 57

## What to build

The thinnest path through every layer: the player adds a game by choosing its executable, its tile appears in
the grid, and it is still there after the launcher is restarted. Together with ticket 02 this is the first
slice agreed in the interview.

- The solution with its three projects (Core, App, Tests), building, testing and publishing with the `dotnet`
  CLI alone, unpackaged and self-contained, using the project properties given in the spec.
- Core: the library interface with open (from a data folder), add manual game (executable path and name) and
  query all games. SQLite storage with write-ahead logging, transactions, the schema version in the
  user-version field and a migration runner that later tickets extend.
- App: the main window of prototype variant A — Mica backdrop, title bar, left navigation pane with Library as
  its only entry for now, and a virtualized cover grid. Each tile is a neutral placeholder showing the game's
  name (real covers arrive in tickets 08 and 09) with the name beneath it.
- An Add game button opening a dialog: choose an executable in a file picker, name prefilled from the file's
  product name when it has one, otherwise from the file name without its extension.
- The App opens the library in `%LOCALAPPDATA%\GameLauncher`; tests open it in a temporary folder.

Navigation entries, buttons and menu items appear only with the ticket that makes them work; nothing dead is
shown.

## Acceptance criteria

- [x] `dotnet build`, `dotnet test` and `dotnet publish` succeed on a machine with only the .NET SDK; the published folder starts by double-clicking its executable.
- [x] Test: a manual game that was added is returned by a query.
- [x] Test: after closing and reopening the library from the same folder, the game is still returned.
- [x] Test: adding an executable that is already in the library is refused with a reason and creates no duplicate.
- [x] By hand: Add game → choose an executable → its tile appears without a restart; after a restart it is still there.
- [ ] By hand: the window shows Mica and follows the system light/dark theme and accent colour. *(Checked in dark theme only — see Comments.)*

## Notes

- The prototype on branch `prototype/winui-shell` shows variant A and the build setup; read it, do not copy it — it has no tests or error handling.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-11 — implemented on branch `feat/01-walking-skeleton`

**What exists now**

- `GameLauncher.slnx` with `src/GameLauncher.Core`, `src/GameLauncher.App` and `tests/GameLauncher.Tests`. All three
  commands succeed with no warnings on a machine without Visual Studio:
  - `dotnet build GameLauncher.slnx -p:Platform=x64`
  - `dotnet test GameLauncher.slnx -p:Platform=x64` — 9 tests pass
  - `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64` — the app lands in
    `src/GameLauncher.App/bin/Release/net10.0-windows10.0.22621.0/win-x64/publish/GameLauncher.exe` (283 MB, untrimmed)
- Core's public surface is one class and its data: `Library.Open(dataFolder)`, `GetGames()`,
  `AddManualGame(executablePath, name)` returning the game or `AddGameFailure.AlreadyInLibrary`,
  `Library.SuggestName(executablePath)` and `Dispose()`.
- Storage: `library.db` in the data folder, write-ahead logging, schema version 1 in `user_version`. Migrations are a
  forward-only list in `Library.cs`; ticket 02 appends the sessions migration to it. Version 1 holds only what this
  ticket uses (`games`: id, source, source key, name, executable) — later tickets add their columns by migration.
- Duplicate rule: `(source, source key)` is unique. A manual game's key is its absolute path in upper case, so the
  same file written with other letter case, forward slashes or `..` segments is the same game (Cyrillic included).
- App: Mica window, custom title bar, navigation pane with Library only (settings entry hidden), cover grid with
  placeholder tiles, Add game button, a warning information bar when an add is refused. Strings are in
  `Strings/en-US` and `Strings/ru-RU`. The library opens in `%LOCALAPPDATA%\GameLauncher`.

**Tests behind the acceptance criteria** (`tests/GameLauncher.Tests/LibraryTests.cs`, real SQLite in a temporary folder)

- added game is returned — `A_manual_game_that_was_added_is_returned_by_a_query`
- survives reopen — `After_closing_and_reopening_from_the_same_folder_the_game_is_still_returned`
- duplicate refused — `Adding_an_executable_that_is_already_in_the_library_is_refused_with_a_reason_and_creates_no_duplicate`
  and `The_same_executable_spelled_differently_is_still_a_duplicate` (4 cases)
- name suggestion — product name when present, otherwise the file name without its extension (2 tests)
- "closing releases the database" is enforced by every test: the fixture deletes its folder afterwards.

**Checked by hand on the published build** (driven through UI Automation, with screenshots)

- The published `GameLauncher.exe` starts; the window is up about 0.3 s after process start (warm).
- Add game → file dialog filtered to `*.exe` → the dialog shows the path and a prefilled name → Add → the tile appears
  at once. Seen with a product name (`notepad.exe` → "Microsoft® Windows® Operating System") and without one
  (`Test Game.exe` → "Test Game"). One more game was added by hand through the real dialog during the check.
- Adding the same executable again adds nothing and shows "This game is already in the library."
- After closing and starting the app again (twice) both tiles are still there. While it runs, `library.db-wal`
  exists; after a normal close only `library.db` remains.
- Dark theme, Mica and the system accent colour (on the navigation indicator and the dialog's Add button) match the
  system settings of the machine.

**Left for a human to check**

- Light theme, and switching theme or accent colour while the app is open. Only the dark theme was seen; changing
  system settings was out of bounds for the agent.
- Russian strings on screen. The machine's display language is English. Both languages are present in the published
  `GameLauncher.pri` (confirmed with a `makepri dump`), but the Russian ones were not seen rendered.
- Starting by double-click from Explorer, and on a machine with no .NET installed. The check started the executable
  from a script on the development machine.
- The check ran from inside the Claude desktop app, which gives child processes a private view of `%LOCALAPPDATA%`.
  That test library holds two entries; a copy started normally begins with an empty library in the real folder.

**Decided here — veto freely**

- Add game opens the file picker first and then one dialog (path shown, name editable): a single confirmation. The
  dialog has no Browse button; editing arrives with ticket 12.
- Games come back in the order they were added. Sorting is ticket 10.
- `Game` exposes only `Name` so far; each later ticket adds the fields it needs.
- Microsoft.Data.Sqlite is pinned to the 10.0 line to match .NET 10 LTS (NuGet offers 11.x by default). xUnit is
  v2 (2.9.3), as the SDK template generates it.

**Not done, for later tickets**

- A database written by a newer schema version is opened without complaint. Belongs with the migration work in 02.
- Core uses one SQLite connection without locking, which is fine while every call comes from the interface thread.
  The first ticket that calls Core from a background thread (02 or 04) must add the lock.
- An unexpected exception in the add flow is unhandled and ends the process. Crash handling is ticket 03.
