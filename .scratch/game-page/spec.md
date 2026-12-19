# Game page

Status: done

Requirements approved by the author on 2026-12-12. The design is in `design.md`, the tickets in `issues/`.

## Problem Statement

Everything the launcher knows about one game is scattered. The cover grid shows the name and the time played; the
right-click menu holds Play, favorite and hide; a manual game's name, cover, executable, arguments and working
folder live in a modal "Edit" dialog. There is no place that shows a game as a whole, and changing one launch
argument means opening a dialog, finding the field and confirming.

The grid also has nothing to grow into: v1 deliberately had no game page, so the motion and material the
launcher now uses for its tiles (a cover that comes up under the pointer, an edge lit from above) stops at the
tile.

## Solution

A game page that takes the grid's place in the content area. A single click on a cover opens it: the cover flies
from its tile into the page's header, and a soft glow of the cover's own colour fills the header behind it. The
page shows the name, the time played, when it was last played, a Play button and the game's actions; for a game
added by hand it also holds every detail the "Edit" dialog held, edited in place and saved as the player goes, as
Windows Settings does. Back returns to the grid where the player left it, the cover flying back into its tile.

The page stays native Fluent: system controls, the system's theme and accent, Mica behind it. It adds no
custom theme; the cover's colour is a glow inside the header, never the window's backdrop.

## User Stories

### Opening and leaving the page

1. As a player, I want a single click on a cover to open that game's page, so that everything about it is one click away.
2. As a player, I want the cover to move from its tile into the page's header, so that I can see where the page came from.
3. As a keyboard user, I want Space on a focused cover to open its page, so that the page is reachable without a mouse.
4. As a player, I want Enter on a focused cover and a double-click on a cover to keep starting the game, so that the fastest way to play is unchanged. A double-click opens the page on its first click and starts the game on its second.
5. As a player, I want the navigation pane's Back button, Alt+Left and the mouse's back button to return to the grid, so that leaving works the way it does elsewhere in Windows.
6. As a player, I want to come back to the grid at the same scroll position with focus on the game I opened, so that I do not lose my place in a large library.
7. As a player who has turned off animation effects in Windows, I want the page to appear and disappear at once, so that motion never gets in my way.

### What the page shows

8. As a player, I want a large cover, the game's name, its time played and when I last played it at the top of the page, so that I recognize the game and its history at a glance.
9. As a player, I want the header behind the cover tinted with the cover's own dominant colour, fading into the page, so that each game's page feels like its own.
10. As a player with a game that has no cover, I want a neutral header with the game's name, so that the page never looks broken.
11. As a player whose cover is the executable's icon, I want the icon shown at its own size, never stretched, so that it stays sharp.
12. As a player using high contrast, I want no tint and no shadow on the header, so that the page keeps the system's colours.
13. As a player, I want the header's background to move more slowly than the page when the page scrolls, so that the header feels behind the content rather than painted on it.

### Acting on the game

14. As a player, I want a Play button on the page, so that I can start the game from where I am reading about it.
15. As a player, I want Play disabled with the reason beside it when the game is not installed, so that I know why I cannot start it. (Superseded on 2026-12-19, see `.scratch/launcher-v1/spec.md`, "Superseded by the critique of the interface": the button then reads "Install in Steam" and hands the game to Steam; the reason stays beside it.)
16. As a player, I want a launch failure shown on the page, with the reason, so that a failed start is never silent.
17. As a player, I want to mark the game as a favorite or remove the mark on the page, so that organizing does not need the context menu.
18. As a player, I want to hide or unhide the game on the page; hiding takes me back to the grid, so that a hidden game leaves my sight at once.
19. As a player, I want to remove a manually added game from the page after confirming, and be taken back to the grid, so that removal works as it does from the menu.

### Details of a manually added game

20. As a player, I want to change the name, cover, executable, launch arguments and working folder of a game I added on its page, so that I can fix a game without a dialog.
21. As a player, I want each change saved when I leave the field or pick a file, so that I never lose an edit and never need a Save button.
22. As a player, I want Esc in a field to put back its saved value, so that I can abandon a change I started.
23. As a player, I want a change that cannot be saved (an empty name, a working folder that does not exist, an executable already in the library) shown next to its field and read out by a screen reader, with the saved value kept, so that a mistake never corrupts the game.
24. As a Steam player, I want the page of a Steam game to show no launch settings, so that I am not offered settings Steam owns.

### Unchanged

25. As a player, I want the right-click menu on a cover to keep Play, favorite, hide, and for manual games remove, so that the fast path from the grid stays.
26. As a player, I want "Add game" to stay a dialog, so that adding is still one confirmation.

## Implementation Decisions

### Vocabulary

- **Game page** — the page of one game, shown in the content area in place of the grid.
- **Header** — the top of the game page: cover, name, play information, Play and the actions.
- **Cover tint** — the glow of the cover's dominant colour behind the header.

### Interface

