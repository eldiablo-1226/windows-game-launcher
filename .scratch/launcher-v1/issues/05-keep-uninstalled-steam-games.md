# 05 — Keep uninstalled Steam games

Status: ready-for-agent
Blocked by: 04
Spec: `.scratch/launcher-v1/spec.md` — user stories 13, 14, 15

## What to build

Uninstalling a game in Steam never erases it from the library.

- Core: on refresh, a previously known Steam game that is no longer seen is marked not installed and is never
  deleted. Queries exclude not-installed games unless asked to include them. A game seen again becomes
  installed with the same identity, favorites flag and history. Launching a not-installed game returns a
  failure reason.
- App: a "show not installed" toggle, off by default. Not-installed tiles are visually distinct.

## Acceptance criteria

- [ ] Test: a game present in one refresh and absent in the next is still in the library, marked not installed, with its time played intact.
- [ ] Test: the default query omits it; the query that includes not-installed games returns it.
- [ ] Test: when it reappears it is installed again and its history is unchanged.
- [ ] Test: launching it while not installed fails with a reason and records nothing.
- [ ] By hand: the toggle shows and hides not-installed games, and they are recognizable at a glance.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
