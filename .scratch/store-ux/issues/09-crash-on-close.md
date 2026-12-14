# 09 — The window sometimes ends the process with 0xC000027B as it closes

Status: done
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

- [x] The cause is named, with the stack of the stowed exception.
- [x] Thirty `--benchmark` runs in a row end with exit code 0.
- [x] `dotnet test` passes.

## Notes

- The ground rules of the store-ux tickets apply: every app run uses `--data-folder <temp folder>` or the benchmark
  switches; `%LOCALAPPDATA%\GameLauncher` is never touched; Windows settings are not changed.

## Comments
### 2026-12-14 — XAML's reentrancy check, on branch `store-ux/09-crash-on-close`

The cause: the benchmark called `window.Close()` from inside XAML's handler of its frame message. The window's
teardown waits on another process, and COM dispatches messages to the thread while it waits; when one of XAML's own
messages came in then, XAML found its handler entered twice, reported "Reentrancy was detected in this XAML
application" and failed fast. The fix closes the window from the queue: `await Task.Yield()` before
`window.Close()`. All three boxes are ticked. Status `done`.

**Commits**

- `ca41ad5` fix: the benchmark closes its window from the queue, not from inside the frame event that ended its
  last pass.
- The docs commit with these Comments and the `design.md` Changelog.

**How it was found**

- The machine has no debugger (Visual Studio Build Tools only, no Debugging Tools for Windows), and nothing was
  downloaded. A small debugger was written in C# against the Win32 debug API (`CreateProcess` with
  `DEBUG_ONLY_THIS_PROCESS`, `dbghelp`'s `StackWalk64`, breakpoints by `int3`). It stays in the scratchpad, never
  committed. There are no symbols, only exports, so XAML's frames are offsets in `Microsoft.ui.xaml.dll` of the
  Windows App SDK 2.7.2 the app ships; `dumpbin /disasm` (Build Tools) read the code at them.
- Under it, `main` (`57bacd4`, published Release x64) ended with 0xC000027B in 3 of 17 runs. Each time, just before
  the end, combase raised its originate-error exception (0x40080201): HRESULT 0x80004005, "Reentrancy was detected
  in this XAML application. Use a debugger to locate the reentrant code and, if necessary, move that code to an
  asynchronous event handler." XAML then wrote `8000FFFF - E_UNEXPECTED` to the debug output. The fail-fast is not
  reported to a debugger as an exception; in the third crash a breakpoint on `KernelBase!RaiseFailFastException`
  caught it, called from `combase!RoFailFastWithErrorContextInternal2` and XAML (`+0x3d1a49`, `+0x30bdda`), and the
  debugger read the stowed exceptions from its record. No managed exception was thrown after the run's start, as the
  first-chance log had found.
- The record holds one stowed exception, HRESULT 0x8000FFFF (E_UNEXPECTED), with a XAML error context nested in it,
  and this stack of 77 frames (innermost first; module + offset, export names left out as they mislead):

```
XAML         +0x30bdbb   the handler of XAML's messages (+0xf0a10), entered with its flag set
XAML         +0xce074, +0x2128fd   XAML's dispatch of its messages
CoreMessagingXP   12 frames
user32, ntdll, win32u, user32   PeekMessageW: a message sent to the thread, dispatched during the wait
combase      CoWaitForMultipleHandles, 4 frames: COM's wait in a single-threaded apartment
combase, rpcrt4   NdrClientCall3, 26 frames: a call to another process
DataExchange +0x134fa, +0x38e9: the window's drag-and-drop registration, let go
combase      +0x3ddcb    CoReleaseMarshalData
twinapi.appcore   +0xb219 ... +0xb956, 6 frames: its WM_DESTROY
user32, ntdll, win32u   NtUserDestroyWindow
Microsoft.UI.Input   +0xba8c8, +0xc9fc9, +0xcb987: destroys its input window
XAML         +0x6749ab, +0x7ef9ed, +0x7ed203, +0x543191: Window.Close
Microsoft.WinUI   +0x19e4a1
GameLauncher.dll  +0x59986: the benchmark's continuation after its last pass
one frame of code compiled at run time, where the stowed stack ends
```

  Past it, a scan of an earlier crash's stack (return addresses, not a walk) found CoreCLR and CoreLib (the await's
  continuation, run inline by `TaskCompletionSource.SetResult`), then XAML `+0xf0ac1`, the same handler
  (`+0xf0a10`) running message 0x402, the frame, then `+0xce074`, XAML's dispatch, and CoreMessagingXP.