- The game page is a third view in the content area, beside the library view and the settings view; the navigation pane stays as it is, and the selected item of the pane does not change while a game page is shown.
- The grid raises an item click for a single click and for Space; Enter keeps launching the focused game. The context menu loses "Edit": the page is where a game is edited.
- The navigation pane's Back button is always visible and enabled only while a game page is shown (changed by the author on 2026-12-12, as in Windows Settings: a button that came and went moved the pane's menu button under the pointer). Alt+Left and the mouse's back button do the same.
- Going back restores the grid's scroll position and puts focus on the tile of the game that was open.
- Connected animation uses the platform's own service: the grid prepares the cover of the clicked item, the page's cover starts it; on Back the page prepares its cover and the grid starts it on the item once the item is in view. With "Animation effects" off in Windows, no animation is prepared or started.
- The header's background is a radial gradient of the cover tint, centred behind the cover and fading to transparent into the page's layer. Its strength comes from tokens in `App.xaml` beside the existing motion and elevation tokens: lower in the light theme than in the dark one; none in high contrast.
- The header's background sits in the platform's parallax control, following the page's scroller at half its speed.
- Inline editing: text fields save on losing focus and on Enter; the cover and the executable save when a file is picked; the working folder saves when a folder is picked or the field loses focus. A refused change shows the reason under its field (the same reasons the dialog shows today), is announced as a live region, keeps the saved value in the library and leaves the typed text in the field until the player corrects it or presses Esc.
- `PRODUCT.md` and the v1 spec's interface section are brought in line: a single click now opens the game page, and there is one.

### Cover tint

- The dominant colour is computed by the interface from a small decoded copy of the cover (for example 32 by 48 pixels), off the interface thread, and cached in memory per cover file for the life of the window. The header shows untinted until the colour is known and fades the tint in.
- "Dominant" here means the most common colour once near-black, near-white and grey pixels are set aside, so that a dark poster does not tint everything grey; a cover with no such colour gives no tint.
- The tint is presentation, not library behaviour: it lives in App, not in Core. No column is added to the database.

### Core

- No change to the library interface is expected. The page uses the existing calls: query a game, launch, set favorite and hidden, edit and remove a manual game. If a single-field edit turns out to need its own call, it is added behind the same seam with its tests.

### Performance

- Opening and closing the page: the cover's flight and the page's appearance finish within 250 ms, by the motion tokens already in `App.xaml`.
- Computing the tint never blocks the interface thread.
- The grid's benchmark figures do not move: the page adds nothing to a tile.

## Testing Decisions

- Core: if a call is added for editing a single field, it gets behaviour tests through the library interface like the existing manual-game tests (refused changes keep the saved value; an accepted change survives reopening the library).
- App: checked by hand against the user stories, in dark, light and high contrast, with animation effects on and off, at 100 % and 150 % scale, and with a 5,000-game library: open the page from the middle of the grid, go back, and find the same scroll position and focus.
- The benchmark switch is run before and after; its figures must stay within the v1 acceptance (first frame within 1 second, no frame over 33 ms).

## Out of Scope

- Session history, statistics and charts of time played. (superseded: see "Superseded by the critique of the interface, repeated" below)
- Editing a Steam game's name or cover.
- Store pages, news, achievements, screenshots, descriptions and any network data. (superseded by `.scratch/external-sources/spec.md`)
- Tags, notes and collections.
- A game page for a game that is not in the current view (no deep links, no "open game" from outside the window).
- Animating anything other than the cover between grid and page.

## Further Notes

**Decided: a double-click opens the page and starts the game** (chosen by the author on 2026-12-12). A single click opens the page at once, so the first click of a double-click has already navigated when the second arrives; a second press within the system's double-click time and distance of the first starts the game from the page. Rejected: making every single click wait out the double-click time (500 ms by default) before the page opens, and dropping the double-click as a launch gesture as Steam's and Xbox's libraries do.

**Decided while writing this spec, not in the interview — veto freely:** Space opens the page and Enter keeps launching; "Edit" leaves the context menu; the Back button shows only on the game page (vetoed by the author on 2026-12-12: always shown, enabled only on the game page); hiding or removing from the page returns to the grid; the tint is computed in App and cached in memory only; parallax applies to the header's background only; Steam games show no launch settings rather than read-only ones; Esc restores a field's saved value.

**Superseded by the Microsoft Store's UI experience.** The spec in `.scratch/store-ux/spec.md` (approved on 2026-12-13) replaces what this spec says of the header's glow, the Play button and the navigation pane. The header shows the game's Steam hero art faded into the page, or its cover enlarged and blurred, in place of the cover tint's glow, still at half the page's speed. Play is a large two-line button painted with the cover's colour instead of the system accent, under the contrast and high-contrast rules of `PRODUCT.md`. Back leaves the navigation pane for the title bar: in a wide window it shows only on the game page; in a narrow one it stays, disabled off the page. The text above is left as the record of the page as first built.

**Superseded by the critique of the interface** (2026-12-19). Esc puts back a field's saved value while there is something to put back, and otherwise leads back to the grid. A game with no cover has a neutral card with a sign on it in the header, beside its name. In a window too narrow for text beside the cover, what the page has to report is said under the cover, across the page.

**Superseded by the critique of the interface, repeated.** The second critique of 2026-12-19 (`.impeccable/critique/2026-12-19T15-27-56Z__src-gamelauncher-app-mainwindow-xaml.md`) found that the page did not answer what a player opens it for. Of three mock-ups the author chose the one with everything in the header ("C"). The line under the name says for how long the game was last played, beside the day, when the launcher timed it: not for a game that was last played from its store, nor while it runs. Under Play a small chart has the hours of the latest twelve weeks, counted from the launcher's own sessions by the calendar of where the player is: a bar for each week in the system's accent, with the week and its hours in a tooltip, the day the first week began and the hours of this one under the bars, and all of the weeks at once for the keyboard and a screen reader. A game not played from here in those weeks has no chart. What is known of the game, and the details of a game added by hand, are folded below the header, a line for each: the genres, the developer and the release stand in the one, the executable in the other. The first is open from the start for a game never played; Rename, and a message's "Choose the file" or "Choose the folder", open the second. With animations off in Windows the header's art moves with the page, and not behind it. The text above is left as the record of the page as first built.
