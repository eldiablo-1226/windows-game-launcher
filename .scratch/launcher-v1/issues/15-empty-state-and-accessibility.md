# 15 — Empty state and accessibility pass

Status: done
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

- [x] Test: the library reports whether Steam was found and which folder was checked, so the empty state has something true to show.
- [ ] By hand: a fresh data folder on a machine without Steam shows the empty-state guidance. *(Checked on the published build with fresh data folders whose Steam folder was set to a folder with no Steam in it, and to a made-up Steam with no games, in both languages. A machine whose registry knows no Steam was not available: its line, "Steam was not found on this PC.", was not seen on screen — see Comments.)*
- [x] By hand: every action in the launcher can be completed with the keyboard alone. *(Real key presses sent by a script to the published build; the table is in Comments.)*
- [ ] By hand: Narrator announces a meaningful name for every control, including grid tiles (game name and time played). *(The names and the announcements were read through UI Automation, the same source Narrator reads; nobody listened. Instructions for a person are in Comments.)*
- [ ] By hand: Accessibility Insights' automated checks report no failures on the main window, the dialog and the settings page. *(Not installed on this machine and not to be downloaded here. A UI Automation script made the first of its checks on every screen — see Comments; running the tool itself is left to a person.)*

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-12 — implemented on branch `feat/15-empty-state-and-accessibility`

**What exists now**

- **Core.** `Library.SteamFolder` is public: the folder a refresh looks for Steam in now (the override, else the
  detected folder; null when there is neither). With `SteamFound` and `SteamFolderOverride` the three cases are
  told apart: Steam found (with no games, when the Steam view is empty), Steam not found where detection pointed (or
  nowhere to look), and a folder the player chose without Steam in it. That is the answer to the open point of
  ticket 04 ("a refresh does not say whether Steam was found at all"): the library says it, the refresh result is
  unchanged.
