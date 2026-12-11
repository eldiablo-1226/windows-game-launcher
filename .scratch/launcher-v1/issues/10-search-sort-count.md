# 10 — Search, sort and game count

Status: ready-for-agent
Blocked by: 02
Spec: `.scratch/launcher-v1/spec.md` — user stories 6, 39, 40

## What to build

The player finds a game in a large library in seconds.

- Core: queries accept search text (case-insensitive match anywhere in the name) and a sort order — by name,
  by last played, or by time played. Games never played come last in the last two orders.
- App: the search box in the navigation pane filters as the player types, a sort selector sits above the
  grid, and the view title shows how many games the current view contains.

## Acceptance criteria

- [ ] Test: search matches regardless of case and position in the name; an empty search returns everything.
- [ ] Test: each of the three sort orders returns the expected sequence, with never-played games last where it applies.
- [ ] Test: search and sort combine.
- [ ] By hand: typing filters the grid immediately with 5,000 games; the count follows the filter.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
