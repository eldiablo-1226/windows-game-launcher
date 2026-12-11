# 03 — Diagnostics and crash safety: logs, crash notice, single instance

Status: done
Blocked by: 01
Spec: `.scratch/launcher-v1/spec.md` — user stories 52, 53, 54

## What to build

The launcher explains itself when something goes wrong and never runs twice against the same data.

- Core: a plain-text file logger under the data folder with a bounded number of files kept, and no external
  logging library. A crash marker that can be set and that the library reports once on the next open.
- App: unhandled exceptions are written to a crash log and set the marker. On the next start an information
  bar says the launcher crashed last time and links to the log folder.
- One instance only: a second start activates the window that is already open and exits.
- No telemetry: nothing leaves the machine.

## Acceptance criteria

- [x] Test: log files never exceed the retention limit.
- [x] Test: with the crash marker set, the next open reports a crash; the open after that does not.
- [ ] By hand: force a crash (through a switch that is not exposed in the interface) → the next start shows the notice and the link opens the log folder containing the crash log. *(Checked up to the Explorer window itself — see Comments.)*
- [x] By hand: starting the launcher twice leaves one window, brought to the front.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-11 — implemented on branch `feat/03-diagnostics-and-crash-safety`

**What exists now**

- Core's public surface grew by `Library.RecordCrash(dataFolder, exception)` (static: it needs no open library),
  `library.PreviousRunCrashed`, `library.LogFolder` and the constant `Library.LogFilesKept` (10).
- Logs are plain UTF-8 text files in `<data folder>\logs`: one per day, `yyyy-MM-dd.log`, with lines of
  `HH:mm:ss message` in local time, and one per crash, `yyyy-MM-dd HH-mm-ss crash.log`, holding the exception with
  its stack trace. After every write the folder is cut back to its newest 10 `*.log` files, by name.
- Core writes to the log of the day when the library opens (schema version, sessions left open by the previous run,
  whether a crash was recorded), before a migration, when a launch succeeds or fails (with the reason) and when a
  game exits.
- The crash marker is an empty file named `crashed` in the data folder. `RecordCrash` writes the crash log and sets
  it; the next `Library.Open` that succeeds reports it through `PreviousRunCrashed` and removes it.
- App: every unhandled exception is recorded, through four hooks, because no single one sees them all:
  the framework's `Application.UnhandledException` (its own callbacks: events, overrides), .NET's
  `AppDomain.UnhandledException` (background threads, the session timer among them),
  `TaskScheduler.UnobservedTaskException` (a failed task nobody waited for), and the launcher's own synchronization
  context for work queued to the interface thread (see "Found and fixed" below).
- On the start after a crash a warning information bar says "GameLauncher closed unexpectedly last time. The details
  are in the log folder." with the link "Open the log folder". It is shown by that one start only.
- One instance: the first holds a named mutex (`GameLauncher.OneInstance`, one per Windows session). A second start
  restores the first one's window if it is minimized, brings it to the front and exits with code 0 before the
  library is opened.
- Hidden switches, one per hook: `GameLauncher.exe --crash` (framework callback), `--crash-queued` (work queued to
  the interface thread), `--crash-thread` (background thread), `--crash-task` (unobserved task). Nothing in the
  interface leads to them.
- Nothing leaves the machine: no network code was added.
- `dotnet build`, `dotnet test` (22 tests) and `dotnet publish -c Release`, all with `-p:Platform=x64`, pass with no
  warnings.

**Tests behind the acceptance criteria** (`tests/GameLauncher.Tests/DiagnosticsTests.cs`, through the Core interface,
real files in a temporary folder, the clock substituted)

- retention — `Log_files_never_exceed_the_retention_limit`: thirty days, each with a start and a crash; the folder
  never holds more than 10 files and the newest are the ones kept. Seen failing with the deletion taken out.
- crash marker — `A_recorded_crash_is_reported_by_the_next_open_and_not_by_the_one_after` (also checks that the
  exception text is in the log folder)
- beyond the criteria: `A_crash_before_the_library_ever_existed_is_reported_by_its_first_open`.

**Checked by hand on the published build** (started by a script, state read through UI Automation, the link clicked
with real mouse input)

- Each of the four switches leaves a crash log with the exception and its stack trace, and sets the marker.
  `--crash` and `--crash-queued` end the process with code 0xC000027B, `--crash-thread` with 0xE0434352;
  with `--crash-task` the launcher keeps running, as .NET intends.
- The next start shows the warning bar and the link, and removes the marker. The start after that shows no bar.
- Clicking the link asks Explorer for `C:\Users\<user>\AppData\Local\GameLauncher\logs`, the right folder. Explorer
  answered "Location is not available": the check ran from inside the Claude desktop app, which gives the launcher a
  private copy of `%LOCALAPPDATA%` that Explorer does not see. So the folder with the crash log in it was not seen
  in an Explorer window.
