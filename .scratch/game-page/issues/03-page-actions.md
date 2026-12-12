# 03 — Actions on the page

Status: done
Blocked by: 01
Spec: `.scratch/game-page/spec.md` — user stories 15, 16, 17, 18, 19
Design: `.scratch/game-page/design.md` — Layout

## What to build

Everything the context menu does for a game, on its page.

- Favorite and Hide buttons beside Play, whose label and icon follow the game's state as the menu's items do.
  Hiding takes the player back to the grid; unhiding (from the Hidden view) keeps the page.
- Remove, for manual games only: the same confirmation as from the menu; once removed, back to the grid. A running
  game is not removed and the page says so, as the grid does today.
- A game that is not installed: Play disabled, the reason beside it.
- A launch failure appears on the page as an information bar with the reason, the same messages the grid shows.
  Ticket 01 already built this bar (`GamePage.LaunchFailedBar`); here it is only checked.
- Removing or hiding from the page is the first time `LibraryViewModel.Opened` clears because the game left the
  view or the library; ticket 01 could not check that on screen.
- Focus moves to the first enabled action when Play is disabled.

## Acceptance criteria

- [x] By hand: favorite, unfavorite, hide and unhide from the page change the game as the menu does, and the grid shows it on return.
- [x] By hand: Remove asks first, removes, and returns to the grid; a running game is not removed and the page says why.
- [x] By hand: a not-installed Steam game's page has Play disabled with its reason; a launch failure shows its bar on the page.
- [x] By hand: every button has an accessible name and is reached by Tab in the order Play, Favorite, Hide, Remove. *(Names read through UI Automation, as in ticket 01; nobody listened to Narrator.)*
- [x] `dotnet test` passes.

## Notes

- Never start a real Steam game or open a real `steam://` link: check launch failures with a manual game whose executable is missing, and Steam states with the made-up Steam of the test data folder.
- Ground rules as in ticket 01.

## Comments

### 2026-12-12 — implemented on branch `ai/charming-zhukovsky-052ca5`

The page does what a tile's menu does, in the menu's words: Favorite, Hide and, for a game added by hand, Remove,
beside Play; a game that is not installed has Play disabled with the reason under it. Checked on the published Release
build. Core is unchanged, no string is new, the Edit dialog and its menu item are as they were; no new test (196
tests, green).

**What exists now**

