# 03 — Actions on the page

Status: ready-for-agent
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

- [ ] By hand: favorite, unfavorite, hide and unhide from the page change the game as the menu does, and the grid shows it on return.
- [ ] By hand: Remove asks first, removes, and returns to the grid; a running game is not removed and the page says why.
- [ ] By hand: a not-installed Steam game's page has Play disabled with its reason; a launch failure shows its bar on the page.
- [ ] By hand: every button has an accessible name and is reached by Tab in the order Play, Favorite, Hide, Remove.
- [ ] `dotnet test` passes.

## Notes

- Never start a real Steam game or open a real `steam://` link: check launch failures with a manual game whose executable is missing, and Steam states with the made-up Steam of the test data folder.
- Ground rules as in ticket 01.

## Comments
