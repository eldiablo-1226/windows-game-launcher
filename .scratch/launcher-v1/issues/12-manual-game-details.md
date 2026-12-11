# 12 — Manual game details: arguments, working folder, edit, remove

Status: ready-for-agent
Blocked by: 02
Spec: `.scratch/launcher-v1/spec.md` — user stories 21, 22, 25, 26, 27

## What to build

A manually added game can be configured, corrected and removed.

- Core: manual games carry launch arguments and a working folder that defaults to the executable's folder;
  both are used at launch. A manual game can be edited (name, executable, arguments, working folder, cover)
  and removed. Removing deletes the game and its sessions from the library and touches no files of the game.
- App: arguments and working folder fields in the Add game dialog; Edit and Remove in the right-click menu for
  manual games only. Edit reuses the dialog. Remove asks for confirmation and says that the recorded hours
  will be lost and the game's files stay.

## Acceptance criteria

- [ ] Test: a game launched with arguments and a custom working folder passes both to the process adapter; without a custom folder the executable's folder is used.
- [ ] Test: editing each field is reflected in queries and at launch, and keeps the game's time played.
- [ ] Test: removing a game removes it and its sessions; the executable on disk is untouched.
- [ ] Test: Steam games cannot be edited or removed this way.
- [ ] By hand: the dialog adds and edits; Remove asks first; the menu shows Edit and Remove only for manual games.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
