# The Microsoft Store's UI experience — design

Status: done

How the requirements in `spec.md` are met. A consensus plan (Planner, Architect and Critic, five iterations),
approved by the author on 2026-12-13 together with the spec's three amendments. The tickets are in `issues/`; each
names the steps below that it builds. The Store captures are in the main checkout's `.omc/research/microsoft-store/`
(see `spec.md`).
## Requirements Summary

Three active parts (two deferred: home showcase, library rows):

1. **Shell** — 48 px title bar, wide centred search, Back on the game page; an always-compact rail (~72 epx) with
   labels under icons: Library, Favorites, Recent, Steam, Manual on top, Hidden and Settings in the footer, no
   "Sources" header; narrow window → hamburger + search icon; Ctrl+F.
2. **Tile** — shimmer while the cover decodes; glow of the cover's colour under a lifted tile; name on a blurred strip
   over the cover, nothing under the tile; on hover the strip grows with time played / last played and a round Play;
   Play starts, a click elsewhere opens the page; not installed → no Play.
3. **Game page** — Steam hero art across the header, faded into the page, half-speed parallax; Steam cache → CDN →
   enlarged blurred cover; cover, name and played line over the art; large two-line Play in the cover's colour;
   round icon buttons for Favorite/Hide/Remove.

Cross-cutting: contrast ≥ 4.5:1 on every state of the coloured Play; high contrast drops sampled colour, glow, blur
and hero art; animations off drops shimmer motion **and the tile lift**; benchmark budgets on the UI thread and the
app's GPU time; EN/RU strings; PRODUCT.md updated first.

## Spec amendments (approved by the author on 2026-12-13)
1. **AC 1 — app icon.** No logo or identity asset exists and PRODUCT.md forbids inventing one (`PRODUCT.md:77`,
   `:87`). The title bar shows the app's name without an icon until an identity exists.
2. **AC 5 — Back.** In a wide window Back appears only on the game page, as the spec says. In Minimal mode
   (narrow window), Back stays visible and is disabled off the game page, so the hamburger next to it never moves
   under the pointer. That is why `MainWindow.xaml:30-32` exists today.
3. **Blur, the spec's "real blur".** D3's measured rule picks acrylic, or else the spec's gradient. Low-resolution
   copy A ships only if the author accepts it as the blur.

## RALPLAN-DR Summary

### Principles
1. **Native first** — WinUI / Composition primitives before any new dependency (PRODUCT.md principles 1 and 5).
2. **Fast at five thousand** — per-tile cost judged at 5,000 games and ~60 realized tiles, on the UI thread **and**
   the compositor; lazy per view, never eager per game.
3. **The library is never at risk** — art fails soft; no schema change for pictures (forward-only migrations,
   `Library.cs:212`; `LibraryTooNewException`, `Library.cs:1301`); nothing written after the library closes
   (`Library.cs:928`).
4. **Every shape-dependent caller moves with the shape** — enumerated in step 3 (navigation) and step 4 (tile),
   including callers that keep compiling when the shape changes.
5. **Accessible by default** — high contrast, animations off, keyboard order and screen reader names are specified
   for every new visual.

### Decision Drivers
1. Scroll and hover smoothness at 5,000 games: UI-thread frame intervals (`Benchmark.cs:19-30`, `:235-241`) and
   the app's own GPU 3D time per frame (new PDH measure, step M), measured on the default GPU, the AMD Radeon
   RX 9070 XT (the author's decision of 2026-12-13: no integrated-GPU runs).
2. Dependency and code weight (no Win2D / Toolkit today — `GameLauncher.App.csproj`).
3. Fidelity to the Store captures, judged side by side by the author.

### Decisions and Viable Options

**D1 — Hero art acquisition**
- **A. Lazy on page open; the Steam cache probed on demand (chosen).**
  `Library.GetHeroAsync(Game)` reads the game's `source`/`source_key` and the Steam folder (`SteamFolder`: the
  setting, else the detected folder, `Library.cs:488-491`), in one query under `_gate`. For Steam it then looks, in
  order:
  - `{steam}/appcache/librarycache/{key}/library_hero.jpg`;
  - else the newest `{steam}/appcache/librarycache/{key}/*/library_hero.jpg`. Steam's newer layout keeps it in a
    hash-named folder: on this machine, 134 of 384 cached heroes, against 250 in the flat place;
  - else the CDN address `…/apps/{key}/library_hero.jpg`, the way `WithCover` builds covers (`Steam.cs:171-181`).

  The two cache lookups need the Steam folder; without it only the CDN is asked. This works before the first
  refresh, and for **uninstalled** Steam games whose art Steam still keeps, which `Findings.Installed` never carries
  (`Library.cs:153-158`). No migration, no refresh change.
- **A′. Refresh-built map** (`AppCache`, `Steam.cs:205-245`, also parses `library_hero`; the refresh keeps a map in
  memory). It knows exact paths for **installed** games only (`Steam.cs:90`), and adds a `FoundGame` field and
  parsing for what one directory listing finds. **Rejected** in favour of A.
- Known limit: a game whose hero exists only in Steam's hashed CDN layout and in no local cache gets the fallback.
- **B. Eager, like covers** (`Library.GetCovers`, `Library.cs:887`). This means thousands of 0.5–1 MB downloads.
  **Rejected** (drivers 1–2).
- **C. Lazy with new `hero_source`/`hero` columns.** A forward-only migration for a picture (principle 3). The
  found-games upsert (`Library.cs:980-985`) would mark every Steam game changed. **Rejected.**
- **D. Lazy, re-asked on `Library.Changed`.** `Changed` fires only when something changed (`Library.cs:879`). It
  arrives off the UI thread (`LibraryViewModel.cs:34-37`). `Opened` is reassigned with an equal record
  (`LibraryViewModel.cs:443`). So the re-ask would not fire in the usual case. **Rejected**; A needs no re-ask.

**D2 — Search in the title bar**
- **A. Windows App SDK `TitleBar` control (favoured, spike-gated).**
  - It exists in 2.7.2 with a 48 px state (`generic.xaml:23365-23368`).
  - Its content column centres only its desired width (`:23433`, `:38807`).
  - Its Back and pane-toggle tooltips are hard-coded in English (`:23426-23427`).
  - Back (column 1) appearing shifts the toggle (column 2).
- **B. Custom `TitleBarArea`** (`MainWindow.xaml:23`, `MainWindow.xaml.cs:34-35`):
  - own Back and toggle buttons;
  - the search box, Back and toggle as passthrough regions (`InputNonClientPointerSource`), recomputed on
    `SizeChanged`, on `XamlRoot.Changed` (scale) and when the narrow-window search expands.
