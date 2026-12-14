# 04 — App: Settings section, notices, start after the first frame, the way back, check scripts

Status: done
Blocked by: 03
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 1, 2, 6 (UI); C10; Notes (the way back)
Design: `.scratch/external-sources/design.md` — App Changes (Settings, start after the first frame,
`--undo-schema-9`); Events and Notices; Keys (Refused and Unreadable texts); The way back; Agent Runs of the App;
Light verification

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/04-settings-and-check-scripts`, in numeric order.

## What to build

The player can enter, check and remove keys; a source's failure shows one notice; the pass starts after the first
frame; the library can be taken back to schema 8; and agents get scripts that make every later app run safe.

- **Settings** (`MainWindow.xaml:469-484`): an "Online sources" heading (Level2, like `AboutHeader` at `:484`) between
  the Logs card and About:
  - SteamGridDB card: `PasswordBox` "SteamGridDB API key"; `HyperlinkButton` "Get a key"
    (`https://www.steamgriddb.com/profile/preferences/api`); Save, Remove; a state line with
    `AutomationProperties.LiveSetting="Polite"`;
  - IGDB card: `TextBox` "Twitch Client ID", `PasswordBox` "Twitch Client Secret"; "Register an application"
    (`https://dev.twitch.tv/console/apps`) and "How" (`https://api-docs.igdb.com/#account-creation`); Save, Remove,
    state line;
  - a hint line ("Steam store: descriptions of Steam games, no key needed") and an attribution line (IGDB.com,
    SteamGridDB, the Steam store, with links; Twitch DSA attribution);
  - fields never show a saved secret; the placeholder reads "A key is saved". `Refused` ("Refused: save a new key")
    and `Unreadable` ("The saved key can't be read on this Windows account. Enter it again.") have their own texts
    (C10); every `KeyState` has a text;
  - an empty Save removes a key.
- **Notices** (`MainWindow.xaml:190-191`): a second `InfoBar` in the library's bar stack for `OnlineFailed`, bound
  TwoWay to one view-model state that the game page's bar (ticket 12) will share, so closing one closes both. The
  plan names that state `OnlineFailures` in this ticket's brief and `OnlineFailed` in its observability notes: pick
  one name and use it for both bars.
- **`MainWindow.xaml.cs`**: Save and Remove handlers; on the **second** `CompositionTarget.Rendering` tick (the
  benchmark's first frame, `Benchmark.cs:191-192`), `ViewModel.StartOnline()` once, then unsubscribe (R8). No
  `App.xaml.cs` option.
- **`LibraryViewModel.cs`**: `SaveKeysAsync`/`RemoveKeys` off the interface thread (as `HeroOf`, `:278`), each save
  followed by `CheckKeyAsync`; key state texts; the notice state via `_interfaceThread.Post` (as `:34-37`);
  `StartOnline()`.
- **`--undo-schema-9`** (`App.xaml.cs:119-150`, `OpenLibrary`): runs `Library.UndoSchema9(DataFolder)` after the
  one-instance mutex and before `Library.Open`, shows the outcome in a message box (as `Refuse` does) and exits;
  ignored beside the benchmark switches.
- **Strings** (en-US, ru-RU): every label and state; `OnlineFailed_{KeyRefused|RateLimited|TimedOut|Unreachable|Error}`
  with `{0}` for the source (pattern `RefreshFailed_*`); `UndoSchema9_{Done|NothingToUndo|TooNew|Failed}`.
- **Check scripts**, committed under `.scratch/external-sources/check/`, exactly as design "Agent Runs of the App"
  describes them:
  - `make-covers.ps1 <steam folder> <app id>…` (Windows PowerShell 5.1, `System.Drawing`): a 600×900
    `library_600x900.jpg` and a 1920×620 `library_hero.jpg` per id in `steam\appcache\librarycache\<id>\`;
  - `seed.ps1 <folder>`: its refusals (a folder that exists; outside `$env:TEMP` or `C:\Temp\gl-*`; inside the
    repository; `%LOCALAPPDATA%\GameLauncher` or anything inside it, compared as text before any file-system call,
    N20); the made-up Steam with public app ids 620, 220, 570, 730, 440 and their covers; then `seed.cs`;
  - `seed.cs` (`dotnet run seed.cs -- <folder>`, a file-based app with `#:project` to Core, `#:property
    TargetFramework=net10.0-windows` and `#:property Platform=x64` (N19), or a throwaway console project if the
    directives fail): `Library.ChooseDataFolder`, `Library.Open(folder)`, `SteamFolderOverride = <folder>\steam`
    before any refresh, then `Character Map (test)`, `Broken Game (test)`, `DOOM` and `Portal` added by hand;
    `seeded.txt` last;
  - `start.ps1 <folder> [arguments]`: refuses `%LOCALAPPDATA%\GameLauncher` or anything inside it as text first, then
    any folder without `library.db` and `seeded.txt`; starts the published `GameLauncher.exe --data-folder <folder>`
    with the arguments.
  - Record in Comments the exact command line the author uses to run `start.ps1` from their own terminal (gates 07 and
    09 refer to it).