**Why it happens**

- XAML's handler of its own messages (`+0xf0a10`) sets a flag on the object it runs for and clears it as it
  returns. Entered with the flag already set, it reports the reentrancy and fails fast with E_UNEXPECTED. It takes
  messages 0x402, 0x406, 0x40C, 0x40F and 0x41A; the others go to another handler. For 0x402 it runs the frame,
  which raises `CompositionTarget.Rendering`.
- Each benchmark pass ends in a `Rendering` handler with `done.SetResult()`. The `await` after it continues inline,
  so the `ok` line, `window.Close()`, the `Closed` handlers and the teardown all ran inside that handler, with the
  flag set. The debugger read the flag as the release began: set in every run of `main` read (7) and in the baseline
  (`4077f9c`, 1); clear in a check build that posted `WM_CLOSE` instead of calling `Close()` (1) and in the fix
  (2, one of them its check build).
- The teardown destroys Microsoft.UI.Input's input window. Its `WM_DESTROY`, in twinapi.appcore, lets go of the
  window's `CoreDragDropManager` registration, made when the window was created, with two `CoReleaseMarshalData`
  calls that reach the drag-and-drop broker in another process. While a single-threaded apartment waits on such a
  call, COM dispatches messages sent to the thread. Under the debugger the release took 2–25 ms.
- If one of those five messages comes in during that wait, the process ends. Most releases see none: in a clean
  run of `main` under the debugger only a 0x403 came in, which the handler does not take. So it is a race, and the
  baseline has it too, with the flag set at the same place; it was not measured why `main` loses it more often.
  Over a whole run `main` dispatches more of XAML's messages (one run each under the debugger: 0x41A 6 648 times
  against 5 912, 0x403 9 640 against 6 918).

**A person's close**

A person's close (the title bar's button, Alt+F4) comes from the message loop as `WM_CLOSE`. In the check build that
posted `WM_CLOSE`, XAML's dispatch was not on the stack at the release and the flag was clear, so a dispatched
message is not reentrant there. Only the benchmark calls `window.Close()`. Not tried by hand.

**The fix**

`src/GameLauncher.App/Benchmark.cs:198–202`: `await Task.Yield()` before `window.Close()`, with a comment. The
continuation goes back through the window's `SynchronizationContext` (`DispatcherQueue.TryEnqueue`), so `Close()`
runs from the queue after the frame has returned. Posting `WM_CLOSE` also clears the flag (one run under the
debugger), but needs a P/Invoke.

**Runs**

Published Release x64, `--benchmark`, no debugger, one after another, nothing else running. The display was awake at
160 Hz: the frame median was 6.2 ms in every run. Exit codes from `Start-Process -Wait -PassThru`; every run wrote
its `ok` line.

| Build | `--benchmark` runs, in a row | ended 0xC000027B | other non-zero exits |
|---|---|---|---|
| `ca41ad5`, the fix (16:07–16:20) | 30 | 0 | 0 |
| `57bacd4`, `main` (16:21–16:34) | 30 | 2 (runs 4 and 24) | 0 |

`dotnet test GameLauncher.slnx -p:Platform=x64`: 272 passed. The build has no warnings.

**Left open**

- Why `main` meets it more often than the baseline was not measured message by message. The fix does not depend on
  it.
- The check builds and the debugger stay in the scratchpad. No Windows setting was changed, nothing was downloaded,
  and `%LOCALAPPDATA%\GameLauncher` was not touched.
