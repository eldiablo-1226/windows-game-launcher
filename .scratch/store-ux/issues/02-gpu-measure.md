# 02 — The GPU measure and the hover pass

Status: ready-for-agent
Blocked by: none
Spec: `.scratch/store-ux/spec.md` — acceptance criterion 21; amendment 3
Design: `.scratch/store-ux/design.md` — Decision Drivers; step M; step 4, GPU pass rule; Verification Steps

## What to build

The benchmark learns to see what the new visuals will cost on the GPU. A baseline is taken on today's UI before
anything visible changes.

- `Benchmark.cs` reads the PDH counter `\GPU Engine(pid_<own pid>_*engtype_3D)\Running Time` through `pdh.dll`
  P/Invokes (`PdhOpenQuery`, `PdhAddEnglishCounter`, `PdhCollectQueryData`, `PdhGetRawCounterArray`). It reads the
  counter before and after each pass, keeps the deltas per adapter (the instance name carries the adapter's LUID),
  and reports the app's GPU 3D time per frame and each adapter's share in its result lines. No new package.
- A hover pass in `--benchmark`: while scrolling, a programmatic hover moves across realized tiles, one tile per
  frame, through a new `Motion.Hover(tile, bool)` that takes the same path as `PointerEntered`/`PointerExited`. Its
  UI-thread frame intervals are reported like the scroll pass's.
- The baseline, on today's UI, five runs of `--benchmark` and of `--benchmark-steam`:
  - on the default GPU (AMD Radeon RX 9070 XT);
  - on the integrated AMD Radeon. The author sets "Power saving" for the built `GameLauncher.exe` in Windows Settings →
    System → Display → Graphics. The session names the exact exe path, asks the author to set it, and waits.

  Record the medians and the max − min spread for each pass in this ticket's Comments, and copy them into the
  Changelog of `design.md`.

## Acceptance criteria

- [ ] `--benchmark` prints GPU time per frame and per-adapter shares for the scroll pass and the hover pass.
- [ ] A deliberately heavier run moves the GPU figure: the counter is shown to measure something. For example, a
  temporary build with a full-window animated acrylic. Do not commit that build.
- [ ] The integrated-GPU runs carry at least 90 % of the app's 3D time on that adapter, or they are not counted.
- [ ] Baseline medians and spreads on both GPUs are recorded in Comments and in `design.md`'s Changelog.
- [ ] `first-frame-ms` and the UI-thread frame figures are unchanged by the measure itself, within the old runs'
  spread.
- [ ] `dotnet test` passes.

## Notes

- Why not DWM's frame counters: they stay 0 on this machine and describe the system compositor, not the app's
  in-process one (design, step M).
- Ground rules: every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark
  switches. `%LOCALAPPDATA%\GameLauncher` is never touched, renamed or moved.
- Animation effects are off on this machine, and Windows' setting is not to be changed. To see motion, make a
  check build, and never commit it. It ignores `Settings.AnimationsEnabled` in `Motion.cs`. It also patches, in its
  own process only, the `SystemParametersInfoW` import of `Windows.UI.dll` and `Microsoft.ui.xaml.dll` to answer
  "on" for client-area animation. `.scratch/game-page/issues/02-cover-flight.md`, under "How it was checked",
  describes it.

## Comments
