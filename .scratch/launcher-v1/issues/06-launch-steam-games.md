# 06 — Launch Steam games and record their sessions

Status: done
Blocked by: 02, 04
Spec: `.scratch/launcher-v1/spec.md` — user stories 33, 34

## What to build

A Steam game starts through Steam, so the overlay, cloud saves and updates keep working, and its time is
recorded like any other game's.

- Core: launching a Steam game opens Steam's run-game protocol link for its app id through the process
  adapter. The session starts when a process whose executable is inside the game's install folder appears
  (provisional wait: two minutes) and ends when no such process remains (provisional grace period: ten
  seconds). If no process appears, no session is recorded and no error is shown.
- App: nothing new — double-click, Enter and Play already launch.

## Acceptance criteria

- [x] Test: launching a Steam game asks the process adapter to open the protocol link for the right app id.
- [x] Test: a matching process appearing after 20 seconds and running 45 minutes records a 45-minute session.
- [x] Test: a process that exits and is replaced by another from the same folder within the grace period stays one session.
- [x] Test: no matching process within the wait records nothing and reports no failure.
- [ ] By hand: three real Steam games, including one with its own launcher, record plausible sessions. *(Left to a human on purpose: an agent must not start the player's Steam or games. What to do and which log lines to read is under "Left for a human to check" in Comments.)*

## Notes

- Not yet verified: the wait and grace values and matching by install folder against real games, especially ones with their own launchers or anti-cheat wrappers. Record what was observed under Comments and adjust the provisional values if needed.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-11 — implemented on branch `feat/06-launch-steam-games`

**What exists now**

- `Library.Launch(game)` on a Steam game opens `steam://rungameid/<app id>` through the process adapter and returns
  null at once, so the interface minimizes as it does for any launch. Nothing is started directly. From then on Core
  looks at the running processes every 5 seconds:
  - the session starts at the first look that finds a process whose executable lies in the game's install folder
    or deeper. Its start is the time of that look, not the time Steam was asked;
  - while a process is there, the session's last-seen time is written every 60 seconds, as for a manual game;
  - a look that finds no process marks the game as gone. If a process is back before 10 seconds have passed, the
    same session goes on and the gap counts as played. Otherwise the session is closed, and it ends at the look
    that first found the game gone, not where the grace period ran out. `Changed` is raised;
  - when no process was seen for 2 minutes after asking Steam, the watch ends. Nothing is recorded, nothing is
    reported and `Changed` is not raised; the log has one line. A process that appears later is not recorded.
- A session left open by a crash or by closing the launcher is closed at its last-seen time by the next open: the
  code that did this for manual games needed no change.
- Launching a Steam game again while it is waited for or while its session runs is refused with
  `LaunchFailure.AlreadyRunning`: no second link is opened and no second session exists. Once the session has ended
  or the wait has run out it can be launched again.
- New reason code `LaunchFailure.CouldNotOpenSteam`: Windows could not open the link (the adapter throws
  `Win32Exception`). Nothing is recorded and the next launch is not blocked.
- Folder matching is done in Core: the install folder plus a path separator must be the start of the executable's
  path, compared without regard to case. So `Game 2\game.exe` and `Game.exe` are not inside `Game`, and it does not
  matter how Steam's list of library folders and Windows each spell the folder.
- The process adapter (`src/GameLauncher.Core/ProcessAdapter.cs`) grew by exactly two members: `Open(link)` and
  `RunningExecutables()`, the full path of the executable of every running process that will tell. The Windows
  implementation opens the link through the shell and reads the paths with `OpenProcess` (least access:
  `PROCESS_QUERY_LIMITED_INFORMATION`) and `QueryFullProcessImageName`, two P/Invoke declarations.
  `Process.MainModule` would have been one line, but Windows refuses it for elevated processes, which a game or its
  anti-cheat may be. Measured on the development machine: 222 processes, 120 paths this way against 111 through
  `MainModule` (the nine extra are elevated helper programs); one look takes 2.4 ms and leaves about 0.5 MB of
  garbage.
- App: no code changed. `LaunchFailed_CouldNotOpenSteam` was added to `Strings/en-US` ("Could not start {0}: Windows
  could not open Steam.") and `Strings/ru-RU`. The wrong "its executable file was not found" for Steam tiles is
  gone: a Steam game no longer goes down the path that looks for an executable.
- The log (`logs\<date>.log` in the data folder) gets one line per event, with the numbers needed to judge the
  provisional values: see "Left for a human to check".
- `dotnet build`, `dotnet test` (44 tests) and `dotnet publish -c Release`, all with `-p:Platform=x64`, pass with no
  warnings.

**Tests behind the acceptance criteria** (`tests/GameLauncher.Tests/SteamTests.cs`, through the Core interface, real
SQLite, the Steam game found by a refresh of a made-up Steam folder tree; only the process adapter and the clock are
substituted)

- the link — `Launching_a_Steam_game_asks_Steam_to_run_its_app_id` (also: nothing is started directly)
- 20 seconds, then 45 minutes — `A_Steam_game_whose_process_appears_after_20_seconds_and_runs_45_minutes_has_a_45_minute_session`
  (also: nothing is recorded while waiting; last played is when the process was noticed, not when Steam was asked;
  `Changed` is raised once; the time survives a reopen)
- replaced within the grace period — `A_process_that_exits_and_is_replaced_by_another_from_the_same_folder_within_the_grace_period_stays_one_session`
  (one session shows as: the gap is part of the time played, and last played stays at the first process)
- nothing within the wait — `A_Steam_game_whose_process_does_not_appear_within_the_wait_records_nothing_and_reports_no_failure`
  (also: a process that appears after the wait is not recorded, and `Changed` is not raised)
- beyond the criteria:
  - `Only_a_process_inside_the_install_folder_is_the_game_however_its_path_is_cased` (Steam itself, a folder whose
    name starts like the install folder's and a file named like it are not the game; an upper-case path is);
  - `Launching_a_Steam_game_again_while_it_is_awaited_or_running_is_refused_and_records_one_session`;
  - `A_Steam_session_cut_short_by_a_crash_is_closed_at_its_last_recorded_minute_on_the_next_open`;
  - `A_Steam_game_that_Windows_cannot_hand_to_Steam_returns_a_failure_reason_and_records_nothing`.
- Each rule was seen failing. With the code changed to compare without the trailing separator, to compare with
  regard to case, to end the session where the grace period ran out, to have no grace period, to never give up
  waiting, to start the session when Steam is asked, to skip the last-seen writes, to open another link, to give up
  the "already running" claim at once, and to let the adapter's exception through, a test failed each time.
- These tests move the fake clock one second at a time. The wait and the grace period are taken from Core's
  constants (`Library.SteamWait`, `Library.SteamGrace`), so the tests follow when the provisional values change.

**Checked by hand, without Steam** (no `steam://` link was opened, Steam was not started and no real game was
launched at any point)

- The real published build cannot be driven onto a Steam tile by an agent: the double-click would open a real link.
  So the launching was checked on a *check build*, published into a scratch folder from the same sources with three
  lines changed and never committed: `WindowsProcesses.Open` does nothing, and the data folder and the Steam folder
  come from environment variables. Everything else is the real code, including the real process listing and the
  real timers. Its library was empty and its "Steam" was a made-up folder tree with one game, "Lantern Tides
  (stand-in)", id 990000010. A script played Steam's part: it started windowless stand-in executables inside the
  install folder. State was read through UI Automation; input was real mouse and keyboard input.
- Double-click on the Steam tile: the window minimized and no information bar appeared. The "executable file was
  not found" message did not appear.
- Double-click again a few seconds later, while "Steam" was still starting the game: the window stayed and the
  bar said "Could not start Lantern Tides (stand-in): it is already running."
- `launcher.exe` started 12 s after the double-click and ran 20 s; `bin\lantern.exe` started 6 s after it had left
  and ran 75 s: 101 s from first start to last exit. The log said the first process was seen 15 s after Steam was
  asked, then "was without a process for about 5 s and has one again (lantern.exe)", then "exited: no process from
  its install folder for 10 s. The session lasted 100 s." The tile showed "1 min". Steam's list of library folders
  spelled the path in lower case and Windows reported it in its real case, so the comparison without regard to
  case was needed for real.
- Play from the right-click menu, with a stand-in running for 140 s in the folder next door (`app990000010 2`) and
  nothing in the install folder: the window minimized; exactly 120 s later the log said "did not start: no process
  from … was seen within 120 s of asking Steam. Nothing was recorded." No bar, and the tile still showed "1 min".
- Enter on the selected tile, with the game up at once for 70 s: the window minimized, the log said the first
  process was seen 5 s after Steam was asked and "The session lasted 70 s.", and the tile showed "2 min". The
  library held two closed sessions of 100.0 and 70.0 seconds. The build closed normally with no crash marker.
- The real published build: starts (window after 0.5 s), shows the test library's 16 tiles with no bar, and closes
  with exit code 0. No tile was clicked in it. Both languages of the new string are in the published
  `GameLauncher.pri`, and the published `GameLauncher.dll` has none of the check build's changes.

**Found and fixed during the hand check**

- With real timers a look comes a few milliseconds early or late. The first run closed the session 14 s after the
  game was gone instead of 10 s: the look at "10 s" saw 9.99 s and left it to the next one. The wait, the grace
  period and the 60-second write are whole numbers of looks, so each is now compared with half a look of slack
  (`Over` in `Library.StartThroughSteam`). The fake clock cannot produce an early look, so no test covers this; the
  second run above is the evidence (10 s, and the wait ran out at exactly 120 s).

**Left for a human to check**

- **The open acceptance criterion: three real Steam games, including one with its own launcher.** An agent did not
  do this, and must not: it starts the player's games, shows them as "in game" to their Steam friends and can
  touch cloud saves.
  1. Start the published `GameLauncher.exe` from Explorer (the real library in `%LOCALAPPDATA%\GameLauncher`).
  2. Pick three installed Steam games: one that goes straight into the game; one that shows its own launcher window
     first (where you press Play once more); and, if there is one, a game with anti-cheat. Start the first with
     Steam already running, and one of the others with Steam closed, so that Steam's own start counts against the
     wait.
  3. For each game: note the time, double-click its tile (the launcher minimizes and shows no bar), let Steam start
     it, go through its launcher if it has one, play at least three minutes, quit the game, wait half a minute, and
     bring the launcher back. The time under the tile should have grown by about what was played; it is shown in
     whole minutes.
  4. Read the log, `%LOCALAPPDATA%\GameLauncher\logs\<date>.log` (the settings page with a link arrives in
     ticket 13). Per launch it has, in this order:
     - `Launched "<name>".` — the moment Steam was asked.
     - `"<name>" is running (<executables>): its first process was seen N s after Steam was asked. The session has
       started.` — N is what the two-minute wait has to cover. If this line is missing and
       `"<name>" did not start: no process from <folder> was seen within 120 s of asking Steam. Nothing was
       recorded.` is there although the game did start, then either the wait is too short (Steam had to start,
       update or ask something first) or the game does not run from its install folder. To tell which: Task
       Manager → Details → right-click the game's process → Open file location, and compare with `<folder>`.
     - `"<name>" was without a process for about N s and has one again (<executables>). The session goes on.` — a
       launcher handing over to the game. N is what the grace period covered.
     - `"<name>" exited: no process from its install folder for 10 s. The session lasted N s.` — compare N with
       the time really played; a few seconds either way is the 5-second look. If this line comes while the game is
       still starting or running, the hand-over took longer than the grace period and the session was cut short:
       the grace period has to grow. If it comes long after quitting, or not at all, something from the install
       folder is still running (a launcher that stays open, a crash reporter): note which program in Task Manager.
  5. While one of the games is running, bring the launcher back and double-click its tile again: the bar says it
     is already running, and Steam is not asked a second time.
  6. Write down per game, under Comments here: N to the first process, any gap, the session's length against the
     time really played, and whether a launcher or helper kept the session open. To change the provisional values:
     `SteamWait` and `SteamGrace` at the top of `Library` in `src/GameLauncher.Core/Library.cs`; the tests follow.
- The `CouldNotOpenSteam` bar on screen. This machine has Steam, so the link always has a taker. On a machine
  without Steam Windows may show its own "choose an app" window instead of reporting a failure; not seen.
- A Steam game that Steam has to update first, or for which Steam asks something before starting (launch options,
  a cloud conflict): the time that takes counts against the two-minute wait.
- Closing the launcher while a Steam game runs, then starting it again: the session ends at its last recorded
  minute. Covered by a test only.
- Russian strings on screen; the machine runs in English.

**Decided here — veto freely**

- The link is `steam://rungameid/<id>`, the one Steam's own desktop shortcuts use, not `steam://run/<id>`.
- The adapter lists the running executables and Core decides which belong to the game, as the spec words it ("list
  running processes"). An adapter method "is anything running in this folder?" would have put the path comparison
  where no test reaches it.
- A third provisional value: the running processes are looked at every 5 seconds. A session's start and end are
  each noticed up to 5 seconds late, so its length is right to within 5 seconds either way.
- The session ends at the look that first found the game gone, so the grace period itself is never counted as
  played. Measured from the moment the last process really exited, the grace period is 10 to 15 seconds.
- The gap between a launcher exiting and the game appearing counts as played, and so does the time spent in the
  game's own launcher: the session starts with the first process from the install folder, whatever it is.
- Any process from the install folder keeps the session open. A launcher or helper that stays after the game makes
  the session too long. The log names the executables seen at the start and after a gap.
- A second launch is refused with "already running" during the whole wait, also when Steam never started the game
  (the player dismissed a Steam dialog): up to two minutes in which the game cannot be launched from the launcher
  again. It is the simplest rule that guarantees one session. The alternative is to open the link again and keep
  the one watch.
- When the wait has run out nobody watches any more. A game that starts later than that is not recorded; launching
  it again from the launcher picks a process that is already running up at the first look.
- A process from the install folder that was already running before the launch (the game was started outside the
  launcher) starts the session at the first look.
- `CouldNotOpenSteam` and its string were added although the ticket says "App: nothing new". Without them the
  failure would have been an unhandled exception or one of the two reasons that speak of an executable file.
- The log names the game and the file names of its executables. It stays on the machine; the "Launched" line of
  ticket 02 already named the game.
- `Game` still does not say which source it came from; `Launch` reads the source from the library.

**Not done, for later tickets**

- The `installed` flag is not consulted: every Steam game counts as launchable. When ticket 05 marks games as not
  installed, it has to decide what launching one does (today Steam would be asked all the same).
- Paths are compared as text. A library folder reached through a junction, a symbolic link or a substituted drive
  may be spelled differently by Steam and by Windows, and then no process matches and nothing is recorded.
- A manual game is still tracked by the one process the launcher started (the spec's known ceiling). The watch in
  `Library.StartThroughSteam` is the folder tracking the spec names as the upgrade path.
- Each look lists every running process. If that ever costs a game frames, watch the processes found and list again
  only when they exit.
- The spec still lists the Steam session heuristics under "Not yet verified": they stay there until the hand check
  above is done. The rule for non-game Steam entries was moved to "Verified since this spec was written" in this
  ticket.
