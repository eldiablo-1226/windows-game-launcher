# 08 — The check pass and side-by-side screenshots

Status: ready-for-agent
Blocked by: 05, 06, 07
Spec: `.scratch/store-ux/spec.md` — all acceptance criteria, especially 21, 23, 24
Design: `.scratch/store-ux/design.md` — Acceptance Criteria, Verification Steps

## What to build

The whole change checked as one, and shown to the author beside the Store.

- **The benchmark:** five runs each of `--benchmark` and `--benchmark-steam`, on the default GPU (RX 9070 XT),
  against ticket 02's baseline. The medians and the pass rule's verdict go into Comments.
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
  the default GPU (RX 9070 XT). (AC 21)
- [ ] `dotnet test` passes. (AC 22)
- [ ] The author has approved the side-by-side screenshots (a human step). (AC 23)
- [ ] `PRODUCT.md` and the strings match what was built. (AC 24)
- [ ] Every acceptance criterion of tickets 05–07 is still true on the published build.

## Notes

- GPU runs: on the default GPU, the AMD Radeon RX 9070 XT, alone. The author declined to set "Power saving"
  (2026-12-13), so there are no integrated-GPU runs and no `.omc\igpu-build\` copy; run the ordinary publish folder.
  The `gpu-share-*` keys stay in the output as information. A run counts only with the display on: first check that
  one `--benchmark` run's frame intervals are about 6.25 ms (160 Hz), not 31 ms. See ticket 02's Comments.
- Ground rules: every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark
  switches. `%LOCALAPPDATA%\GameLauncher` is never touched.
- The Store captures are Microsoft's UI: they stay out of git.

## Comments
