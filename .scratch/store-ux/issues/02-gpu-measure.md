# 02 — The GPU measure and the hover pass

Status: done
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
- The baseline, on today's UI, five runs of `--benchmark` and of `--benchmark-steam` on the default GPU (AMD Radeon
  RX 9070 XT), with the display on. There are no integrated-GPU runs: the author declined to set "Power saving"
  (2026-12-13).

  Record the medians and the max − min spread for each pass in this ticket's Comments, and copy them into the
  Changelog of `design.md`.

## Acceptance criteria

- [x] `--benchmark` prints GPU time per frame and per-adapter shares for the scroll pass and the hover pass.
  *(`gpu-ms-per-frame` and `gpu-share-<adapter>` for every pass, with the pass's prefix: none, `looking-`, `hover-`;
  `--benchmark-steam` has them for its one scroll. See Comments.)*
- [x] A deliberately heavier run moves the GPU figure: the counter is shown to measure something. For example, a
  temporary build with a full-window animated acrylic. Do not commit that build.
  *(Eight full-window drop shadows with an animated blur: 0.693 → 0.902 ms per frame in the scroll, 0.781 → 0.963
  in the hover pass, against spreads of 0.024 at most. A full-window acrylic did not blur here and moved nothing:
  see Comments. Neither build was committed.)*
- [x] The baseline runs are on the default GPU (RX 9070 XT) with the display on: the scroll's frame intervals are
  about 6.25 ms (160 Hz), not 31 ms. *(The first runs, with the monitor off at a 32 Hz frame clock, do not count.
  Every run of 2026-12-13 evening had a frame median of 6.2–6.3 ms and a 100.0 % share on the RX 9070 XT.)*
- [x] Baseline medians and spreads on the default GPU are recorded in Comments and in `design.md`'s Changelog.
- [x] `first-frame-ms` and the UI-thread frame figures are unchanged by the measure itself, within the old runs'
  spread.
  *(At 160 Hz, ten alternating runs each against `aa6d4d5`: every median differs from `aa6d4d5`'s by less than its
  spread, or in the measured build's favour. The occasional long look, with one looking frame over 33 ms, is in
  both builds: see Comments.)*
- [x] `dotnet test` passes. *(200 tests, green; 272 on `main` at `cc04f96`.)*

## Notes

- Why not DWM's frame counters: they stay 0 on this machine and describe the system compositor, not the app's
  in-process one (design, step M).
- GPU runs: on the default GPU, the AMD Radeon RX 9070 XT, alone. The author declined to set "Power saving"
  (2026-12-13), so there are no integrated-GPU runs and no `.omc\igpu-build\` copy; runs use the ordinary publish
  folder. The `gpu-share-*` keys stay in the output as information. A run counts only with the display on: first
  check that one `--benchmark` run's frame intervals are about 6.25 ms (160 Hz), not 31 ms.
- Ground rules: every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark
  switches. `%LOCALAPPDATA%\GameLauncher` is never touched, renamed or moved.
- Animation effects are off on this machine, and Windows' setting is not to be changed. To see motion, make a
  check build, and never commit it. It ignores `Settings.AnimationsEnabled` in `Motion.cs`. It also patches, in its
  own process only, the `SystemParametersInfoW` import of `Windows.UI.dll` and `Microsoft.ui.xaml.dll` to answer
  "on" for client-area animation. `.scratch/game-page/issues/02-cover-flight.md`, under "How it was checked",
  describes it.

## Comments

### 2026-12-13 — the measure and the hover pass, on branch `store-ux/02-gpu-measure`; integrated-GPU runs to come

The benchmark now reports the app's own GPU time per frame and which adapter did it, and `--benchmark` has a third
scroll with a hover moving across the tiles on screen. The integrated-GPU copy of the build is in place. Not done:
the integrated-GPU runs, which wait for the author's setting. **Every figure below was taken with the monitor off**
(see Conditions). The figures do show that the measure works, and that it costs nothing at the clock they had. But
that frame clock was 32 Hz, not 160 Hz, so the discrete baseline must be taken again with the monitor on, in the
same sitting as the integrated-GPU runs. Status stays `ready-for-agent`.

**What exists now**

- **The GPU measure** (`Benchmark.GpuTime`, `GpuFigures`, `Adapters`):
  - `pdh.dll` P/Invokes (`PdhOpenQueryW`, `PdhAddEnglishCounterW`, `PdhCollectQueryData`,
    `PdhGetRawCounterArrayW`) read `\GPU Engine(pid_<own pid>_*engtype_3D)\Running Time`: one instance per 3D engine
    of each adapter, cumulative, in 100 ns. The query is opened by the first pass, after the first frame, so
    `first-frame-ms` never pays for it, and it is never closed (`ponytail:`; the process ends with the run).
  - Each pass reads it after its first frame and before its stopwatch starts, and again after its last frame, so
    no measured frame contains a read. The deltas are summed per adapter, by the `luid_0x…_0x…` in the instance name.
  - LUIDs are new at every start of Windows, so the adapters are named. DXGI (`CreateDXGIFactory1`,
    `EnumAdapters1`, `GetDesc1`, through `[ComImport]` declarations) maps each LUID to the adapter's description,
    spaces turned to dashes. The objects are released at once. This machine lists the RX 9070 XT three times (two
    seem to be for the virtual displays it draws), so adapters of the same name are added up. A LUID that DXGI does
    not list is named by the LUID.
  - New figures for every pass, with the pass's prefix (none, `looking-`, `hover-`):
    - `gpu-ms-per-frame`: the pass's delta ÷ its `frames`, 3 decimals;
    - `gpu-share-<adapter>`: that adapter's percentage of the pass's GPU time, 1 decimal; one key for each adapter
      that did any of it. Here the keys are `gpu-share-AMD-Radeon-RX-9070-XT` and, for the integrated GPU,
      `gpu-share-AMD-Radeon(TM)-Graphics`.
  - A PDH call that fails fails the run, with its status: `The GPU's performance counters answered 0x…`.
