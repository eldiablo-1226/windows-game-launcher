# 05 — Cover tint and parallax

Status: done
Blocked by: 01
Spec: `.scratch/game-page/spec.md` — user stories 9, 12, 13
Design: `.scratch/game-page/design.md` — Cover tint, Motion and performance

## What to build

The header glows with the cover's own colour, and that glow sits behind the page as it scrolls.

- `CoverTint.Of(file)`: the dominant colour of a cover, or none; decoded at 32 × 48 pixels off the interface thread;
  4-bit-per-channel buckets without low-saturation, very dark and very light pixels; the fullest bucket averaged;
  cached by path and last write time for the life of the window.
- The header's background: a `RadialGradientBrush` from the colour at `CoverTintDark` or `CoverTintLight` opacity
  (new tokens in `App.xaml`) at the centre, behind the cover, to transparent at the edge. None in high contrast.
- The page shows untinted first; the tint fades in by `MotionPage` on the compositor, or at once with animation
  effects off.
- The background in a `ParallaxView` on the page's scroller, moving half as far as the page over the header's height.
- The tint and the background are not in the accessibility tree.
- The page's cover gets the far shadow of a raised tile, at rest strength (`TileShadowFarBlur`, `TileShadowFarOffset`,
  `TileShadowDark`/`TileShadowLight`), none in high contrast: the design's Layout asks for it and ticket 01 left it
  out as belonging to no ticket.

## Acceptance criteria

- [x] Test or check: a self-check of the colour rule on small generated pixel arrays (a red poster gives red, a grey one gives none, a dark poster with one saturated area gives that area's colour), runnable without the interface. *(`CoverTintTests` in GameLauncher.Tests, which links the rule's file from App; 199 tests.)*
- [x] By hand: in dark and light themes the glow is visible but never makes text harder to read; in high contrast there is none. *(Contrast measured in screenshots and computed for the worst colour the rule keeps: secondary text above 4.5 to 1 in both themes; see Comments.)*
- [x] By hand: opening a page never waits for the colour; the interface thread shows no frame over 33 ms while it is computed. *(41 pages opened one after another with frames logged: none over 33 ms; see Comments.)*
- [x] By hand: on a page that scrolls, the glow moves at half the page's speed. *(0.498 px per px scrolled, measured in screenshots.)*

## Notes

- Seeing motion on this machine (Animation effects off) takes more than ignoring the setting in `Motion.cs`: the
  platform's own animations read it too. The check-build recipe ticket 02 used is in `game-page-02-handover.md` in the
  shared side-session notes folder; never commit it.
- The colour rule is presentation and lives in App; a pure function on a pixel array keeps it checkable without a window.
- Ground rules as in ticket 01.

## Comments

### 2026-12-12 — implemented on branch `ai/lucid-poitras-15c339`

The page's header glows with the cover's own colour, the glow moves behind the page at half its speed, and the cover
has the far shadow of a raised tile. Checked on the published Release build. Core is unchanged; three new tests (199,
green).

**What exists now**

- **The colour**: `CoverTint.Of(file)` (`CoverTint.cs`) decodes the file at 32 × 48 pixels (`BitmapDecoder`, Fant) on
  a pool thread and caches the result by path and last write time for the life of the process; a file that cannot be
  read or decoded gives none. The rule itself is `CoverTint.Dominant` (`CoverTint.Colour.cs`), a pure function on
  BGRA pixels: pixels mostly transparent, with value under 0.2, lightness over 0.8 or saturation under 0.3 are left
  out; the rest are counted in 4-bit-per-channel buckets and the fullest bucket's pixels are averaged. A bucket of
  fewer than one pixel in fifty is no colour of the picture's (a grey poster with a speck of red has none). An icon
  used as the cover is tinted by its own pixels; the transparent ones around it are left out.
- **The glow**: a `Rectangle` behind the page's `ScrollViewer` (the page's root is now a grid holding both), filled
  with a `RadialGradientBrush` centred on the cover's middle (124, 166 epx from the page's corner), 640 epx across
  and 220 epx down from there, at `CoverTintDark` (0.25) or `CoverTintLight` (0.2) opacity at its centre. It falls
  off as (1 − d²)² over nine stops: a linear two-stop fall-off showed a ring at its edge. None when the cover has no
  colour, and none in high contrast; it follows a change of theme or of high contrast while the page shows
  (`ActualThemeChanged`).
- **Order**: the page shows untinted; when the colour arrives (and the page still shows that cover), the glow fades in
  by `MotionPage` on the compositor (`Motion.Appear`), or at once with Animation effects off.
- **Parallax**: the rectangle is the child of a `ParallaxView` whose source is the page's scroller: 158 epx of shift
  over the header's 316, not clamped, so it moves at half the page's speed all the way down. A `ParallaxView` lays
  out its child at the child's own size, so the rectangle has an explicit size (the glow's reach). The view is `Raw`
  in the accessibility tree; the tree is unchanged.
- **The cover's shadow**: `CoverShadow`, a border behind the cover card carrying a composition drop shadow
  (`Motion.Raise`): `TileShadowFarBlur` / `TileShadowFarOffset`, at `TileShadowDark` / `TileShadowLight` by the page's
  theme. It fades in with the page when it opens (`MotionPage`, at once with animation effects off), follows a
  change of theme, and goes in high contrast. The tiles' own shadows now share `Motion.Caster` and read high
  contrast from one `AccessibilitySettings`.
