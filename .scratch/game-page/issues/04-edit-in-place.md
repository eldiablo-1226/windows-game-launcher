# 04 — Edit a manual game in place

Status: done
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
- From ticket 03: the Details rows lie under the lower part of the grid's first row of tiles. The second press of a
  double-click that opened the page can land in a text field: the game starts (right) and the field takes the focus
  and the caret (wrong). Ticket 03 lets a pressed button go in that case (`GamePage.Page_PointerPressed`); fields
  need the same, so that a double-click only starts the game.

## Acceptance criteria

- [x] By hand: each of the five fields saves on its own and survives a restart of the app.
- [ ] By hand: an empty name, a missing working folder and an executable already in the library are each refused at their field, announced by Narrator, and leave the game as it was; Esc restores the field. *(Refused at their field, the game unchanged, Esc restores: checked. The announcement was read through UI Automation, the source Narrator reads: one live-region event per refusal from the message, which the field names as its description; nobody listened to Narrator — see Comments.)*
- [x] By hand: changing the cover or the name updates the header at once; "Use the icon" shows the executable's icon.
- [x] By hand: the context menu has no Edit; Add game still adds through the dialog.
- [x] By hand: a double-click on a first-row tile whose second press lands on a Details field starts the game once and leaves no field focused.
- [x] `dotnet test` passes. *(196 tests. No call was added to Core: each field is saved through the existing `EditGame`.)*

## Notes

- Core's `EditManualGame` takes the game's own `Cover` to keep it, another picture to copy, or null for the icon (ticket 12 of v1, Comments).
- Ground rules as in ticket 01.

## Comments

### 2026-12-12 — implemented on branch `ai/awesome-turing-0d2b38`

A game added by hand is changed on its page now: a Details section under the header holds what the Edit dialog
held, and each detail is saved as the player goes. The menu's Edit and the dialog's editing branch are gone. Checked
on the published Release build. Core is unchanged (each detail goes through the existing `EditGame`); no new test
(196 tests, green).

**What exists now**

- **Details**: a level-2 heading "Details" and five rows in the settings page's card style (`Card`, moved from the
  settings page into `App.xaml` and shared): what each is on the left, its control on the right, at most 400 epx wide;
  the section is at most 1,000 epx wide. Rows: **Name**; **Cover** (a 48 × 72 preview in a tile's shape, "Choose
  image", "Use the icon"); **Executable file** (read only, Browse); **Launch arguments** (placeholder "None");
  **Working folder** (placeholder "The folder of the executable file", Browse). Collapsed for a Steam game.
- **Saving**: a text field is saved when the keyboard leaves it or on Enter; a path when it is picked (even one tried
  before); "Use the icon" at once; a picked picture once the preview has shown it. Each save is
  `GamePage.SaveDetails(game, wanted)`: the window calls `ViewModel.EditGame` with this detail's new value and every
  other one as saved (`with` on `Game`). On success the field shows the value as the library keeps it (a name without
  spaces around it), the header follows through `Opened`, and a bar that named the game as it was closes, as after
  the dialog. Back, Alt+Left and the mouse's back button save a field still being typed in (`GamePage.SaveFields` in
  `GoBack`).
