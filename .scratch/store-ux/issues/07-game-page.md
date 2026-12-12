# 07 — The game page: hero art, coloured Play, icon buttons

Status: ready-for-agent
Blocked by: 03, 04, 06
Spec: `.scratch/store-ux/spec.md` — acceptance criteria 14–20, 23
Design: `.scratch/store-ux/design.md` — D1, D5 (with its two layers); step 5

## What to build

The game page in the manner of the Store's product page.

- **Wiring:**
  - `GamePage.Hero` (`Func<Game, Task<string?>>`) is set by `MainWindow` the way `SaveDetails` is, calling
    `LibraryViewModel.HeroOf(game)`, which calls `Library.GetHeroAsync` (ticket 03);
  - the result is applied only if the page still shows that game.
- **Header layers**, replacing the radial glow inside the `ParallaxView`:
  - two hosts, each with a `SpriteVisual` masked by a `CompositionMaskBrush` with a linear-gradient mask, so the art
    fades into the page and Mica shows through;
  - the fallback paints first: `CoverTint.Small`, then `CoverTint.Blur`, then an in-memory PNG (ticket 04). No
    picture for an icon cover, no cover, or a colourless cover;
  - the hero, once it arrives, fades in over the fallback through `Motion.Appear`;
  - both hosts take the page's `ActualWidth`; decoded at the displayed width; the old surfaces are disposed;
  - a token bounds the art's opacity under text, so secondary text keeps at least 4.5:1.
- **Header content:** the 200 × 300 cover on the left, unchanged for the flight; the name and the played line
  beside it, over the art.
- **Play:**
  - two lines, "Play" and time played;
  - its fill, foreground and shades come from `ForButton` on the cover's colour, set on brushes in the button's
    `Resources`;
  - the accent style when there is no colour, and in high contrast;
  - disabled with its reason when the game is not installed.
- **Favorite, Hide and Remove** become 48 × 48 round icon buttons, with tooltips and UIA names from the existing
  `Say(...)` strings.
- **High contrast:** no hero, no fallback picture, no sampled colour.

## Acceptance criteria

- [ ] A Steam game with cached hero art: the art spans the header, fades into the page and moves at half the scroll
  speed. (AC 14)
- [ ] An uninstalled Steam game, and a game opened before the first refresh: the hero comes from the cache or the
  CDN, or else the fallback shows. The header is never empty. (AC 15)
- [ ] While the hero downloads, the fallback shows at once and the hero fades in over it.
- [ ] A manual game shows the blurred cover. Icon, missing and colourless covers show the colour's gradient, or
  nothing. (AC 15)
- [ ] The cover, name and played line sit over the art; the cover flight to and from the grid still lands on the
  cover. (AC 16)
- [ ] Play is two lines in the cover's colour, at least 4.5:1 in every state (measured on screenshots for three
  covers: dark, light, saturated). (AC 17)
- [ ] Favorite, Hide and Remove are round icon buttons with tooltips and Narrator names. (AC 18)
- [ ] Not-installed and launch-failure messages show, and the Details section of a manual game still edits and
  saves. (AC 19)
- [ ] High contrast and animations off follow the spec's rules on this page. (AC 20)
- [ ] The name and the played line over the art keep at least 4.5:1. Measure it on screenshots of the three
  brightest heroes in the test library, in light and dark themes. (AC 20)
- [ ] Five runs, medians compared: the GPU pass rule holds on the integrated GPU, and `first-frame-ms` ≤ 1000 with
  no UI-thread frame over 33 ms. Opening pages one after another shows no frame over 33 ms. The medians go in
  Comments.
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
  switches. `%LOCALAPPDATA%\GameLauncher` is never touched. Network checks of the CDN path use a temporary data
  folder.
- A `ParallaxView` lays its child out at the child's own size (`GamePage.xaml.cs:46`), so the hosts need an
  explicit width.
- Animation effects are off on this machine, and Windows' setting is not to be changed. To see motion, make a
  check build, and never commit it. It ignores `Settings.AnimationsEnabled` in `Motion.cs`. It also patches, in its
  own process only, the `SystemParametersInfoW` import of `Windows.UI.dll` and `Microsoft.ui.xaml.dll` to answer
  "on" for client-area animation. `.scratch/game-page/issues/02-cover-flight.md`, under "How it was checked",
  describes it.

## Comments
