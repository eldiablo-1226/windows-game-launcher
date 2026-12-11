# 11 — Favorites, hidden games and views

Status: ready-for-agent
Blocked by: 10
Spec: `.scratch/launcher-v1/spec.md` — user stories 31, 41, 42, 43, 44

## What to build

The player organizes the library and switches between views of it.

- Core: favorite and hidden flags on a game. Queries take a view: all, favorites, recent (games that have been
  played, newest first), hidden, or one source. Hidden games appear only in the hidden view.
- App: navigation entries for Favorites and Recent, a Sources group with Steam and Added manually, and Hidden.
  The right-click menu gains add to and remove from favorites, and hide and unhide.

## Acceptance criteria

- [ ] Test: a favorite appears in the favorites view and stays in the all view.
- [ ] Test: a hidden game disappears from every view except hidden, and returns when unhidden.
- [ ] Test: the recent view lists only played games, newest first.
- [ ] Test: each source view lists only that source's games.
- [ ] Test: the flags survive reopening the library and a Steam refresh.
- [ ] By hand: every navigation entry shows the right games, and the menu items toggle correctly.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
