# 07 — After Add game, the keyboard goes to the new game's tile

Status: done
Blocked by: none
Spec: `.scratch/launcher-v1/spec.md` — Manually added games, Interface

## What to build

Older than the game page; found by game-page ticket 04 and confirmed by ticket 06. After a game is added with Add
game, the new game is selected, but the keyboard goes to the first tile of the grid instead of the new game's tile
whenever that tile is far down the sorted grid and not yet made (`MainWindow.AddGame_Click` calls `FocusSelected`,
which finds no container for the selected game and falls back to the grid).

- After Add game, the new game's tile is brought into view and takes the keyboard, wherever it lands in the grid.

## Acceptance criteria

- [x] By hand, on the 5,000-game test library: a game whose name sorts far down (for example one the dialog names
  "Microsoft® Windows® Operating System") is added; its tile is in view and has the keyboard; Enter launches it.
- [x] By hand: a game whose tile is already in view keeps today's behaviour (no scroll).

## Notes

- Seen on 2026-12-12 with the published Release build: `charmap.exe` copied as `zzz-last.exe` and added with the
  suggested name; UI Automation reported the keyboard on "Aa Red Poster", the first tile.
- Likely a few lines: scroll the selected game into view (`GamesGrid.ScrollIntoView`) and lay the grid out before
  focusing, as `BackToGrid` does.

## Comments

### 2026-12-12 — fixed on branch `ai/hopeful-hamilton-557d24`

`MainWindow.AddGame_Click` now lays the grid out, calls `GamesGrid.ScrollIntoView` on the selected game and lays the
grid out again before `FocusSelected`. `ScrollIntoView` moves the grid the least way, so a tile already wholly in view
does not scroll. Core is unchanged. The Release build has 0 warnings, and the 200 tests pass.

Checked with the published Release build, by UI Automation and screenshots, on a fresh copy of the 5,000-game test
library. Each step ran once on the old build (`fd0037b`) and once on the fixed build:

| Step | Before (`fd0037b`) | After |
|---|---|---|
| Add "Ab Added Near" (first row) | keyboard on its tile, grid 0 % → 0 % | same |
| Add `charmap.exe` with the suggested name "Microsoft® Windows® Operating System" (a third of the way down the 5,002 games) | grid 0 % → 0 %, keyboard on the grid's last-focused tile ("Ab Added Near") | grid 0 % → 33.3 %, the tile wholly in view at the bottom edge, with the keyboard |
| Enter after that | not pressed: the keyboard was not on the new tile | the log says `Launched`, and the copy of Character Map ran (closed again by the script) |
| Grid scrolled to 60 %, add "Stellar Voyage II 2" next to the visible "Stellar Voyage II" | keyboard on its tile, grid 60 % → 60 % | same |

- On the old build, the fallback `GamesGrid.Focus` gives the keyboard to the tile the grid last had focused, not
  always the first tile. "Aa Red Poster" only got it in the first report because nothing else had been focused yet.
- A renamed copy of `charmap.exe` (such as `zzz-last.exe`) quits at once, because Windows looks for its language
  resource under the new name. To see a launched game stay running, copy `charmap.exe` under its own name into a
  folder with `en-US\charmap.exe.mui` beside it.
