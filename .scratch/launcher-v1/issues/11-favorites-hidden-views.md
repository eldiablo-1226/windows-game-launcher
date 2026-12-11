# 11 — Favorites, hidden games and views

Status: done
Blocked by: 10
Spec: `.scratch/launcher-v1/spec.md` — user stories 31, 41, 42, 43, 44

## What to build

The player organizes the library and switches between views of it.

- Core: favorite and hidden flags on a game. Queries take a view: all, favorites, recent (games that have been
  played, newest first), hidden, or one source. Hidden games appear only in the hidden view.
- App: navigation entries for Favorites and Recent, a Sources group with Steam and Added manually, and Hidden.
  The right-click menu gains add to and remove from favorites, and hide and unhide.

## Acceptance criteria

- [x] Test: a favorite appears in the favorites view and stays in the all view.
- [x] Test: a hidden game disappears from every view except hidden, and returns when unhidden.
- [x] Test: the recent view lists only played games, newest first.
- [x] Test: each source view lists only that source's games.
- [x] Test: the flags survive reopening the library and a Steam refresh.
- [x] By hand: every navigation entry shows the right games, and the menu items toggle correctly.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-12 — implemented on branch `feat/11-favorites-hidden-views`

**What exists now**

- Core's public surface:
  - `Game` grew `Favorite` and `Hidden` (its last two positional parameters). Both are the player's: nothing a
    refresh writes touches them, so they stay through a rename by Steam, an uninstall, a reinstall and a reopen.
  - `View { All, Favorites, Recent, Hidden, Steam, Manual }` and `GetGames(search, sort, includeNotInstalled, view
    = View.All)`. A hidden game is only in `Hidden`. Every view leaves out games that are not installed unless asked,
    `Hidden` too. `Recent` is the games with at least one session, newest first, whatever order is asked for. A
    source's view is the games whose stored source has that name ("Steam", "Manual"). Search works inside the view.
  - `SetFavorite(game, bool)` and `SetHidden(game, bool)`: one `UPDATE` and a log line each ("…": favorite set).
    Neither raises `Changed`, like `AddManualGame`: the caller shows its own change.
- Schema 6: two columns, `favorite` and `hidden`, `INTEGER NOT NULL DEFAULT 0`. The migration makes the usual
  `library.v5.db` copy first.
- App:
  - The navigation pane: Library, Favorites, Recent, a **Sources** header with Steam and Added manually, a
    separator, Hidden; Settings stays in the footer. System `NavigationViewItem`s with system icons (Library,
    Favorite, and Segoe Fluent Icons Recent E823, Game E7FC, OpenFile E8E5, Hide ED1A). Each item's `Tag` is the
    name of its `View`.
  - The title above the grid is the selected item's name; the count next to it, the search, the sort selector and
    the "Show not installed" switch all work inside the view. The sort selector is collapsed in Recent. The
    title now changes with the view, and «Добавленные вручную» is long: where the row is too narrow for the title,
    the count and the commands, the title is cut short with an ellipsis and the rest stays whole. Before, the
    commands were drawn over the title (in Russian at 1000 px wide already).
  - The tile's menu: Play, a separator, then **Add to favorites** or **Remove from favorites**, and **Hide** or
    **Unhide**: only the item that applies is shown, so each names what it will do. Play is disabled on a game that
    is not installed. The menu key and Shift+F10 open it over the focused tile (`ContextRequested`, as before).
  - A favorite's tile carries a filled star (E735) in its top right corner, in the accent colour on a small plate of
    the theme's base background with the card stroke, outside the dimmed part, so it reads on any cover and on a
    not-installed tile. A screen reader hears "<name>, favorite" (then ", not installed" when that applies).
  - A change from the menu is shown in place: `ShowChanges` removes or replaces only the tile concerned. When the
    game leaves the view (hidden, unhidden in Hidden, removed from favorites in Favorites) the tile that takes its
    place, or the one before when it was the last, is selected and gets the keyboard focus. A view switch gives the
    grid a new list, starting from the top, and keeps the selection when the game is in the new view.
  - A search typed while the settings are shown returns to the view that was shown before them.
  - 11 new strings, each in English and Russian (five items of the pane and its header, the four menu items, the
    spoken favorite). `LibraryTitle.Text` is gone: the title comes from the pane. 80 keys in each file, ticket 13's
    audit script says "clean".
- The spec's reconciliation rule now points at the exceptions recorded in ticket 05's Comments.

**Tests** (`tests/GameLauncher.Tests/ViewTests.cs`, through the Core interface on real SQLite in a temporary
folder, Steam as a folder tree the test writes; three helpers of `SteamTests` became `internal` for it)

- `A_favorite_appears_in_the_favorites_view_and_stays_in_the_all_view`
- `A_hidden_game_disappears_from_every_view_except_hidden_and_returns_when_unhidden` (every view, with a search,
  with a sort; a hidden game that is not installed is in Hidden only with the not-installed flag)
