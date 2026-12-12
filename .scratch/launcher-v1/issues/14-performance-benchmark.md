# 14 — Performance benchmark switch and acceptance run

Status: done
Blocked by: 08, 10
Spec: `.scratch/launcher-v1/spec.md` — user stories 2, 3, 59

## What to build

The performance promises can be checked on any build.

- App: a command-line switch that opens a generated library of 5,000 games with covers in a scratch data
  folder — never the player's real one — measures the time from process start to the first frame and the
  interface-thread frame intervals during a fixed-speed scroll (4,000 px/s for 8 seconds), writes the results
  and exits.
- The prototype's benchmark mode on branch `prototype/winui-shell` is the model, including its cover generator
  and its control figures (distance scrolled, covers requested) that prove the scroll really happened.

## Acceptance criteria

- [x] The switch runs unattended on a published build and writes its results.
- [x] Warm start: first frame within 1 second.
- [x] Scroll test: no frame longer than 33 ms; the control figures show the list actually moved.
- [ ] Cold start after a reboot, run by the maintainer: first frame within 1 second as the target and 2 seconds as the limit.
- [x] All measured figures are written under Comments.

## Notes

- The cold-start run needs a human: it has to be the first launch after a reboot.
- Agreed priority if the target is missed: native Fluent matters more than start time. Up to 2 seconds is acceptable; a move away from WinUI 3 is justified only by crashes or scroll stutter that cannot be fixed.
- Optional, if time allows: try trimming and record whether it is safe and what it does to the 279 MB published size.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-12 — implemented on branch `feat/14-performance-benchmark`

Done except the cold start, which needs a reboot and a person: the instructions are below. Every target that was
measured was met on the first build; nothing in `src/` had to be changed for speed. One fix to the benchmark's own
failure path was made on the way (below). Trimming was tried and is not safe as things are.

**What exists now**

