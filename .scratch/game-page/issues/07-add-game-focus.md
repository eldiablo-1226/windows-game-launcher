# 07 — After Add game, the keyboard goes to the new game's tile

Status: needs-triage
Blocked by: none
Spec: `.scratch/launcher-v1/spec.md` — Manually added games, Interface

## What to build

Older than the game page; found by game-page ticket 04 and confirmed by ticket 06. After a game is added with Add
game, the new game is selected, but the keyboard goes to the first tile of the grid instead of the new game's tile
whenever that tile is far down the sorted grid and not yet made (`MainWindow.AddGame_Click` calls `FocusSelected`,
which finds no container for the selected game and falls back to the grid).

- After Add game, the new game's tile is brought into view and takes the keyboard, wherever it lands in the grid.

## Acceptance criteria

- [ ] By hand, on the 5,000-game test library: a game whose name sorts far down (for example one the dialog names
  "Microsoft® Windows® Operating System") is added; its tile is in view and has the keyboard; Enter launches it.
- [ ] By hand: a game whose tile is already in view keeps today's behaviour (no scroll).

## Notes

- Seen on 2026-12-12 with the published Release build: `charmap.exe` copied as `zzz-last.exe` and added with the
  suggested name; UI Automation reported the keyboard on "Aa Red Poster", the first tile.
- Likely a few lines: scroll the selected game into view (`GamesGrid.ScrollIntoView`) and lay the grid out before
  focusing, as `BackToGrid` does.

## Comments