- **The action row**: Play (accent), then three standard buttons with the menu's icons and words: "Add to favorites" /
  "Remove from favorites" (star, crossed star), "Hide" / "Unhide" (the menu's two eye glyphs), "Remove from library"
  (bin), the last only for a game added by hand. Each button's accessible name is its words, renewed with them. The
  row is a small `WrapPanel` (in `GamePage.xaml.cs`; WinUI has none of its own): a row that does not fit goes on below,
  so nothing is cut off in a narrow window or in Russian.
- **Favorite** calls `SetFavorite`; the page stays, the button turns, the keyboard stays on it. Unmarking a game in
  the Favorites view keeps the page too; going back then finds the neighbour selected in its place and nothing flies.
- **Hide** calls `SetHidden` and goes back to the grid at once; the game has no tile there, so the prepared flight is
  cancelled and the keyboard goes to the neighbour that took its place, as after hiding from the menu; an emptied view
  is announced as from the menu. **Unhide** (from the Hidden view) keeps the page, and the button turns to Hide.
- **Remove** is the window's own `Remove`: the same question, Cancel the default. Once the game is removed, `Opened`
  turns null in the library's look, the page goes, and the grid comes back as from Back: at its offset, the keyboard
  on the neighbour. A running game is not removed: the page's own warning bar (`GamePage.RemoveFailedBar`) gives the
  grid's message, and the keyboard stays on Remove. Whether the page is the place to say it is decided once the
  question is answered (Back still works while it is asked).
- **Not installed**: Play disabled, and "Not installed" (the tile's label) under the row in secondary text. Opening the
  page then puts the keyboard on the first action (`FocusFirstAction`, which was `FocusPlay`); so do coming back from a
  launch and closing a bar with its button.
- **The way back** is `GoBack` (prepare the flight, close) and `BackToGrid(opened)`: the offset back, the opened game
  selected again if it is in the view, and the flight only into its own tile.
- **The double-click**: the tiles of the first row lie under the action row by their top few epx. A second press that
  lands on Favorite, Hide or Remove belongs to the double-click: the game starts as before, and the button lets the
  press go (its pointer capture is released), so it is not clicked. Play keeps its rule from ticket 01.
- **`LibraryViewModel.Opened`** is seen to clear on screen by Remove: nothing but the library's look sets it to null
  there, and the page goes with it. Hiding does not clear it that way: `Opened` follows a game out of its view (ticket
  01), which is what keeps the page when unhiding in the Hidden view or unmarking in Favorites; Hide leaves the page
  through Back.

**How it was checked**

A copy of the 5,000-game test library, its Steam folder pointed at the copy's made-up Steam. Changed in the copy: one
game renamed "Aardvark Charmap", its executable `C:\Windows\System32\charmap.exe` (the stand-in for a running game);
and the made-up Steam given a library folder with one app manifest ("Wandering Lantern", an invented app id) and that
app's cover in its own picture cache, so no cover was asked of the network. The first start found the game installed
and copied its cover from the cache; the manifest was then taken away, and the next start marked it not installed.
The published Release build, started by a PowerShell script with `--data-folder`, window 2000 × 1250 px at 150 %; the
same script sent the input (`SendInput`), read names, states and focus through UI Automation, counted launches in the
day's log, read the copy's database, and took a screenshot of each step (kept outside the repository). The Steam game
was reached by the keyboard only: no click, no Enter, no Play.

| Done | Seen |
|---|---|
| Click on a tile | the page; Play, "Add to favorites", "Hide", "Remove from library", named so; the keyboard on Play |
| Tab from Play, four times; Shift+Tab | Add to favorites, Hide, Remove from library, then the pane's Back (with a bar open, its Close before Back); back to Play |
| Add to favorites; Alt+Left | "Remove from favorites" with the crossed star, the keyboard still on it; favorite set in the database; the grid: the tile with its star, named "…, favorite" |
| Remove from favorites; Alt+Left | "Add to favorites"; the tile without the star |
| Hide | the grid at once, 5,000 games to 4,999; the keyboard on the neighbour; hidden set |
| The Hidden view: the game's page, Unhide; Alt+Left | the page stays, the button says Hide; hidden cleared; back: the Hidden view, "Games: 0", "No hidden games." |
| Play on a game whose executable is missing | the page's bar "Could not start Ancient Canyon: its executable file was not found."; one launch in the log; the keyboard on Play. The bar's close button: the bar goes, the keyboard on Play |
| Remove from library; Esc | the menu's question ("Remove Ancient Canyon from the library?", Cancel focused); Esc: nothing removed, the keyboard back on Remove |
| Remove from library; Remove | the grid, the page gone with `Opened`; one game fewer; the keyboard on the neighbour; the game gone from the database |
| Aardvark Charmap: Play; the window brought back | Character Map started, the launcher minimized; back: the keyboard on Play |
| Remove from library; Remove, Character Map still open | the page's bar "Could not remove Aardvark Charmap: it is running. Close the game, then remove it."; the game still in the library; the keyboard on Remove |
| Character Map closed; Remove again | removed; the grid; the keyboard on the neighbour |
| Steam view, Show not installed, Tab to the tile, Space | the page: "Steam · Not played yet", Play disabled and left out of Tab, "Not installed" under the row, no Remove; the keyboard on Add to favorites; Tab: Hide, then Back; no launch; Space's release did not mark it a favorite |
| A double-click on the top edge of a first-row tile whose second press lands on Add to favorites, and on Remove from library | one launch each (the page's bar); the favorite mark unchanged; no question asked |
| Russian, window 1300 px and 900 px wide | «Играть», «Добавить в избранное», «Скрыть», «Удалить из библиотеки»; the row in two lines (three and one, two and two); the same Tab order |

**Benchmark** (ticket 14's switches, in one sitting: the published Release builds of `e1bc9b2` and of this branch,
six rounds per switch, the two builds alternating and their order swapped each round; 24 runs, all `ok`, none
preparing its library). Median, with the worst in brackets:

| | first frame, ms | grid ready, ms | longest frame, ms | frames over 33 ms | longest frame while looking, ms |
|---|---|---|---|---|---|
| `--benchmark`, before | 362 (789) | — | 12.9 (14.3) | 0 (0) | 24.3 (28.2) |
| `--benchmark`, after | 363.5 (374) | — | 12.85 (13.0) | 0 (0) | 24.2 (33.6) |
| `--benchmark-steam`, before | 335.5 (337) | 479 (514) | 18.7 (18.8) | 0 (0) | — |
| `--benchmark-steam`, after | 335 (339) | 474.5 (480) | 18.7 (18.8) | 0 (0) | — |

Within v1's acceptance (first frame within 1 s, no frame over 33 ms) and no different from before: the benchmark never
opens a page. The worst first frame is the sitting's first run. One run after had one frame of 33.6 ms in the second
scroll, the one that looks at the library while it moves (not an acceptance figure; nothing in this change runs
there); four more rounds of `--benchmark` right after, alternating as before, had that scroll's longest frame at
22.5–24.0 ms after and 23.8–24.7 ms before, none over 33 ms.

**Left over**

- Once, in the first run of a new build, a single click on a tile was followed by one launch from the page (its bar
  and one line in the log). It was not seen again in 42 single clicks, on fresh and on warm starts. The machine was in
  use at the time (a later run lost the foreground to another window), so a key press reaching the focused Play is
  the likely cause; that is not proven.
- In that later run the launcher did not come to the front, and the script's Space and three Tabs went to an open
  Explorer window: focus moved there, nothing was opened. The script now withholds keys unless the launcher is in
  front, and clicks unless it is the window under the point.
- Narrator was not listened to; light theme, high contrast and 100 % scale were not looked at (ticket 06's pass).
- Ticket 04's Details rows will lie under the lower part of the first row of tiles: a second press of a double-click
  that lands in a text field would start the game and leave the field focused. The release of a pressed button here
  does not cover fields.
