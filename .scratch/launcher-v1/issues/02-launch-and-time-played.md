# 02 — Launch a manual game and record time played

Status: done
Blocked by: 01
Spec: `.scratch/launcher-v1/spec.md` — user stories 28, 29, 30, 31, 32, 34, 35, 36, 37, 38

## What to build

The player starts a manually added game from the grid and the launcher records how long it ran.

- Core: launch a game through the process adapter, with the executable's folder as the working folder
  (arguments and a custom working folder arrive in ticket 12). A session opens at start, its last-seen time is
  written every 60 seconds, and it closes when the process exits. On open, any session left open is closed at
  its last-seen time. Time played is the sum of a game's sessions; last played is its latest session start.
- A missing executable makes launch return a failure reason and creates no session.
- The first schema migration (sessions). The database file is copied aside before a migration runs.
- App: single click selects a tile, double-click launches, Enter launches the selection, and a right-click
  menu offers Play. On a successful launch the window minimizes to the taskbar. A failed launch shows an
  information bar with the reason. Each tile shows the time played beneath the name, or "not played yet".

## Acceptance criteria

- [x] Test: launch, advance the clock 90 minutes, end the process → the game's time played is 90 minutes and last played is the launch time.
- [x] Test: launch, advance 5 minutes 30 seconds, reopen the library without closing it first (as a crash would) → 5 minutes are recorded and the session is closed.
- [x] Test: two games running at once are tracked independently.
- [x] Test: launching a game whose executable is gone returns a failure reason and records nothing.
- [x] Test: a database at the previous schema version opens, migrates and keeps its games; a copy of the old file exists.
- [x] By hand: double-click starts the game and minimizes the launcher; single click only selects; Enter and the menu's Play both launch; the tile's time grows after a session.

## Notes

- Only the process adapter and the clock (`TimeProvider`) are substituted in tests.
- Known ceiling, recorded in the spec: an executable that starts another process and exits records a short session.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-11 — implemented on branch `feat/02-launch-and-time-played`

**What exists now**

- Core's public surface grew by `Library.Launch(game)`, the `Library.Changed` event, `IProcessAdapter`,
  `LaunchFailure` and `LibraryTooNewException`. `Game` now carries `Id`, `TimePlayed` and `LastPlayed`.
  `Library.Open(dataFolder, processes, time)` takes the two substitutes; the App passes neither.
- `Launch` returns null on success, otherwise `LaunchFailure.ExecutableMissing` or `LaunchFailure.CouldNotStart`
  (Windows refused to start the file). A failed launch records nothing. On success a session row is written, a timer
  from the `TimeProvider` writes its last-seen time every 60 seconds, and the process exit closes it and raises
  `Changed`.
- The process adapter (`src/GameLauncher.Core/ProcessAdapter.cs`) has one method: start an executable in a working
  folder and return a task that completes when the process exits. The Windows implementation starts through the
  shell, so that a game needing elevation gets its consent prompt.
- Schema version 2 adds `sessions` (game, start, last seen, closed flag; times in Unix milliseconds) with a foreign key
  to `games` that deletes a game's sessions with the game. Before an existing database is migrated, its content is
  copied to `library.v<old version>.db` in the data folder; renaming that file back is the way to undo a migration.
- On open, every session still marked open is closed at its last-seen time. A closed session never changes again.
- A database written by a newer schema version is refused with `LibraryTooNewException` before anything is written to
  it. The App shows a message box ("This library was saved by a newer version…") and exits.
- One lock now guards the single SQLite connection: timer ticks and process exits arrive on other threads.
- App: single click selects, double-click and Enter launch, the right-click menu (also opened by the Menu key)
  selects the tile and offers Play. A successful launch minimizes the window; a failed one shows an error information
  bar naming the game and the reason. Under each name: "Not played yet", "Less than a minute", "N min" or "N h M min".
  The tile is refreshed when a session ends, keeping the selection. Strings are in `Strings/en-US` and `Strings/ru-RU`.
- `dotnet build`, `dotnet test` (18 tests) and `dotnet publish -c Release`, all with `-p:Platform=x64`, pass with no
  warnings.

**Tests behind the acceptance criteria** (real SQLite in a temporary folder; only the process adapter and the clock
are substituted)

- 90 minutes — `SessionTests.A_game_that_ran_for_90_minutes_has_90_minutes_played_and_was_last_played_when_it_was_launched`
  (also checks that both values survive a reopen)
- crash after 5 min 30 s — `SessionTests.A_session_cut_short_by_a_crash_is_closed_at_its_last_recorded_minute_on_the_next_open`
- two games — `SessionTests.Two_games_running_at_once_are_tracked_independently`
- missing executable — `SessionTests.Launching_a_game_whose_executable_is_gone_returns_a_failure_reason_and_records_nothing`
- migration — `LibraryTests.A_database_at_the_previous_schema_version_opens_migrates_and_keeps_its_games_and_a_copy_of_the_old_file_exists`
- beyond the criteria: Windows refusing to start the file, the working folder passed to the adapter, `Changed` raised
  when a session ends, and a newer database refused and left as it was (4 tests).