- `The_recent_view_lists_only_played_games_newest_first` (the sort asked for is ignored; search works)
- `Each_source_view_lists_only_that_sources_games`
- `The_flags_survive_reopening_the_library_and_a_Steam_refresh` (a favorite and a hidden Steam game through a
  rename by Steam, an uninstall, a reopen, a reinstall and another reopen; a manual one through the reopens)
- 144 tests pass (the 139 from before and these 5). `dotnet build`, `dotnet test` and `dotnet publish -c Release`,
  all with `-p:Platform=x64`: no warnings.
- Each rule was seen failing. Nine deliberate breaks of `Library.cs`, each made the tests that should notice fail:
  the hidden flag ignored (2 tests failed), the favorites filter ignored (1), Recent keeping unplayed games (1),
  Recent following the sort (1), the source ignored (1), a refresh clearing the flags (1), an uninstall clearing
  them (2), the not-installed flag ignored in Hidden (2), the flag never written (3).

**Speed at 5,000 games** (the generator from ticket 10's note, adapted: 5,000 made-up games, 4,800 shown, 500
favorites, 200 hidden, 2,000 played, 3,000 covers, in a check data folder with a made-up Steam of four games; the
published build; display at 150 %)

- Core, median of 30 (slowest): view All 8–10 ms (13), Favorites 1.0, Recent 3.8, Hidden 0.5, Manual 8.6, Steam
  0.3; `SetFavorite` 1.5 ms (6.5). The query ticket 10 measured, all games by name, is 8.1 ms (ticket 10: 8.6): the
  two extra conditions cost nothing measurable.
- Timed from outside, from the mouse button going down (held 40 ms, as a finger does) until the pixels change on
  screen, captured with `CopyFromScreen` (which itself lags a frame or more):
  - switching views with the mouse, 18 switches: median 163 ms, worst 195 ms (count line); first row 168 / 189;
  - the same switches by UI Automation (no pointer, no menu): median 75 ms, worst 125 ms;
  - Hide in the library, 5 times: 173 / 176; Add to and Remove from favorites on a tile that stays, 10 times, the
    star: 169 / 171; Unhide in Hidden, 5: 175 / 178; Remove from favorites in Favorites, 5: 177 / 178.
  - All 61 did what they should. After each of the 15 menu actions that took a game out of the view, its
    neighbour was selected and had the keyboard focus; after the 10 favorite toggles the tile itself kept both.
- Where the time goes, from marks the app wrote with the same clock during a check build (taken out again): a mouse
  view switch is selected about 8 ms after the button comes up; reading the view and making the new list take 5–14
  ms; the grid's layout and the first frame with the new tiles come 20–35 ms later. A menu item's click arrives with
  the button's release, the menu has closed 2–3 ms later, the change (`SetHidden` and `ShowChanges`) takes 15–18 ms
  and the frame follows within 1–12 ms. So the launcher's own share of a switch or an action is about 20–45 ms; the
  rest of what the outside clock sees is the 40 ms press, and composition, the display and the capture.

**Checked by hand**

(The published build; display at 150 %, Windows in dark theme. Every start had `--data-folder` with a fresh folder
under the agent's temporary folder, seeded before the first start with the Steam folder set to a made-up Steam of
four invented games (covers generated), and five manual stand-ins with made-up names, three of them played. The walk
is a script, `manual11.ps1`: real clicks on the pane's items and the tiles' menus, real keys, the screen read through
UI Automation, and the names compared with the `.resw` files. Run once in English and once in Russian, each in its
own new folder. Screenshots looked at show only the made-up games. Play was never chosen and no tile was started.)

- The pane: Library, Favorites, Recent, the "Sources" header, Steam, Added manually, Hidden, then Settings; the
  title follows the item. As seeded: Library 9, Favorites 0, Recent 3 (the three played stand-ins, newest first,
  the sort selector gone), Steam 4, Added manually 5, Hidden 0.
- Add to favorites on a manual tile and on a Steam tile: the menu then offers "Remove from favorites", the tiles
  carry the star (screenshot) and read "…, favorite"; Favorites shows those two. Remove from favorites in Favorites:
  the game left the view and the remaining tile was selected and focused.
- Hide on an unplayed Steam tile in Library: gone from Library (8) and Steam (3), the next tile selected and
  focused; in Hidden, whose menu offers "Unhide". Unhide: Hidden empty, the game back in Library and Steam. A hidden
  favorite: gone from Favorites, in Hidden as "…, favorite", back in Favorites once unhidden.
- The keyboard on a manual tile: the menu key opened the menu with the focus on Play; Down moved it to "Add to
  favorites"; Enter made the game a favorite and the focus went back to its tile. Shift+F10 opened it again ("Remove
  from favorites" now); Escape closed it, the focus on the tile.
- A not-installed game: a Steam game made a favorite, then uninstalled from the made-up Steam and Refresh: gone from
  the grid; with "Show not installed" on it is back, dimmed, with the star and the label, read "…, favorite, not
  installed", and its menu has **Play disabled** (screenshot). Hidden from Favorites: in Hidden only while the switch
  is on. Unhidden, reinstalled, Refresh: an ordinary tile again, still a favorite.
- A search typed while the settings were shown (opened from Recent): back to Recent, filtered; cleared, all three
  again.
