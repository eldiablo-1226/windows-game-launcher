# 08 — The check pass and side-by-side screenshots

Status: ready-for-agent
Blocked by: 05, 06, 07
Spec: `.scratch/store-ux/spec.md` — all acceptance criteria, especially 21, 23, 24
Design: `.scratch/store-ux/design.md` — Acceptance Criteria, Verification Steps

## What to build

The whole change checked as one, and shown to the author beside the Store.

- **The benchmark:** five runs each of `--benchmark` and `--benchmark-steam`, on both GPUs, against ticket 02's
  baseline. The medians and the pass rule's verdict go into Comments.
- **Screenshots at 1600 × 1000**, in light, dark and high contrast, from a temporary data folder:
  - the library;
  - a hovered tile;
  - an uninstalled tile;
  - a game page with hero;
  - a game page with the fallback;
  - a narrow window.

  Place them beside the Store captures on one page: an HTML file outside git. The captures are in
  `.omc/research/microsoft-store/` of the main checkout, the first path `git worktree list` prints. The narrow
  window has no Store capture and is judged alone.
- **Human step:** send the page to the author and wait for approval. The session's report names the file's
  absolute path.
- **By hand:** keyboard and Narrator over the shell, the tile and the page, with animation effects on (the
  check-build recipe) and off, at 100 % and 150 %.
- **Records:** `spec.md` and `design.md` get `Status: done` only after the author approves the screenshots
  (AC 23). Anything found goes into Comments, as a fix here or as a new ticket.

## Acceptance criteria

- [ ] The benchmark passes: `first-frame-ms` ≤ 1000, no UI-thread frame over 33 ms, and the GPU pass rule holds on
  the integrated GPU. (AC 21)
- [ ] `dotnet test` passes. (AC 22)
- [ ] The author has approved the side-by-side screenshots (a human step). (AC 23)
- [ ] `PRODUCT.md` and the strings match what was built. (AC 24)
- [ ] Every acceptance criterion of tickets 05–07 is still true on the published build.

## Notes

- Integrated-GPU runs: the integrated-GPU build is always the copy in `.omc\igpu-build\` of the main checkout,
  `C:\Users\el-diablo\Documents\Projects\GameLauncher\.omc\igpu-build\` (gitignored; the first path
  `git worktree list` prints). Publish, replace that folder's content with the whole publish folder, and run
  `.omc\igpu-build\GameLauncher.exe`. The author sets "Power saving" for that exe path once, in Windows Settings →
  System → Display → Graphics; the setting is per exe path, so no other build has it. A run counts only when
  `gpu-share-AMD-Radeon(TM)-Graphics` is at least 90 for the passes compared; otherwise ask the author to check the
  setting. Runs from the ordinary publish folder use the default GPU (RX 9070 XT). See ticket 02's Comments.
- Ground rules: every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark
  switches. `%LOCALAPPDATA%\GameLauncher` is never touched.
- The Store captures are Microsoft's UI: they stay out of git.

## Comments
