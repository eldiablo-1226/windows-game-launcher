# 04 — App: Settings section, notices, start after the first frame, the way back, check scripts

Status: ready-for-agent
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

- [ ] Settings shows the Online sources section with both cards, the links, the hint and the attribution; Narrator
      names every control; Tab order runs through the cards. (AC 1)
- [ ] Saving a key sends one check, and its state shows beside it; fake keys show "Refused" for both sources; an empty
      Save removes a key. (AC 2)
- [ ] The library's notice bar for `OnlineFailed` is in place, bound as above, with its texts in EN and RU. With the
      fake keys saved (state `Refused`), the next start sends nothing to either source and shows no notice (C10), and
      the library keeps working. A live notice is seen in the author's offline run, ticket 15. (AC 6, UI)
- [ ] The pass starts on the second rendering tick, never before the first frame.
- [ ] `--undo-schema-9` on a seeded folder says the library is back at version 8; the next start migrates it to 9
      again (the migration's log line).
- [ ] `start.ps1` refuses an empty temp folder and `%LOCALAPPDATA%\GameLauncher`; both refusals are recorded in
      Comments.
- [ ] Without keys, the log has no SteamGridDB or IGDB line.
- [ ] Every new string exists in en-US and ru-RU.
- [ ] `dotnet test` passes.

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