- **Empty states** (App). The grid is folded away while its view is empty, and in its place:
  - a library with no game at all: the heading "The library is empty", "Add a game by choosing its executable
    file. Installed Steam games appear here on their own.", an accent **Add game** button, and one line about Steam:
    "Steam was found in {folder}, with no games installed." / "Steam was not found in {folder}." / "Steam was not
    found in the folder you chose, {folder}." / "Steam was not found on this PC.", with the link **Choose the Steam
    folder in Settings** when Steam was not found (it opens the settings with the keyboard on Choose folder). The
    guidance waits for the first refresh to finish, so a new library with Steam games never flashes it; the Steam
    line is left out while the refresh-failure bar explains what went wrong.
  - an empty view of a library with games, one line: no match for the search (`No games match "{0}".`), only
    games that are not installed ("None of the games here is installed. To see them, turn on Show not
    installed."), every game hidden, no favorites yet, no games played yet, no hidden games, no games added
    manually, and for the Steam view the Steam line (with the link) or "No Steam games."
  - System typography and theme brushes only; no picture. 21 new strings, each in English and Russian.
- **Narrow window** (defect 1). The commands are a system `CommandBar` on a line of their own under the title:
  Add game, Refresh, **Sort** (a button with a menu of three radio items, as Explorer's Sort) and **Show not
  installed** (an `AppBarToggleButton`; the `ToggleSwitch` and the `ComboBox` are gone). What does not fit moves
  into the bar's "…" menu, last command first. The title and count keep their own line. The navigation pane folds
  by `NavigationView`'s own rules (it was fixed to `Left`): open beside the content from 1008 px, a strip of icons
  from 641, behind its button below; in that last mode the titles move clear of the button. The window keeps at
  least 500 × 500 effective pixels (`OverlappedPresenter.PreferredMinimum*`, scaled by the display, renewed when
  the scale changes).
- **Keyboard and focus.**
  - Defect 2: back from being minimized by a launch, the keyboard is on the game's tile; when the game ends while
    the window is in front, the update that remakes the tile with the new time keeps the keyboard on it (that was
    the second half of the defect). Any update the library itself announces does the same.
  - Defect 3: a view emptied by the player's own change gives the keyboard to the view's item in the pane (or to
    the empty library's Add game button), and the empty line is announced.
  - Defect 4: a launch or removal failure bar is about one game; editing (saving) or removing that game closes
    it. A bar shown again over itself is closed and reopened, so a screen reader hears it again. Closing any bar
    with its own button puts the keyboard back on the grid.
  - The keyboard starts on the first tile (it started on the pane's button, the same trap as defect 2), and
    Enter launches the tile the keyboard is on, which becomes the selection.
  - Ctrl+F lives on the window's root (it was on the search box, which a folded pane hides) and opens a folded
    pane first. Enter in the search box takes the keyboard to the results.
  - After Add game the new game is selected and its tile has the keyboard (the empty library's button that
    opened the dialog is gone by then).
- **Screen reader.**
  - A tile's name: "{name}, {time played}[, favorite][, not installed]".
  - The grid is named by the view's title; the title is a level-1 heading, the empty library's heading level 2.
  - The count, or the reason for an empty view, is announced (UI Automation notification, "most recent" so that
    fast typing is not read out letter by letter) after each search keystroke, the not-installed switch and a view
    switch, without moving the keyboard. Info bars announce themselves: WinUI's `InfoBar` raises its own
    notification when it opens ("Error icon  Could not start …").
  - An open menu is named after what it acts on: the game, or "Sort".
  - In high contrast a not-installed tile is not dimmed (the label says it); every colour of the launcher's own
    marks is a theme brush with a high-contrast version (checked in the markup: no literal colour anywhere).
- `dotnet build` and `dotnet publish -c Release` with `-p:Platform=x64`: no warnings. `dotnet test`: 188 pass (the
  185 from before and 3 new).

**Tests** (`tests/GameLauncher.Tests/SteamTests.cs`, through the Core interface, real SQLite, Steam as a folder
tree the test writes)

- `Steam_that_is_found_with_no_games_is_reported_with_the_folder_it_is_in`
- `Steam_that_is_not_found_is_reported_with_the_folder_that_was_looked_in`
- `A_chosen_folder_without_Steam_is_reported_as_the_folder_looked_in_and_the_detected_one_is_not`
- With `SteamFolder` made to ignore the override, 6 tests failed (the third of these and 5 from ticket 13). A
  machine with no Steam in the registry cannot be written as a test: detection with no folder given reads the
  real registry.

**Checked by hand** (the published build. The display of this machine is now at **100 %** (96 DPI, 2868 × 1320),
not the 150 % earlier tickets had, so effective and physical pixels are the same here. Windows in English and
dark. Every start had `--data-folder` with a fresh folder under the agent's temporary folder, seeded before the
first start with the Steam folder set to a made-up Steam (four invented games), a made-up Steam with no games, or
a folder with no Steam in it; the manual games were made-up stand-ins, and the only one ever launched was the probe
from ticket 12, a program that writes its command line and waits for a stop file. No `steam://` link, no real
game, Reset never pressed; `%LOCALAPPDATA%\GameLauncher` was not opened, listed or written. Screens read through UI
Automation, real key presses, screenshots looked at.)

- **Empty library**, English with a made-up Steam without games: the heading, the hint, Add game, "Steam was found
  in …\steam-empty, with no games installed.", no link; the keyboard starts on Add game. Russian with a folder
  without Steam: «Библиотека пуста», «Добавьте игру, выбрав её исполняемый файл. Установленные игры Steam
  появляются здесь сами.», «Добавить игру», «Steam не найден в выбранной вами папке …\steam-none.», and the link
  «Выбрать папку Steam в параметрах»: Tab to it, Enter, the settings page with the keyboard on «Выбрать папку
  Steam». The Steam view of an empty library shows the same guidance. Adding a game from the empty state's button
  (picker, dialog, Enter): the guidance is gone, the new tile is selected and has the keyboard.
- **Empty views** of a library with games, in both languages: Favorites, Recent, Hidden, Steam (Steam not found:
  the line and the link), a search with no match, and the Steam view after the Steam folder was changed to one
  without games (four games marked not installed): "None of the games here is installed…"; Space on Show not
  installed showed the four, dimmed and named "…, not installed"; off again, the line again. Not seen on screen:
  "Every game in the library is hidden." and "No games added manually."; they come from the same code path.
- **Widths** (defect 1), Russian, the view «Добавленные вручную» (the longest title):
  - 1200 px: pane open beside the content; «Добавленные вручную  Игр: 3» whole; «Добавить игру», «Обновить»,
    «Сортировка», «Показывать неустановленные» in one row, no "…".
  - 800 px: pane as a strip of icons; title and count whole; all four commands in the row.
  - 500 px: pane behind its button, the title clear of it (button ends at 52 px, title starts at 64 px); title and
    count whole; three commands and "…"; «Показывать неустановленные» inside "…", reached with Tab, Enter, and
    toggled with Enter.
  - Asked for 300 × 300, the window stayed at 500 × 500.
  - English, empty library: the same at 1200, 800 and 500 ("Show not installed" in "…" at 500).
  - Before this ticket, at 800 px in Russian the end of the command row was cut off by the window's edge.
- **Defect 2**: Enter on the probe → minimized; window brought back while it ran → the keyboard on its tile; stop
  file → session closed and tile remade with the new time → still on its tile (before the fix: the pane's "Close
  Navigation" button). Again with the game ending while the window was down: back on the tile, and Enter started
  it again.
- **Defect 3**: Hide on a tile (Shift+F10, Down, Enter) → the next tile has the keyboard; in Hidden, Unhide on
  the only game → the keyboard on the "Hidden" item, "No hidden games." announced. The same at 800 px (pane as a
  strip of icons): on the "Hidden" item; at 500 px (pane folded behind its button): on Add game, the first command.
- **Defect 4**: a game whose executable was moved away → Enter → "Could not start Quiet Harbor (test): its
  executable file was not found." (announced by the bar). Renamed through Edit → the bar closed. Failed again →
  bar with the new name; its Close button with the keyboard → the keyboard back on the tile. Failed again, then
  Remove from library → the bar closed, the neighbour has the keyboard. The crash bar (after `--crash`) closed
  with the keyboard → back on the tile.
- **Announcements**, caught as UI Automation notification events: "Games: 2" after typing "q"; `No games match
  "qz".` and `No games match "qzz".` while typing on; "Games: 7" after clearing; the empty line or the count at each
  view switch; "Games: 4" after the not-installed switch; the bars' own "Error icon  Could not start …" and
  "InfoBar dismissed". The keyboard stayed in the search box throughout.
- **UI Automation audit** (the first checks Accessibility Insights makes): every element that is interactive or
  keyboard-focusable has a name and a control type; no focusable element of type pane, group, custom or text;
  names repeated on one screen listed. Clean: the empty library (both languages), the library with games, the tile
  menu, the sort menu, the "…" menu, the Add game dialog, the Edit game dialog, the settings page. Found and
  fixed on the way: the open menus had no name. Allowed and kept: "Add game" twice on the empty library (the
  command and the empty state's button do the same thing) and "Close" twice while a bar is open (the window's
  caption button and the bar's own, both named by Windows and WinUI).
- **Strings**: ticket 13's audit script (with the `GameFailure_` and `Empty_` prefixes mapped to their enums):
  116 keys in each language, none in only one, the same placeholders, a resource for every `x:Uid`, none unused,
  no text in the markup. "TileName_TimePlayed" is `{0}, {1}` in both.

**The keyboard, action by action** (each row done with real key presses on the published build, except where
noted)

| Action | Keyboard |
|---|---|
| Move between the parts of the window | Tab / Shift+Tab: pane button → search box → the selected view in the pane → Settings → Add game → Refresh → Sort → Show not installed → each open bar's link and Close → the grid (or the empty state's button and link) → back to the pane button |
| Search | Ctrl+F from anywhere (a folded pane opens first), then type; the count or the empty line is announced |
| Go from the search to the results | Enter in the box: the selected game if it was found, else the first |
| Clear the search | Ctrl+A, Backspace in the box |
| Switch view | Up/Down among the pane's items, then Enter or Space |
| Open or close the pane in a narrow window | Tab to its button, Enter; the keyboard lands in the search box |
| Settings | the pane's Settings item, Enter; then Tab: Choose folder, Reset, the language box (Up/Down), the log folder link |
| Move in the grid | arrows (the selection follows); Ctrl+arrows move the keyboard alone |
| Launch | Enter on a tile (at start the first tile has the keyboard) |
| Tile menu: favorite, hide, unhide, edit, remove | Menu key or Shift+F10, Up/Down, Enter; Esc closes it and the keyboard is back on the tile |
| Sort | Tab to Sort, Enter, Up/Down, Enter |
| Show not installed | Tab to it, Space or Enter |
| Refresh | Tab to it, Enter |
| Add game | Tab to Add game (or the empty library's button), Enter; Windows' file dialog; then the game dialog |
| Commands that do not fit | Tab to "…", Enter, Up/Down, Enter |
| Game dialog | Tab through Name, Executable file, Choose the executable file (editing), Launch arguments, Working folder, Choose the working folder, Choose image, (Remove), Add/Save, Cancel; Enter saves, Esc cancels |
| Remove confirmation | Enter or Esc cancels (the default); Tab to Remove, Enter |
| Close an information bar | Tab to its Close, Enter or Space; the keyboard returns to the grid |
| From an empty library without Steam to the folder setting | Tab to the link, Enter: the keyboard is on Choose folder |
| Back to the launcher after starting a game | Alt+Tab or the taskbar; the keyboard is on the game's tile |
| Close the window | Alt+F4 |

Not pressed here: Alt+F4 and Alt+Tab (the script closed the window and brought it to the front through Windows
calls), Home/End in the grid, the log folder links (they open Explorer; the handler is ticket 13's), Reset (it
goes back to the real Steam).

**Left for a human to check**

- **Narrator, by ear** (Ctrl+Win+Enter turns it on and off). Start the launcher; Tab through the window and
  listen for a name and a role on every stop; on a tile, the name, the time played, and "favorite" / "not
  installed" where they apply. Type in the search: the count should be read while the keyboard stays in the box,
  and "No games match …" when nothing matches. Open a tile's menu (Shift+F10): its name is the game's. Make a
  launch fail (a game whose file was moved): the bar should be read without the keyboard moving. Unhide the last
  hidden game in Hidden: "No hidden games." and the Hidden item. Repeat in Russian.
- **Accessibility Insights for Windows** (https://accessibilityinsights.io, free, from Microsoft): FastPass on
  the main window (library with games, and an empty library), on the Add game dialog and on the settings page;
  expect no failures. The menus' names and the duplicate names above are what a UI Automation script could not
  judge for it.
- **High contrast**: Settings → Accessibility → Contrast themes, any theme. The favorite star, the "Not installed"
  label, the empty states, the bars and the focus rectangles should follow the theme; a not-installed tile should
  not be dimmed.
- **Light theme**, and **a display scale above 100 %**: the minimum size should stay 500 × 500 effective pixels
  (Microsoft's reference does not say whether `PreferredMinimumWidth` counts physical or effective pixels; the code
  assumes physical and scales, which cannot be told apart at 100 %).
- **A PC without Steam** (nothing in the registry): the empty library should say "Steam was not found on this PC."
  with the settings link.
- A real mouse and keyboard for a few minutes, and your own library on its next start.

**Decided here — veto freely**

- The commands always sit on their own line under the title, at every width, rather than beside it when there
  is room: in Russian the title and the four commands need about 1,350 px, so a "beside" layout would still need
  a second arrangement below that, and the bar needs the row's width to know what fits.
- Sort is a button with a menu, as Explorer's; the order in force shows as the menu's check mark, not on the
  button. The not-installed switch is a toggle button with the system's filter glyph (E71C); in the "…" menu it
  shows a check mark.
- The navigation pane folds at the control's own thresholds (1008 and 641 px); the minimum window is 500 × 500.
- The empty library's guidance waits for the first refresh; until then a new library shows only "Games: 0".
- The empty library's Steam line is left out while a refresh-failure bar is open (the two would contradict each
  other); the Steam view then says "No Steam games."
- An empty view says why in one line, and the search's own line wins over the view's only when the view has
  games: a search typed in an empty Favorites says "No favorites yet…".
- The keyboard starts on the first tile, and Enter launches the tile the keyboard is on. In an emptied view the
  keyboard goes to the view's item in the pane (in a pane folded behind its button, to the commands).
- A failure bar closes when the player edits or removes the game it names. A name changed by Steam itself does not
  close it (rare; not done).
- Announcements are UI Automation notifications raised by the count's text, "most recent" processing; the count
  is not a live region, which would be read on every change.
- The duplicate "Add game" on an empty library is kept: both do the same.
- Not dimmed in high contrast: `AccessibilitySettings.HighContrast` is read when a tile is made, so switching
  contrast on with the launcher open applies to tiles made after that.

**Seen in passing, not done**

- The "…" button of the command bar is named and titled by WinUI in the language of Windows, not the one chosen
  in the settings ("More options", "Less app bar" while open, tooltip "See more"), like the caption buttons
  ticket 13 listed. Overriding it means reaching into the bar's template on every open and close.
- Esc neither clears the search nor folds a pane that lies over the content; after choosing an item in such a
  pane, WinUI puts the keyboard on the pane's button.
- The spec's Interface section still says "a sort selector" and "a 'show not installed' toggle"; both are now
  command-bar buttons (the spec was outside this ticket's reach).
- The display of this machine went from 150 % to 100 % since ticket 13; the earlier hand-over notes' pixel numbers
  assume 150 %.
