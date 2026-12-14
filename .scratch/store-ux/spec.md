# The Microsoft Store's UI experience

Status: done

Requirements from a deep interview with the author (11 rounds, 2026-12-13), approved by the author on 2026-12-13
together with the three amendments at the end of this file. The design is in `design.md`, the tickets in `issues/`.

The Store was studied by observation only: screenshots and UI Automation trees of the running Store, kept out of
git in the main checkout's `.omc/research/` (`microsoft-store-ui.md` and the captures in `microsoft-store/`). The
main checkout is the first line of `git worktree list`. Nothing from the Store's package is copied.

## Topology
| Component | Status | Description | Coverage / Deferral Note |
|-----------|--------|-------------|--------------------------|
| Shell | active | Store-like window chrome: search centred in a 48 px title bar, always-compact navigation rail with labels under icons, content on a raised rounded layer | AC 1–6 |
| Cards and effects | active | The library grid's tile rebuilt in the Store's manner: shimmer, cover-colour glow, name on a blurred strip, hover strip with time played and Play | AC 7–13 |
| Game page | active | The game page in the manner of the Store's product page: Steam hero art faded into the page, a large two-line Play in the cover's colour, round icon buttons | AC 14–20 |
| Home showcase | deferred | Hero mosaic carousel, shelves, category pills | Not selected by the author in Round 0 (2026-12-13) |
| Library rows | deferred | Card rows as in the Store's "Updates & downloads" | Not selected by the author in Round 0 (2026-12-13) |

## Goal
Give GameLauncher the Microsoft Store's UI experience in three places: the window's shell (a Store-style title bar
with centred search and a labelled navigation rail), the library grid's tile (shimmer while loading, a glow of the
cover's colour, the name on a blurred strip over the cover, and a hover strip with time played and Play), and the
game page (Steam hero art across the top faded into the page, a large Play button in the cover's colour, round icon
buttons for the other actions) — without losing the launcher's speed at 5,000 games, its keyboard and screen reader
reach, or its behaviour under high contrast and with animations off.

## Constraints
- WinUI 3 / Windows App SDK 2.7 as today; patterns are reimplemented with public WinUI / Composition APIs.
  Nothing is copied from the Microsoft Store package (no XAML, assets or code); the Store was studied by
  observation only (see the top of this file).
- Mica stays the window backdrop (memory: Mica Base kept).
- **PRODUCT.md changes, decided in this interview:**
  - The binding visual constraint "system accent colour only" is relaxed: colour sampled from a game's art may
    paint the game page's Play button and gradients, as the Store does (Round 4).
  - The network rule grows from "a missing Steam cover" to "a missing Steam cover or Steam hero art" (Round 5).
- Hero art: Steam's local `appcache/librarycache` first; if absent, Valve's CDN at the same path shape the cover
  uses; if neither, an enlarged blurred cover with a gradient of its colour. Manual games always use the blurred cover.
- (Amended, 3.) The tile's blurred strip is a real blur; if it breaks the 33 ms frame budget at 5,000 games, a darkening
  gradient replaces it (engineering default, stated in Round 9).
- Cover colour is computed lazily (first hover / page open) and cached — `CoverTint` already does this.
- Accessibility: text on a cover-coloured Play has contrast ≥ 4.5:1, otherwise the button uses the system accent;
  high contrast drops sampled colour, glow and blur; with Windows animations off there is no shimmer motion and no
  tile lift. Every new control has a screen reader name; icon buttons have tooltips.
- Speed budgets of PRODUCT.md hold: first frame ≤ 1 s with 5,000 games, no frame > 33 ms while scrolling.
- Agent runs of the app pass `--data-folder <temp>` or `--benchmark`; `%LOCALAPPDATA%\GameLauncher` is left alone
  (memory: app runs with private LOCALAPPDATA).

## Non-Goals
- No hover pop-out card over neighbouring tiles (Round 1).
- No home/showcase page, hero carousel, shelves or category pills (deferred).
- No Store-style list rows for the library (deferred).
- No video trailers, screenshots gallery, ratings or descriptions — the launcher has no such data. (descriptions superseded by `.scratch/external-sources/spec.md`)
- No external metadata services beyond Steam's CDN for covers and hero art. (superseded by `.scratch/external-sources/spec.md`)

