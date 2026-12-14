# 06 — The tile: name strip, hover strip, Play, shimmer and glow

Status: done
Blocked by: 02, 05
Spec: `.scratch/store-ux/spec.md` — acceptance criteria 7–13, 21, 23; amendment 3
Design: `.scratch/store-ux/design.md` — D3 and its rule; step 4 (template contract, strips, cover flight, hover strip,
Play, shimmer, glow, failed cover, GPU pass rule)

## What to build

Each tile in the grid becomes a Store card.

- **Spike D3 first:** acrylic strips, measured with ticket 02's measure on the default GPU (RX 9070 XT) against
  the baseline, by the GPU pass rule. If acrylic passes, it ships; otherwise the darkening gradient ships
  (amendment 3). Record the figures and the outcome in Comments and in `design.md`'s Changelog.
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

- [x] A cover that is still decoding shimmers; once it is decoded, the shimmer is gone. (AC 7)
- [x] A lifted tile glows in its cover's colour. A colourless cover, or no cover, keeps today's neutral shadow.
  (AC 8)
- [x] The name is on a strip at the bottom of the cover; nothing is under the tile. (AC 9)
- [ ] On hover the strip grows and shows time played, last played and Play. Narrator reads time played in the
  tile's name. The tile's Play has a UIA name ("Play" and the game's name) and a tooltip. (AC 10)
- [x] Play starts the game. A click elsewhere opens the page. Enter and double-click behave as before. A failed
  launch from Play shows the failure bar and returns focus to this tile. (AC 11)
- [x] An uninstalled game: no Play, "Not installed" visible, its name strip not dimmed. (AC 12)
- [x] The favorite mark, the focus ring, a failed cover and the cover flight both ways still work. The strips are
  hidden during the flight back and shown once it lands or is cancelled. A tile recycled meanwhile shows its
  strips. (AC 13)
- [x] Animations off: no shimmer motion, and no scale or lift; the glow, the edge and the hover strip appear at once.
- [x] High contrast: no glow, no shimmer, and solid strips.
- [ ] Five runs, medians compared: the GPU pass rule holds for the scroll and hover passes on the default GPU
  (RX 9070 XT). `first-frame-ms` ≤ 1000, and no UI-thread frame over 33 ms. The medians go in Comments. (AC 21)
- [x] `dotnet test` passes; every new string is in EN and RU.

## Notes

- GPU runs: on the default GPU, the AMD Radeon RX 9070 XT, alone. The author declined to set "Power saving"
  (2026-12-13), so there are no integrated-GPU runs and no `.omc\igpu-build\` copy; run the ordinary publish folder.
  The `gpu-share-*` keys stay in the output as information. A run counts only with the display on: first check that
  one `--benchmark` run's frame intervals are about 6.25 ms (160 Hz), not 31 ms. See ticket 02's Comments.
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
### 2026-12-13 — the tile, spike D3 and the checks, on branch `store-ux/06-tile`

Built and checked. Two boxes stay open. The GPU box: the GPU pass rule fails in the hover pass, 0.247 ms of GPU
time per frame against a limit of 0.204, and the author decides what to do about it. AC 10: Narrator needs a person.
Status `ready-for-human`.

**Commits**

- `6b44fd6` feat: the tile as a Store card. Name strip, hover strip with time played and Play, shimmer, glow, and the
  strips around the cover flight back.
- `0e2667f` fix: the grid's `ItemContainerStyle` stretches each tile over its container. Without it every tile but
  the first was clipped flat to its rest bounds when lifted (see "The clip" below).
- The docs commit with these Comments and the `design.md` Changelog.

**Spike D3: acrylic fails; the darkening gradient ships**

- What was measured: an in-app `AcrylicBrush` (tint `#202020` at 0.35, luminosity 0.6) on every name strip. Five
  alternating `--benchmark` runs against `.omc\baseline-build\` on the RX 9070 XT at 160 Hz, on the tree before the fix described
  below.
- Median GPU ms per frame (spread), against the limits:
  - scroll 0.493 (0.094), limit 0.277;
  - looking 0.495 (0.157), limit 0.302;
  - hover 0.482 (0.169), limit 0.234.
- That is about 2.5 times the baseline. Two of the five acrylic runs had UI-thread frames over 33 ms in the looking
  and hover passes: up to 35 in one pass, the longest 87 ms. No baseline run had any.
- The acrylic does blur. On a PrintWindow capture, its strip over a checkerboard is one even tint.
- Repeated on the fixed tree (`0e2667f`), five alternating rounds of the baseline, acrylic strips and the gradient:
  - scroll 0.697, against a limit of 0.242;
  - looking 0.698, against 0.255;
  - hover 0.680, against 0.201.

  That is about four times the baseline (0.179, 0.201 and 0.158). Without the clip, the acrylic costs more than on
  `6b44fd6`. In the same series the gradient tile measured 0.202, 0.222 and 0.247, the same hover failure as in the
  GPU check below.
- Recorded in the `design.md` Changelog.

**Built as design step 4, with these differences**

- Play's tooltip is the existing "Play" string (`PlayMenuItem/Text`, through `LibraryViewModel.PlayText`). Play's UIA
  name is the one new string, `TilePlay`: "Play {0}" and "Играть: {0}".
- The shimmer's one compositor animation moves the shared brush's `StartPoint` and `EndPoint`. This sweeps the band
  as an offset would.
- An icon cover is asked for its colour like any other cover, so its tile may glow. A tile with no cover, or with a
  colourless cover, keeps the black shadow.
- `x:Phase="2"` for the strip image does not apply: the gradient has no image.
- New, not in the design: the `ItemContainerStyle` of `0e2667f`, described in the next section.

**The clip, found in the checks and fixed in `0e2667f`**

- On `6b44fd6`, only the first tile visibly lifted. Every other tile kept its rest outline when hovered: no scale, no
  lift, no lit edge, and no shadow or glow past its rest bounds. Its hover strip still grew inside. On `main`, all nine
  tiles of the first row lift: the top edge goes from 287 to 281 px.
- The cause was layout rounding at 150 %:
  - the card is 225 epx high, which is 337.5 px;
  - measured, the first tile's root wanted 158 × 233.333 epx, but the others wanted 158 × 232.667 while they drew
    225.333 + 8;
  - the `GridViewItem`'s presenter centres its content at the desired size, because `VerticalContentAlignment` is
    Center. It gave these tiles a 232.667 slot and clipped them to it, which cut the raised card and its shadow at the
    rest bounds.
- These were tried and ruled out: the strips, Play, the hit-test flag, the glow, `Present`, `Placed`, XAML `Scale` and
  `Translation` instead of the animations, a 14 epx bottom margin, `MinHeight`, `UseLayoutRounding="False"` on the
  root, and a Grid root. An explicit `ItemsWrapGrid` item size clipped every tile.
- The fix: the container stretches its content, with `HorizontalContentAlignment` and `VerticalContentAlignment` set
  to `Stretch`. The tile now fills its slot instead of being centred in it at a size a pixel short. After the fix, all
  nine tiles lift to 281 with rounded corners, and the glow shows.
- The clip also cost GPU time. A five-round series before the fix measured:
  - scroll 0.271, against a limit of 0.237;
  - looking 0.301, against 0.267;
  - hover 0.338, against 0.207.

  For the figures after the fix, see the GPU check below.

**How it was checked**

- Builds:
  - the Release publish of `0e2667f`;
  - uncommitted check builds, which are copies of the tree with hooks:
    - the benchmark window stays open;
    - chosen tiles are hovered 3 s after they appear;
    - light theme, set in the app's own process;
    - a cover source set 4 s late, for the shimmer;
    - Motion's `Settings.AnimationsEnabled` read as false;
    - high contrast in the app's own process. `Contrast.HighContrast` is forced on, and the process's own
      `SystemParametersInfoW`/`GetSysColor` imports answer with a high-contrast black palette, so XAML draws its
      HighContrast theme;
    - acrylic strips;
    - variants with parts removed.
- Every run was a `--benchmark` or `--benchmark-steam` run, or a `--data-folder` run on a temp copy of a test library
  with a made-up Steam. `%LOCALAPPDATA%\GameLauncher` was not touched.
- Screens are PrintWindow captures of the launcher's window alone. Hover in the captures comes from the hook, not from
  the pointer.
- Windows' "Animation effects" setting is **on** on this machine, though the ticket's Notes say off. The apps' theme
  is dark. Neither was changed. Motion was therefore seen on ordinary builds.
- A temp cleanup emptied the scratchpad at about 20:30, during the checks. The screenshots taken before then are
  gone, and what they showed is written below from the session's notes. Every screenshot named in the report was taken
  after the fix.

Per box:

- AC 7, shimmer (ticked):
  - On a check build that sets the cover's source 4 s late, the cards shimmer: the band shows at 2.6 s. At 8 s the
    decoded covers show without it.
  - Seen before the cleanup: the shimmer stops on recycle, and there is no shimmer on an icon cover or with no cover.
- AC 8, glow (ticked):
  - All nine tiles of the first row were hovered at once. Against rest, the colour under each lifted tile moves toward
    its cover's hue:
    - green cover: G +45, R +27;
    - red cover: R +43, G +28;
    - teal cover: B +49, R +28.
  - Two covers with no dominant colour moved evenly: +10/+10/+13 and +12/+12/+12.
  - Under `--benchmark-steam`, where there are no covers, the lifted shadow is neutral: R, G and B are within 1 of each
    other.
  - `CoverTintTests` holds a grey gradient to no colour.
- AC 9 (ticked): at rest the name is on a strip at the bottom of the cover, and there is nothing under the tile. Seen
  in both the dark and the light capture.
- AC 10 (not ticked):
  - Hovered, the strip grows and shows Play and the time played and last played, or "Not played yet" for a game never
    played.
  - Through UI Automation, Play's name is "Play <game>", or "Играть: <game>" in Russian, and its tooltip is "Play".
  - The tile's name with time played is `TileName`, which is unchanged.
  - Narrator itself needs a person.
- AC 11 (ticked):
  - Play was used through UI Automation and with the pointer, in a temp data folder.
  - On `Character Map (test)`, Play started Character Map, which was closed afterwards, and the window minimized as
    before.
  - On the broken test game, the failure bar showed and focus went back to its tile.
  - A press on Play does not sink the tile.
  - A click elsewhere on the card opens the page. Enter and double-click work as before.
- AC 12 (ticked): an uninstalled game shows "Not installed" at the top left and has no Play. Its name strip is not
  dimmed.
- AC 13 (ticked):
  - Checked: the favorite mark, the focus ring, a failed cover (the name shows), and the cover flight both ways.
  - The strips are hidden during the flight back and come back once it lands.
  - A check build delayed the flight back by 4 s, so that it could not start. The strips stayed hidden at 0.4, 2.8 and
    3.9 s, and were shown at 4.28 s, once the start had failed.
  - A tile recycled during the flight shows its strips.
  - All of this was seen on `6b44fd6`; `0e2667f` changes only how the container places the tile.
- Animations off (ticked; seen on `6b44fd6`'s first tile, which the clip did not touch):
  - the shimmer is static;
  - a hovered tile neither scales nor lifts;
  - the hover strip, the lit edge and the glow appear at once.
- High contrast (ticked; simulated in the app's own process as above, with the system setting unchanged):
  - the strips are solid system colours with system text, and Play is drawn in the theme's colours;
  - there is no glow and no shimmer.
- GPU (not ticked): see below.
- Tests and strings (ticked): `dotnet test GameLauncher.slnx -p:Platform=x64` passes 272 of 272 after `0e2667f`. The
  one new string is in EN and RU.

**The GPU check**

- The builds: the Release publish of `0e2667f`, against `.omc\baseline-build\` (`4077f9c`, ticket 02's baseline
  build).
- The runs:
  - five of each switch per build, alternating;
  - the monitor was on, and every run's frame median was 6.2–6.3 ms (160 Hz);
  - 100.0 % of the GPU time was on the RX 9070 XT;
  - all runs ended `ok`.
- Two such series were run. The first started with a cold baseline run: first frame 742 ms, every GPU figure about
  40 % up, and `--benchmark-steam`'s first frame at 1,875 ms. That widened the baseline's spreads enough for every pass
  to pass: hover 0.248 against a limit of 0.308. The rule is judged on the second series, which has no such outlier.
- A third series, the spike's repeat above, gave the same verdict: scroll 0.202 against a limit of 0.242, and hover
  0.247 against 0.201.

Median (spread, max − min), ms of GPU time per frame, second series:

| Pass | baseline | limit: median + spread + 20 % | after | verdict |
|---|---|---|---|---|
| Scroll | 0.178 (0.011) | 0.225 | 0.205 (0.005) | pass |
| Hover | 0.163 (0.008) | 0.204 | 0.247 (0.004) | **fail** |
| Looking (not judged) | 0.202 (0.005) | 0.247 | 0.223 (0.009) | — |

- Under 4.2 ms: yes. The highest run was 0.207 in the scroll pass and 0.250 in the hover pass.
- UI-thread frames over 33 ms, per run:
  - scroll pass: none, in any run of either switch;
  - looking pass: 0, 0, 1, 1, 2, against the baseline's 0, 0, 0, 0, 1;
  - hover pass: 0, 0, 1, 1, 1, against none for the baseline.

  Longest frames, worst run: scroll 19.4 ms, looking 35.4, hover 36.2. The hover pass's 95th-percentile frame is
  13.0 ms against 6.6, so about one hover frame in twenty takes two refreshes. The rule's "no UI-thread frame over
  33 ms" therefore fails in the looking and hover passes. The plan's scroll-only wording ("no UI-thread scroll frame
  over 33 ms") holds.
- `first-frame-ms`: 398 (395–404) against 365 (364–376), under 1,000.
- `--benchmark-steam`:
  - first frame 343 (343–345) against 331 (330–332);
  - grid ready 498 against 479;
  - GPU 0.181 against 0.165;
  - longest frame 18.8 ms against 12.5, none over 33 ms.
- For information:
  - covers asked for in the scroll: 1,161 against 848. The tile is 56 epx shorter now that no text sits under it, so
    more tiles are on screen;
  - memory at the end: 415 MB against 303.
- For comparison, ticket 05 on `main` measured scroll 0.205 and hover 0.170. The scroll pass is back to ticket 05's
  cost. The hover pass costs about 0.08 ms more per frame.

What the hover pass pays for. These are check builds of the fixed tree, three alternating rounds each, with the
median GPU ms per frame for scroll and hover and the hover pass's 95th-percentile frame:

| Variant | scroll | hover | hover p95, ms |
|---|---|---|---|
| The tile as committed | 0.203 | 0.247 | 12.9 |
| Hover strip collapsed | 0.197 | 0.204 | 7.1 |
| Old tile height (56 epx more under the cover) | 0.200 | 0.235 | 12.9 |

A second variant series, three rounds, in which the tile as committed measured 0.202, 0.245 and 12.9:

| Variant | scroll | hover | hover p95, ms |
|---|---|---|---|
| No Play button | 0.192 | 0.229 | 7.1 |
| No hover text | 0.198 | 0.243 | 12.8 |
| No opacity animation on the hover strip (its clip alone hides it) | 0.203 | 0.214 | 13.0 |

Most of the hover pass's extra cost comes from the hover strip: without it, the hover pass is at the limit, 0.204.
Within the strip:
- the opacity animation costs about 0.03 ms;
- Play costs about 0.016 ms. Play also causes the frames that take two refreshes: without it, the hover pass's
  95th-percentile frame is 7.1 ms;
- the hover text costs next to nothing.

The denser grid adds a little: 0.235 at the old height. Nothing short of removing the hover strip brings the hover pass
under its limit. The author decides:
- accept the cost: it stays far under the 4.2 ms clause;
- or change the hover strip.

### 2026-12-13 — Play's late frames, and the GPU check under the author's amended rule

The author chose to make Play cheaper and to accept the hover strip's GPU cost. `design.md` step 4's GPU pass rule now
lets the tile's hover pass exceed the relative limit by the cost of the hover strip, about 0.04–0.08 ms per frame,
as long as it stays under 4.2 ms with no late frames from Play.

Results:
- **Cause:** the late frames came from Play's tooltip. `x:Bind` set `ToolTipService.ToolTip` again each time a tile was
  reused, and while tiles were hovered that cost a late frame for each new row of tiles.
- **Fix (`ca7e4c3`):** the tooltip now comes from `x:Uid`, once per tile.
- **GPU:** the hover pass is within the author's allowance.
- **Late frames:** most of them are gone, but not all. The GPU box stays unticked, for the author to judge (see the end of
  this comment). Narrator remains as well, so Status stays `ready-for-human`.

**What made the late frames**

- Variants of Play in check builds, three alternating `--benchmark` rounds each. Median of the hover pass's 95th
  percentile frame (range), and its GPU ms per frame:

| Play | hover p95, ms | hover GPU |
|---|---|---|
| As in `0e2667f` | 12.9 (12.9–12.9) | 0.248 |
| No border (`BorderThickness="0"`; the accent style's border is a gradient) | 12.9 (12.9–13.0) | 0.239 |
| Square corners | 12.9 (12.8–13.0) | 0.237 |
| Hover strip never hit-testable | 12.9 (12.9–12.9) | 0.234 |
| No tooltip | 7.2 (7.2–7.5) | 0.237 |
| A plain `Border` with the glyph instead of the button, no tooltip | 7.3 (7.1–12.7) | 0.230 |

- Frame logs of one hover pass each: 8 s, a frame every 6.25 ms. "Slow" means an interval over 10 ms, that is two
  refreshes. "At a GC" means a garbage collection fell in that frame or the next.

| Build | slow frames | at a GC | the rest |
|---|---|---|---|
| As in `0e2667f` | 135, 137 | 25, 25 | 110, 112 |
| No tooltip | 55, 56 | 24, 25 | 31, 31 |
| The tooltip as a fixed string, set once per tile | 59, 33 | 22, 22 | 37, 11 |
| `ca7e4c3` (`x:Uid`) | 52, 51, 42 | 27, 22, 23 | 25, 29, 19 |
| `ca7e4c3`, Play's UIA name a fixed string | 46, 56 | 25, 27 | 21, 29 |
| `ca7e4c3`, Play's visibility not bound | 54, 38 | 24, 25 | 30, 13 |
| No Play at all | 34, 32, 40 | 26, 23, 24 | 8, 9, 16 |

- On `0e2667f`, the late frames not at a GC fell every 8–9 hovers, about 58 ms apart. That is one per row of tiles the
  hover pass scrolls in: a row is 233 epx, and the pass scrolls at 4,000 epx/s.
- The tooltip never opened. A check build logged its `Opened` event: none in a whole run, and the pointer was not over
  the window.
- So the cost lies in replacing the tooltip:
  - `x:Bind` re-sets every binding of a reused tile, so each new row gave each Play a new tooltip;
  - with the tooltip given once per tile, those frames go;
  - the scroll pass reuses the same rows with no late frames (p95 6.7–7.0 ms). Why the cost shows only while tiles
    are hovered was not established.

**The change (`ca7e4c3`)**

- Play's tooltip comes from `x:Uid="TilePlayButton"`, given once when the tile's template is made. The new string,
  `TilePlayButton.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip`, is "Play" and "Играть".
  `LibraryViewModel.PlayText` is gone.
- Nothing else changed: the same `Button` and `AccentButtonStyle`, 32 epx and round, with the play glyph. Its UIA name
  still comes from `x:Bind` (`PlayName`). It is not a tab stop, it is hit-testable only on a lifted tile, it is
  collapsed when the game is not installed, and it calls `TilePlay_Click`. The press check (`OnPlay`, any
  `ButtonBase`) is unchanged.
- `dotnet test GameLauncher.slnx -p:Platform=x64`: 272 of 272 passed.

**The GPU check**

- The builds: `ca7e4c3`, published with `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`, against
  `.omc\baseline-build\` (`4077f9c`).
- The runs: five of each switch per build, alternating. A baseline run before the series showed a frame median of
  6.2 ms, so the display was on at 160 Hz. Every run's frame median was 6.2–6.3 ms, 100.0 % of the GPU time was on the
  RX 9070 XT, and all runs ended `ok`.

Median (spread), ms of GPU time per frame:

| Pass | baseline | limit | after | verdict |
|---|---|---|---|---|
| Scroll | 0.187 (0.007) | 0.231 | 0.196 (0.008) | pass |
| Hover | 0.157 (0.011) | 0.199 | 0.238 (0.006) | 0.039 over the limit: within the amended rule's 0.04–0.08 |
| Looking (not judged) | 0.212 (0.009) | 0.263 | 0.220 (0.015) | — |

- Under 4.2 ms: yes. The highest runs were 0.198 in the scroll pass and 0.240 in the hover pass.
- The hover pass's 95th-percentile frame, per run:
  - after: 7.3, 7.6, 7.6, 9.3 and 12.5 ms, median 7.6;
  - baseline: 6.5–6.7, median 6.6;
  - before the change: 12.8–13.0 in every run.
- UI-thread frames over 33 ms:
  - none in the scroll pass, nor with `--benchmark-steam`;
  - none in the hover pass, where `0e2667f` had up to 7 in a run;
  - in the looking pass, one in one run, as the baseline had.
- Longest frames, median of runs: scroll 19.2 ms, looking 28.9, hover 31.0. Worst run: 20.2, 36.6 and 32.7.
- `first-frame-ms`: 397 (395–421), against the baseline's 365 (361–371).
- `--benchmark-steam`:
  - first frame 343 against 329;
  - grid ready 489 against 477;
  - GPU 0.179 against 0.179;
  - longest frame 18.7 ms against 12.6.
- For information: memory at the end 423 MB against 302; covers asked for 1,161 against 848.

**Play rechecked** (`ca7e4c3`'s tree, through UI Automation, no pointer or keyboard input)

- The temp data folder: a copy of the benchmark's made-up library, 5,000 games whose executables do not exist. Its
  Steam was set to the copy's made-up Steam before the first start. Game 1 became "Aa Character Map (test)"
  (`charmap.exe`), and game 2 "Ab Broken Game (test)", with a missing executable. The earlier test library was lost in
  the cleanup.
- English:
  - Play is a button named "Play Ab Broken Game (test)", not keyboard-focusable;
  - invoked, it shows the bar "Could not start Ab Broken Game (test): its executable file was not found." The tile
    has keyboard focus, and the window stays as it was;
  - Play on Character Map started one Character Map, closed again at once, and the launcher minimized.
- Russian:
  - the name is "Играть: Ab Broken Game (test)";
  - the bar reads "Не удалось запустить «Ab Broken Game (test)»: исполняемый файл не найден.", and focus is on the tile;
  - Character Map started and the launcher minimized.
- The tooltip: a check build logged `ToolTipService.GetToolTip` of Play on every tile shown. It was "Play" on all 198
  tiles in English and "Играть" in Russian. It was not opened with the pointer.
- Not touched by this change, and not rechecked: the tab stop, hit-testing, the uninstalled case, the press that does
  not sink the tile, and high contrast.
- Screenshot: `t06-play-light.png`, one tile hovered in the light theme, with the same look as before.

**Why the GPU box stays unticked**

The amended rule's GPU allowance, the 4.2 ms clause and the 33 ms clause hold for the scroll and hover passes. The
late frames from the tooltip are gone too: per 8 s hover pass, the slow frames not at a GC fell from about 110 to
19–29. But Play still adds some:
- without Play at all there are 8–16 such frames;
- a plain `Border` in Play's place, a fixed UIA name, or an unbound visibility do no better than the button;
- the hover pass's p95 median is 7.6 ms (two runs of five at 9.3 and 12.5), where the target is about 6.6–7.1.

Whether that remainder meets "no late frames from Play" is the author's call.

### 2026-12-14 — the glow no longer throws once its tile is gone
`Motion.Glow` read `tile.Content` after awaiting the cover's colour; a tile torn down meanwhile (the window closing, seen in ticket 07's loaded runs as "benchmark failed" on a `COMException` 0x8000FFFF) threw from an `async void`. The read and the colouring now sit in a `try` that drops `COMException` and `ObjectDisposedException`. The game page's hero decode likewise returns when the page has no `XamlRoot` any more.
Checked: `dotnet test` 272 of 272; three `--benchmark` runs at 160 Hz, all "ok", no frame over 33 ms in the looking pass.

### 2026-12-14 — closed at the author's request

The author asked to close every store-ux ticket. The boxes still unticked here were not checked, and this ticket is
closed without them: Narrator, the keyboard at 100 % scale with Windows' animation effects off, and the frame boxes
that the light verification rule (ticket 10's Comments) replaced.
