# 15 — Empty state and accessibility pass

Status: ready-for-agent
Blocked by: 04, 11
Spec: `.scratch/launcher-v1/spec.md` — user stories 7, 49

## What to build

A first-time player knows what to do, and the launcher is usable without a mouse or with a screen reader.

- App: when the library is empty, the content area explains how to add a game and says whether Steam was
  found and where the launcher looked. An empty view of a non-empty library (no favorites yet, nothing matches
  the search) says so in one line.
- Every interactive control has an accessible name. Everything is reachable by keyboard: the navigation pane,
  search, sort, the grid, the context menu (Menu key or Shift+F10), dialogs and information bars, in a sensible
  tab order.

## Acceptance criteria

- [ ] Test: the library reports whether Steam was found and which folder was checked, so the empty state has something true to show.
- [ ] By hand: a fresh data folder on a machine without Steam shows the empty-state guidance.
- [ ] By hand: every action in the launcher can be completed with the keyboard alone.
- [ ] By hand: Narrator announces a meaningful name for every control, including grid tiles (game name and time played).
- [ ] By hand: Accessibility Insights' automated checks report no failures on the main window, the dialog and the settings page.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