## Acceptance criteria

- [x] Settings shows the Online sources section with both cards, the links, the hint and the attribution; Narrator
      names every control; Tab order runs through the cards. (AC 1) — Seen in the dark theme, in English and in
      Russian. UI Automation, which is what Narrator reads, names every control in both languages. Tab order: the
      Settings markup sets no `TabIndex`, so Tab follows the tree. Light, high contrast, a live Tab press and Narrator
      itself are left to the author; see Comments.
- [x] Saving a key sends one check, and its state shows beside it; fake keys show "Refused" for both sources; an empty
      Save removes a key. (AC 2) — Each Save made one request, and the log says so:
      `check: Refused (401 from www.steamgriddb.com /api/v2/heroes/steam/220)` and
      `check: Refused (400 from id.twitch.tv /oauth2/token)`. Both state lines read
      "Checking…" → "Refused: save a new key". An empty Save logged "the SteamGridDB key was removed", and the state
      line read "No key saved".
- [x] The library's notice bar for `OnlineFailed` is in place, bound as above, with its texts in EN and RU. With the
      fake keys saved (state `Refused`), the next start sends nothing to either source and shows no notice (C10), and
      the library keeps working. A live notice is seen in the author's offline run, ticket 15. (AC 6, UI) — The next
      start with both keys `Refused`:
      - no SteamGridDB, IGDB or Twitch line in the log;
      - no TCP connection owned by the process 8 s after the start;
      - no InfoBar open;
      - all 9 tiles shown;
      - Settings showed both states as "Refused: save a new key".
- [x] The pass starts on the second rendering tick, never before the first frame. — `StartOnlineAfterFirstFrame` is
      hooked to `CompositionTarget.Rendering` from the window's `Loaded` handler. It counts the ticks, unsubscribes on
      the second, then calls `ViewModel.StartOnline()`. That is the only caller of `StartOnline` and of
      `StartOnlineSources` (checked with grep). This is read from the code; no check build was made.
