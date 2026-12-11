# 04 — Steam games appear in the library

Status: done
Blocked by: 01, 03
Spec: `.scratch/launcher-v1/spec.md` — user stories 5, 8, 9, 10, 11, 12, 18, 50, 58

## What to build

Installed Steam games show up in the grid on their own, and a broken Steam integration never takes the
library down.

- Core: the internal integration contract and its error boundary — an exception or a timeout (provisionally
  30 seconds) marks that integration as failed for this refresh with a reason, is logged, and leaves the rest
  of the library untouched.
- Core: the Steam integration. Steam's folder comes from configuration, otherwise from the registry (the
  settings page for the override arrives in ticket 13). Library folders are read from Steam's library-folders
  file, and each app manifest yields the app id, name, install folder and install state. Only fully installed
  apps are returned. Known non-game entries are skipped. Valve's text format is read by a small parser inside
  Core.
- Refresh inserts or updates the games seen and marks them installed. It runs in the background at start and
  on demand, and reports success or a failure reason per integration. A change notification lets the grid
  update.
- Steam not being installed is not a failure: the refresh succeeds with no Steam games.
- An unreadable app manifest skips that one game and is logged; an unreadable library-folders file fails the
  integration.
- App: Steam games in the grid with placeholder tiles (covers arrive in ticket 09), a Refresh button, and an
  information bar with the reason when an integration fails. The library as last saved is shown immediately at
  start, before the refresh finishes.

## Acceptance criteria

- [x] Test: games in two library folders under different roots are both found.
- [x] Test: a partially installed app is not returned; a redistributable or runtime entry is not returned.
- [x] Test: one corrupt app manifest skips only that game.
- [x] Test: a corrupt library-folders file fails the Steam integration with a reason while manual games still query, add and launch.
- [x] Test: an integration that exceeds the timeout is reported as failed and the refresh still returns.
- [x] Test: with no Steam folder at all, the refresh succeeds and the library works.
- [ ] By hand: on a machine with Steam, installed games appear at start without any sign-in; Refresh picks up a newly installed game. *(Appearing at start: checked. Refresh: checked with a stand-in for installing a game — see Comments.)*

## Notes

- Not yet verified: a reliable rule for recognizing non-game Steam entries. Check it against a real installation before fixing the rule, and record what was found under Comments.
- Fixtures are folder trees written by the tests with made-up ids and names; never copy files from a real Steam installation into the repository.
- The timeout test needs a deliberately slow integration. Making the integration list visible to the test project for this one case is acceptable.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-11 — implemented on branch `feat/04-steam-discovery`

**What exists now**

- Core's public surface grew by `library.Refresh()`, which returns one `RefreshResult(Source, Failure)` per
  integration, the reason codes `RefreshFailure.FilesUnreadable`, `TimedOut` and `Error`, and a fourth, optional
  argument of `Library.Open`: the Steam folder (null, as the App passes it, means "ask the registry"). `Changed` is
  now also raised after a refresh that added or changed games.
- The internal contract is `IIntegration` in `Library.cs`: a `Source` name and `FindGames(note)`, which returns the
  games installed right now as `FoundGame(Key, Name, InstallFolder)` and may write lines to the log. The library keeps
  its integrations in the internal list `Library.Integrations`; today that is the Steam integration alone.
- The error boundary (`Library.Ask`): every integration runs on a background thread and is waited for at most 30
  seconds, measured on the library's `TimeProvider`. An exception or the timeout is logged with the reason and
  reported for that source; nothing of that source is written. Each integration that answers is saved in one
  transaction of its own, so one failing does not hold back another.
- Saving inserts a game by `(source, source key)` or updates its name and install folder, and marks it installed.
  Nothing is deleted or marked not installed yet (ticket 05).
