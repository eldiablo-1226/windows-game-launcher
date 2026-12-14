# 07 — The game page: hero art, coloured Play, icon buttons

Status: done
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

- [x] A Steam game with cached hero art: the art spans the header, fades into the page and moves at half the scroll
  speed. (AC 14)
- [x] An uninstalled Steam game, and a game opened before the first refresh: the hero comes from the cache or the
  CDN, or else the fallback shows. The header is never empty. (AC 15)
- [x] While the hero downloads, the fallback shows at once and the hero fades in over it.
- [x] A manual game shows the blurred cover. Icon, missing and colourless covers show the colour's gradient, or
  nothing. (AC 15)
- [x] The cover, name and played line sit over the art; the cover flight to and from the grid still lands on the
  cover. (AC 16)
- [x] Play is two lines in the cover's colour, at least 4.5:1 in every state (measured on screenshots for three
  covers: dark, light, saturated). (AC 17)
- [ ] Favorite, Hide and Remove are round icon buttons with tooltips and Narrator names. (AC 18)
- [x] Not-installed and launch-failure messages show, and the Details section of a manual game still edits and
  saves. (AC 19)
- [x] High contrast and animations off follow the spec's rules on this page. (AC 20)
- [x] The name and the played line over the art keep at least 4.5:1. Measure it on screenshots of the three
  brightest heroes in the test library, in light and dark themes. (AC 20)
- [ ] Five runs, medians compared: the GPU pass rule holds on the default GPU (RX 9070 XT), and `first-frame-ms`
  ≤ 1000 with no UI-thread frame over 33 ms. Opening pages one after another shows no frame over 33 ms. The medians
  go in Comments.
- [x] `dotnet test` passes; every new string is in EN and RU.

## Notes

