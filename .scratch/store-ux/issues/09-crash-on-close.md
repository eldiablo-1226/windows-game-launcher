# 09 — The window sometimes ends the process with 0xC000027B as it closes

Status: needs-triage
Blocked by: —
Spec: `.scratch/store-ux/spec.md` — none directly; found by ticket 08's benchmark runs
Design: `.scratch/store-ux/design.md` — step 4 (the tile's composition: shadows, glow, strips)

## What to build

Find what ends the process inside `Window.Close()`, and stop it.

- **What is seen:** a `--benchmark` run writes its `ok` line, calls `window.Close()`, and the process ends with
  0xC000027B (`STATUS_STOWED_EXCEPTION`, a native fail-fast). The results are already written, so the run counts, but
  the exit code is not 0.
- **Nothing records it:**
  - no crash log in the benchmark's `logs` folder;
  - no event in the Application log, and no file under `%LOCALAPPDATA%\CrashDumps`;
  - none of the App's five crash hooks sees it, as `launcher-v1` ticket 03 says of a stowed exception.
- **Where it happens:** a check build of `ef62802` logged every first-chance exception and the close
  (`AppDomain.FirstChanceException`, never committed). It crashed in 2 of 16 runs. In both:
  - the window's `Closed` event had run, its handlers included (`CloseLibrary`, `SaveFields`);
  - no managed exception was thrown after the `ok` line. Every run, clean or not, threw the same four at its start
    (SQLite's static constructor and a missing `loginusers.vdf`), all caught;
  - `Close()` never returned, and `ProcessExit` never came.

  In a clean run, `Close()` returns about 63 ms after `Closed`. So the failure is native, in the window's teardown
  after `Closed`, most likely in XAML or Composition.
- **How often (2026-12-14, 160 Hz, nothing else running):**

| Build | `--benchmark` runs | ended 0xC000027B |
|---|---|---|
| `.omc\baseline-build\` (`4077f9c`) | 8 | 0 |
| `4077f9c` with a frame or GC log | 5 | 0 |
| `ef62802` (`main`), as published | 8 | 1 |
| `ef62802` with a frame log, with Play and without | 13 | 0 |
| `ef62802` with a GC log | 2 | 1 |
| `ef62802` with a GC log, no glow (`Motion.Glow` not called) | 2 | 1 |
| `ef62802` with a first-chance log | 16 | 2 |
| `ca7e4c3` and `f42f9ec`, as published | 6 | 0 |

  `--benchmark-steam` never did, in 10 runs (5 of `main`).
- **Earlier sightings:**
  - ticket 02: the temporary build with the shadow, once in four runs;
  - ticket 07: once, under load.

  The glow is not the cause: the run without it crashed too.
- **Ideas, not tried:**
  - a dump from a debugger attached to a benchmark run (`procdump -e`, or Visual Studio) for the stowed exception's
    stack. No Windows settings were changed for this ticket, so no WER LocalDumps;
  - the Composition objects the tile and the page make (`DropShadow`, the strips' brushes, the far shadow), let go
    or not before `Close`.
- Whether a person closing the window meets it too is not known: only the benchmark's programmatic `Close()` was
  watched.

## Acceptance criteria

- [ ] The cause is named, with the stack of the stowed exception.
- [ ] Thirty `--benchmark` runs in a row end with exit code 0.
- [ ] `dotnet test` passes.

## Notes

- The ground rules of the store-ux tickets apply: every app run uses `--data-folder <temp folder>` or the benchmark
  switches; `%LOCALAPPDATA%\GameLauncher` is never touched; Windows settings are not changed.

## Comments