- **Two hidden switches**, offered nowhere in the interface, like `--crash`; no string was added to the resources.
  - `GameLauncher.exe --benchmark`: a library of 5,000 made-up games, each with a generated cover. It measures the
    time from the start of the process to the first frame (the prototype's method: the second
    `CompositionTarget.Rendering` tick after the window's content is loaded, against `Process.StartTime`); waits
    3 s for the first covers, as the prototype did; scrolls the grid from its top for 8 s at 4,000 px/s with a new
    position every frame (`ScrollViewer.ChangeView` from `CompositionTarget.Rendering`, the prototype's method: the
    worst case, as dragging the scroll bar's thumb, where every frame brings new tiles) and records each interval
    between two frames of the interface thread; then does the same scroll again with a look at the library every
    100 ms (see "Further measurements").
  - `GameLauncher.exe --benchmark-steam`: the first start of a library that a made-up Steam fills with 5,000 games,
    none of which has a cover: the first frame, the first frame that shows all 5,000, then the same 8 s scroll while
    the covers of all of them are asked for in the background and not had.
  - The window is set to 1600 × 900 layout units (2400 × 1350 pixels at 150 %), the same on every machine.
  - Each run appends one line to **`%TEMP%\GameLauncher.Benchmark\results.txt`** and exits with code 0. A run that
    fails writes `failed` and the reason (the exception with its stack trace, on one line) and exits with code 1;
    so does an exception that reaches the crash hooks during a run, even one the framework would carry on after;
    a run with no result after two minutes writes `failed no result after two minutes.` and exits with code 1.
    The path is fixed: a window application has no console to print it to, and the library's log is Core's own.
  - The line: date and time, the switch, `ok`, then `key=value` figures: `first-frame-ms`; for each scroll
    `frames`, `frame-median-ms`, `frame-p95-ms`, `frame-longest-ms`, `frames-over-33ms`, and the control figures
    `scrolled-px` (where the list ended; 32,000 asked), `covers-requested` (cover pictures the tiles asked for during
    that scroll) and `off-target-frames` (frames at which the list was not where the previous frame put it: anything
    else moved it); the second scroll's figures start with `looking-` and add `looks`, `look-median-ms`,
    `look-longest-ms`; for the Steam switch `grid-ready-ms`; then `games` (tiles in the grid), `window` (pixels),
    `scale`, `memory-mb` (working set at the end), `version` (the assembly's informational version, which carries
    the commit), and `prepared-in-this-run-s` when the run generated its library first.
- **Core**: `Library.BenchmarkFolder` (`%TEMP%\GameLauncher.Benchmark`), and `Library.ChooseDataFolder` knows the
  two switches: each has its data folder there (`benchmark`, `benchmark-steam`), whatever else the command line
  says. The folder then passes the same rules as any `--data-folder`: a full path on a drive, never the launcher's
  own folder or one inside it.
- **App**: `Benchmark.cs` (generation, measuring, the results line); `App` opens the benchmark's library through
  it, and a second run of one switch while another is going fails instead of bringing the other to the front;
  `LibraryViewModel.LookAtLibrary` (what every `Changed` does, now named) and a count of cover pictures asked for;
  `MainWindow.GridScroller`.
- **Tests**: `DataFolderTests.The_benchmark_runs_in_a_folder_of_its_own_whatever_else_the_command_line_says`,
  eight command lines (below). 196 tests in all, green.
- **Preparation is a run of its own.** The first run that finds no `ready` file in its data folder deletes the
  folder (only when it carries the benchmark's marker, below), generates what it needs, writes `ready`, and then
  measures as usual; its line carries `prepared-in-this-run-s`, and its `first-frame-ms` includes the generation:
  those lines are not start figures, and the summaries below leave them out. Every later run uses the library as it
  is. Measured here: 20 s for the covers' library, 2 s for the Steam one.
  - `benchmark`: 5,000 games added through `Library.AddManualGame`, as a player adds a game with a picture, one
    per logical processor at a time. The covers are JPEGs of 600 × 900, the size the prototype's generator made: a
    gradient between two colours and four lighter circles, as the prototype's, plus a little grain so that they cost
    what a picture with detail costs to decode (162 KB each). Names are made up, a third in Russian. The executables
    do not exist. Nobody has played any of the games. About 800 MB on disk.
  - `benchmark-steam`: a made-up Steam folder with `libraryfolders.vdf` and 5,000 app manifests (made-up ids from
    900000000), no app cache, no cover files. Every run starts by deleting the library the previous run filled
    (`library.db*`), so every run is a first start.
- **Nothing is generated into the repository.** Everything is under `%TEMP%\GameLauncher.Benchmark`.

**The safety rules, and the check behind each** (on the published build; `%LOCALAPPDATA%\GameLauncher` was not
opened, listed, written or named on any command line)

- *Only its own folder, whatever the command line says.* The test above: the launcher's own folder and a folder
  inside it after `--data-folder`, before and after the switch; another folder; `--data-folder` with no path; both
  switches at once; `--crash` beside them. Each gives the benchmark's folder in `%TEMP%`, never one inside the own
  folder. Seen failing: with the two switches taken out of `ChooseDataFolder`, all eight cases failed; put back,
  all passed. **Decided: `--data-folder` beside a benchmark switch is not heard**, rather than refused:
  refusing would need a message box, which waits for a person. On the published build, `--data-folder <a scratch
  folder> --benchmark-steam` ran in the benchmark's folder, exit 0, and the scratch folder was not created. The own
  folder was given to the switch only in the unit test, as text; never on a command line.
- *Deletes only a folder it made.* Every data folder the benchmark makes carries
  `made-by-the-gamelauncher-benchmark.txt`; it deletes nothing (neither when it makes the folder anew nor the
  Steam switch's `library.db*`) in a folder without it. Checked: with the marker renamed away, a run failed with
  exit 1 and `"…\benchmark-steam" was not made by the benchmark, so it is left as it is.`, and the folder had its
  5,008 entries before and after. With a junction put inside the folder, pointing at a scratch folder outside, and
  `ready` deleted: the run deleted the folder's content, removed the junction and left the file behind it in place.
  That run failed (exit 1): .NET's `Directory.Delete` asks Windows to unmount a junction before removing it, is
  refused, removes it all the same and throws at the end. What is left is the empty folder without its marker,
  which the next run refuses to touch until a person deletes it. Nothing outside was touched; a junction does not
  get there unless a person puts it there. Done twice, the same both times.
  - A run cut short during the generation (it happened once here: see "Seen in passing") left the marker and no
    `ready`: the next run deleted the folder and generated it again. Done once more on the final build, by
    deleting `ready` and running the maintainer's command below: `prepared-in-this-run-s=21`, 5,000 covers, the
    temporary pictures gone, and the next run an ordinary one.
- *A made-up Steam, and no network.* The library is opened with the Steam folder given (`steamFolder`), so the
  registry is not asked, and with a cover fetch that throws "The benchmark has no network." Checked: the covers'
  library shows `games=5000` (the machine's real Steam has games installed: any of them would have made it more)
  and its log says `Steam has 0 game(s) installed`; the Steam switch's log has 5,000 lines `"…" has no cover yet …
  The benchmark has no network.`; that process was watched every 100 ms for its whole run and had no TCP connection
  and no UDP endpoint at any time.
- *Starts nothing.* The library is opened with a process adapter that refuses to start a process or open a link,
  so a key or a click in the benchmark's window cannot start anything either (the Steam switch's tiles would
  otherwise open `steam://` links to made-up ids). The benchmark itself never launches; neither library's log has
  a launch line.
- *Unattended, with an exit code.* Every run below ended by itself, with 0. A second run of the same switch while
  one was going: exit 1, `failed another run of this benchmark is still going.`; the first ended with 0.
  `--benchmark-steam --crash`: the line `failed System.InvalidOperationException: Crash forced from the command
  line. | at …` and the crash log in the benchmark's own `logs`, exit 1. The two-minute watchdog was not provoked.
  - **Fixed on the way (commit `9714971`).** The trimmed build (below) showed that an exception WinUI only reports
    to the crash hooks and then carries on after (here, one thrown by a compiled binding when the window is
    activated) wrote `failed`, and the run went on, wrote `ok`, and exited with 0. Any exception reaching the hooks
    during a benchmark now ends the run at once with code 1. Checked on the trimmed copy rebuilt with the fix: one
    `failed` line, exit 1. Before the fix `--crash` ended with 0xC000027B; it now ends with 1. The second-run case
    was checked again after it. The acceptance figures were measured on `6cd4920`; the fix changes only the failure
    path, and three `--benchmark` and three `--benchmark-steam` runs of `9714971` gave the same figures (first frame
    341–353 ms and 320–328 ms, longest frame 12.6–13.0 ms and 12.6–19.0 ms, none over 33 ms).
- *Generation is not in the start figure*: see "Preparation is a run of its own" above.
- *Hidden*: no resource, no element and no menu item leads to it.

**Conditions of every figure below**

- AMD Ryzen 7 9800X3D (8 cores, 16 threads), 32 GB of memory (31.1 GB usable), NVMe SSDs (the system and the
  temporary folder on a Samsung 990 PRO), AMD Radeon RX 9070 XT, Windows 11 Pro 10.0.26200.
- Display 3840 × 2160 at 160 Hz, scale **150 %**; benchmark window 2400 × 1350 pixels.
- A desktop on mains power (no battery), power plan as the owner set it (Ultimate Performance); not changed.
  Other applications were open as in daily use; nothing else was started during the series.
- Build: `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64` (self-contained, ReadyToRun, x64, not
  trimmed) of commit `6cd4920`, version `1.0.0+6cd4920ee450764d7b480856b8efa1a97ba93932`. Run from
  `src\GameLauncher.App\bin\Release\net10.0-windows10.0.22621.0\win-x64\publish`, one run after another with 2 s
  between them, each started by a script and left alone.
- Warm: the build and its library had been run many times before; the operating system's file cache held them.

**Warm start and scroll — the acceptance figures** (`--benchmark`, 12 runs in a row, all `ok`, exit 0)

| Figure | Median | Worst | Target |
|---|---|---|---|
| First frame after process start | 347 ms | 409 ms | ≤ 1,000 ms — met |
| Scroll: frames in 8 s | 1,276 | 1,272 | |
| Scroll: frame interval, median / 95th percentile | 6.2 / 6.5 ms | 6.2 / 6.7 ms | |
| Scroll: longest frame interval | 13.0 ms | 14.8 ms | ≤ 33 ms — met |
| Scroll: frames over 33 ms | 0 | 0 | 0 — met |
| Control: distance scrolled (32,000 px asked) | 31,986 px | 31,975 px | moved — yes |
| Control: frames where the list was not where it was put | 0 | 0 | |
| Control: cover pictures asked for during the scroll | 880 | 880 | asked for — yes |
| Working set after both scrolls | 327 MiB | 339 MiB | |

- First frame, every run: 354, 348, 351, 348, 343, 343, 347, 343, 347, 346, 344, 409 ms. Longest frame, every run:
  14.8, 12.6, 12.7, 13.2, 13.3, 12.8, 13.1, 12.8, 13.0, 13.0, 12.8, 13.0 ms.
- 1,276 frames in 8 s is the display's 160 Hz: the interface thread never missed a frame by more than one.
- The prototype, for comparison (its own figures, at an unknown scale): 260–310 ms warm, longest frame 13 ms,
  180–220 MB. The launcher's grid has more in it (a name and the time played under each cover, a menu, the
  keyboard), and its window here is larger at 150 %.

**Further measurements** (not acceptance criteria)

- **A full look at the library on `Changed`, at 5,000 games, during a scroll.** Every `Changed` makes the view
  model read the whole view again (`Library.GetGames`, 5,000 rows here) on the interface thread and compare it with
  the grid. The second scroll of `--benchmark` does that 80 times in its 8 s (every 100 ms, inside a frame's
  callback, so its cost falls wholly on that frame): far more often than anything real causes it.

  | Figure (12 runs) | Median | Worst |
  |---|---|---|
  | One look, median of the run | 12.0 ms | 12.3 ms |
  | One look, longest of the run | 22.9 ms | 27.9 ms |
  | Frame interval, 95th percentile | 12.6 ms | 18.3 ms |
  | Longest frame interval | 24.8 ms | 29.3 ms |
  | Frames over 33 ms | 0 | 0 |
  | Control: distance / off-target frames / covers asked for | 31,995 px / 0 / 943 | 31,984 px / 0 / 943 |

  So a `Changed` during a scroll costs about 12 ms of the interface thread, two frames at 160 Hz, and still no
  frame over 33 ms; the list was never moved by it (no frame off target). The margin is thin: the longest frame was
  29.3 ms on a fast processor, so one some 15 % slower could already see frames over 33 ms while covers arrive
  during a scroll. Not changed
  here (the target is met); the upgrade path is to read the view on a background thread and only compare on the
  interface thread, or to read only when the grid is not scrolling.
- **The first start with 5,000 Steam games and no covers** (`--benchmark-steam`, 10 runs, all `ok`, exit 0; the
  network off, every cover fetch failing at once):

  | Figure | Median | Worst |
  |---|---|---|
  | First frame | 325 ms | 376 ms |
  | Grid ready: the first frame that shows all 5,000 | 456 ms | 536 ms |
  | Scroll during the background cover attempts: longest frame interval | 12.6 ms | 18.8 ms |
  | Frames over 33 ms | 0 | 0 |
  | Control: distance scrolled | 31,977 px | 31,976 px |
  | Working set at the end | 240 MiB | 241 MiB |

  `covers-requested` is 0 on every run, as it should be: a tile without a cover shows the placeholder and asks for
  no picture. The scroll began right after the grid was ready, while the 5,000 cover attempts were still being
  made and logged in the background.
- **The `ApplicationData.Current` exception at start.** Microsoft.Data.Sqlite asks for
  `Windows.Storage.ApplicationData.Current` when its first connection is made, which throws in an app without a
  package (two `InvalidOperationException`s and a `TargetInvocationException`, all caught inside the library).
  Measured with a check build outside the repository (a copy of this commit's `src` that times `Library.Open` and
  lists every first-chance exception), 10 runs each way of `--benchmark`, alternated:
  - as shipped: `Library.Open` takes 28.5 ms (median; 27.5–29.7), the library is open 100 ms after the process
    started;
  - with the same failing lookup made first, on its own: the lookup takes 10.0 ms (9.5–11.5), `Library.Open` then
    18.2 ms (it fails the lookup again, cheaply), the library is open at 99.5 ms.

  So the exception costs about 10 ms once per start, 3 % of the warm start, and moving it would not save it.
  Nothing done. (The first run of the check build, its first start ever, took 93 ms to open and is left out.)
- **Published size**: 295,941,359 bytes (282 MiB, 296 MB; the prototype's "279 MB" does not say which) in 527 files, of
  which 271 MiB are DLLs.
- **Trimming: not safe with this stack as it is; not put into the project.** Tried on a copy outside the
  repository (`<PublishTrimmed>true</PublishTrimmed>` added to the App project, nothing else):
  - the publish succeeds with two warnings, IL2104 "Assembly 'Microsoft.Windows.SDK.NET' produced trim warnings"
    and the same for `WinRT.Runtime`;
  - the size falls to 162,452,716 bytes (155 MiB, 45 % less) in 361 files;
  - the window opens but the grid never gets its games: setting the grid's `ItemsSource` from the compiled binding
    throws a `NullReferenceException` inside CsWinRT (`WinRT.TypeExtensions.GetAbiToProjectionVftblPtr`, while
    making the COM wrapper of the view model's collection): the trimmer removed what WinRT needs to hand a .NET
    collection to XAML. Both switches failed on it; the Steam one even wrote an `ok` line with
    `scrolled-px=0` first (see the fix below).

  Making it safe means making the App trim-safe for CsWinRT (its source generators and attributes for every type
  handed to XAML) and then walking every screen by hand, which is more than a measurement ticket; the 279/282 MiB
  is the price of self-contained WinUI 3 without that.

**Cold start after a reboot — for the maintainer** (not done here: it has to be the first start after a reboot)

1. Before rebooting, once, from the repository's root in PowerShell: publish if the build is not there
   (`dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`) and run the command of step 3. That run makes
   sure the benchmark's library exists (on this machine it already does, in `%TEMP%\GameLauncher.Benchmark\benchmark`;
   about 800 MB).
2. Reboot. Sign in, wait until the desktop has settled, start nothing else.
3. Open PowerShell in the repository's root and run, as the first command:

   ```powershell
   Start-Process .\src\GameLauncher.App\bin\Release\net10.0-windows10.0.22621.0\win-x64\publish\GameLauncher.exe -ArgumentList '--benchmark' -Wait; Get-Content $env:TEMP\GameLauncher.Benchmark\results.txt -Tail 1
   ```

   A window with 5,000 made-up games opens, scrolls by itself for about 20 s and closes; then the line is printed.
4. The figure is `first-frame-ms`: the target is 1000 or less, the limit 2000. The line must say `ok` and must not
   carry `prepared-in-this-run-s` (if it does, the library was missing, for instance because the temporary
   folder was cleaned, and the start includes generating it: run the command once more, reboot, and repeat). The
   same line has the scroll figures of a cold run; a `frame-longest-ms` over 33 is worth reporting too.
5. The file is `%TEMP%\GameLauncher.Benchmark\results.txt`, one line per run, the newest last. Write the line under
   these Comments and tick the criterion if the target or the limit is met.

What the command touches: only `%TEMP%\GameLauncher.Benchmark`. The data folder comes from
`Library.ChooseDataFolder`, which gives `--benchmark` a folder in `Path.GetTempPath()` whatever else the command line
says, and refuses it if that were ever the launcher's own folder or one inside it (the test above). The command was
run here exactly as written, from the repository's root in PowerShell: it waited for the window to close and
printed `… benchmark ok first-frame-ms=340 …` (a warm run, of course). The agent's shell sees the same `%TEMP%` as the
user's terminal (it is not redirected: the private storage of the app the agent runs in has no `Temp` folder), and
the run's library, logs and line appeared there. It read no Steam and started nothing. It cannot meet the player's
running launcher either: it has a one-instance name of its own.

**Decided here — veto freely**

- `--data-folder` beside a benchmark switch is not heard, rather than refused (see above).
- The generation happens in the first run that needs it, and that run's line says so, rather than in a separate
  "prepare" switch: one switch to remember, and a reboot test that only needs the command twice.
- The results go to a fixed file in the benchmark's folder rather than to a path printed somewhere.
- The window is 1600 × 900 layout units on every machine: as many tiles on every machine, whatever its display.
- Covers of 600 × 900, as the prototype's; Steam's local covers are 300 × 450 (ticket 09), so real libraries
  decode less.
- Nobody has played the generated games: the sorts and the "time played" line are those of a fresh library.
- The second scroll looks at the library every 100 ms, the worst stream of covers arriving that seemed plausible.
- A junction inside the benchmark's folder makes its regeneration fail after removing the junction, and leaves an
  empty folder the benchmark will not touch: fail-safe, and not handled further.

**Seen in passing, not done**

- The first version of the generation waited on each picture's asynchronous encoder from `Parallel.For` and starved
  the thread pool (2,409 empty pictures, 7 GB of memory, no end after ten minutes); it was stopped by hand and
  rewritten with `Parallel.ForEachAsync`. That stopped run is the one whose folder the next run regenerated.
- The display of this machine is at 150 % again (ticket 15 found it at 100 %, ticket 13 at 150 %). Ticket 15's
  "a display scale above 100 %" check of the minimum window size could be done now.
- A look at the library on the interface thread at 5,000 games (above) is the only thing found that comes near the
  frame budget.
