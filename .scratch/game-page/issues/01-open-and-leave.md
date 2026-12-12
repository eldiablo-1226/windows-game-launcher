# 01 — Open and leave the game page

Status: done
Blocked by: none
Spec: `.scratch/game-page/spec.md` — user stories 1, 3, 4, 5, 6, 8, 10, 11, 14, 25
Design: `.scratch/game-page/design.md` — Layout, Structure, Opening and leaving

## What to build

The walking slice: a single click on a cover shows that game's page in place of the grid, and Back returns to the
grid where the player left it. No motion yet; the views swap at once.

- `GamePage` (a `UserControl`), a third view in the content area beside `LibraryView` and `SettingsView`, with a
  plain header: the cover (200 × 300 epx, `TileCornerRadius`, `TileStrokeBrush`), the name, the line of source,
  time played and last played, and Play. A game without a cover shows a card with its name; an icon cover is
  shown at its own size.
- `LibraryViewModel`: `Opened`, `Open(game)`, `Close()`. `Opened` follows every change to the game and clears when
  the game leaves the library.
- The grid: `IsItemClickEnabled`; `ItemClick` (click, tap, Space) opens the page. Enter keeps launching. A
  double-click opens the page on its first click and launches on its second (system double-click time and
  rectangle); the grid's own `DoubleTapped` handler goes.
- Back: the navigation pane's Back button, visible and enabled only while the page shows; Alt+Left; the mouse's
  back button. Picking another pane item or searching closes the page first.
- Coming back: the grid's scroll offset as it was, the game's tile in view and focused. Focus on opening goes to
  Play.
- Every new string in English and Russian.

## Acceptance criteria

- [x] By hand: click, tap and Space open the page; Enter and a double-click start the game (the double-click shows the page on the way). *(Real mouse, key and touch input sent by a script to the published build; the table is in Comments.)*
- [x] By hand: Back, Alt+Left and the mouse's back button return to the grid at the same scroll position, from the middle of a 5,000-game library, with focus on the game's tile.
- [x] By hand: choosing another view in the pane or typing a search while the page shows returns to the grid in that view.
- [x] By hand: a game without a cover and a game whose cover is an icon look right on the page.
- [ ] By hand: the page's name is heading level 1 and Narrator reads the header in order. *(Heading level 1 and the order were read through UI Automation, the source Narrator reads; nobody listened to Narrator — see Comments.)*
- [x] `dotnet test` passes; the benchmark switch's figures stay within v1's acceptance.

## Notes

- Ground rules: Core does not change; behaviour tests, if any are needed, go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
- If a collapsed grid loses its scroll offset or rebuilds its containers, keep the library view in the tree with zero opacity and no hit testing while the page shows (design, Risks).
- Every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark switches.

## Comments

### 2026-12-12 — implemented on branch `ai/adoring-mendel-cc4df7`

Everything the ticket asks for is built and was checked on the published Release build, except listening to
Narrator (read through UI Automation instead). Nothing here moves, so the machine's Animation effects being off did
not matter. Core is unchanged; there is no new test (196 tests, green).

**What exists now**

- **`GamePage`** (`GamePage.xaml`, `GamePage.xaml.cs`), a third view in the content area after `LibraryView` and
  `SettingsView`, collapsed until a game is opened. In a scroller (landmark Main, named by the game): the cover,
  200 × 300 epx, `TileCornerRadius`, `TileStrokeBrush`, on the card background; beside it the name
  (`TitleLargeTextBlockStyle`, heading level 1, up to two lines), one line of source · time played · last played
  in secondary text, and an accent **Play** button with the play glyph. The source is "Steam" or "Added manually"
  (v1 has those two; a `ponytail:` comment says where a third store goes); time played is the tile's own text, so
  "Not played yet" too; "Last played {0:d}" is the player's short date, left out when the game was never played.
  - No cover, or a cover that fails to load: the card shows the name, as the tile does. An icon cover is shown at
    its own size in the middle of the card, never stretched (only scaled down past 160 epx). The picture not in use
    is collapsed, so a screen reader meets one picture, named by the game, or none.
- **`LibraryViewModel`**: `Opened` (the game whose page shows; null while the grid shows), `Open(game)` (which also
  makes it the selected game) and `Close()`. Every look at the library renews `Opened` from the games of the view,
  or, when the game is out of the view (hidden, not installed, another source), from the whole library; null once
  the game has gone. The old `Close()`, which closes the library when the window closes, is now `CloseLibrary()`.
- **The grid**: `IsItemClickEnabled`; `ItemClick` (click, tap, Space) opens the page and puts the keyboard on Play.
  Enter on a tile launches, as before. `DoubleTapped` is gone; the page tells a double-click itself: a second press
  of the left button by the same pointer, within the system's double-click time and inside the system's
  double-click rectangle centred on the first press (`GetDoubleClickTime`, `GetSystemMetricsForDpi` with
  `SM_CXDOUBLECLK`/`SM_CYDOUBLECLK` at the window's scale), anywhere on the page, launches. A second press that
  lands on Play is left to Play's own click, so the game starts once.
- **Back**: the pane's Back button, there and enabled only while the page shows; Alt+Left (a keyboard accelerator on
  the page with a hidden tooltip; it works from anywhere in the window, the search box included); the mouse's back
  button anywhere in the window. Picking a pane item (another view, Settings, or the current view again) or typing
  a search closes the page first; the search then filters the view as it always did.