- GPU runs: on the default GPU, the AMD Radeon RX 9070 XT, alone. The author declined to set "Power saving"
  (2026-12-13), so there are no integrated-GPU runs and no `.omc\igpu-build\` copy; run the ordinary publish folder.
  The `gpu-share-*` keys stay in the output as information. A run counts only with the display on: first check that
  one `--benchmark` run's frame intervals are about 6.25 ms (160 Hz), not 31 ms. See ticket 02's Comments.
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
### 2026-12-13 — the game page and its checks, on branch `store-ux/07-game-page`

Built and checked. Two boxes stay open. AC 18: Narrator needs a person. The GPU and frames box: the GPU pass rule
holds as the author amended it, with the same figures as `main`, but late UI-thread frames remain. They come from
ticket 06's hover pass (22 frames over 33 ms, as on `main`) and from the first opening of a game page (36–40 ms,
against 34–37 ms on `main`). Left to the author.
Status `ready-for-human`.

**Commits**

- `f42f9ec` feat: the game page. Hero art over the blurred cover, Play in the cover's colour on two lines, and round
  icon buttons.
- The docs commit with these Comments and the `design.md` Changelog.

**Built as design step 5, with these differences** (also in the `design.md` Changelog)

- The hero's mask is two gradients in one:
  - down the page, as D5 has it: whole to 35 % of the art's height, then a smoothstep fade to nothing at its bottom;
  - across it: under the name, the played line and the actions, the hero is held at the `HeroUnderTextDark` and
    `HeroUnderTextLight` opacity (0.25 in both), then rises to full strength over 240 epx past where that text ends.

  A `CompositionMaskBrush` takes no mask brush as its source: it threw "Unsupported source brush type". So the two
  gradients are drawn on a visual of the art's size, and that visual is the mask through a `CompositionVisualSurface`.
  The fallback has the down mask alone, and stays at the token's opacity everywhere, for a manual game's Details lie
  over it.
- The text beside the cover is no wider than `GameTextWidth`, 480 epx, so a long name wraps instead of holding the
  hero faint across the page. The art is `HeroHeight`, 420 epx, high.
- `Motion.GiveWay` (new) fades the fallback out over the 250 ms in which `Motion.Appear` fades the hero in. Shown again
  for the next game, the fallback is there at once.
- Two shortcuts, each marked with a `ponytail:` comment:
  - the fallback's surface is let go 1 s after the hero shows, not at the end of the fade;
  - the hero is decoded once, at the page's width × scale when it shows, so a window widened afterwards stretches it.
- `LibraryViewModel.HeroOf` runs `Library.GetHeroAsync` through `Task.Run`. Before its first await, the look-up reads
  the database, `heroes\` and Steam's cache on the calling thread.
- When high contrast is turned on or off while a page shows, the page asks again for the art and Play's colours, on
  `ActualThemeChanged`. Not seen: the checks opened pages with high contrast already on.
- Play is 48 epx high and at least 200 epx wide. Its six brushes are in its `Default` and `Light` theme dictionaries.
  With no cover colour they take the accent style's colours from `UISettings`: `AccentLight2` in the dark theme and
  `AccentDark1` in the light one, at 100, 90 and 80 % for rest, pointer over and pressed, with the
  `TextOnAccentFillColor*` text. Its `HighContrast` dictionary is empty, so with high contrast the system's own
  brushes apply.
- No new strings. Play's words are `GamePlayText` ("Play", "Играть") and the time played. The round buttons' tooltips
  and names are the tile menu's strings, through `Say(...)`.
- For the author: the Store's gift and share buttons measure 48 × 48 pixels at 150 % in `02-pdp-game.uia.txt`, which
  is 32 epx. Ours are 48 epx, as the ticket asks.

**How it was checked**

- Builds:
  - the Release publish of `f42f9ec`, for the GPU runs;
  - uncommitted check builds, which are copies of the tree with hooks:
    - the window set to 2400 × 1500 pixels (1600 × 1000 epx at 150 %) from inside the app, or to 1600 × 1000 pixels
      for the side-by-side;
    - a game's page opened by name 2 s after start, as a tile's click does it, with the cover flight;
    - light or dark theme, set in the app's own process;
    - the hero's answer delayed by 2.5 s;
    - the first refresh skipped;
    - room below the header, and the page scrolled by 300 epx;
    - the texts over the art hidden after a capture, for the background under them;
    - Play put in its PointerOver and Pressed states through `VisualStateManager`;
    - Play invoked through UI Automation (the broken test game only), and the Name field renamed and saved;
    - Motion's `Settings.AnimationsEnabled` read as false;
    - high contrast in the app's own process, as in ticket 06: `Contrast.HighContrast` forced on, and the
      `SystemParametersInfoW`/`GetSysColor` imports of the XAML modules answering with a high-contrast black palette;
    - a log of the UI thread's frames while 20 pages open and close one after another. The same hook alone was built
      on `main` (`6e3ca37`).
- The test library is a temp data folder whose Steam path is the machine's Steam install:
  - Steam's `librarycache` was read and never written;
  - 280 uninstalled games were added from its art, named "Steam app <id>", with Counter-Strike 2, Half-Life 2,
    The Witcher 3, Portal and "No Art Anywhere (test)" by name;
  - manual games with generated covers (dark, light, saturated, grey and a poster), Character Map's icon, and a broken
    game. Their executables, except Character Map's, point to missing files. No game was launched;
  - heroes from the CDN went to the temp folder's `heroes\`.
- Screens are PrintWindow captures of the launcher's window alone. `%LOCALAPPDATA%\GameLauncher` was not touched, and
  no Windows setting was changed. "Animation effects" is on on this machine.
- Contrast was measured per pixel, on captures with the texts and without them: each glyph pixel's colour against the
  background under it, and the worst over the text's box.

Per box:

- AC 14 (ticked): Half-Life 2's cached hero spans the header from the rail to the window's edge. It is faint under the
  text, full past it, and faded out by the header's bottom. Scrolled by 300 epx (450 pixels), the cover moved 450
  pixels and the art 225, measured by matching the two captures.
- AC 15, uninstalled and before the first refresh (ticked):
  - Half-Life 2, not installed: its hero from Steam's cache.
  - Opened before the first refresh:
    - Half-Life 2's hero came from the cache, 1 ms after the page asked;
    - The Witcher 3's came from the CDN, 809 ms after. It was saved to `heroes\steam-292030.jpg` and taken from there
      the next time.
  - Portal has no hero in the cache or on the CDN; the answer came after 627 ms, and its blurred cover stayed.
  - Headers with no art, as D5 has it for a game with no cover colour: "No Art Anywhere (test)", with no cover and no
    hero, and The Witcher 3 until its hero came, as the test library has no cover for it.
- Fallback, then hero (ticked): with the hero's answer delayed by 2.5 s, the blurred cover showed 45 ms after the page
  opened. Then the hero faded in. The mean luminance of the hero's part of the header, in captures 40 ms apart: 0.047,
  0.177, 0.307, 0.413, 0.441, 0.494, 0.514, 0.518. With animations off it went from 0.047 to 0.518 between two
  captures.
- AC 15, manual games and other covers (ticked):
  - the poster game's cover shows blurred, at 0.25, in both themes;
  - the broken game's notepad icon gives its teal as a wash down the header;
  - Character Map's icon gives no colour, and neither do the grey cover or a missing cover: no art.
- AC 16 (ticked): the 200 × 300 cover is on the left, with the name and the played line beside it, over the art. The
  cover flight was caught every 50 ms: from the tile it lands on the page's cover, and back on the grid it lands on
  its tile.
- AC 17 (ticked): Play shows "Play" over the time played. Measured on captures; both themes give the same figures, as
  the fills are opaque. Rest, pointer over and pressed:
  - dark cover #142667, white text: 13.97, 16.91 and 19.25;
  - light cover #F5E497, black text: 16.43, 17.98 and 19.53;
  - saturated cover #D71921, white text: 5.18, 6.96 and 9.39.

  With no colour (the grey cover) Play has the accent style's colours. Dark theme: 8.86, 7.58 and 2.87. Light theme:
  4.53, 4.10 and 2.50. The pressed text is the system's `TextOnAccentFillColorSecondary`, as on any accent button with
  this machine's accent.
- AC 18 (not ticked): Favorite, Hide and Remove are 48 × 48 with a corner radius of 24. Through UI Automation their
  names, and their tooltips, are "Add to favorites", "Hide" and "Remove from library". Remove is folded away on a Steam
  game. Narrator itself needs a person.
- AC 19 (ticked):
  - an uninstalled game shows "Not installed" under the actions, and its Play is disabled;
  - Play on the broken game shows "Could not start Broken Game (test): its executable file was not found.";
  - a manual game's Name field, renamed and left, saved: the page's title changed, and so did the database row.
- AC 20, high contrast and animations off (ticked):
  - in simulated high contrast, Half-Life: Alyx, Half-Life 2 and the poster game showed no hero, no fallback and no
    sampled colour. Play and the round buttons have the system's colours, and the texts their backplates;
  - with animations off, the hero shows at once (above);
  - not seen: high contrast turned on or off while a page shows.
- AC 20, text over the brightest heroes (ticked): the three heroes brightest under the text in the test library
  (mean luminance there) are app 668580 (0.783), app 39160 (0.746) and Half-Life 2 (0.745). Worst contrast over the
  text's box:
  - dark theme: name 6.51, played line 4.67, "Not installed" 4.85;
  - light theme: name 9.58, played line 4.82, "Not installed" 4.88.

  Over the three darkest (no art under the text): 16.71, 10.38 and 10.36 dark; 9.57, 4.82 and 4.87 light.
- GPU and frames (not ticked):
  - Five alternating rounds of `.omc\baseline-build\`, `main` (`6e3ca37`, ticket 06) and `f42f9ec`, on the RX 9070 XT
    at 160 Hz: every frame median is 6.2–6.3 ms, and all 30 runs ended "ok". Medians of GPU ms per frame (spread),
    against the limits:

    | pass | baseline | limit | `main` | this branch |
    |---|---|---|---|---|
    | scroll | 0.128 (0.033) | 0.187 | 0.148 | 0.156 |
    | looking | 0.145 (0.034) | 0.208 | 0.166 | 0.166 |
    | hover | 0.144 (0.011) | 0.184 | 0.248 | 0.245 |
    | Steam, scroll | 0.104 (0.020) | 0.145 | 0.120 | 0.124 |

    The hover pass is 0.061 over its limit, within the author's allowance of 0.04–0.08 for the hover strip, and the
    same as on `main`. Every pass is far under 4.2 ms.
  - `first-frame-ms`: 572 with 5,000 games and 536 under `--benchmark-steam` (baseline 572 and 516; `main` 661 and 549).
  - UI-thread frames over 33 ms, median per run (range), this branch against `main`: scroll 0 (0–2) against 0 (0–1);
    looking 12 against 13, and the baseline has 14 there; hover 22 against 21, the baseline 0; Steam 1 (0–2)
    against 0 (0–2). The game page is not part of the benchmark: these are ticket 06's.
  - Pages one after another: 20 Steam games' pages opened, each for 700 ms, then Back, alternating with the same
    hook on `main`. Five rounds of each ran with nothing else running; a sixth, run while another process polled, is
    left out. The UI thread's frame median is 6.3 ms. Each round has one frame over 33 ms, as the first page opens and
    the page is made: 35.8–39.5 ms here, 33.5–37.0 on `main`. No other frame went over 33 here; one Back on `main`
    took 35.2.
  - A first series is not counted. Several of its runs were not at 160 Hz (frame medians up to 515 ms), and five grid
    runs, three of `main` and two of this branch, ended "benchmark failed" on a `COMException` (0x8000FFFF) in
    `Motion.Glow` (ticket 06): `tile.Content`, read after `await CoverTint.Of(cover)`, threw. A sixth, of this branch,
    ended with 0xC000027B and no log. None happened at 160 Hz. Left to the author, as a ticket 06 bug.
- Tests (ticked): `dotnet test GameLauncher.slnx -p:Platform=x64` passed 272 of 272. The build has no warnings. There
  are no new strings.
- AC 23: our page at 1600 × 1000 beside the Store's `02-pdp-game.png` is in the report, for the author.

### 2026-12-14 — closed at the author's request

The author asked to close every store-ux ticket. The boxes still unticked here were not checked, and this ticket is
closed without them: Narrator, the keyboard at 100 % scale with Windows' animation effects off, and the frame boxes
that the light verification rule (ticket 10's Comments) replaced.