- [x] `--undo-schema-9` on a seeded folder says the library is back at version 8; the next start migrates it to 9
      again (the migration's log line). — The message box said "The library is back at version 8: …".
      The log said `Schema 9 undone: the library is at schema version 8 again; …`, and `library.v9.db` was kept.
      The next start logged `Migrating the library from schema version 8 to 9. The library as it was is kept in
      library.v8.db.`
- [x] `start.ps1` refuses an empty temp folder and `%LOCALAPPDATA%\GameLauncher`; both refusals are recorded in
      Comments.
- [x] Without keys, the log has no SteamGridDB or IGDB line. — First start of the seeded folder with no keys: the log
      holds only the library's open, Steam, refresh and cover lines. The process owned no TCP connection.
- [x] Every new string exists in en-US and ru-RU. — Both `Resources.resw` hold the same 196 keys: none missing on
      either side, none empty, none twice.
- [x] `dotnet test` passes. — 359 passed, 0 failed. This ticket changes no Core code, so the count is the same.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`.
- One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
- Then, every start through `start.ps1` on a folder made by `seed.ps1` (design "Agent Runs of the App"; fake keys
  only: `x` for SteamGridDB, `x`/`y` for Twitch; never Settings' Steam-folder Reset; never Play, Enter or double-click
  a Steam tile; only `Character Map (test)` may be launched; `%LOCALAPPDATA%\GameLauncher` is never touched):
  - `start.ps1` on an empty temp folder and on `%LOCALAPPDATA%\GameLauncher` → both refused, recorded;
  - without keys: the section, links and names; no SteamGridDB or IGDB log line;
  - fake keys → "Refused" for both; an empty Save removes a key;
  - `--undo-schema-9` on a seeded folder → "back at version 8"; the next start migrates to 9 again (log line);
  - screenshots in light, dark and high contrast; Narrator names every control; Tab order runs through the cards.
- No benchmark.

## Notes

- Line numbers date from `89950c2`; find the code by name if they moved.
- The seeded folder's Steam games have their own covers and heroes from `make-covers.ps1`, so a start asks Valve's CDN
  nothing for them.

## Comments

### What was done

- **Settings**: the "Online sources" heading, the SteamGridDB card and the IGDB card. Each card has its links, a field
  or two, Save, Remove and a state line (`SteamGridDbKeyState`, `IgdbKeyState`). Then the Steam store line and the
  attribution: one `TextBlock` whose four `Hyperlink`s are IGDB.com, the Twitch Developer Services Agreement,
  SteamGridDB and the Steam store. The cards use the `Card` style. The fields sit in a `*` column capped at 400, as on
  the game page.
- **Notice**: a second `InfoBar` in the library's bar stack (`Severity="Warning"`), with
  `Message="{x:Bind ViewModel.OnlineFailures}"` and `IsOpen="{x:Bind ViewModel.OnlineFailed, Mode=TwoWay}"`.
- **Pass start**: on the second `CompositionTarget.Rendering` tick, once, then the handler unsubscribes.
- **`--undo-schema-9`** in `App.OpenLibrary`: after the mutex, before `Library.Open`. It shows a message box, then
  `Environment.Exit(0)`. It is ignored when `Benchmark.Kind` is set.
- **Check scripts**: `make-covers.ps1`, `seed.ps1`, `seed.cs` and `start.ps1`. `seed.cs`'s `#:project` directive
  works, so the throwaway console project was not needed.
- Commits on `external-sources/04-settings-and-check-scripts`:
  - `38915b8`: the check scripts;
  - `5674034`: the App, and `start.ps1` pointed at the real publish folder;
  - this ticket's docs commit.

### The command line for the author (gates 07 and 09)

In a PowerShell window (PowerShell 7 or Windows PowerShell 5.1), from the repository root:

```
.scratch\external-sources\check\start.ps1 C:\Temp\gl-g07
```

Use `C:\Temp\gl-g09` for gate 09. This runs under the machine's own `RemoteSigned` policy. It was tested with
`-ExecutionPolicy RemoteSigned` in both shells:
- an empty folder was refused (exit 1);
- a seeded folder started the launcher.

From `cmd.exe`, the same is:

```
powershell -NoProfile -File .scratch\external-sources\check\start.ps1 C:\Temp\gl-g07
```

`start.ps1` returns at once and prints the process id: `Started GameLauncher, process <id>: --data-folder <folder>`.

### How an agent starts the app now

From the repository root, after the one `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`:

```
pwsh -NoProfile -File .scratch\external-sources\check\seed.ps1 $env:TEMP\gl-<name>
pwsh -NoProfile -File .scratch\external-sources\check\start.ps1 $env:TEMP\gl-<name> [arguments]
```

- `seed.ps1` takes about 11 s and wants a new folder each time.
- Read the process id from `start.ps1`'s line.
- Close the window through UI Automation's `WindowPattern.Close`.
- The published launcher is `src\GameLauncher.App\bin\Release\net10.0-windows10.0.22621.0\win-x64\publish\GameLauncher.exe`
  (no `x64` folder under `bin`; the first commit of `start.ps1` had one, and `5674034` fixed it). `start.ps1` refuses
  to run without it.

### The refusals, as run

```
> start.ps1 C:\Users\el-diablo\AppData\Local\Temp\gl-04-empty
start.ps1 refused: not a folder seed.ps1 made (no library.db and seeded.txt): C:\Users\el-diablo\AppData\Local\Temp\gl-04-empty
(exit 1)

> start.ps1 "$env:LOCALAPPDATA\GameLauncher"
start.ps1 refused: this is GameLauncher's own data folder or inside it, which agents never use: C:\Users\el-diablo\AppData\Local\GameLauncher
(exit 1, in PowerShell 7 and in Windows PowerShell 5.1)
```

These refusals were written and tested before the first app run.

The text checks were tested on a copy of `start.ps1` cut before its first file-system call, so the forbidden path was
never touched. All of these were refused:
- a trailing `\` or `.`, and trailing spaces;
- other letter cases;
- `\logs` and other subfolders;
- `Temp\..\GameLauncher`;
- forward slashes;
- the `~` short name;
- a relative `GameLauncher`;
- `\\?\`.

`seed.ps1`'s text checks were tested the same way:
- refused:
  - `$env:TEMP` itself;
  - `C:\Temp\other` and `C:\Temp\gl-x\nested`;
  - `D:\Temp\gl-x`;
  - the repository, and inside it;
  - a folder that exists;
- accepted: `$env:TEMP\gl-…` and `C:\Temp\gl-g07`.

### Hand checks

Every start went through `start.ps1` on folders seeded by `seed.ps1` (`$env:TEMP\gl-04-a`, `-b`, `-c`). No app run
touched `%LOCALAPPDATA%\GameLauncher`. Fake keys only, never Reset, and no tile was started.

1. Without keys:
   - 9 tiles, 5 of them the made-up Steam's with their `make-covers.ps1` covers;
   - no bar open, no TCP connection;
   - no SteamGridDB or IGDB log line;
   - UI Automation names in the section:
     - "Get a SteamGridDB API key"; "SteamGridDB API key";
     - "Save the SteamGridDB key", "Remove the SteamGridDB key";
     - "Register a Twitch application", "How to get the IGDB keys";
     - "Twitch Client ID", "Twitch Client Secret";
     - "Save the Twitch keys", "Remove the Twitch keys";
     - the four attribution links by their text;
     - the state lines by their text.
2. `x` for SteamGridDB, then `x`/`y` for Twitch:
   - both state lines read "Checking…" → "Refused: save a new key";
   - one request each (log lines above);
   - each field emptied and its placeholder read "A key is saved".
3. Restart with both keys `Refused`: nothing sent, no notice, the library worked.
4. Then, in that run:
   - empty SteamGridDB Save: "No key saved";
   - Twitch Client ID alone over refused keys: saved and checked, "Refused";
   - Remove: "No key saved";
   - Client ID alone with nothing else saved: "Both the Client ID and the Client Secret are needed", and the log said
     `not checked: Missing; nothing was sent`;
   - empty Twitch Save: both removed.
5. `--undo-schema-9`:
   - on a seeded folder: "back at version 8";
   - again on the same folder: "Nothing to undo: the library is not at version 9. Nothing was changed.", with the log
     line `Schema 9 was not undone: the library has schema version 8`;
   - the next normal start migrated 8 → 9.
6. Language set to Русский in the seeded folder's own settings: the whole section, its names and states read in
   Russian; nothing is clipped at 2880×1537.

### Judgement calls

- **One state for both bars: `OnlineFailed`** (bool, TwoWay), with its text in `OnlineFailures`. This is the
  `RefreshFailed`/`RefreshFailures` pair's shape. Ticket 12's game-page bar binds the same two.
  - The bar's lines are the sources that stopped since the player last closed it, one line per source (a later
    failure of the same source replaces its line).
  - Closing the bar clears the lines.
- **An empty Save** means every field of the card is empty, and it removes that card's keys. A partly filled IGDB
  card saves only the filled fields and keeps the other key.
- **The Twitch Client ID is treated as a secret** like the Client Secret: it is never shown again, its field is
  emptied after Save, and the placeholder says a key is saved.
- **Two texts the design did not list**:
  - `KeyState_MissingOne` ("Both the Client ID and the Client Secret are needed") when IGDB is `Missing` with one
    Twitch key saved;
  - `KeyState_Checking` ("Checking…"), shown only by the App while a check runs.
- **The state lines raise `LiveRegionChanged` themselves** when their text changes. XAML does not do this for
  `LiveSetting="Polite"`.
- **The undo message box**:
  - an information icon for `Done` and `NothingToUndo`, an error icon for `TooNew` and `Failed`;
  - the exit code is 0 in every case;
  - the strings take `{0}` = data folder and `{1}` = log folder (`Failed` only).
- **`seed.cs` sets `#:property PublishAot=false`** besides the design's two properties.
  - A file-based app defaults to AOT. That pulls in `Microsoft.DotNet.ILCompiler`, which `dotnet run` flagged with
    NU1903; the property removes the warning.
  - It passes `steamFolder: <folder>\steam` to `Library.Open` as well as setting `SteamFolderOverride`, so the first
    open never reads the registry's Steam folder.
- **Refusals beyond the design**:
  - both scripts refuse a path that is not a full drive path, and any `~` (a short name could hide GameLauncher's own
    folder);
  - `start.ps1` refuses a `--data-folder` among the arguments;
  - `seed.ps1` refuses a folder under a junction or symbolic link;
  - `C:\Temp\gl-*` is accepted only as a direct child of `C:\Temp`.
- **The scripts take `$args`, not `param()`**, so `--undo-schema-9` and other arguments pass through untouched in both
  PowerShell versions.

### Left to the author

- **Screenshots in light and high contrast.** This PC is in the dark theme. Switching needs a system setting, which
  agents may not change. Only dark-theme screenshots were taken.
- **Narrator itself, and a live Tab press.**
  - Names were read through UI Automation, which is what Narrator reads.
  - The Tab order is the tree order, since no `TabIndex` is set: SteamGridDB's link, field, Save, Remove; then IGDB's
    two links, two fields, Save, Remove; then the four attribution links.
  - Tab was not sent: another application's window was in front, and keys were not sent to it.
- **A live notice.** The pass has no steps yet (ticket 03), so nothing can stop a source in a run. The bar's binding and
  texts are in place; the author's offline run (ticket 15) sees it.

### Notes for later tickets

- Ticket 05 onward: "with refused keys the next start sends nothing" holds today because the pass skeleton has no
  steps. Re-check it once steps exist (C10).
- Ticket 12: bind the game page's bar to `ViewModel.OnlineFailures` and `ViewModel.OnlineFailed` (TwoWay). Nothing
  else is needed for "closing one closes both".
- The Settings page's Steam card still shows the folder found in the registry ("Detected: …"). This is existing
  behaviour, and the seeded library never reads it, but a screenshot or UI Automation dump of Settings prints that
  path.
- `start.ps1` prints the process id. Agents close the window with UI Automation (`WindowPattern.Close`); the
  undo message box closes the same way, and the process then exits.
- Scripts written from PowerShell 7 for Windows PowerShell 5.1 need a BOM (`-Encoding utf8BOM`) if they hold
  non-ASCII text.