- Schema version 3 adds `install_folder` and `installed` (default 1) to `games`.
- The Steam integration (`src/GameLauncher.Core/Steam.cs`) reads local files only and writes nothing:
  - the Steam folder from the argument, otherwise from the registry: `HKCU\Software\Valve\Steam\SteamPath`, then
    `HKLM\SOFTWARE\WOW6432Node\Valve\Steam\InstallPath`;
  - the library folders from `steamapps\libraryfolders.vdf` (each numbered block's `path`);
  - per library folder every `steamapps\appmanifest_*.acf`: `appid`, `name`, `installdir`, `StateFlags`; the install
    folder is `<library>\steamapps\common\<installdir>`;
  - what kind of thing each installed app is from `appcache\appinfo.vdf` (see the rule below).
  Files are opened so that Steam may be writing them at the same moment.
- Valve's text format is read by `Vdf` in the same file: quoted words in pairs and nested blocks in braces, keys
  compared without regard to case, `\\`, `\"`, `\n` and `\t` unescaped. Anything else in the text refuses the file.
- What counts as what:
  - no Steam folder, or a folder without `steamapps\libraryfolders.vdf`: no Steam games, and the refresh succeeds;
  - a library folder that is listed but not there (a drive that is not connected): skipped and logged, not a failure;
  - an app manifest that cannot be read or understood: that one game is skipped and logged;
  - a library-folders file that cannot be read or understood: the Steam integration fails with `FilesUnreadable`.
- App: the library as last saved is on screen at once (the view model reads it before anything else), then the
  refresh runs in the background and new tiles arrive through `Changed`, queued through the `SynchronizationContext`.
  A Refresh button sits next to Add game and is disabled while a refresh runs. A warning information bar names the
  source and the reason when an integration fails ("Could not refresh Steam games: …"), and closes on the next
  refresh that succeeds. Steam games use the same placeholder tile as manual ones. Strings are in `Strings/en-US` and
  `Strings/ru-RU`.
- `dotnet build`, `dotnet test` (36 tests) and `dotnet publish -c Release`, all with `-p:Platform=x64`, pass with no
  warnings.

**The rule for non-game entries, and what it rests on** (the note "not yet verified" above)

Checked read-only against the Steam installation on the development machine on 2026-12-11: 14 app manifests in three
library folders on three drives. No names or ids of the player's games were recorded anywhere; the one entry named
below is Steam's own redistributables entry, which nearly every installation has.

- An app manifest does not say what the app is. All 14 manifests have the same kind of keys (`appid`, `name`,
  `installdir`, `StateFlags`, sizes, depots, …), the redistributables entry included. No rule can be built on the
  manifest alone, other than a list of known ids.
- The only local record is Steam's app cache, `appcache\appinfo.vdf`: a binary file in which every app the account
  knows has `appinfo/common/type`. All 14 installed apps had an entry there: 6 `Game`, 6 `Application` (software sold
  through Steam) and 2 `Tool`: "Steamworks Common Redistributables" (id 228980) and a runtime of Valve's own. Across
  the whole cache (1,369 apps) the types were game, dlc, tool, config, application, demo, music, beta and video,
  written with varying case, and 22 entries with no type.
- **The rule:** a fully installed app is skipped when its id is 228980, or when the app cache gives its type as
  `tool`, `config`, `music`, `video` or `dlc`, compared without regard to case. Everything else is listed: games,
  demos, betas, software, and any app the cache does not know or gives no type for.
- On that installation the rule lists 12 of the 14: the two tools are skipped. A separate script reading the same
  files gave the same count. Not seen on a real installation: installed apps of type config, music, video or dlc
  (none were installed); they are in the rule on the strength of Steam's own type names and are covered by a fixture
  only.
- The cache has no published format. The launcher reads the one layout Steam writes today (first four bytes
  `29 44 56 07`, in use since 2024: a 16-byte header, the apps, then one table of key strings). With another layout,
  a file that cannot be read, or anything unexpected inside it, the types are treated as unknown, a line goes to the
  log, and everything fully installed is listed except id 228980, which is why that id is in the rule by itself.
- Found on the way, and built in: `StateFlags` is a set of bits. 10 manifests had `4` (fully installed) and 4 had
  `6`, which is fully installed with an update waiting. "Fully installed" is therefore bit 4 being set; comparing
  with 4 would have hidden 4 of the 14 apps. While Steam downloads or updates an app the bit is off (for example
  `1026`), and the app is not returned.
- Also seen: `steamapps\libraryfolders.vdf` and `config\libraryfolders.vdf` were identical byte for byte; the files
  are UTF-8 without a byte-order mark, with line feeds and tabs; every manifest's file name matched its `appid`, and
  every install folder existed.

**Tests behind the acceptance criteria** (`tests/GameLauncher.Tests/SteamTests.cs`, through the Core interface, real
SQLite, and Steam as a folder tree the tests write themselves; ids are made up, in a range Steam has not reached)

- two library folders — `Games_in_two_library_folders_under_different_roots_are_both_found` (one name with quotes and
  Cyrillic; also checks that the games are there after a reopen, before any refresh)
- partially installed, redistributable or runtime — `A_partially_installed_app_is_not_returned` (states 4 and 6 are
  listed; 2, 1026 and 514 are not) and `A_redistributable_or_runtime_entry_is_not_returned` (an app cache in the real
  binary layout: tools and a soundtrack skipped, a game and a piece of software listed)
- one corrupt manifest — `One_corrupt_app_manifest_skips_only_that_game` (three cases: cut off mid-write, filled with
  zeros, empty; also checks the log names the file)
- corrupt library-folders file — `A_corrupt_library_folders_file_fails_the_Steam_integration_with_a_reason_while_manual_games_still_query_add_and_launch`
  (the Steam game found earlier is still there)
- timeout — `An_integration_that_exceeds_the_timeout_is_reported_as_failed_and_the_refresh_still_returns` (a second,
  stuck integration added through `Library.Integrations`; Steam's games are saved all the same)
- no Steam — `With_no_Steam_folder_at_all_the_refresh_succeeds_and_the_library_works`
- beyond the criteria: a game seen again is updated and keeps its identity; `Changed` is raised when a refresh finds
  something new and not when it finds the same; without a readable app cache the redistributables are still skipped
  and the rest is listed.
- Each rule was seen failing: with the code changed to compare the state with 4, to ignore the state, to ignore the
  types, to forget id 228980, to let a corrupt manifest through, to read only the first library folder, to raise
  `Changed` every time, and to report a failed integration as a success, the matching test failed each time.

**Checked by hand on the published build** (started by a script against the real Steam installation, state read
through UI Automation; Steam's files were only ever read)

- To make a game "appear" and the integration "fail" without changing Steam's files, the script held a file open so
  that nobody else could read it for a moment: one app manifest during the start, the library-folders file during
  one refresh.
- First start on the test library (4 manual games, schema version 2): the window was up after 0.5 s and showed 15
  tiles, the 4 manual games and 11 from Steam, with no sign-in and nothing to configure. The log had one "Skipped the
  Steam app manifest" line. The library was migrated to version 3 and `library.v2.db` appeared.
- Refresh, with the manifest readable again: 16 tiles without a restart, and the button was enabled again.
- Refresh, with the library-folders file held: the warning bar said "Could not refresh Steam games: the files of
  Steam could not be read. The library is as it was; the details are in the log folder." All 16 tiles stayed. The
  next refresh closed the bar.
- Second start: 16 tiles at once, 0.2 s after process start; the log said "12 game(s) installed, 0 of them new or
  changed".
- No tile for either of the two tools. In the library: 12 Steam games, all with an install folder that exists on
  disk.
- The agent's process read Steam's folder from the registry (the two registry values agreed) and read Steam's files
  directly, so discovery itself ran against the real installation. Its `%LOCALAPPDATA%` is a private copy: the Steam
  games went into the test library, not into the player's own.
- Both languages of the new strings are in the published `GameLauncher.pri` (found by searching the file).

**Left for a human to check**

- Install a game in Steam while the launcher is open, press Refresh and see its tile. The check above stood in for
  this with a manifest that could not be read at first.
- Start the published `GameLauncher.exe` normally: the real library in `%LOCALAPPDATA%\GameLauncher` is migrated to
  version 3 on that first start (the old one is kept as `library.v2.db`) and the Steam tiles appear.
- A refresh while Steam is running, and while Steam is downloading or updating a game. Steam was not running during
  the check.
- A machine without Steam. Covered by a test only.
- The bars for a timeout and for an unexpected error, closing the bar with its X, and closing the window while a
  refresh is running. None of these was seen on screen.
- Russian strings on screen, and the light theme. The machine runs in English and dark.

**Decided here — veto freely**

- Software that Steam sells (type `Application`) is listed next to the games, as Steam's own library lists it; only
  tools and things that cannot be played are skipped. On the development machine that is 6 of the 12 Steam tiles. To
  keep software out, add `application` to the `NotPlayed` list in `Steam.cs`: one word.
- An app whose type is unknown is listed: a tool on screen is a smaller loss than a game that is missing.
- The Steam folder is an argument of `Library.Open`, not a setting yet. Ticket 13's stored override goes on top of
  it, and 13's tests can use the argument as "what detection finds".
- A Steam folder with no Steam in it counts as "no Steam" and the refresh succeeds, also when the folder was given
  explicitly. Ticket 13 may want to tell the player that the folder they chose is wrong.
- The registry is asked for the folder Steam's client last ran from before the one its installer recorded.
- A library folder that is listed but missing is skipped and logged. With ticket 05 its games will show as not
  installed until the drive is back.
- The same app id in two library folders: the first one found wins.
- An integration that timed out is no longer waited for, but it is not stopped: it runs until it returns and its
  answer is dropped. The timeout stays at the provisional 30 seconds.
- Three reason codes: the store's files could not be read, it took too long, anything else.
- `Changed` is raised only when a refresh really added or changed a game.
- The Refresh button is disabled while a refresh runs; there is no progress indicator. The failure bar is a warning
  with no link to the log folder; until the settings page (13) the crash notice is the only link there.
- A refresh writes counts to the log, not game names. A skipped manifest is logged with its path, which contains the
  app id.
- `install_folder` and `installed` are stored now, as the ticket asks, though nothing reads them before tickets 05
  and 06.
- The test project sees Core's internals (`InternalsVisibleTo`), for the slow integration only.
- Not read: the library-folders layout Steam used before 2021 and the app cache layouts from before 2024. A Steam
  client that still runs has updated itself past both.

**Not done, for later tickets**

- Launching a Steam game is ticket 06. Until then a double-click on a Steam tile shows "Could not start …: its
  executable file was not found.", which is the wrong reason.
- A game Steam no longer has installed stays in the library as it was (ticket 05). The same goes for a tool that got
  listed during a refresh in which the app cache could not be read.
- A game that Steam is updating is not "fully installed" for that while. Today that only delays a new game; with
  ticket 05 it would show a game as not installed during its update, which 05 should decide about.
- `Game` does not say which source it came from and Steam tiles look like manual ones; views by source are ticket
  11, covers ticket 09.
- A refresh does not say whether Steam was found at all: "no Steam" and "Steam with no games" both come back as a
  success. The empty state of ticket 15 ("whether Steam was found") will need that.
- The spec still lists the non-game rule under "Not yet verified"; the spec file was outside this ticket's reach.
