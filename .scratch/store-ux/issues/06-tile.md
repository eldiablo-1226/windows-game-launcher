# 06 — The tile: name strip, hover strip, Play, shimmer and glow

Status: ready-for-agent
Blocked by: 02, 05
Spec: `.scratch/store-ux/spec.md` — acceptance criteria 7–13, 21, 23; amendment 3
Design: `.scratch/store-ux/design.md` — D3 and its rule; step 4 (template contract, strips, cover flight, hover strip,
Play, shimmer, glow, failed cover, GPU pass rule)

## What to build

Each tile in the grid becomes a Store card.

- **Spike D3 first:** acrylic strips, measured with ticket 02's measure on the integrated GPU against the baseline,
  by the GPU pass rule. If acrylic passes, it ships; otherwise the darkening gradient ships (amendment 3). Record
  the figures and the outcome in Comments and in `design.md`'s Changelog.
- **The template:**
  - the cover panel's children follow the order in design step 4;
  - `CoverCard` keeps the name TextBlock first, and the shimmer host comes second;
  - `Lift` reaches `HoverStrip` as `Children[^3]`, with a `Debug.Assert` wherever a pattern fails.
- **Strips:**
  - `NameStrip`: the name on the cover. `HoverStrip`: time played, last played and a round Play.
  - Both sit outside `CoverCard`, so the dimming of uninstalled games leaves them alone.
  - Both are solid system colours in high contrast.
  - The text under the tile goes.
- **Hover:**
  - the strip grows by `Translation` inside its clip;
  - with animations off, `Lift` neither scales nor lifts, for Up and for Down (the guard sits in its state switch),
    while the glow, the edge and the strip still appear at once.
- **Play:**
  - not a tab stop; not hit-testable at rest; absent when the game is not installed;
  - a click selects the game and calls the window's `Launch`;
  - a press on Play does not sink the tile.
- **Shimmer:**
  - one shared compositor animation, one sprite per container;
  - it shows on a non-icon cover until `ImageOpened` or `ImageFailed`, and stops on recycle;
  - none in high contrast; static with animations off.
- **Glow:**
  - reset to black per game on recycle;
  - recoloured from `CoverTint.Of` on the first lift, only if the tile still shows that game;
  - none in high contrast.
- **Cover flight back to the grid:**
  - `CoverTo(grid, item)` hides the target tile's strips before the flight starts;
  - it restores them on `Completed`, when the start fails, and right after `Cancel()`;
  - `ContainerContentChanging` resets them for each new game.

## Acceptance criteria

- [ ] A cover that is still decoding shimmers; once it is decoded, the shimmer is gone. (AC 7)
- [ ] A lifted tile glows in its cover's colour. A colourless cover, or no cover, keeps today's neutral shadow.
  (AC 8)
- [ ] The name is on a strip at the bottom of the cover; nothing is under the tile. (AC 9)
- [ ] On hover the strip grows and shows time played, last played and Play. Narrator reads time played in the
  tile's name. The tile's Play has a UIA name ("Play" and the game's name) and a tooltip. (AC 10)
- [ ] Play starts the game. A click elsewhere opens the page. Enter and double-click behave as before. A failed
  launch from Play shows the failure bar and returns focus to this tile. (AC 11)
- [ ] An uninstalled game: no Play, "Not installed" visible, its name strip not dimmed. (AC 12)
- [ ] The favorite mark, the focus ring, a failed cover and the cover flight both ways still work. The strips are
  hidden during the flight back and shown once it lands or is cancelled. A tile recycled meanwhile shows its
  strips. (AC 13)
- [ ] Animations off: no shimmer motion, and no scale or lift; the glow, the edge and the hover strip appear at once.
- [ ] High contrast: no glow, no shimmer, and solid strips.
- [ ] Five runs, medians compared: the GPU pass rule holds for the scroll and hover passes on the integrated GPU.
  `first-frame-ms` ≤ 1000, and no UI-thread frame over 33 ms. The medians go in Comments. (AC 21)
- [ ] `dotnet test` passes; every new string is in EN and RU.

## Notes

- Integrated-GPU runs: the integrated-GPU build is always the copy in `.omc\igpu-build\` of the main checkout,
  `C:\Users\el-diablo\Documents\Projects\GameLauncher\.omc\igpu-build\` (gitignored; the first path
  `git worktree list` prints). Publish, replace that folder's content with the whole publish folder, and run
  `.omc\igpu-build\GameLauncher.exe`. The author sets "Power saving" for that exe path once, in Windows Settings →
  System → Display → Graphics; the setting is per exe path, so no other build has it. A run counts only when
  `gpu-share-AMD-Radeon(TM)-Graphics` is at least 90 for the passes compared; otherwise ask the author to check the
  setting. Runs from the ordinary publish folder use the default GPU (RX 9070 XT). See ticket 02's Comments.
- Line numbers in `design.md` date from commit `6f0169d`. Earlier tickets move them, so find the code by name.
- Ground rules: every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark
  switches. `%LOCALAPPDATA%\GameLauncher` is never touched. Core does not change in this ticket.
- Animation effects are off on this machine, and Windows' setting is not to be changed. To see motion, make a
  check build, and never commit it. It ignores `Settings.AnimationsEnabled` in `Motion.cs`. It also patches, in its
  own process only, the `SystemParametersInfoW` import of `Windows.UI.dll` and `Microsoft.ui.xaml.dll` to answer
  "on" for client-area animation. `.scratch/game-page/issues/02-cover-flight.md`, under "How it was checked",
  describes it.
- `Motion.cs`'s patterns return silently when the template's shape changes. Check lift, ring and the failed-cover
  name on screen, not only in the build.

## Comments
