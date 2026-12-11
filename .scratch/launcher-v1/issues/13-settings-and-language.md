# 13 — Settings page and interface language

Status: ready-for-agent
Blocked by: 03, 04
Spec: `.scratch/launcher-v1/spec.md` — user stories 17, 47, 48

## What to build

The player points the launcher at an unusual Steam installation and chooses the interface language.

- Core: settings for the Steam folder override and the interface language (system, English, Russian), stored
  in the library's database.
- App: a Settings entry in the navigation pane's footer and a settings page showing the detected Steam folder
  with an override (browse and clear), the language choice, a link to the log folder and the version. Changing
  the Steam folder triggers a refresh. The language applies after a restart, and the page says so.
- Go through every screen built so far and confirm that no user-visible string is hard-coded and that both
  languages are complete.

## Acceptance criteria

- [ ] Test: with an override set, Steam games are discovered from that folder instead of the detected one.
- [ ] Test: clearing the override returns to detection.
- [ ] Test: settings survive reopening the library.
- [ ] By hand: on an English Windows, choosing Russian and restarting shows the whole interface in Russian, and the reverse.
- [ ] By hand: no screen shows a string in the wrong language or a missing-resource placeholder.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