- Restarted: favorites and an empty Hidden as left.
- The row above the grid, after the title fix, read through UI Automation and looked at in screenshots: in English
  title, count and switch apart at 1333 and 1000 px wide (effective pixels); in Russian whole at 1333, «Добавлен…»
  at 1133 with the count whole, cut to its first letter at 1000. Nothing overlaps at any width.
- In Russian the same walk gave the same results with «Библиотека», «Избранное», «Недавние», «Источники»,
  «Steam», «Добавленные вручную», «Скрытые»; the menu «Играть» / «Добавить в избранное» / «Убрать из избранного» /
  «Скрыть» / «Показать»; the tile «…, в избранном»; the count «Игр: N».
- No `steam://` link was opened, Steam was not started, no game was launched, and `%LOCALAPPDATA%\GameLauncher` was
  not opened, listed or written by any step.

**Left for a human to check**

- **A real mouse and a real keyboard**, a few minutes of ordinary use: choose several items in a row from tile menus
  (see the synthetic-click trap under "Seen in passing"), use the menu key and Shift+F10, switch views. Nothing a
  script can tell about how it feels.
- A screen reader: the names are there ("…, favorite", the items of the pane and the menu); nobody listened.
- The look in the light theme and at a display scale other than 150 %: the star's plate, the "Sources" header.
- Your own library: mark a favorite and hide a game, press Refresh, close and start again: both stay.

**Decided here — veto freely**

- Hidden and not installed combine like every other view: Hidden lists the hidden games that are installed, and with
  "Show not installed" on, those that are not too. A hidden game never shows in Favorites, a source or Recent, even
  when it is a favorite; it keeps the star in Hidden and is a favorite again once unhidden. The two flags are
  independent.
- Recent has its own order, most recently played first, so the sort selector is collapsed there (not disabled: a
  disabled selector would still offer an order that does nothing). The order chosen elsewhere comes back when
  leaving Recent. Recent lists every played game, with no limit; 2,000 at 5,000 games took 3.8 ms.
- "Played" for Recent means at least one session, the only record of play today. Ticket 07 (not done yet) imports
  Steam's last-played time, and the spec counts it as last played when a game has no sessions: that ticket has to
  make Recent's `HAVING` and its order count the imported time too.
- A source's view goes by the source as stored ("Steam", "Manual"), the enum's names. No sources table.
- `SetFavorite` and `SetHidden` raise no `Changed`: the window that made the change shows it itself, at once,
  without waiting for the dispatcher.
- A view switch gives the grid a new list (it starts at the top, the scroll position of the previous view is not
  kept) and keeps the selection only when the game is in the new view. The search text stays when the view changes.
- The selection moves to the neighbour only after the player's own menu action. When a refresh takes a game out of
  the view, the selection is simply cleared, as before.
- The menu shows one item of each pair, worded as the action ("Add to favorites" / "Remove from favorites", "Hide"
  / "Unhide"), rather than a check mark on "Favorite". English "Unhide", Russian «Показать»; Russian «Недавние» for
  Recent and «Добавленные вручную» for Added manually.
- Play is disabled, not hidden, in the menu of a game that is not installed: the menu keeps its shape and the item
  says what is not possible. Enter and double-click on such a tile still show ticket 05's refusal bar.
- The star: the system's filled star glyph in the accent colour on a plate of the solid base background with the
  card stroke, 14 px, top right, not dimmed on a not-installed tile. Colour is not the only sign: the glyph is the
  sign, and the spoken name says "favorite".
- Icons: Library and Favorite are system symbols; Recent E823, Steam E7FC (game), Added manually E8E5 (open file),
  Hidden ED1A, Unhide E7B3 (eye), Remove from favorites the UnFavorite symbol. No brand logo for Steam.
- A menu item acts after the menu has closed, queued once more on the dispatcher, so that the menu's own return of
  the focus to the tile comes first and the focus the change sets is the last word.

**Seen in passing, not done**

- Synthetic input trap: `SetCursorPos` followed by `mouse_event` down/up made the second item chosen from a reopened
  tile menu do nothing (the menu stayed open with the focus on Play), on `main` too. With absolute moves, as a mouse
  driver reports them, everything worked. Most likely an artifact of the input, not of the app; a person with a
  real mouse should confirm (above).
- When a menu action empties the view (unhiding the last hidden game), there is no tile left to take the focus and
  the framework gives it to the pane's menu button. Ticket 15 (empty state and accessibility) may want it elsewhere.
- The navigation pane selects an item on the button's release, so a click held longer switches later.
- A narrow window in Russian: at about 800 px wide (effective) the row of commands alone («Показывать
  неустановленные», the sort selector, «Обновить», «Добавить игру») is wider than the space, so its end is cut
  off at the window's edge and the title has no room at all. It was so before this ticket too. It needs the
  commands to move under the title in a narrow window, or a minimum window width: a design decision for a human,
  or ticket 15.
- The view and the sort order are not remembered between runs (the spec's settings are the Steam folder and the
  language).
- Ticket 05's note "a not-installed game's tile still offers Play in its menu" is done here: the item is disabled.