- **Spike pass criteria for A — all must hold:**
  - search stretches to `MaxWidth=532` (the Store's 798 physical px at 150 %), centred on the window;
  - caption buttons are 48 px (`PreferredHeightOption=Tall`);
  - Back and toggle tooltips can be set to localized strings;
  - Back can be hidden in wide mode and shown disabled in Minimal mode (amendment 2).

  Otherwise B, and the B spike checks its region bookkeeping on resize, a scale change and search expansion.

**D3 — The tile's blurred name strip (one template part `NameStrip`, fill swappable)**
- **A. Low-resolution copy.** The cover is decoded about 16 px wide, stretched with linear interpolation and clipped
  to the strip. It is cheap, but it is an approximation and may show bands. In the grown hover state it must still
  line up with the part of the cover it mirrors: grow by an inner `Translation` and clip, with the copy itself
  fixed.
- **B. In-app `AcrylicBrush` per strip.** The system material; it respects "Transparency effects" being off. The
  benchmark's UI-thread intervals cannot see its GPU cost; step M's GPU measure can.
- **C. Win2D Gaussian backdrop.** A new dependency. **Rejected** (principle 1, driver 2).
- **Rule (chosen; no human gate in the step order):**
  - The D3 spike measures B with step M's GPU measure and the step-4 pass rule. The default GPU, the AMD Radeon
    RX 9070 XT, decides; there are no integrated-GPU runs (the author's decision of 2026-12-13).
  - B passes → B ships; it is the spec's real blur.
  - B fails → the spec's darkening gradient ships.
  - A ships only if the author accepts it at plan approval (amendment 3).

**D4 — The labelled rail**
- **A. `NavigationView` with content-only items and an own Settings item (chosen).**
  - Each item: `Icon` unset (the `IconCollapsed` state shrinks the icon column, `generic.xaml:34497-34500`);
    `Content` is an icon-over-label panel; `AutomationProperties.Name` set by hand.
  - `OpenPaneLength` and `CompactPaneLength` are both 72 epx; `ExpandedModeThresholdWidth=100000`, so the pane never
    opens wide.
  - Settings is an ordinary footer item, `SettingsNavItem`, with `IsSettingsVisible=False`. It is not the built-in
    item re-dressed: the control re-sets the built-in item's icon, content, name and tag whenever the template is
    applied, `PaneDisplayMode` changes or the footer items change, and adds a tooltip of its own on every pane open
    and close. Its callers move to it (step 3).
  - The Store itself is a `NavigationView` (UIA: `NavigationViewItem`, 108×93 physical px at 150 %, so 72×62 epx).
- **B. Fork the item template (~600 lines).** A VisualState sets the presenter style with a `StaticResource`
  (`generic.xaml:18000`), so a style alone cannot replace it. The fork would drift with SDK updates. **Rejected.**
- **C. Own rail** (`ListView` + `SplitView`). It re-implements what A keeps. **Rejected** unless A's spike fails.
- **Spike pass criteria for A:**
  - the label sits under the icon at 72 epx;
  - the selected item shows the accent pill and the selected fill (AC 4);
  - the Settings item matches the others and keeps its look and name through a window resize and a
    `PaneDisplayMode` round trip (Minimal and back);
  - no wide pane at 2560 px;
  - a window under 641 px shows Minimal mode with a hamburger;
  - arrow keys move along the rail;
  - UIA names are present.

**D5 — Fading the hero into the page**
- **A. Composition mask (chosen).**
  - A `SpriteVisual` with a `CompositionMaskBrush`: source a `LoadedImageSurface` (by file URI, else
    `StartLoadFromStream`), mask a `CompositionLinearGradientBrush`.
  - It is the child visual of the `ParallaxView`'s child, so it moves with it (`GamePage.xaml:13-17`).
  - It is real transparency over Mica.
- **B. Gradient overlay to an opaque colour.** It paints over Mica. **Rejected.**
- **Fallback picture:**
  - `CoverTint.Small(file)` decodes the cover to 32×48 BGRA, as `Of` does today (`CoverTint.cs:38-43`), on demand
    and uncached: one small decode per page open, where caching it beside every glow colour would grow with every
    hover.
  - A pure `CoverTint.Blur(bgra, 32, 48)` (box blur, 3 passes; in `CoverTint.Colour.cs`, which has no Windows
    types) runs on it.
  - The result is encoded to an in-memory PNG and loaded with `StartLoadFromStream`.
  - Icon cover, no cover, or a colourless cover (`Dominant` returns null) → no picture. The header then has only
    the colour's gradient, or nothing when there is no colour.
- **Two layers.** The ParallaxView's child holds two host elements, the fallback's and the hero's. Each has its own
  masked `SpriteVisual`, so the hero can fade in over the fallback.

## Implementation Steps

Order:
1. Step 0 (PRODUCT.md).
2. Step M (the GPU measure), whose baseline must be taken before anything visible changes.
3. Steps 1 and 2, which are independent of each other and need no spike.
4. The spikes S.
5. Steps 3, 4, 5.

Step 5 needs steps 1 and 2. Each numbered step is one reviewable change.

**0. PRODUCT.md first.** Update the lines that the new design changes.
- `:47` (network): "a missing Steam cover or Steam hero art".
- `:54` (left navigation pane → labelled rail).
- `:58` (game page "glow" → hero art or blurred cover).
- `:79`, the binding visual constraint: sampled cover colour is allowed on the game page's Play, the header gradient
  and the tile glow, under the contrast and high-contrast rules.
- `.scratch/launcher-v1/spec.md`, where it describes the pane and the tile.
- `.scratch/game-page/spec.md`, which `PRODUCT.md:58` points to and which specifies the glow and the accent-coloured
  Play.

**M. GPU measure and hover pass.** Files: `Benchmark.cs`, `Motion.cs` (`Hover`). Its own commit, on today's UI.
- Why not DWM's counters: `DwmGetCompositionTimingInfo` was probed on this machine (Windows 11 26200, 160 Hz). Its
  `cFramesMissed` and `cFramesDropped` stay 0, and they describe the system compositor, not the app's own
  in-process compositor, where acrylic and shimmer cost lands.
- `Benchmark.cs` reads the PDH counter `\GPU Engine(pid_<own pid>_*engtype_3D)\Running Time` (cumulative, in
  100 ns units; the wildcard matches the lowercase `engtype_3d` instances). It uses a few `pdh.dll` P/Invokes:
  `PdhOpenQuery`, `PdhAddEnglishCounter`, `PdhCollectQueryData` and `PdhGetRawCounterArray`.
  - It reads the counter before and after each pass and keeps the deltas per adapter. The instance name carries the
    adapter's LUID.
  - It reports GPU time per frame: the delta divided by the pass's frame count (`Benchmark.cs:224-268`), plus each
    adapter's share. The shares are information: no rule reads them.
- A new **hover pass** in `--benchmark` (which has covers, unlike `--benchmark-steam`) moves a programmatic hover
  across realized tiles while scrolling, one tile per frame. It uses `Motion.Hover(tile, bool)`, the same path as
  `PointerEntered`.
- Five runs per measurement; the median is compared.
- **Baseline:** taken on the default GPU, the AMD Radeon RX 9070 XT, before step 3, and its medians recorded in this
  plan's changelog. The D3 spike and step 4 reuse the same measure.
- Every run is on the default GPU: no graphics preference is set for the app, and no copy of the build is kept for
  another adapter (the author's decision of 2026-12-13).
- A run counts only with the display on: the scroll's frame intervals are about 6.25 ms (160 Hz). With the display
  off or asleep they are about 31 ms, and such runs do not count.

**S. Spikes** (≤ 1 h each, throwaway; results and the D3 outcome go in this plan's changelog):
- D2 — pass criteria above.
- D3 — step M's measure with acrylic strips, decided on the default GPU (RX 9070 XT) by the step-4 pass rule.
- D4 — pass criteria above.

**1. Core: hero art.** Files: `Library.cs` (the CDN address reuses `SteamCdn.Host`, `Steam.cs:287`); tests in
`CoverTests.cs`.
- **`Library.GetHeroAsync(Game) → Task<string?>`:**
  - Manual games → null.
  - Otherwise, in order: `<data>/heroes/steam-{source_key}.jpg` (beside `covers`, `Library.cs:322`); the two Steam
    cache lookups of D1-A, read in place; the CDN through `_fetchCover`, with its 20 s timeout (`Steam.cs:295`).
  - The saved file is named by `source_key`, not by the game's id: no row points to it, and an id can be reused or
    the library rebuilt (`--benchmark-steam` deletes `library.db` every run, `Benchmark.cs:69-72`). A key always
    names the same game, and Steam keys are digits only (`Steam.cs:73-76`). Steam rows are never deleted
    (`RemoveManualGame` takes manual games only, `Library.cs:722-735`), so `heroes/` has no orphans. It is never
    cleaned or refreshed.
  - Concurrency: a `Dictionary<string, Task<string?>>` keyed by `source_key`, read and written under `_gate`, holds
    each fetch until it completes. A second caller gets the same task; no fetch starts twice.
  - Only real fetch failures (CDN error or timeout, a picture rejected by `Pictures.Check`) are remembered for the
    run. "No source yet" is never cached.
  - Writing: the decode check and the write to `heroes/steam-{key}.jpg.tmp` run off the UI thread, outside `_gate`.
    Then under `_gate`: if the library is disposed, delete the temp file and return null; otherwise
    `File.Move(…, overwrite: true)` puts it in place. A half-written file is never served, and nothing is written after close (`Library.cs:928`).
  - Errors are logged once and never thrown. The log line is written under `_gate` and only while the library is
    open, as `Library.cs:944` does.
- **Tests:**
  - lookup order: the flat cache file; else the newest hashed-folder file; else the CDN; the second call is served
    from `heroes/`; a game opened before any refresh is found the same way;
  - games: an uninstalled Steam game → CDN default; no Steam folder → CDN only; a manual game → null;
  - a rebuilt library whose ids differ still serves each game its own saved hero;
  - failures: CDN failure → null and one log line, not retried in the run; concurrent calls share one fetch;
  - closing: a library disposed mid-fetch leaves no file in `heroes/`.

**2. Colour: button colours and the fallback blur.** Files: `CoverTint.Colour.cs`, `CoverTint.cs`,
`CoverTintTests.cs`.
- **`ForButton((byte R, byte G, byte B) fill, (byte R, byte G, byte B) page) → ButtonColours`.** The type is all tuples,
  because the test project has no `Windows.UI.Color` (`CoverTint.Colour.cs:3-4`, `GameLauncher.Tests.csproj:26`).
  - Fill (since the critique of 2026-12-19, which measured 1.1:1 against the page): at least 3:1 against the page at
    its nearest, which is the theme's grey under white art in the dark theme and under black art in the light one. A
    colour that has less is moved in lightness until it has that: lighter in the dark theme, darker in the light one.
    The accent, where a cover gives no colour, goes by the same rule.
  - Text: the one of black or white with the higher contrast against the fill. Every sRGB fill then reaches at
    least 4.58:1.
  - Pointer-over and pressed: the fill moved 8 % and 16 % lightness away from the text colour. With white text the
    fill darkens; with black text it lightens. Moving away from the text only raises contrast.
  - The second line uses the same foreground at full opacity, so its contrast equals the first line's.
  - Tests over a grid of fills (dark, light, mid-grey, saturated, the 0.18-luminance crossover): every state's
    contrast is ≥ 4.5:1, and the shades move away from the text.
- **`Blur(bgra, w, h)`**, with a test that a single bright pixel spreads and keeps the total brightness within 1 %.
- **`CoverTint.Small(file)`** decodes the 32×48 pixels on demand, sharing the decode code `Of` uses
  (`CoverTint.cs:38-43`); nothing new is cached.

**3. Shell.** Files: `MainWindow.xaml`, `MainWindow.xaml.cs`, `App.xaml`, `Strings/*/Resources.resw`.

Title bar (per D2's spike):
- 48 px high, with the name; search with `MaxWidth=532`, centred on the window; localized Back and toggle tooltips.
- Back: hidden in a wide window outside the game page; visible but disabled in Minimal mode (amendment 2).
- Back is enabled where `Navigation.IsBackEnabled = shown` is today (`MainWindow.xaml.cs:359`). Its click goes
  where `Navigation_BackRequested` goes today (`:414`), and that handler and `IsBackButtonVisible`
  (`MainWindow.xaml:33`) go.
- Alt+Left and the mouse's back button keep calling `GoBack` (`:151-161`, `:362`).

Rail (per D4-A):
- `MenuItems`: Library, Favorites, Recent, Steam, Manual.
- `FooterMenuItems`: Hidden, then `SettingsNavItem` (`Tag="Settings"`); `IsSettingsVisible=False`.
- The header and the separator go (`MainWindow.xaml:44`, `:55`). Short labels in EN and RU.

Callers that change with the rail (principle 4):
- `:36` and `:49` cast `item.Content` to a string. View titles come from resources by tag instead.
- `:43`, `:44`, `:45`, `:53` and `:54` read `e.IsSettingsSelected`, which stays false once `IsSettingsVisible=False`.
  They would still compile, and Settings would never show. The handler instead computes
  `var settings = e.SelectedItemContainer == SettingsNavItem;` first and uses it at all five, before any `Tag` is
  parsed as a `View`.
- `:67` and `:310` compare with or select `Navigation.SettingsItem`. They use `SettingsNavItem`.
- `:69-70` searches `MenuItems` only. It must search `MenuItems` and `FooterMenuItems`; otherwise searching from
  Settings while Hidden was the last view throws in `First()`.
- `:127-135`: the 72 px and 40 px clearances for the folded pane's buttons go.
- Strings: the `*NavItem.Content` x:Uid keys (`Strings/*/Resources.resw:8-14`) would overwrite the icon-over-label
  panels. The keys move to each label `TextBlock` (`.Text`), plus `AutomationProperties.Name`; view titles get keys
  of their own.

Search:
- It leaves `NavigationView.AutoSuggestBox` (`MainWindow.xaml:65-68`).
- The Ctrl+F accelerator target (`MainWindow.xaml:14-16`) moves to the new box. `SearchShortcut_Invoked`
  (`:286-292`) stops opening the pane, and in a narrow window expands the collapsed search first.
- In a narrow window the box collapses to an icon button (`AdaptiveTrigger`).

Tab order and layer:
- Tab goes title bar (Back, search) → rail → content, which is the tree order.
- The raised, rounded content layer is `NavigationView`'s default (`generic.xaml:2513-2517`): verify it, do not add
  it.

**4. Tile.** Files: the item template (`MainWindow.xaml:215-292`), `Motion.cs`, `MainWindow.xaml.cs`,
`LibraryViewModel.cs`, `App.xaml` tokens.

Template contract with `Motion.cs:87` and `:231`:
- The root stays a Panel wrapper. Its first child stays the cover panel.
- The cover panel's children, in order:
  - the shadow place;
  - `CoverCard`;
  - the not-installed label, moved to the top-left;
  - the favorite plate, top-right;
  - `NameStrip`;
  - `HoverStrip` (time played / last played + Play);
  - the ring;
  - the edge.
- `Lift` reaches `HoverStrip` as `Children[^3]`, documented beside the pattern. `Debug.Assert` where a pattern
  fails.
- `CoverCard`'s children: the name `TextBlock` stays first, so `Cover_ImageFailed` (`MainWindow.xaml.cs:540`)
  still finds it. The shimmer host is a new `Border` at `Children[1]`: under the cover image and the stroke, with the
  card's rounded clip.

Strips:
- `NameStrip` and `HoverStrip` sit outside `CoverCard`, so the 0.4 dimming of uninstalled cards (`:238`) does not dim
  the name. Each has its own rounded bottom clip.
- In high contrast each strip is a solid `SystemColorWindowColor` with `SystemColorWindowTextColor` text.
- The text `StackPanel` under the cover (`:283-290`) goes, and the tile shrinks by its height.
- The hover text is a new `LibraryViewModel.HoverText(time, lastPlayed)`: `TimePlayedText` plus the last-played
  words the page uses (`GamePage.xaml.cs:98`).

Cover flight (AC 13):
- The flight into the page is straight and takes `MotionOpen` (380 ms), with a soft start; the library fades out
  under the page (`Motion.Swap`, the platform's hide animation, `MotionHover`), and the page fades in to be whole as
  the cover lands. The author's choice out of five ways shown, 2026-12-18. The tile fades with the library, strips
  and all, while its cover flies; the flight back needs the strips hidden.
- `Motion.CoverTo(grid, item)` (`Motion.cs:203`) sets the target tile's two strips to opacity 0 before
  `TryStartConnectedAnimationAsync`. It restores them on the flight's `Completed`, and explicitly when the start
  returns false and right after `flight.Cancel()` (`Motion.cs:212`), without counting on `Completed` after a cancel.
- `Games_ContainerContentChanging` (`:323`) sets the strips back to opacity 1 for each new game, so a container
  recycled mid-flight never shows a tile without its name.

Hover strip:
- One element holds both strips since 2026-12-18, with one name. With `Lift(Up)` the name goes up by `Translation`, and
  the row with the time played and Play shows by `Opacity` below it, where the name was; `Rest` undoes both. The rows
  are laid out as at rest; the row is put in its place by a `RenderTransform`, which a click on Play goes by. Before, a
  second strip with a copy of the name came up by `Translation` inside its clip and drew that copy across the name
  strip's on the way; the author chose this out of five ways shown to them.
- Since the critique of 2026-12-19 a line stands under the name at rest while the grid is in the order of something the
  names do not say: the time played, or the day the game was last played, as in the recent view. Under the pointer the
  row takes the place of both, and the line fades out. The shade at rest is drawn by units and not by its own height,
  so it is as dark at the name's top with the line as without it.
- Since then, too, the tiles fill the row (`FitTiles`): as many as fit at no less than 136 wide, so three in the
  smallest window, the cover half as high again as it is wide, in whole pixels. The size in the markup, 150 by 225, is
  there only until the width of a row is known. A name that does not fit on its tile is told whole: in a tooltip under
  the pointer, and for the keyboard on the tile itself, in as many lines as it takes, up to four (`Motion.Ring`). A
  tooltip that opens for the keyboard goes again at once while the pointer rests anywhere over the window.
- The ring shows once a key has been pressed, and goes with the next press of the mouse. The first tile has the keyboard
  from the start, and a ring on it then read as a selection. Alt and the Windows key do not count: with Alt+Tab a player
  who goes by the mouse leaves the window, and would come back to a ring.
- And the card of a game without a cover is solid (`TilePlainBrush`), with a sign in its middle: its name was on it and
  on the strip both, and on the page its shadow showed through. In the light theme the card darkens downward, into the
  strip's shade, which read as a slab on an even light card.
- **With animations off, `Lift` neither scales nor lifts the tile**, for Up and for Down: the guard sits in
  `Lift`'s state switch (`Motion.cs:234-239`), which yields scale 1 and lift 0. The glow and the bright edge still
  appear, at once (`Timed`, `:305`), and so does the hover strip, so the time and Play stay reachable.

Play:
- A round button: `IsTabStop=False` (Enter launches the focused tile already); `IsHitTestVisible=False` and opacity 0
  at rest; shown while hovered; absent when the game is not installed.
- Click: set `ViewModel.Selected`, then the window's `Launch` (`MainWindow.xaml.cs:518`). The failure bar and the
  focus on return (`:82`) then point at this tile.
- Motion's press handlers see handled events (`Motion.cs:61-66`): a press whose original source is in Play does not
  sink the tile.

Shimmer:
- One shared compositor animation drives a `CompositionLinearGradientBrush` offset sweep. Each container gets one
  `SpriteVisual` using that brush, as the child visual of the shimmer host, and keeps it across recycling. No
  UI-thread storyboard.
- It shows from `Games_ContainerContentChanging` (`:323`) for a tile with a non-icon cover. It hides on the cover
  image's `ImageOpened` or `ImageFailed`, and when the container is recycled.
- No shimmer for no cover, an icon cover, or in high contrast. It is static with animations off. The strip image
  uses `x:Phase="2"`.

Glow:
- The far `DropShadow.Color` (`Motion.cs:272-279`) goes back to black for each new game on recycle.
- On first lift, `CoverTint.Of(cover)` (cached) recolours it, but only if the tile still shows that game.
- High contrast: no shadow (the branch at `Motion.cs:255`).
- Its shape (2026-12-19, the author's word: no outline to see, not square, the weight below the middle as
  before): the caster is smaller than the tile by `TileGlowInset` on every side and its shadow is blurred by
  `TileGlowBlur`, far wider than the far shadow's 24, so what shows past the tile is the blur's soft tail: a round
  pool under the tile's lower edge that is gone at its corners. The far shadow's own numbers stay with the game
  page's cover.

Failed cover:
- `Cover_ImageFailed` (`:536-545`) still finds the card whose first child is the name `TextBlock`. `CoverCard` keeps
  that first child; the shimmer host comes second.

Screen reader:
- `TileName` (`LibraryViewModel.cs:210`) already reads time played and is unchanged.

GPU pass rule (step M's measure; also decides the D3 spike):
- It is judged on the default GPU, the AMD Radeon RX 9070 XT, alone, for the scroll pass and the hover pass (the
  author's decision of 2026-12-13: no integrated-GPU runs):
  - the after-change median of GPU time per frame is at most the baseline median, plus the baseline's spread
    (max − min), plus 20 % of the baseline median;
  - absolute clause: it stays under 4.2 ms, a quarter of a 60 Hz frame. If the baseline is already above 3 ms, the
    clause becomes "after minus baseline ≤ 1 ms";
  - no UI-thread frame exceeds 33 ms;
  - the tile's hover pass (the author's decision of 2026-12-13, after ticket 06): it may exceed the relative limit by
    the cost of the hover strip, about 0.04–0.08 ms per frame, as long as it stays under 4.2 ms with no late frames
    from Play.

**5. Game page.** Files: `GamePage.xaml`, `GamePage.xaml.cs`, `MainWindow.xaml.cs`, `LibraryViewModel.cs`, `Motion.cs`,
`App.xaml`, `Strings`.

Wiring:
- `GamePage` gets `Func<Game, Task<string?>> Hero`, set by `MainWindow` as `SaveDetails` is (`GamePage.xaml.cs:65`),
  calling `LibraryViewModel.HeroOf(game)` → `Library.GetHeroAsync`.
- The page awaits it on the UI thread and applies the result only if it still shows that game.

Hero layer (per D5):
- It replaces the radial `Glow` (`GamePage.xaml:17`, `Paint` at `GamePage.xaml.cs:135-159`).
- The fallback (D5) is painted in its host as soon as the page shows a game, so the header is never empty while a
  CDN fetch takes up to 20 s. The hero, once it arrives, fades in over it in its own host through `Motion.Appear`
  (`Motion.cs:113`), and the fallback surface is then released.
- Both hosts take the page's `ActualWidth`, set on `SizeChanged`, because the ParallaxView gives its child only the
  size it asks for (`GamePage.xaml.cs:46`).
- It is decoded at the page width × scale. The previous surface is disposed. A failed `LoadCompleted` keeps the
  fallback.
- A token bounds the art's opacity under the title and played line, so secondary text keeps ≥ 4.5:1, as the tint
  does today (`App.xaml:44-47`).
- The fallback and its edge cases are as in D5. Manual games always use the fallback.

Header:
- The 200×300 cover stays on the left, so the connected flight is unchanged. The name and the played line sit beside
  it, over the art.

Play:
- A play glyph and two lines: "Play" and `TimePlayedText`. The played line beside the name does not repeat the time.
- Its fill, foreground and shade brushes live in the button's `Resources`. Only their colours change per game, from
  `ForButton`.
- No colour → the accent's, by the same rule; high contrast → the system's.
- "Install in Steam", with one line, when the game is not installed; the played line says so and has the time played.

Icon buttons:
- Favorite, Hide and Remove become 48×48 round icon buttons.
- `ToolTipService.ToolTip` and `AutomationProperties.Name` come from the existing `Say(...)` strings
  (`GamePage.xaml.cs:105-109`).

High contrast:
- No hero, no fallback picture, no sampled colour; the header is the system background.

## Tickets

One ticket per step, worked one at a time in this order (a ticket can start when every ticket it is blocked by is done):

| Ticket | Step | Blocked by |
|---|---|---|
| 01 The product's documents first | 0 | none |
| 02 The GPU measure and the hover pass | M, with the baseline | none |
| 03 Hero art in Core | 1 | none |
| 04 Button colours and the fallback blur | 2 | none |
| 05 The shell | spikes D2 and D4, then 3 | 01, 02 |
| 06 The tile | spike D3, then 4 | 02, 05 |
| 07 The game page | 5 | 03, 04, 06 |
| 08 The check pass | Verification Steps | 05, 06, 07 |

## Acceptance Criteria
The spec's 24 items (as amended above), plus:
- `--benchmark` and `--benchmark-steam` show `first-frame-ms` ≤ 1000, no UI-thread scroll frame over 33 ms, and the
  GPU rule from step 4 on the default GPU (RX 9070 XT). Run five times before and after steps 3–5, on that GPU with
  the display on; record the medians in the change description.
- The new Core and colour tests pass, and `dotnet test` is green.
- UIA:
  - every rail item, the tile Play and the page's icon buttons expose names;
  - Tab goes title bar → rail → content;
  - Ctrl+F focuses the search in wide and narrow windows.
- Settings and Back:
  - searching while Settings is shown, with Hidden as the last view, selects Hidden without an exception;
  - the empty library's "Open settings" link opens Settings;
  - the title-bar Back is enabled on the game page, and returns to the grid with focus on the tile.
- Uninstalled games:
  - the tile's name strip is undimmed, there is no Play, and "Not installed" is visible;
  - its game page shows the CDN hero, or the fallback.
- During the flight back to the grid, the tile's strips are hidden; once it lands, or is cancelled, they show again.
  A tile recycled meanwhile shows its strips.
- With "Animation effects" off: no shimmer motion, no tile scale or lift; the glow, the edge and the hover strip
  appear at once.
- On a game page whose hero is still downloading, the fallback shows at once and the hero crossfades in over it.
- Rail selection shows the accent pill (AC 4); verified on screenshots.
- A game page opened before the first refresh finishes shows the hero (Steam cache or CDN) or the fallback, never an
  empty header.
- AC 19, after the header is laid out again: a failed launch from the page still shows its failure bar, and the
  Details section (folder, arguments) still edits and saves.
- `--benchmark` reports the app's GPU time per frame for every pass, and each adapter's share as information.

## Risks and Mitigations
| Risk | Mitigation |
|------|-----------|
| Template change silently breaks `Lift`/`Ring`/`Cover_ImageFailed` (they return on mismatch) | Enumerated contract (step 4); `Debug.Assert`; on-screen check of lift, ring, failed cover |
| `TitleBar` cannot centre or localize | Spike pass criteria; D2-B with its own spike |
| Strip, glow, shimmer or hover cost GPU time | PDH per-process GPU time plus a hover pass in the benchmark, five runs, the default GPU (RX 9070 XT) decides; D3 rule; one shared shimmer animation; colour cached per cover |
| The GPU measure is noisy | Median of five runs against the baseline's own spread, plus an absolute budget |
| 4K hero bitmaps | Decoded at the displayed width; one surface alive, disposed on change |
| Hero downloads pile up or are half-written | One task per game; failures remembered per run; temp file + move under `_gate` |
| Uninstalled or not-yet-refreshed games without a hero | Steam cache probed by key (flat, then hashed folder), then the CDN; tested |
| A cost that a weaker GPU would feel stays small on the RX 9070 XT | The relative clause (20 % of the baseline median, plus its spread) catches growth on any GPU; no integrated-GPU runs, by the author's decision of 2026-12-13; per-adapter shares stay in the output as information |
| Runs taken with the display off (a 32 Hz frame clock) | Check first that the scroll's frame intervals are about 6.25 ms (160 Hz); runs at about 31 ms do not count |
| Baseline already near the absolute budget | Baseline recorded first (step M); above 3 ms the absolute clause becomes "after − baseline ≤ 1 ms" |
| Unreadable sampled colour | `ForButton` text rule plus shades moving away from the text; tests over a fill grid; bounded art opacity under text |
| Settings or Back wiring lost | Own `SettingsNavItem`, its callers listed (`:43-45`, `:53-54`, `:67`, `:310`); Back enabling and handler moved explicitly; acceptance checks |
| A saved hero shown for the wrong game | Saved by `source_key`, never by id; tested with a rebuilt library |
| Recycled tile shows the previous game's glow | Reset per game; async colour applied only to a tile still showing that game |

## Verification Steps
1. `dotnet build`, `dotnet test`.
2. Run `--benchmark` and `--benchmark-steam` five times each, before and after, on the author's machine, on the
   default GPU (AMD Radeon RX 9070 XT). No graphics preference is set: the author declined "Power saving" on
   2026-12-13, so there are no integrated-GPU runs. First check that the display is on: one `--benchmark` run's frame
   intervals are about 6.25 ms (160 Hz), not 31 ms.

   Compare the `Benchmark.Results` lines.
3. Run with `--data-folder <temp>` only. Take screenshots at 1600×1000:
   - library;
   - a hovered tile;
   - an uninstalled tile;
   - a game page with hero;
   - a game page with the fallback;
   - a narrow window (≤ 640 px; the Store has no capture of it, so this one is judged on its own).

   Take each in light, dark and high contrast, and place them beside the Store captures.
4. With "Animation effects" off, check every item of the animations-off criterion.
5. Do a keyboard and Narrator pass per the acceptance list.

## Optional improvements (not required)
- Prefetch heroes for the first few games of Recent after a refresh.

## ADR: The Microsoft Store's UI experience in GameLauncher

**Decision.** Rebuild the shell, the tile and the game page in the Store's manner. Use only the platform's own
pieces and add no package:
- the shell: the `TitleBar` control, or a custom title bar if its spike fails, with a centred search; a
  `NavigationView` held as a 72 epx labelled rail, with content-only items and an own Settings item;
- the tile: the name on a strip over the cover; a hover strip with time played and a round Play; a shimmer driven by
  the compositor; a glow in the cover's colour;
- the game page: Steam hero art, loaded lazily (Steam cache by key, then CDN) and faded into the page with a
  composition mask; a blurred 32×48 cover as the fallback; a two-line Play in a contrast-safe cover colour.

The strip's blur is chosen by a measured rule: acrylic if it passes the GPU budget on the default GPU, the AMD Radeon
RX 9070 XT, else the spec's gradient. There are no integrated-GPU runs (the author's decision of 2026-12-13).

**Drivers.**
1. Smoothness at 5,000 games, on the UI thread and the GPU (the default GPU, the RX 9070 XT).
2. Dependency and code weight.
3. Fidelity to the Store captures.

**Alternatives considered.**
- Heroes:
  - eager downloads like covers (B), rejected for bandwidth;
  - new database columns (C), rejected: a forward-only migration for a picture;
  - a re-ask on `Library.Changed` (D), rejected: it does not fire in the usual case;
  - a refresh-built map (A′), rejected: installed games only, and more code than probing a folder.
- Title bar: the `TitleBar` control (A) against a custom title area with passthrough regions (B), decided by a
  spike.
- Strip blur:
  - a low-resolution copy (A), kept only as the author's option;
  - acrylic (B);
  - Win2D (C), rejected as a new dependency.
- Rail:
  - a forked item template (B), rejected: 600 lines that drift with the SDK;
  - an own `ListView` rail (C), the fallback if the spike fails;
  - the re-dressed built-in Settings item, rejected: the control resets it.
- Hero fade: an overlay to an opaque colour (D5-B), rejected because it paints over Mica.
- Compositor measure: DWM's frame counters, rejected: they stay 0 here and do not see the app's own compositor.

**Why chosen.** Each choice is the most native option that meets the spec and leaves the library alone:
- no migration;
- no new dependency;
- no file written after the library closes;
- every visual has a high-contrast and an animations-off answer.

The measured blur rule and the spikes replace the human gates of earlier drafts, so an executor never stalls on a
judgement call.

**Consequences.**
- About 15 files change across Core and App, in seven reviewable steps (0, M, 1–5).
- Two of the steps are gated by three throwaway spikes.
- `heroes/` grows by one picture per opened Steam game and is never cleaned.
- The benchmark gains a GPU measure and a hover pass, worth keeping beyond this work.
- The GPU rule is judged on the default GPU alone; the author declined integrated-GPU runs (2026-12-13). A cost
  that only a weaker GPU would feel is caught by the rule's relative clause, or not at all.
- The title-bar search and the labelled rail change the window's chrome for every view.
- The hard-coded parts are:
  - the item template's child order: the shape Motion's patterns depend on, documented and asserted;
  - the Settings item's callers, listed.
- Three spec amendments need the author's sign-off: no icon in the title bar (AC 1), Back's narrow-window behaviour
  (AC 5), and the blur rule.

**Follow-ups.**
- The deferred parts of the spec: the home showcase (hero carousel, shelves) and library rows.
- The hover-expanded card the author declined (Round 1), if ever wanted.
- An app icon, once an identity exists (it unblocks AC 1 as written).
- Prefetching heroes for Recent.
- The hashed CDN layout, for games whose hero is in neither cache.

## Changelog
- Iteration 1: initial draft.
- Iteration 2 (Architect: REVISE):
  - D1: no migration; a shared task per game; writes outside `_gate`.
  - D2: spike checklist.
  - D3: synthesis behind one seam.
  - D4: content-only items.
  - D5: load fallbacks.
  - Step order: PRODUCT.md first; spikes added.
  - Tile and shell callers fixed; citations corrected.
- Iteration 3 (Critic: REJECT):
  - D1: hero sources derived on demand from `source_key`, which covers the time before the first refresh and
    uninstalled games. "No source" is never cached. Writes go to a temp file and are moved under `_gate`. The new
    rejected option D records why a re-ask on `Changed` fails.
  - Step 2: `ForButton` gets a decided text rule, shades that move away from the text, the second line's foreground
    and the disabled state, with tests over a fill grid. The impossible null test is removed. `Blur` and
    `CoverTint.Small` are added.
  - Step 3: the built-in Settings item is kept, so `:67`, `:310` and `:43-45` keep working. Back enabling (`:359`)
    and its handler (`:414`) are moved.
  - Compositor measure: DWM missed and dropped counters plus a hover pass, a 1 % rule, and both GPUs named. D3 gets a
    measured rule with no human gate.
  - Animations off: a no-lift guard.
  - Spec amendments added: AC 1 icon and AC 5 Back.
  - Steps now cover AC 4, the flight with strips hidden (AC 13), AC 10's last played, and AC 15 and AC 19 for
    uninstalled games.
  - Fallback edge cases: icon cover, no cover, colourless cover.
  - The shimmer runs on the compositor.
  - The D4 spike has pass criteria.
  - Step 0 covers `PRODUCT.md:54` and `:58`.
  - `GamePage` gets the hero through a `Hero` function.
  - Step order: steps 1 and 2 run before the spikes.
- Iteration 4 (Architect: APPROVE WITH CHANGES):
  - GPU measure: DWM's frame counters stay 0 on this machine and describe the system compositor. They are replaced
    by PDH per-process GPU 3D time, with a median of five runs, the baseline's spread and an absolute budget. The
    integrated GPU decides; the discrete GPU is for information.
  - D4: an own footer `SettingsNavItem` replaces the built-in Settings item, which the control re-dresses. Its
    callers are listed (iteration 5 completes the list). The spike's language criterion becomes a `PaneDisplayMode` round
    trip, since the language applies only after a restart.
  - Step 4: strips are hidden on the flight back (`CoverTo(grid, item)`), not on the flight out, which is never
    seen. They are restored on landing, failure and cancel, and reset on recycle. The shimmer host is `CoverCard`'s
    `Children[1]`, one sprite per container, with no shimmer in high contrast. The no-lift guard sits in `Lift`'s
    state switch and covers Down; the glow and edge stay.
  - D1:
    - the Steam folder comes from `SteamFolder`, and without it only the CDN is asked;
    - saved heroes are named by `source_key`;
    - log lines are written only while the library is open;
    - in-flight fetches are kept in a dictionary under `_gate`.
  - Step 5: the fallback shows at once and the hero crossfades in.
  - Step 2: `CoverTint.Small` decodes on demand and nothing new is cached.
- Iteration 5 (Critic: OKAY, no blockers; plan-text fixes applied, no further round needed):
  - Step 3: `e.IsSettingsSelected` is also read at `:53` and `:54`. All five reads use one `settings` local.
  - New step M: the GPU measure and the hover pass land as their own commit on today's UI, and the baseline is
    recorded from it. The pass rule is defined: 20 % of the baseline median, with a fallback clause when the
    baseline is above 3 ms. Deltas are kept per adapter, with a 90 % check that the integrated GPU is the one
    measured. The hover pass runs in `--benchmark`, which has covers.
  - D5 and step 5: two hosts, each with a masked visual, so the hero fades in over the fallback. The hosts follow the
    page's `ActualWidth`.
  - D1: the refresh-built map (now A′) is replaced by probing `librarycache/{key}`, flat then hashed folder. This was
    checked on this machine: 250 flat and 134 hashed heroes. It also covers uninstalled games with cached art, and
    `Steam.cs`/`FoundGame` stay as they are. `heroes/` sits beside `covers`, is never cleaned, has no orphans (Steam
    rows are never deleted), and is written with `File.Move(…, overwrite: true)`.
  - Step 3: rail strings move from `*NavItem.Content` to the label TextBlocks.
  - Step 4: the strips are restored explicitly after `flight.Cancel()`.
  - Step 0 covers `.scratch/game-page/spec.md`.
  - `CoverTint.Blur` is named correctly.
  - An AC 19 check is added.
- Spike outcomes (ticket 05, 2026-12-13):
  - D2: A fails, so B is built. The `TitleBar` control centres its content's desired width in its own column: an
    `AutoSuggestBox` with `MaxWidth=800` came out 96 epx wide, its middle 32 epx left of the window's. It leaves the
    caption buttons 32 epx high. Its Back and toggle tooltips are fixed in the template; their UIA names are
    localized. Back's visibility and enabled state can be set. B passed its own checks: the passthrough regions
    follow a resize, Back appearing and the narrow search unfolding. A change of scale was not tried (one display).
  - D4: A passes every criterion: the label sits under the icon in a 108 epx rail; pill and fill; the Settings item
    keeps its look and name through a resize and a Minimal round trip; the rail stays 108 epx at 2560 epx; Minimal
    with the title bar's hamburger under 641 epx; arrow keys; UIA names.
  - Found on the way: a content-only item selected in markup (`IsSelected="True"`) stops the app at start with
    `COMException 0x80040111` naming `LimitedAccessFeatures`; selecting it from code after load works.
  - The narrow-window fold of the search follows the rail's `DisplayMode`: an `AdaptiveTrigger` on the window's root
    did not apply at 600 epx.
- Rail width (2026-12-13): the rail is 72 epx, not 108. The Store's UIA dump (`01-home.uia.txt`) gives physical
  pixels at 150 %: its caption buttons are 69×48, the standard 46 epx × 1.5, so its 108×93 rail items are 72×62 epx.
  The 108 was those physical pixels read as epx. D4, the summary, the ADR and spec AC 3 now say 72 epx. The search's
  `MaxWidth=800` came from the same misread (the Store's box is 798 physical px, about 532 epx); it is unchanged.
- Since the critique of 2026-12-19 the rail is 80 epx wide, and its labels have the caption's own size, 12: at 10.5 they
  were the smallest text of the window, and at 12 "Библиотека" is 64 epx, which an item of the 72 epx rail cut short.
- 2026-12-13, after ticket 05: the search box's `MaxWidth` is 532 epx, not 800. The 800 read the Store's 798 physical px
  as epx, as the rail's 108 was (the author asked for the Store's width).
- 2026-12-13, the author's decision: no integrated-GPU runs. The author declined to set "Power saving" for the app, so
  the GPU pass rule is judged on the default GPU, the AMD Radeon RX 9070 XT, alone. Every rule that named the
  integrated GPU now names the default GPU: Decision Drivers, D3's rule, step M, spike D3, step 4's GPU pass rule (its
  spread rule and 4.2 ms clause unchanged), the Acceptance Criteria, Risks, Verification Steps and the ADR; spec
  amendment 3; tickets 02 and 05–08. Step M loses the 90 % per-adapter validity check, and the `.omc\igpu-build\`
  copy of the build is gone. The per-adapter shares stay in the benchmark's output as information. A run counts only
  with the display on (frame intervals about 6.25 ms, 160 Hz): ticket 02's first runs were taken at 32 Hz with the
  monitor off.
- Step M's baseline (ticket 02, 2026-12-13): today's UI, `main` at `4077f9c` (`.omc\baseline-build\`), on the RX 9070 XT
  at 160 Hz with the monitor on, five runs per switch; median (spread, max − min):
  - `--benchmark`: first frame 370 ms (11). GPU ms per frame: scroll 0.202 (0.009), looking 0.228 (0.012), hover
    0.163 (0.007); `gpu-share-AMD-Radeon-RX-9070-XT` 100.0 in every pass. Longest UI-thread frame: scroll 13.2 ms
    (5.9), looking 26.7 (14.3), hover 19.2 (9.2); frames over 33 ms 0 in every pass (one run had one, 39.7 ms, in the
    looking pass).
  - `--benchmark-steam`: first frame 337 ms (11), grid ready 482 ms (11); GPU 0.199 ms per frame (0.024); longest
    frame 12.6 ms (0.1), none over 33 ms.
  - The rule's limits: scroll 0.251 ms, hover 0.203 ms. The measure itself costs nothing: against `aa6d4d5`, ten
    alternating runs each, its first-frame and UI-thread medians differ from `aa6d4d5`'s by less than `aa6d4d5`'s
    spread, or in the measured build's favour.
- Spike D3 (ticket 06, 2026-12-13): **acrylic fails; the darkening gradient ships** (amendment 3). An in-app
  `AcrylicBrush` (tint `#202020` at 0.35, luminosity 0.6) on a name strip over every tile, against
  `.omc\baseline-build\`, five alternating `--benchmark` runs each on the RX 9070 XT at 160 Hz; median (spread):
  - GPU ms per frame: scroll 0.493 (0.094) against the limit 0.277 (baseline 0.193, spread 0.045); looking 0.495
    (0.157) against 0.302; hover 0.482 (0.169) against 0.234. About 2.5 times the baseline in every pass; under the
    4.2 ms clause.
  - UI-thread frames over 33 ms, in the scroll, looking and hover passes: 0, 16, 17 in the first acrylic run and 14,
    25, 35 in the second (longest 87 ms; that run's frame median 8.3 ms); none in the other three, nor in any baseline
    run. First frame 388-407 ms.
  - The acrylic does blur: on a PrintWindow capture its strip over a white and yellow checkerboard of 40 px squares is
    one even olive tint, with nothing of the squares above it, and not the red fallback colour.
  - Repeated on ticket 06's fixed tree (`0e2667f`, below), five alternating rounds: scroll 0.697 against 0.242,
    looking 0.698 against 0.255, hover 0.680 against 0.201; about four times the baseline. The verdict stands.
- Ticket 06 (2026-12-13), the tile:
  - The grid's `ItemContainerStyle` stretches each tile over its container (`HorizontalContentAlignment` and
    `VerticalContentAlignment` `Stretch`). Layout rounding at 150 % measured most tiles a pixel shorter than they draw
    (the 225 epx card is 337.5 px). The container centred them at that size and clipped the raised card and its shadow
    at the rest bounds, so on hover only the first tile visibly lifted.
  - Step 4's GPU pass rule fails in the hover pass: 0.247 ms of GPU time per frame against a limit of 0.204 (baseline
    0.163, spread 0.008). The scroll pass holds, 0.205 against 0.225. The hover strip is most of the cost: 0.204
    without it. Left to the author; the figures are in ticket 06's Comments.
- 2026-12-13, the author's decision after ticket 06: the tile's hover pass may exceed the GPU pass rule's relative
  limit by the cost of the hover strip, about 0.04–0.08 ms per frame, as long as it stays under 4.2 ms with no late
  frames from Play; step 4's GPU pass rule now says so. Play's late frames were its tooltip: `x:Bind` set it anew
  each time a tile was reused. It now comes from `x:Uid`, once per tile (ticket 06's Comments).
- Ticket 07 (2026-12-13), the game page:
  - The hero's mask is two gradients drawn together: D5's, down the page, and one across it. Under the text beside
    the cover, the hero is held at the `HeroUnderTextDark`/`HeroUnderTextLight` opacity (0.25); past the text it
    rises to full strength over 240 epx. A `CompositionMaskBrush` takes no mask brush as its source, so the two
    gradients are drawn on a visual of the art's size and used through a `CompositionVisualSurface`. The fallback
    keeps D5's mask, at the token's opacity everywhere. The text beside the cover is capped at `GameTextWidth`,
    480 epx.
  - `Motion.GiveWay` fades the fallback out as the hero fades in. The fallback's surface is let go 1 s after the hero
    shows, not at the end of the fade. The hero is decoded at the page's width when it shows, and a window widened
    later stretches it. Both shortcuts are marked `ponytail:`.
  - `HeroOf` runs `GetHeroAsync` through `Task.Run`: the look-up reads the database and the disk before its first
    await.
  - Play's accent style, for a cover with no colour, is the system's. Its pressed text,
    `TextOnAccentFillColorSecondary`, measures 2.87:1 in the dark theme and 2.50:1 in the light theme with this
    machine's accent, and its pointer-over state 4.10:1 in the light theme. The cover colours keep at least 5.18:1 in
    every state.
  - The Store's round buttons on its product page are 32 epx (48 pixels at 150 %). Step 5's are 48 epx, as built.
    Left to the author.
  - The GPU pass rule holds as amended after ticket 06, with the same figures as `main`; ticket 06's hover pass still
    has late frames. The first opening of a game page, which makes the page, takes one frame of 36–40 ms, against
    34–37 ms on `main`. Under load, `Motion.Glow` (ticket 06) threw on `tile.Content` after its `await`, and five
    benchmark runs failed; none did at 160 Hz. All left to the author; the figures are in ticket 07's Comments.
- Ticket 08 (2026-12-14), the check pass on `ef62802`, five alternating rounds at 160 Hz against the baseline:
  - The GPU pass rule holds: scroll 0.190 ms per frame against 0.198, looking 0.217 against 0.235, Steam 0.165
    against 0.185. The hover pass is 0.240 against 0.200, 0.040 over: the lower edge of the author's allowance.
    `first-frame-ms` is 403 (Steam 359).
  - Frames over 33 ms: none in the scroll pass or in `--benchmark-steam`, but 0–2 per run in the hover pass and
    0–3 in the looking pass, against none in the baseline. They fall at gen-2 garbage collections, which the
    decoded covers' memory pressure brings two to four times as often as in the baseline (ticket 10).
  - The window sometimes ends the process with 0xC000027B as it closes (ticket 09).
  - `PRODUCT.md` now says that the rail never widens and folds in a narrow window, and that a hovered cover's Play
    starts the game.
  - Left to the author, with the side-by-side page (AC 23); the figures are in ticket 08's Comments.
- 2026-12-14: the author approved the side-by-side page (spec AC 23), and the spec and this design are done. Still
  open, with the author: Narrator and the keyboard at 100 % for tickets 05–07, the hover pass's frames over 33 ms
  (ticket 10) and the crash as the window closes (ticket 09).
- Ticket 09 (2026-12-14), the crash as the window closes: the benchmark called `window.Close()` inside the
  `CompositionTarget.Rendering` handler that ended its last pass. The teardown lets go of the window's drag-and-drop
  registration through a call to another process, COM dispatches messages while it waits, and one of XAML's own
  messages coming in then trips XAML's reentrancy check, which fails fast (0xC000027B). The benchmark now awaits
  `Task.Yield()` before `Close()`: 30 runs in a row end with exit code 0, against 2 crashes in 30 for `main`. A
  person's close comes from the message loop as `WM_CLOSE`, outside that check. The stack is in ticket 09's Comments.
- Ticket 10 (2026-12-14), the hover pass's frames over 33 ms: the glow decoded each hovered cover again for its
  colour, once per run. In the benchmark's hover pass that is every hover. Its garbage brought 6–8 blocking gen-1 and
  1–2 blocking gen-2 collections per pass, and about 100 MB. `CoverTint` now keeps the colour beside the cover, in
  `<cover>.tint`, and the library deletes it with the cover. The tile's look is unchanged: the captures are
  pixel-identical to ticket 08's. The exception is a capture at a cover's first hover, which differed only in the
  window's backdrop (active Mica). Covers were already decoded at their drawn size, and `SustainedLowLatency` did not
  help, so neither changed. In the light run, every frame was under 33 ms, but the scroll pass's GPU time was 0.214 ms
  against 0.198. Left to the author; see ticket 10's Comments.
- 2026-12-14: the author made light verification the rule for later tickets, because benchmark rounds made each ticket
  take hours:
  - unit tests with `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`;
  - one `--benchmark` run at 160 Hz of the build to ship, against ticket 08's stored baseline figures (first frame
    361 ms; GPU scroll 0.160, spread 0.006; looking 0.190, spread 0.007; hover 0.160, spread 0.008, with the +0.08
    allowance; no frame over 33 ms), with no rerun of the baseline. If it fails, a second run; the criterion passes
    if either run passes;
  - check builds only when the next option cannot be chosen without them;
  - the look check as before.

  This replaces the five alternating rounds of the Verification Steps and the Acceptance Criteria.
- 2026-12-14: tickets 09 (the benchmark's close, fixed) and 10 (the glow's tint kept beside the cover) are merged, and
  every store-ux ticket is closed at the author's request. Not checked, and not tracked further: Narrator, the keyboard
  at 100 % with Windows' animation effects off, the scroll pass's GPU figure in single runs (0.206–0.214 ms against
  0.198), and the looking pass's occasional frame over 33 ms from a library lookup.
