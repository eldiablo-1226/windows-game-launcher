# 01 — Open and leave the game page

Status: ready-for-agent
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

- [ ] By hand: click, tap and Space open the page; Enter and a double-click start the game (the double-click shows the page on the way).
- [ ] By hand: Back, Alt+Left and the mouse's back button return to the grid at the same scroll position, from the middle of a 5,000-game library, with focus on the game's tile.
- [ ] By hand: choosing another view in the pane or typing a search while the page shows returns to the grid in that view.
- [ ] By hand: a game without a cover and a game whose cover is an icon look right on the page.
- [ ] By hand: the page's name is heading level 1 and Narrator reads the header in order.
- [ ] `dotnet test` passes; the benchmark switch's figures stay within v1's acceptance.

## Notes

- Ground rules: Core does not change; behaviour tests, if any are needed, go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
- If a collapsed grid loses its scroll offset or rebuilds its containers, keep the library view in the tree with zero opacity and no hit testing while the page shows (design, Risks).
- Every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark switches.

## Comments