- The tests move the fake clock in 30-second steps. One large jump runs every timer that came due with the clock
  already at the end of the jump, which is not how time passes for the launcher.

**Checked by hand on the published build** (real mouse and keyboard input injected by a script, state read through
UI Automation; the "game" was `charmap.exe`, added as "Character Map (test)")

- Started on the version-1 library left by ticket 01: both games were kept, `library.v1.db` appeared, tiles showed
  "Not played yet".
- Single click: the tile is selected, nothing starts, the window stays.
- Double-click: the game starts and the launcher minimizes. The database was written 60 seconds after the start;
  after a 69-second session the tile showed "1 min", and it still did after a restart.
- Enter on the selected tile launches. Arrow keys move the selection.
- Right-click on a tile that was not selected selects it and opens a menu with Play; Play launches. The Menu key opens
  the same menu on the selected tile and Enter on Play launches.
- Killing the launcher 95 seconds into a session (the game kept running): after a restart the session was closed at
  60.0 seconds and the tile went from "1 min" to "2 min".
- A text file named `.exe` → "Could not start Broken Game (test): Windows could not run its executable file." After
  deleting the file → "…its executable file was not found." The window did not minimize, the tile stayed "Not played
  yet", and the bar closed on the next successful launch.
- With the library marked as schema version 99 the message box appeared, the process exited when it was closed, and
  the file was unchanged. The version was then set back.
- `notepad.exe` (launched once by accident) recorded a 0.15-second session: on Windows 11 it is a stub that hands
  over to the Store app and exits. This is the known ceiling from the spec.

**Found and fixed during the hand check**

- A flyout set as the grid's `ContextFlyout` is opened by the framework before the grid's own handler runs, so the
  menu appeared without selecting the tile and Play would have started whichever tile was selected before. The menu is
  now an attached flyout shown from the handler.
- Launching from the menu minimized the window while the menu was still open. Its popup window then stayed behind,
  invisible, and swallowed clicks where the menu had been. Play now launches when the menu has closed.

**Left for a human to check**

- A real game, in particular one that asks for elevation (the consent prompt path was not exercised) and one whose
  executable is only a launcher for another process.
- A physical mouse and keyboard, and starting the launcher from Explorer against the real library in
  `%LOCALAPPDATA%\GameLauncher`. The check ran from inside the Claude desktop app, which gives child processes a
  private copy of that folder. That test library now also holds "Character Map (test)" and "Broken Game (test)".
- Russian strings on screen. The machine's display language is English; the new strings are present in the published
  `GameLauncher.pri` (confirmed with a `makepri dump`) but were not seen rendered.
- Sessions of an hour or more ("N h M min" was not seen on screen), and the light theme.

**Decided here — veto freely**

- The copy made before a migration is written with SQLite's `VACUUM INTO`, not a file copy: a file copy would miss
  what is still in the write-ahead log. The copy is therefore compacted, not byte-identical. Copies are never pruned.
- Closing the launcher while a game runs leaves the session open; the next start closes it at its last-seen time, the
  same path as a crash. Up to the last minute is lost, as the spec allows, and so is everything played after the
  launcher was closed.
- A tile's time is refreshed when the session ends, not while the game runs.
- Right-click selects the tile before the menu opens, as Explorer does.
- The failure bar names the game and the reason, not the path. The path becomes visible with the edit dialog (12).
- The newer-database refusal is a plain Win32 message box, because no window exists yet at that point.
- Microsoft.Extensions.TimeProvider.Testing is pinned to the 10.x line (10.11.1), like the other packages.
- Added after the ticket was closed, on branch `feat/03-diagnostics-and-crash-safety`: launching a game whose process
  the launcher started and has not yet seen exit is refused with `LaunchFailure.AlreadyRunning`. No second process is
  started and no second session is recorded, so the time is counted once. The App shows the same information bar as
  for the other launch failures ("Could not start {0}: it is already running."). The game can be launched again as
  soon as its process has exited. The launcher only knows about processes it started itself in this run: a game
  started outside the launcher, or still running from before a launcher restart, is not detected. Test:
  `SessionTests.Launching_a_game_that_is_already_running_is_refused_and_records_no_second_session`.

**Not done, for later tickets**

- `Launch` starts the process on the calling thread, which is the interface thread. A slow start (or a consent
  prompt) holds the window until it returns.
- An exception while writing the last-seen time on the timer thread is unhandled, like every other unexpected
  exception until ticket 03.