- **Refusals**: the existing message (`GameFailure_*`) under the field it is about, in `FieldError` (moved from the
  dialog into `App.xaml`: critical colour, wraps, assertive live region). The message is the field's `DescribedBy`, and
  the page raises `LiveRegionChanged` on it. The library is unchanged; the typed text stays. Text that was refused is
  not tried or said again until it changes (the field's `Tag` holds the text last saved or tried). Esc anywhere in the
  row (the field or its Browse) puts back the saved value and takes the message away. A refused executable is said at
  the Executable row; a refused name at Name; a missing folder at Working folder.
- **Cover**: a picture that cannot be read is not saved: the preview goes back to the saved cover and the page's
  warning bar says "This file cannot be shown as a cover." (the dialog's string). A picture WinUI can show but the
  library will not take (over its size limits) becomes the icon, as Core does; the same bar says so. "Use the icon" is
  disabled while the cover is the icon; pressing it moves the keyboard to "Choose image".
- **Alt+Left in a field**: a text field with text in it takes Alt+Left as Left, so the window's accelerator never heard
  it. The window now handles it in the page's `PreviewKeyDown` when it comes from a text field.
- **The double-click**: a second press that lands in a Details field has its pointer capture released, as a button's
  is since ticket 03, and if a field took the keyboard it goes to the first action. Only the game starts.
- **Gone**: the menu's Edit (`EditItem`, `Edit_Click`, the window's `Edit`), the dialog's `editing` parameter and its
  executable Browse, and the strings `EditGameDialog_Title`, `EditGameDialog_Save`, `EditMenuItem.Text`. New strings,
  in English and Russian: the heading, the five row titles, "Use the icon", the two placeholders.

**How it was checked**

A copy of the 5,000-game test library, its Steam folder pointed at the copy's made-up Steam; in the copy, one game's
executable set to a copy of `charmap.exe` in the scratchpad (never started), and next to it two more copies, a folder,
a PNG and a file of garbage with a `.png` name, the only files the pickers were driven to. The published Release
build, started by a PowerShell script with `--data-folder`, window 2000 × 1250 px at 150 %; the same script sent the
input, typed paths into the launcher's own pickers, read names, values, focus and UI Automation events
(`LiveRegionChanged`, `Notification`), counted launches in the day's log, read the copy's database, and took a
screenshot of each step (kept outside the repository). A fresh copy for each scenario.

| Done | Seen |
|---|---|
| Click on a manual game's tile | "Details" and the five rows, filled in with the saved values. Tab from Play: Add to favorites, Hide, Remove from library, Name, Choose image, Use the icon, Executable file, Choose the executable file, Launch arguments, Working folder, Choose the working folder, then Back |
| Name retyped, Enter | saved; the header's name at once; the keyboard stays in the field |
| Name retyped, Esc | the saved name back; nothing saved |
| Name emptied, Enter | "Enter a name." under the field, one live-region event; the database unchanged. Tab away: the field stays empty, nothing said again. Esc: the saved name, the message gone |
| "  Spaced Name  ", Tab | saved as "Spaced Name"; the field shows it so |
| Launch arguments `-windowed "two words" %TEMP%`, Tab | saved as typed |
| Working folder `C:\nope\missing`, Enter; then `relative\folder`, Tab | refused each time with the folder message, said each time; the database unchanged. Esc: empty again |
| Working folder: an existing folder typed; then another picked with Browse | each saved |
| Executable: Browse, the file another game uses | "Another game in the library already uses this file." under the row, said; the field shows the picked path; Esc on Browse: the saved path back |
| Executable: Browse, a file no game uses | saved |
| Cover: Choose image, the garbage `.png` | the bar "This file cannot be shown as a cover." (a `Notification` event); the preview and the database unchanged |
| Cover: Choose image, the PNG | saved as a new file in the copy's covers; the header and the preview show it |
| Use the icon | `cover_is_icon` set; the header shows the executable's icon at its own size; the button disabled, the keyboard on Choose image; the picture's file deleted |
| The app restarted; the game found by search, Space | the name, cover, executable, arguments and folder as last saved |
| A tile's context menu | Play, Add to favorites, Hide, Remove from library: no Edit |
| Add game, an executable picked | the dialog "Add game", no Browse beside the executable; Add: 5,001 games, the new one with its icon |
| Double-click on two first-row tiles whose second press lands on the Name field | one launch each (the page's failure bar); the keyboard on Play; no field focused |
| A click on a tile, then a click on the Name field 700 ms later | no launch; the Name field focused, as a click should |
| Name typed, Alt+Left; Name typed, the mouse's back button | each saved; the grid, the keyboard on the renamed tile |
| Alt+Left from Name, Launch arguments, Executable file and Play | the grid each time (from a field with text, not before the fix above) |
| Steam view, Show not installed, Tab to a made-up not-installed Steam game, Space | the page without Details: no heading, no Name field; Play (disabled), Add to favorites, Hide. Alt+Left: its tile |
| Russian, window 1000 × 1150 px | «Сведения», «Название», «Обложка» (its two buttons in two lines), «Исполняемый файл», «Параметры запуска», «Рабочая папка»; «Введите название.» and the folder message wrapped under their fields; Esc put both back; the tile menu without «Изменить» |

**Benchmark** (ticket 14's switches, in one sitting: the published Release builds of `cfef87e` and of this branch,
six rounds per switch, the two builds alternating and their order swapped each round; 24 runs, all `ok`, none
preparing its library). Median, with the worst in brackets:

| | first frame, ms | grid ready, ms | longest frame, ms | frames over 33 ms | longest frame while looking, ms |
|---|---|---|---|---|---|
| `--benchmark`, before | 364 (670) | — | 12.85 (13.4) | 0 (0) | 24.55 (25.3) |
| `--benchmark`, after | 362 (369) | — | 12.65 (18.8) | 0 (0) | 24.55 (39.4) |
| `--benchmark-steam`, before | 336 (340) | 474 (511) | 18.75 (18.8) | 0 (0) | — |
| `--benchmark-steam`, after | 339 (379) | 475 (559) | 18.8 (18.9) | 0 (0) | — |

Within v1's acceptance (first frame within 1 s, no frame over 33 ms) and no different from before: the benchmark never
opens a page. The worst first frame is the sitting's first run. One run after had one frame of 39.4 ms in the second
scroll, the one that looks at the library while it moves (not an acceptance figure; as in ticket 03, nothing in this
change runs there); four more rounds of `--benchmark` right after, alternating as before, had that scroll's longest
frame at 22.6–24.4 ms after and 22.7–28.1 ms before, none over 33 ms. Memory after the scroll: 318–349 MB after,
318–328 MB before (medians 322 and 325 over all ten runs each).

**Left over**

- Narrator was not listened to: the refusals were read as UI Automation events (from the message, which the field
  names as its description). Light theme, high contrast and 100 % scale were not looked at (ticket 06's pass).
- Closing the window while a field is being typed in was not tried; the typed text is likely lost (no field loses
  the keyboard then).
- A saved working folder that has since gone makes every other detail's save refused, at the Working folder row (the
  library checks the whole set). The message there says what to do, but the player must fix the folder first.
- A picture WinUI shows but the library refuses for its size was not tried by hand.
- Seen, not of this ticket: after Add game, the keyboard went to the first tile, not the new one, whose tile (far
  down the sorted grid) was not yet made.