- **Coming back**: the grid is only collapsed while the page shows; it keeps its offset and its containers, so the
  fallback of the Notes (zero opacity) was not needed. Going back sets the offset taken at the click again (no
  animation), brings the tile into view if it is not realized, settles it (`Motion.Settle`, as before) and gives
  it the keyboard.
- **A launch that fails from the page** is reported on the page, in an information bar of its own under Play (the
  grid's bar would be behind the page). Ticket 03 lists this bar; it is here already because Play must not fail in
  silence and the double-click check needs it. 03 only has to check it.
- **Narrow window**: in the pane's Minimal mode the page moves 40 epx down, so the Back and menu buttons do not lie
  over the cover.
- **Strings**, English and Russian: Play / Играть (the button's text and its name), Steam, Added manually / Добавлена
  вручную, Last played {0:d} / Последний запуск {0:d}.

**How it was checked**

A copy of the 5,000-game test library (5,000 manual games with generated covers; its Steam folder set to the empty
made-up Steam inside the copy), with three games changed in its database: one without a cover, one whose cover is a
32 × 32 icon, one with 2 h 5 min played and a last-played date. The published Release build was started by a
PowerShell script with `--data-folder` set to that copy, window 2000 × 1250 px at 150 %; the same script sent the
input (`SendInput` for mouse and keys, `InjectTouchInput` for the tap), read focus and scroll position through UI
Automation, counted launches in the day's log, and took a screenshot of each step (kept outside the repository).
The manual games' executables do not exist, so a launch shows the failure bar.

| Done | Seen |
|---|---|
| Click on a tile | the page; the keyboard on Play |
| Tap on a tile | the page; the keyboard on Play |
| Right, Right, Space | the third game's page; the keyboard on Play |
| Enter on a tile | the grid's failure bar ("Could not start …: its executable file was not found."); one launch in the log |
| Double-click on a tile | the page, then the page's failure bar; one launch |
| Double-click whose second press lands on Play | one launch, not two. One click on Play, and Enter on Play: one each. A later single click on the page: none. A second press 12 px away within the time: none |
| From the middle of the library (scrolled 57.6124 %): click, then the mouse's back button | the grid at 57.6124 %; the keyboard on the opened tile; the screenshots of the grid before and after differ only in the tile's selection |
| Alt+Left on the page; Alt+Left with the keyboard in the search box | the grid; the keyboard on the tile |
| The pane's Back button | the grid; the keyboard on the tile |
| The mouse's back button over the pane | the grid; the keyboard on the tile (at first the pane's scroller kept the keyboard: going back now waits for the press to finish) |
| Favorites in the pane; the current view's item again; Settings | the Favorites grid; that view's grid; the settings |
| Ctrl+F and "echo" typed on the page | the Favorites grid filtered to 25 games; the keyboard still in the search box |
| The game without a cover; the game with an icon cover | the name on the card; the icon at its own size in the middle of the card |
| The game with time played | "Added manually · 2 h 5 min · Last played 2026-12-09" |
| Russian interface | «Добавлена вручную · Ещё не запускалась», «Играть» |
| Narrow window (Minimal pane) | before the fix Back and the menu button lay over the cover; after it they do not; Back works |
| UI Automation tree of the page | the picture named by the game (only when there is one), the name at heading level 1, the line, Play |

Narrator itself was not started: it would speak aloud on this machine. A person can check it in a minute: with Narrator on,
open a game, press Caps Lock+W (read window) and listen for the name as a heading, then the line, then Play.

**Benchmark** (ticket 14's switches, in one sitting: the published Release builds of `e4ea113` and of this branch,
six rounds per switch, the two builds alternating and their order swapped each round; 24 runs, all `ok`, none
preparing its library). Median, with the worst in brackets:

| | first frame, ms | grid ready, ms | longest frame, ms | frames over 33 ms | longest frame while looking, ms |
|---|---|---|---|---|---|
| `--benchmark`, before | 362 (797) | — | 13.1 (16.8) | 0 (0) | 23.9 (26.2) |
| `--benchmark`, after | 365 (671) | — | 13.0 (13.2) | 0 (0) | 24.3 (25.9) |
| `--benchmark-steam`, before | 332 (333) | 481 (521) | 18.8 (18.8) | 0 (0) | — |
| `--benchmark-steam`, after | 335 (342) | 479 (487) | 18.8 (18.8) | 0 (0) | — |

Within v1's acceptance (first frame within 1 s, no frame over 33 ms) and no different from before: the page is
collapsed until a game is opened. The worst first frames are each build's first run of the sitting.

**Left over**

- The design puts a raised tile's far shadow, at rest strength, under the page's cover. This ticket asks for a plain
  header and no other ticket names the shadow; it is not there.
- A click on the pane's Back button takes the button away with the page, and the pane's menu button moves up under
  the pointer: a quick second click opens the pane. That follows from Back being there only with the page.
- The keyboard's Browser Back key does nothing: XAML cannot name it, and an accelerator for it made in code did not
  fire for the script's key presses. The ticket asks for Alt+Left and the mouse's button only.
- `Opened` turning null when the game leaves the library was not seen on screen: nothing on the page removes a game
  yet (03 adds Remove), and the grid cannot be reached while the page shows. It is the same look at the library that
  every change goes through.
- The Edit dialog and the tile's Edit menu item are as they were (04). No cover flight (02), no tint or parallax
  (05).