- **The hover pass**: a third scroll in `--benchmark`, after the two that were there, so those still run as before.
  - Every frame, the next tile on screen is hovered and the previous one is left, through `Motion.Hover`. The tiles
    on screen are those from `ItemsWrapGrid.FirstVisibleIndex` to `LastVisibleIndex`, taken in turn and round again.
    The last one is left at the end.
  - Its figures are the first scroll's, prefixed `hover-`, plus `hovers` (tiles hovered: one per frame), and its GPU
    figures.
  - `--benchmark-steam` has no hover pass: its tiles have no covers.
  - Animation effects are off on this machine, so every hover takes effect at once (`Motion`'s 1 ms "at once"), as
    a real pointer's does here. With them on, each lift would be animated for `MotionHover`.
- **`Motion.Hover(GridViewItem tile, bool over)`**: `Lift` to `Up` or to `Rest`. `PointerEntered` (mouse and pen)
  and `PointerExited` call it. The duration field of the same name is renamed `HoverTime`. `MainWindow.Grid` hands
  the grid to the benchmark.
- **The integrated-GPU build**: the whole publish folder, copied with `robocopy /MIR` to `.omc\igpu-build\` of the
  main checkout (529 files, 296,124,875 bytes, the same as the publish folder; `GameLauncher.dll` has the same
  hash). One `--benchmark-steam` run from there gave exit 0 and `gpu-share-AMD-Radeon-RX-9070-XT=100.0`: no
  preference is set yet, and `HKCU\Software\Microsoft\DirectX\UserGpuPreferences` has no entry for that path
  (read, not written).
- No new package, no unsafe code. Nothing else changed.

**Conditions**

- The machine of ticket 14: Ryzen 7 9800X3D, RX 9070 XT, the integrated AMD Radeon(TM) Graphics, Windows 11 26200,
  3840 × 2160 at 160 Hz and 150 %; the benchmark window is 2400 × 1350.
- Built with `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64` and run from the ordinary publish folder.
  The lines carry `version=1.0.0+aa6d4d5f…`: the branch's tree, uncommitted, on `aa6d4d5`. `main` was built the
  same way from a `git archive` copy of `aa6d4d5` in a scratch folder, with `-p:SourceRevisionId=aa6d4d5-main`.
- Runs went one at a time, 2 s apart, started by a script.
- **The monitor was off.** It was 02:14–02:51 and nobody had touched the machine for 71 minutes.
  `Get-PnpDevice -Class Monitor -PresentOnly` lists no monitor at all, though Windows keeps the 160 Hz mode. Every
  run's interface thread got a frame every 31.0 ms: 258–260 frames in 8 s, against 1,276 in ticket 14. Two things
  did not bring the display back:
  - a mouse move of no distance through `SendInput`, before every run;
  - a display-required power request (`SetThreadExecutionState`) held through the runs.

  No setting was changed. So:
  - `first-frame-ms` can be compared with earlier tickets.
  - Frame intervals are those of a 31 ms clock. A frame that misses one tick shows as 40–47 ms, so
    `frames-over-33ms` and `*-frame-longest-ms` here are not 160 Hz figures.
  - GPU time per frame is per frame of a 32 Hz scroll, in which each frame moves the list 125 px rather than 25. At
    160 Hz it will be different.

**How it was checked**

| Done | Seen |
|---|---|
| Units, from outside: during a `--benchmark` scroll, the process's summed Running Time read twice with `Get-Counter`, 6.2 s apart, and Task Manager's `Utilization Percentage` over the same seconds | 1,159,809 units in 6.22 s, which is 1.86 % busy if the unit is 100 ns; Utilization Percentage 2.29 %; the run's own figure, 0.688 ms × 32 frames/s, about 2.2 %. The same order: the unit is 100 ns |
| The counter measures something: a temporary build (not committed; published outside the repository, the change reverted at once) with eight full-window sprites carrying drop shadows with a radial-gradient mask and a blur radius animated 30 → 150 → 30 forever, on top of the window. 3 runs of it and 3 of this branch, alternating | Median (min–max), ms per frame. Scroll: 0.693 (0.686–0.702) → 0.902 (0.890–0.914). Looking: 0.619 (0.613–0.623) → 0.832 (0.823–0.839). Hover: 0.781 (0.775–0.783) → 0.963 (0.957–0.969). About +0.2 ms in every pass, ten times the spread; frames and first frame unchanged; a red glow over the window in a screenshot |
| The same with a full-window `AcrylicBrush` first (a `Rectangle` over both rows of the window, opacity pulsing), 3 + 3 runs | Nothing rose: scroll 0.695 → 0.666, hover 0.776 → 0.737. A full-resolution screenshot showed the text under it sharp, with a reddish tint (its fallback was red): the acrylic was not blurring. Not looked into; see Left over |
| The hover takes effect | `hovers` equals `hover-frames` in every run, and the hover pass costs the GPU more than the plain scroll in every run: 0.780 against 0.690 ms per frame (medians below). That is the raised tiles' shadows and edges |
| The measure costs nothing: `main` and this branch alternating, the order swapped each round, five rounds per switch | The table below |

**The measure costs nothing**: median (min–max), five runs each.

| Figure | `main` (no measure) | this branch |
|---|---|---|
| `--benchmark` first frame, ms | 381 (374–390) | 376 (372–399) |
| First scroll: frames in 8 s | 258 (258–258) | 259 (259–259) |
| First scroll: frame median / p95, ms | 31.0 / 31.3 | 31.0 / 31.3 |
| First scroll: longest frame, ms | 31.7 (31.5–32.1) | 31.8 (31.6–32.1) |
| First scroll: frames over 33 ms | 0 (0–0) | 0 (0–0) |
| Looking: frame p95, ms | 31.8 (31.4–46.0) | 31.7 (31.4–32.0) |
| Looking: longest frame, ms | 46.6 (46.5–46.7) | 46.6 (46.5–47.2) |
| Looking: frames over 33 ms | 12 (10–17) | 12 (8–12) |
| Looking: one look, median of the run, ms | 12.0 (12.0–12.2) | 12.0 (11.8–12.0) |
| Looking: one look, longest of the run, ms | 23.4 (22.8–23.4) | 39.4 (23.9–39.6) |
| `--benchmark-steam` first frame, ms | 345 (342–347) | 341 (338–351) |
| Grid ready, ms | 488 (484–502) | 483 (479–497) |
| Scroll: longest frame, ms | 31.7 (31.6–43.9) | 31.8 (31.7–41.7) |
| Scroll: frames over 33 ms | 0 (0–2) | 0 (0–1) |

- First frames and frame figures are within each other's spread. The first frames also match the warm figures of
  ticket 14 (347 ms; 325 for the Steam switch) and of the game page's ticket 05 (369–373 ms; 341–343).
- The branch gets one frame more in 8 s. Its stopwatch starts after the read, later within its frame, and nothing
  else differs.
- The `--benchmark-steam` rows are from the build before the DXGI objects were released explicitly (below). That
  change runs after the Steam switch's only pass, so it cannot reach these figures.
- At 32 Hz a frame has some 25 ms to spare, and a cost smaller than that would not show. The check is to be
  repeated at 160 Hz. By construction no read falls inside a measured frame: the reads come before each stopwatch
  starts and after the last frame.
- **The longest look**, not a frame figure, differs. On this build one look of the looking pass takes 39.1–40.0 ms
  in about half the runs: 3 of 5, then 4 of 5. Otherwise it is 23–25 ms; `main` stays at 22.1–23.5, with one 33.2,
  in 10 runs. The extra 15.6 ms is one tick of Windows' default timer.
  - Releasing the DXGI objects at once rather than through the finalizer did not change it (the second five runs).
    The release was kept: it is right in any case.
  - An instrumented copy of this build was made, not committed. It names the slow looks and counts each pass's
    collections, and an environment variable makes it skip the PDH reads. In 6 runs, 3 with the reads and 3
    without, no look took more than 25.1 ms. The looking pass ran 12 collections in every run, 6 of them gen 2.
  - So the reads themselves do not lengthen a look. The likeliest cause is where the collections fall, which moves
    with any change to what the process allocates; the copy's few extra allocations moved it away. Not settled.
  - The frame figures of that pass do not move: longest 46.5–47.2 ms on both builds.
  - Ticket 14's build had 22.9 ms as its median longest look (27.9 worst), and earlier tickets' check builds had
    30–45 ms in some runs.

**Discrete baseline, monitor off.** RX 9070 XT, this branch's final build, five runs per switch. Median, with the
spread (max − min) in brackets. Not the baseline the GPU pass rule compares against: see Conditions.

`--benchmark`: first frame 376 ms (27).

| Pass | frames | frame median / p95 / longest, ms | frames over 33 ms | GPU ms per frame | `gpu-share-AMD-Radeon-RX-9070-XT` |
|---|---|---|---|---|---|
| Scroll | 259 (0) | 31.0 / 31.3 / 31.8 (0 / 0 / 0.5) | 0 (0) | 0.690 (0.014) | 100.0 (0) |
| Looking | 261 (3) | 31.0 / 31.7 / 46.6 (0.1 / 0.6 / 0.7) | 12 (4) | 0.614 (0.040) | 100.0 (0) |
| Hover | 258 (2) | 31.0 / 31.3 / 31.8 (0 / 0.1 / 14.6) | 0 (1) | 0.780 (0.019) | 100.0 (0) |

- Control figures:
  - every pass ends at 31,889–31,984 px, with 0 off-target frames;
  - covers asked for: 848, then 911 and 911;
  - `hovers` equals `hover-frames` in every run.
- Looks: 80 per run; one look takes 12.0 ms (0.2) as the median of a run, and 39.4 ms (15.7) as the longest.
- Memory at the end: 308 MB (76).

`--benchmark-steam`:
- first frame 345 ms (10); grid ready 497 ms (8);
- scroll: 259 frames (1); frame median / p95 / longest 31.0 / 31.3 / 31.9 ms (0 / 0.1 / 14.8); frames over 33 ms
  0 (1);
- GPU 0.458 ms per frame (0.014); `gpu-share-AMD-Radeon-RX-9070-XT` 100.0 (0);
- covers asked for 0; memory 247 MB (2).

All 30 runs of this branch's builds tonight wrote `ok`, and every one whose exit code was taken (29) ended with 0. `design.md`'s Changelog
gets the figures once the integrated runs are in.

**Next**

1. The author sets "Power saving" for
   `C:\Users\el-diablo\Documents\Projects\GameLauncher\.omc\igpu-build\GameLauncher.exe` (Windows Settings →
   System → Display → Graphics).
2. With the monitor on, five runs of each switch from `.omc\igpu-build\` and five from the ordinary publish folder
   (the same build). An integrated-GPU run counts only with `gpu-share-AMD-Radeon(TM)-Graphics` and
   `hover-gpu-share-AMD-Radeon(TM)-Graphics` at 90 or more. These two sets are the baseline, and they go here and
   to `design.md`'s Changelog.
3. At 160 Hz, `main` against this branch once more, for the last open criterion.

**Left over**

- For ticket 06's D3 spike, which measures acrylic strips: the full-window `AcrylicBrush` above did not blur, and
  cost no GPU time. It may have fallen back because the window was not the active one (it was started from a
  script) or because no monitor was present; not looked into. Before trusting a low acrylic figure, check on a
  screenshot that it blurs.
- The temporary shadow build once ended with 0xC000027B after writing its `ok` line (1 run of 4). No run of this
  branch's own builds did.

### 2026-12-13 — the baseline at 160 Hz, on branch `store-ux/02-baseline`

The baseline is taken again with the monitor on, on the default GPU alone. The author declined to set "Power
saving" (2026-12-13), so there are no integrated-GPU runs: the 90 % check is gone from the rules and
`.omc\igpu-build\` is deleted (`design.md`'s Changelog). The measure costs nothing at 160 Hz either. Every box is
ticked; Status: done. The "Next" steps of the first Comment are replaced by this one.

**Conditions**

- The machine of the first Comment, with the monitor on: Windows lists it present ("Generic Monitor"), and the
  RX 9070 XT drives it at 3840 × 2160, 160 Hz. The author was at the machine.
- The display was checked first: one `--benchmark` run from `.omc\baseline-build\` gave 1,276 scroll frames in 8 s,
  frame median 6.2 ms, p95 6.6. Every later run had its scroll's frame median at 6.2–6.3 ms.
- No input was sent to the machine: the earlier scripts' mouse nudge before each run was dropped. A display-required
  power request (`SetThreadExecutionState`, as a video player makes) was held through the runs. No setting changed.
- The builds, all `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`:
  - the baseline: `.omc\baseline-build\`, `main` at `4077f9c`, today's UI with the measure (`version=1.0.0+4077f9c…`);
  - `main` before the measure: `aa6d4d5`, built in a temporary `git worktree` with
    `-p:SourceRevisionId=aa6d4d5-main`; its publish folder was copied out and the worktree removed;
  - `main` at `cc04f96`, for ticket 05's GPU check (its Comments).
- One series: the three builds in turn, the order rotated by one each round, five rounds; in each round every build
  ran `--benchmark`, then every build `--benchmark-steam`; 2 s apart, one at a time. Before it, one uncounted
  `--benchmark-steam` run of each fresh build, to warm the file cache. Then five more rounds of `--benchmark`,
  `aa6d4d5` and the baseline alternating. All 40 counted runs, the two warm-ups and the display check wrote `ok` and
  ended with 0.

**Baseline, RX 9070 XT, 160 Hz.** `.omc\baseline-build\`, five runs per switch. Median, with the spread (max − min)
in brackets.

`--benchmark`: first frame 370 ms (11).

| Pass | frames | frame median / p95 / longest, ms | frames over 33 ms | GPU ms per frame | `gpu-share-AMD-Radeon-RX-9070-XT` |
|---|---|---|---|---|---|
| Scroll | 1,277 (2) | 6.2 / 6.6 / 13.2 (0 / 0 / 5.9) | 0 (0) | 0.202 (0.009) | 100.0 (0) |
| Looking | 1,144 (16) | 6.3 / 12.9 / 26.7 (0 / 5.8 / 14.3) | 0 (1) | 0.228 (0.012) | 100.0 (0) |
| Hover | 1,264 (8) | 6.3 / 6.6 / 19.2 (0.1 / 0.1 / 9.2) | 0 (0) | 0.163 (0.007) | 100.0 (0) |

- Control figures: every pass ends at 31,975–32,000 px with 0 off-target frames; the scroll asks for 848 covers;
  `hovers` equals `hover-frames` in every run.
- Looks: 80 per run; one look takes 12.0 ms (0.6) as the median of a run, and 25.5 ms (13.3) as the longest.
- The one frame over 33 ms: 39.7 ms in the looking pass of round 2, the run whose longest look was 37.6 ms. That is
  the long look of the first Comment; `aa6d4d5` has it too (below).
- Memory at the end: 306 MB (38).
- GPU time per frame is about a third of the 32 Hz figures (0.202 against 0.690 in the scroll), each frame moving
  the list 25 px rather than 125. The hover pass now costs less per frame than the plain scroll, in every run
  (0.157–0.164 against 0.200–0.209), where at 32 Hz it cost more. Not looked into.

`--benchmark-steam`:
- first frame 337 ms (11); grid ready 482 ms (11);
- scroll: 1,278 frames (1); frame median / p95 / longest 6.2 / 6.4 / 12.6 ms (0.1 / 0 / 0.1); frames over 33 ms
  0 (0);
- GPU 0.199 ms per frame (0.024); `gpu-share-AMD-Radeon-RX-9070-XT` 100.0 (0);
- covers asked for 0; memory 247 MB (3).

The GPU pass rule's limits from this baseline (design step 4): scroll 0.202 + 0.009 + 0.040 = 0.251 ms; hover
0.163 + 0.007 + 0.033 = 0.203 ms; both far under 4.2 ms, so the absolute clause is the plain one.

**The measure costs nothing at 160 Hz.** `aa6d4d5` (no measure, no hover pass) against `.omc\baseline-build\`,
alternating. Median (min–max); ten runs each of `--benchmark` (both sets of five), five of `--benchmark-steam`.

| Figure | `aa6d4d5` (no measure) | baseline build |
|---|---|---|
| `--benchmark` first frame, ms | 372.5 (366–376) | 368.5 (358–376) |
| Scroll: frames in 8 s | 1,275 (1,274–1,276) | 1,276.5 (1,275–1,277) |
| Scroll: frame median / p95, ms | 6.2 / 6.6 | 6.2 / 6.6 |
| Scroll: longest frame, ms | 13.3 (12.9–15.9) | 13.2 (12.8–18.8) |
| Scroll: frames over 33 ms | 0 (0–0) | 0 (0–0) |
| Looking: frames | 1,140.5 (1,120–1,151) | 1,137.5 (1,132–1,148) |
| Looking: frame p95, ms | 15.2 (12.5–18.7) | 17.6 (12.6–18.7) |
| Looking: longest frame, ms | 26.5 (22.5–38.1) | 26.6 (25.4–39.7) |
| Looking: frames over 33 ms | 0 (0–1); 1 run of 10 | 0 (0–1); 2 runs of 10 |
| Looking: one look, median of the run, ms | 12.1 (11.8–12.4) | 12.05 (11.8–12.4) |
| Looking: one look, longest of the run, ms | 25.3 (21.4–36.5) | 25.5 (24.3–37.6) |
| `--benchmark-steam` first frame, ms | 333 (328–340) | 337 (330–341) |
| Grid ready, ms | 479 (474–481) | 482 (479–490) |
| Scroll: frames in 8 s | 1,274 (1,272–1,275) | 1,278 (1,278–1,279) |
| Scroll: longest frame, ms | 18.8 (18.5–18.8) | 12.6 (12.6–12.7) |
| Scroll: frames over 33 ms | 0 (0–0) | 0 (0–0) |

- Every median of one build lies within the other's range, with three exceptions, none a cost:
  - frame counts: the measured build gets 1–4 frames more in 8 s, as at 32 Hz, because its stopwatch starts after
    the read;
  - grid ready: 482 ms against `aa6d4d5`'s 474–481, 3 ms apart, less than either build's spread;
  - `--benchmark-steam`'s longest frame, shorter with the measure (below).
- The looking pass's p95 falls in two groups in both builds, 12.5–12.9 ms or 17.2–18.7 ms, so its median moves with
  how the runs split.
- **The long look settles.** At 160 Hz both builds have it: a look of 35–38 ms, and with it the pass's one frame over
  33 ms, in 1 of 10 runs of `aa6d4d5` (38.1 ms) and 2 of 10 of the baseline (36.2 and 39.7 ms). It is not the
  measure's. At 32 Hz it showed only in this branch's build, where it fell in about half the runs.
- `--benchmark-steam`'s longest frame is shorter with the measure (12.6 against 18.8 ms), the other way from a
  cost; its first frame and grid are within each other's range.

Logs, in `C:\Users\el-diablo\AppData\Local\Temp\claude\s\516710597540\scratchpad\`: `series-160.log` (the 30 runs)
and `series-160-cost2.log` (the 10 more).
