# 08 — Covers for manually added games

Status: ready-for-agent
Blocked by: 01
Spec: `.scratch/launcher-v1/spec.md` — user stories 4, 23, 24

## What to build

A manually added game looks at home in the grid.

- Core: a manual game's cover is the image the player chose, copied into the data folder; when none was
  chosen, the executable's icon is extracted and stored; when that fails too, the game has no cover and the
  interface shows the placeholder.
- App: a cover picker in the Add game dialog. The grid shows covers with the technique from the prototype —
  one bitmap per realized tile, decoded at display size, with phased loading (text first, cover next). The
  snippet is in the spec.

## Acceptance criteria

- [ ] Test: a game added with an image has a cover file inside the data folder, and it survives deleting the original image.
- [ ] Test: a game added without an image gets a cover taken from its executable's icon.
- [ ] Test: a game whose executable has no icon has no cover and still queries normally.
- [ ] By hand: chosen covers and icon covers render in the grid, and scrolling stays smooth.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