- **The self-check**: `CoverTintTests` in GameLauncher.Tests (a red poster gives red, a grey one gives none, a dark
  poster with one saturated area gives exactly that area's colour), on generated 32 × 48 pixel arrays. The test
  project links `CoverTint.Colour.cs` from App, which has no Windows type in it; no test framework in App, Core
  unchanged.

**How it was checked**

A copy of the 5,000-game test library, its Steam folder pointed at the copy's made-up Steam; in the copy, seven
manual games given generated covers: a red poster, a grey one, a dark one with a cyan disc, a pale yellow one
(255, 255, 150, near the brightest colour the rule keeps), a navy one, a transparent icon with a green disc
(`cover_is_icon`), and no cover. The published Release build, started by a PowerShell script with `--data-folder`,
window 2000 × 1250 px at 150 % unless said; the same script sent the input, read UI Automation and took screenshots
(kept outside the repository). Motion was looked at on a check build that forces animation effects on and logs
frames (the recipe from ticket 02; not committed).

| Done | Seen |
|---|---|
| Each of the seven pages, dark theme | red: a red glow; grey: none; dark poster: cyan, the disc's colour; pale yellow: yellowish; navy: faint navy; icon: green; no cover: none. The glow is centred on the cover and gone before the Details heading (under 3 % there). The cover's shadow under each |
| Contrast, measured in the screenshots, dark | worst on the pale yellow page: secondary text 5.21 to 5.29 to 1 at the places sampled under Play, where a not-installed game's note sits (9.48 untinted); primary 7.39 or more |
| The same pages, light theme (app mode switched and put back) | a pink glow for red, cyan, yellowish, navy; worst on the navy page: secondary 5.31 to 1 (6.11 untinted), primary 11.75 or more |
| The rule's worst case, computed | the most visible colour the rule keeps at the glow's full strength, under secondary text: 4.81 to 1 in the dark theme (on 255, 255, 153) and 5.14 in the light one (on 0, 0, 51); 0.3 in the dark theme would have left it at 4.20 |
| High contrast turned on while the red page showed; then pages opened in it; then turned off on a page | glow and shadow gone at once; pages opened in it have one flat background (sampled across the header and under the cover) and no shadow; turned off: both back at once |
| A page scrolled by UI Automation (window 2000 × 700) to 0, 25, 50, 75 and 100 % | the glow's peak moved 0.498 px per px scrolled, and on past the header's height |
| Opening a page, screenshots every 15 ms, check build (animation effects on) | the page untinted at 31 ms; the glow at a fifth of its strength by 46 ms, four fifths by 121 ms, full by about 180 ms; the cover lands at 240–270 ms |
| The same, animation effects off | the page untinted at 46–61 ms; the glow full one frame later (76 ms); the shadow with the page |
| 41 pages opened one after another by keyboard (Enter on a tile, Back), frames logged on the interface thread | each colour computed on a pool thread (median 3.4 ms, longest 14.5 ms); 4,977 frames, median 6.2 ms, longest 25.1 ms (the first page's opening), none over 33 ms; the 48 frames while a colour was being computed: longest 25.1 ms. The build before: longest 24.8 ms, also the first opening; the check build: 29.3 ms, the same |
| UI Automation tree of a page, raw and control views, this branch and the build before | identical (99 and 60 elements); no parallax view, no rectangle |

**Benchmark** (ticket 14's switches, in one sitting: the published Release builds of `55c7e72` and of this branch,
six rounds per switch, the two builds alternating and their order swapped each round; 24 runs, all `ok`, none
preparing its library). Median, with the worst in brackets:

| | first frame, ms | grid ready, ms | longest frame, ms | frames over 33 ms | longest frame while looking, ms |
|---|---|---|---|---|---|
| `--benchmark`, before | 373 (421) | — | 13.1 (14.7) | 0 (0) | 29.35 (46.6) |
| `--benchmark`, after | 369 (410) | — | 13.0 (15.9) | 0 (0) | 26.95 (43.2) |
| `--benchmark-steam`, before | 341 (344) | 476 (512) | 18.8 (18.8) | 0 (0) | — |
| `--benchmark-steam`, after | 343 (344) | 474 (486) | 18.75 (18.9) | 0 (0) | — |

Within v1's acceptance (first frame within 1 s, no frame over 33 ms) and no different from before: the benchmark never
opens a page. In the scroll that looks at the library while it moves (not an acceptance figure), two runs of each
build had one frame over 33 ms (40.0 and 43.2 after, 40.7 and 46.6 before), as ticket 04 saw; nothing of this change
runs there. Memory after the scroll: medians 330 MB after, 340 MB before. The interface thread while colours are
computed, which the benchmark does not reach, is the 41-page row of the table above.

**Left over**

- The glow does lower the contrast of text over it, if never far: secondary text in the dark theme goes from 9.48
  to 5.21 to 1 at worst on the test covers, and to 4.81 for the worst colour the rule keeps. "Never harder to read"
  was taken as staying above 4.5 to 1 (WCAG AA). If no lowering at all is wanted, the two tokens are the knob;
  keeping the glow out from under the text would leave little more than a halo around the cover.
- The glow has faint rings in its outer part when looked at closely: an 8-bit gradient this dim has few steps, and
  the brush has no dithering.
- The cover's shadow shows through a card that is not opaque: an icon's card and the no-cover card are a little
  darker in the middle than before. Fine to my eye; ticket 06 may judge.
- No not-installed Steam game was opened (its line's place was measured), 100 % scale and a narrow window were not
  looked at, Narrator was not listened to (ticket 06's pass).
- Turning high contrast on and back off left Windows reporting the scheme "High Contrast Black" where it reported
  none before (the profile already named that scheme; nothing was written to it). High contrast itself is off, as it
  was.