## Acceptance Criteria

Shell
- [ ] 1. (Amended, 1.) The title bar is 48 px high and holds the app icon and name on the left and a wide search box centred; the
      search box takes clicks and typing while the rest of the bar still drags the window.
- [ ] 2. Ctrl+F puts focus in the search box from anywhere in the window.
- [ ] 3. The navigation is an always-compact rail (~72 epx (the Store's 108 physical px at 150 %)) with labels under
      icons: Library, Favorites, Recent, Steam, Manual at the top; Hidden and Settings at the bottom. The "Sources"
      header is gone.
- [ ] 4. The selected item shows the Store's selection (filled tile and pill), driven by the system accent.
- [ ] 5. (Amended, 2.) On the game page a Back arrow appears in the title bar left of the icon; Alt+Left and the mouse's back button
      still go back.
- [ ] 6. In a narrow window the rail folds behind a hamburger button and the search collapses to an icon button that
      opens it.

Cards and effects (library tile)
- [ ] 7. While a cover decodes, its card shows a shimmer sweep instead of a still neutral card.
- [ ] 8. A tile lifted under the pointer casts a soft glow of its cover's dominant colour instead of a grey shadow.
- [ ] 9. The game's name sits on a blurred strip at the bottom of the cover; there is no text under the tile.
- [ ] 10. On hover the strip grows and shows time played / last played and a round Play button; the screen reader
      always reads time played as part of the tile's name.
- [ ] 11. The tile's Play starts the game; a click elsewhere on the tile opens the game page; Enter and double-click
      behave as today.
- [ ] 12. A game that is not installed shows no Play on hover and keeps its "Not installed" label.
- [ ] 13. Favorite mark, keyboard focus ring and the connected cover flight to the game page keep working.

Game page
- [ ] 14. The header shows Steam hero art across the page's width, faded into the page by a gradient / opacity mask,
      moving at half the scroll speed as the tint does today.
- [ ] 15. A Steam game whose hero is not in Steam's cache gets it from the CDN; a manual game, or one with no hero
      anywhere, shows its enlarged blurred cover with a gradient of its colour.
- [ ] 16. The cover (box art), name and played line sit over the art as on the Store's product page.
- [ ] 17. Play is a large two-line button ("Play" + time played) painted with the cover's colour.
- [ ] 18. Favorite, Hide and (manual games) Remove are round icon buttons with tooltips and screen reader names.
- [ ] 19. Not-installed and launch-failure messages and the manual game's Details section keep working.
- [ ] 20. Contrast, high contrast and animations-off rules from Constraints hold on this page.

Whole change
- [ ] 21. `--benchmark` with 5,000 games: first frame ≤ 1 s, no frame > 33 ms while scrolling.
- [ ] 22. All existing tests pass; Core changes (hero art lookup) have tests.
- [x] 23. Screenshots of GameLauncher at 1600×1000 (library, hovered tile, game page with hero, game page with
      blurred fallback, narrow window) beside the Store captures (see the top of this file), approved by
      the author.
- [ ] 24. PRODUCT.md updated for the relaxed colour rule and the hero-art network access; English and Russian
      strings for every new label and tooltip.

## Assumptions Exposed & Resolved
| Assumption | Challenge | Resolution |
|------------|-----------|------------|
| "An app like the Store" means a new app | Round 0 topology | It is GameLauncher; three parts now, two deferred |
| The Store's signature hover pop-out is wanted | Portrait covers only, no description data | No pop-out; the tile itself changes (Rounds 1, 8) |
| Hero art needs a new source | Steam keeps `library_hero` locally for most games | Steam cache → CDN → blurred cover (Rounds 2, 5) |
| The accent-only rule of PRODUCT.md is binding | Contrarian: the Store paints buttons with sampled colour | Relaxed: Play and gradients use cover colour, with contrast and high-contrast guards (Rounds 4, 11) |
| The Store's rail can keep the "Sources" grouping | A labelled rail has no group headers | Header removed; Hidden and Settings move to the footer (Round 7) |
| Time played must stay visible on every tile | Name moves onto the cover | Shown on hover; always read by the screen reader (Round 9) |
| "Like the Store" needs pixel-exact metrics | Simplifier: what is the least that proves it | Side-by-side screenshots approved by the author plus the speed budgets (Round 6) |

## Technical Context
- `MainWindow.xaml`: `TitleBarArea` Grid (32 px) set by `SetTitleBar` in `MainWindow.xaml.cs:34`; `NavigationView`
  (OpenPaneLength 240, `IsBackButtonVisible`, `AutoSuggestBox` in the pane, `NavigationViewItemHeader` "Sources");
  Ctrl+F accelerator placed on `SearchBox`. The WinAppSDK `TitleBar` control (content slot, back button) or
  `InputNonClientPointerSource` passthrough regions are the two ways to put search in the title bar.
- Tile: `GridView` item template at `MainWindow.xaml:215-292` — 150×225 `CoverCard`, cover in `x:Phase="1"`, name and
  `TimePlayedText` under it, favorite plate, focus ring, highlight border.
- `Motion.cs`: `Track`/`Lift`/`Ring`/`Settle`/`Arrive`, `DropShadow` per tile (`Shadows`), `Raise`, connected
  animation `CoverFrom`/`CoverTo`; tokens in `App.xaml`.
- `GamePage.xaml`: `ParallaxView` behind a `ScrollViewer`; cover 200×300 with `CoverShadow`; name, played line, a
  `WrapPanel` of Play (AccentButtonStyle), Favorite, Hide, Remove; InfoBars; Details section. `GamePage.xaml.cs`
  tints with `CoverTint.Of(cover)`.
- `Steam.cs:WithCover` builds a cover's cache path and CDN address from the app cache; hero art follows the same
  layout (`library_hero.jpg`). On the author's machine the cache holds `library_hero` for 745 apps.
- Store observations: see the top of this file.

## Ontology (Key Entities)
| Entity | Type | Fields | Relationships |
|--------|------|--------|---------------|
| Game | core domain | name, source, installed, favorite, hidden, time played, last played | has a Cover; may have HeroArt |
| Cover | core domain | file, is icon | shown on a Tile and on the GamePage; yields a SampledColour |
| HeroArt | core domain | cache path, CDN address | shown on the GamePage; else BlurredCoverBackdrop |
| SampledColour | supporting | dominant colour, contrast | paints Tile glow, Play button, gradients under AccentPolicy |
| AccentPolicy | supporting | contrast ≥ 4.5:1, high contrast off | decides sampled colour vs system accent |
| Tile | core UI | cover card, NameStrip, HoverStrip, glow, focus ring | one per Game in the LibraryGrid |
| NameStrip | supporting UI | blur or gradient, name | part of Tile |
| HoverStrip | supporting UI | time played, TilePlayButton | grows from NameStrip on hover |
| TilePlayButton | supporting UI | enabled when installed | starts the Game |
| ShimmerPlaceholder | supporting UI | sweep animation | shown on Tile while the Cover decodes |
| LibraryGrid | core UI | games, scroll | holds Tiles |
| GamePage | core UI | hero, cover, name, played line, actions, details | opened from a Tile |
| BlurredCoverBackdrop | supporting UI | blurred enlarged Cover, gradient | GamePage header when no HeroArt |
| IconActionButton | supporting UI | glyph, tooltip, name | Favorite / Hide / Remove on GamePage |
| Shell | core UI | TitleBar, SearchBox, NavRail, back | frames LibraryGrid, GamePage, Settings |
| NavRail | supporting UI | labelled items, footer, hamburger mode | part of Shell |
| StoreReferenceShots | external reference | captures at 1600×1000 | acceptance comparison |

## Amendments approved by the author (2026-12-13)

1. **AC 1 — no app icon.** No logo or identity asset exists, and `PRODUCT.md` forbids inventing one. The title bar
   shows the app's name without an icon until an identity exists.
2. **AC 5 — Back.** In a wide window Back appears in the title bar only on the game page. In a narrow window
   (Minimal mode) it stays visible and is disabled off the game page, so the hamburger beside it never moves under
   the pointer.
3. **The strip's blur.** The tile's strip uses in-app acrylic if it passes the GPU budget measured on the default
   GPU, the AMD Radeon RX 9070 XT (design, step M and step 4); otherwise the darkening gradient. The
   low-resolution-copy look is not used. (2026-12-13: the author declined to set "Power saving", so there are no
   integrated-GPU runs; the default GPU alone decides.)
