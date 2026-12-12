# 04 — Edit a manual game in place

Status: ready-for-agent
Blocked by: 01
Spec: `.scratch/game-page/spec.md` — user stories 20, 21, 22, 23, 24, 26
Design: `.scratch/game-page/design.md` — Layout, Editing a manual game in place, Accessibility

## What to build

The page's Details section takes over from the "Edit" dialog.

- Details, for manual games only, in the card rows of the settings page: Name, Cover (preview, Choose…, Use the
  icon), Executable (Choose…), Launch arguments, Working folder (Choose…; empty means the executable's folder).
- Saving: a text field on losing focus or Enter; a picker when something is picked; "Use the icon" at once. Each
  save calls `EditGame` with the other fields' saved values and this field's new one; the header follows the game
  the library returns.
- A refusal shows its existing message under its field, linked with `DescribedBy` and announced as a live region;
  the saved value stays in the library and the typed text in the field. Esc puts back the saved value.
- A picture that cannot be read is not saved, and the page says so.
- "Edit" leaves the context menu; `GameDialog` keeps adding only, its editing branch removed.
- Steam games have no Details section.

## Acceptance criteria

- [ ] By hand: each of the five fields saves on its own and survives a restart of the app.
- [ ] By hand: an empty name, a missing working folder and an executable already in the library are each refused at their field, announced by Narrator, and leave the game as it was; Esc restores the field.
- [ ] By hand: changing the cover or the name updates the header at once; "Use the icon" shows the executable's icon.
- [ ] By hand: the context menu has no Edit; Add game still adds through the dialog.
- [ ] `dotnet test` passes. If a single-field edit call is added to Core instead, it has behaviour tests through the library interface (a refusal keeps the saved value; an accepted change survives reopening).

## Notes

- Core's `EditManualGame` takes the game's own `Cover` to keep it, another picture to copy, or null for the icon (ticket 12 of v1, Comments).
- Ground rules as in ticket 01.

## Comments