- Second start with the window open behind another window: the window comes to the front, the second process exits
  after about 150 ms with code 0, one process remains. With the window minimized: it is restored and in front.
- The fix from ticket 02's follow-up, on the same build: double-clicking "Character Map (test)" twice leaves one
  Character Map process, the launcher stays up and shows "Could not start Character Map (test): it is already
  running."; after closing Character Map the game starts again.
- The log of the day held the lines expected: one "Library opened…" per start, and "Launched…" and "…exited." per
  session.
- Both languages of the three new strings are in the published `GameLauncher.pri` (found by searching the file).

**Found and fixed during the hand check**

- With Windows App SDK 2.7.2, an exception thrown by work queued to the interface thread's dispatcher queue ends the
  process (code 0xC000027B) without raising `Application.UnhandledException` or `AppDomain.UnhandledException`. That
  is where the rest of an async handler runs after an `await` (Add game) and where the view model refreshes the
  tiles, so the first version of the hooks recorded nothing for the crashes most likely to happen. The App now
  replaces the interface thread's synchronization context with its own (`App.InterfaceThread`), which records the
  exception and lets it go on to end the process. The view model queues its refresh through that context. Checked:
  an `await` inside a later framework callback resumes through it, and its exception is recorded.

**Left for a human to check**

- The Explorer window: start the published `GameLauncher.exe --crash` normally (not from an agent), start it again,
  click "Open the log folder" and see the crash log there.
- Starting twice by a real double-click in Explorer, from the Start menu or from a taskbar pin. Windows decides
  whether a process may take the foreground from how it was started; the script start worked.
- Russian strings on screen, and the warning bar in the light theme. The machine runs in English and dark.
- A real failure on the session timer thread. It reaches the same .NET hook as `--crash-thread`, but was not provoked.

**Decided here — veto freely**

- 10 files are kept, daily logs and crash logs counted together. The limit is on the number of files, not their
  size: the launcher writes a few lines per run.
- Game names appear in the log of the day ("Launched …"). The files stay on the machine.
- The marker is a file and not a row in the database, so that a crash can be recorded when the database is what
  failed, or before the library was ever opened.
- An open that is refused (library from a newer version) leaves the marker for the next successful open.
- A crash is recorded and then ends the process the way the platform ends it: no dialog of our own, no restart.
- An unobserved task exception is recorded as a crash although the launcher keeps running, so the next start says it
  "closed unexpectedly" when it did not. Session-end bookkeeping is the one place this can come from today.
- The notice is a warning bar on the one start after the crash. Closing it or restarting dismisses it; until the
  settings page (13) the link in it is the only way to the log folder from the interface.
- One instance uses a named mutex and finds the first window by process name, rather than Windows App SDK's
  activation redirection, which needs a hand-written `Main` for the same result. Arguments of a second start are
  ignored.
- A log that cannot be written (disk full, no access) is skipped silently and never fails the operation it describes.
- Four crash switches rather than one: each hook was worth checking on the published build.
- Added after the ticket was closed, on branch `feat/04-steam-discovery`, and decided without the user: a library
  that cannot be opened for another reason than its version (damaged file, disk error) is refused the same way as one
  from a newer version. `Library.Open` throws `LibraryUnreadableException`; the App shows a plain message box
  ("GameLauncher could not open its library…") with the paths of the data folder and of the logs, and exits. The
  reason, with its stack trace, goes to the log of the day; no crash log is written and the crash marker is not set,
  so the next start does not claim a crash. The library file is never deleted, rewritten or repaired by the launcher:
  the player decides what to do with it, and every start says the same until they do. The refusal covers SQLite
  errors and file-system errors (`IOException`, `UnauthorizedAccessException`) raised while opening. Test:
  `LibraryTests.A_library_file_that_cannot_be_read_is_refused_with_the_reason_logged_and_left_as_it_was` (a file that
  is no database, and a database cut off in the middle).

**Not done, for later tickets**

- A second start that arrives while the first has no window yet, or is on its way out, exits and nothing comes to
  the front. A launcher running elevated cannot be brought forward by a second start that is not.
- An exception while writing the last-seen time on the timer thread still ends the launcher; it is now recorded. It
  is not retried.
- New interface code must queue work through `SynchronizationContext`, never `DispatcherQueue.TryEnqueue`, or its
  exceptions go unrecorded again. Said in a comment in `App.xaml.cs`; nothing enforces it.
- Seen in passing: Microsoft.Data.Sqlite probes `Windows.Storage.ApplicationData.Current` once at start, which
  throws and is caught inside the package in an unpackaged app. Harmless; worth a look in the benchmark ticket (14).
