---
target: "current UI: library, game page, settings, dialogs (no target named)"
total_score: 25
max_score: 40
na_heuristics: 
p0_count: 0
p1_count: 2
target_identity: "file:C:\\Users\\el-diablo\\Documents\\Projects\\GameLauncher\\src\\GameLauncher.App\\MainWindow.xaml"
target_fingerprint: "sha256:98a3577719395ad6d18434d78c6703519a09eba10edf5c477e6fda08fab48b89"
target_path: "C:\\Users\\el-diablo\\Documents\\Projects\\GameLauncher\\src\\GameLauncher.App\\MainWindow.xaml"
timestamp: 2026-12-19T09-09-50Z
slug: src-gamelauncher-app-mainwindow-xaml
closed: true
---
# Critique: GameLauncher (library, game page, Settings, dialogs)

Method: dual-agent (A: design review of source and screenshots · B: detector and measurements). Native WinUI 3 app; no browser overlay. Commit `efe96b5`, test library of 86 games (72 with real Steam covers), dark and light, English and Russian, windows 1600, 900 and 500 wide. The main claims were checked again in the source, and those on search and on what is remembered also in the running app.

## Design Health Score

| # | Heuristic | Score | Key Issue |
|---|-----------|-------|-----------|
| 1 | Visibility of System Status | 2 | After Play the window minimizes in silence, even when the game did not open |
| 2 | Match System / Real World | 3 | Plain words; `Manual` and `hero art` stand out |
| 3 | User Control and Freedom | 3 | Esc neither clears the search nor closes the game's page |
| 4 | Consistency and Standards | 3 | Sort, Genre and Show not installed show their state in three different ways |
| 5 | Error Prevention | 3 | Save with an empty field deletes the saved key |
| 6 | Recognition Rather Than Recall | 3 | Hours only under the pointer, the order in force only in its menu |
| 7 | Flexibility and Efficiency | 2 | A letter on a tile does nothing, choices are forgotten, no bulk actions |
| 8 | Aesthetic and Minimalist Design | 3 | The page's Play often melts into the background |
| 9 | Error Recovery | 2 | An empty result names a wrong cause |
| 10 | Help and Documentation | 1 | The keys and drag and drop are told nowhere once the library has games |
| **Total** | | **25/40** | **Acceptable (20-27)** |

Cognitive load: 4 of 8 items fail (chunking: five commands in one row; hierarchy: Play vanishes while the switched-on filter shouts; minimal choices: rail 7, genres 9, Settings 15 controls; working memory: the order and the scope of the search).

## Design Specificity Verdict

Half is the product's own, half is the Microsoft Store without prices: a film catalogue could take over the shell, the tile and the page unchanged. Its own part is good (hours and Play on the cover, faded games that are not installed, the honest question before a removal), but what only this launcher knows is hardly seen. The library opens on the letter A although Recent knows what was played last; the page of a game with 139 hours begins with Steam's sales copy.

Detector: exit 2, 6 findings, all false: `overused-font` at line 498 of six copies of Microsoft's `map.html` under `src/GameLauncher.App/bin`. It cannot read XAML (`.xaml` is not a scannable extension, and its rules match CSS and HTML only), so its clean result on the five XAML files proves nothing. Measured instead: every text on an enabled control passes (worst 4.53 against 4.5, white on the light accent), no interactive element without a name, six text sizes. Failures: the fill of Play against the page and the length of names on tiles.

Overlays: not applicable, there is no web page.

## Overall Impression

The main promise is kept: it looks like part of Windows. Behaviour is weaker: it answers "where is my game" and "did it start" badly. Peak: a tile that shows your hours under the pointer. Valley: the silence after Play. The biggest opportunity is the search: the main way to a game, and a small fix.

## What's Working

1. The wall of covers with the player's own data: hours, date and Play appear on the same tile, and the grid does not move.
2. Calm risky moments: the question before a removal says what is lost and what stays, Cancel is the default; a failed refresh says the library is as it was.
3. A real Windows program: native controls, a clean reflow down to 500, complete Russian; in the source, animation off and high contrast are honoured.

## Priority Issues

### 1. [P1] Search misses games that are there and gives a false reason
- **What** (checked live): an exact substring is looked for (`src/GameLauncher.Core/Library.cs:632`): "counter strike", "half life", "stalker", "dont starve" find nothing. Genre RPG and "portal": "None of the games here has the genre", with 25 of them. "hades" while Hades is not installed: "None of the games here is installed", with 81 installed (`src/GameLauncher.App/LibraryViewModel.cs:673-689`). In Added manually "hades" says no game matches although Library has it. In an empty Favorites the text ignores the search. Esc leaves the text.
- **Why it matters**: finding a game is the first job; a false "no" makes the player doubt the library itself.
- **Fix**: match every typed word with `CompareInfo.IndexOf` and `IgnoreCase | IgnoreNonSpace | IgnoreSymbols` (tried on 15 queries: right on all but a query of symbols alone, which keeps today's rule); one sentence naming every condition in force; under it buttons to where the game is, with counts ("Show 3 in all genres", "Show not installed"); Esc clears. The spec shows hidden games only in Hidden: whether to mention a hidden match is the author's call.
- **Suggested command**: /impeccable clarify

### 2. [P1] After Play the launcher goes silent, and a late start is not counted
- **What** (from the source; no Steam game was started): the window minimizes and nothing says starting or running (`src/GameLauncher.App/MainWindow.xaml.cs:791-804`). No process within two minutes: only the log says so, and a game that opens later, after an update, is not recorded at all (`src/GameLauncher.Core/Library.cs:331`, `1541-1546`). A second Play in those two minutes gives a red "it is already running" (`Library.cs:1464`). Refresh is silent too: 86 became 81 without a word (seen live).
- **Why it matters**: the most travelled path, and the hours are one of the product's three jobs.
- **Fix**: "Starting" then "Running" on the page's Play and on the tile; an informational bar for the second press; after two minutes go on looking at a slower pace, and tell the player on their return if the game has not opened; after a refresh "5 games are no longer installed" with Show. Nothing appears over the game.
- **Suggested command**: /impeccable harden

### 3. [P2] A grid for a hundred games, with thousands promised
- **What**: 27 whole tiles at 1600x1000; 5,000 games are about 165 screens (calculated) with only the scroll bar beside the search. The order, the filter and the window's size are forgotten at every start (checked by a restart; `LibraryViewModel.cs:176`, `200-205`). Sorting by time shows no time, Recent no dates. 24 of 86 names are cut with no tooltip; Sid Meier's Civilization V and VI read the same. Unused at the right: 153 units at 900 wide, 151 at 500.
- **Why it matters**: "playing within seconds" holds only for those who remember Ctrl+F and the exact spelling.
- **Fix**: a letter typed on a tile goes to the search; remember the order, the filter and the window's place (changes a decision of the v1 spec: two settings); a second line at rest in Recent and when sorted by time; the full name in a tooltip set on hover, not by binding; a tile width that follows the row.
- **Suggested command**: /impeccable shape

### 4. [P2] The page's main button melts into the background
- **What**: Play's fill against the page is 1.11:1 for ELDEN RING in the dark theme (need 3); the disabled one of Arma 3 is 1.64. The same button runs from 1.10 to 7.72 across the pages. Estimate over 46 covers with a colour of their own: 33 below 3 in the dark theme (21 below 1.5), 8 in the light one. The rule checks the text on the fill, never the fill on the page (`src/GameLauncher.App/CoverTint.Colour.cs:42-49`). For a game that is not installed the biggest control is dead and nothing leads on.
- **Why it matters**: the page exists to start the game. The label stays readable, hence P2.
- **Fix**: move the fill's lightness until 3:1 against the page (`Lighten` is there); add the play glyph; show the hours once; for a game that is not installed make the button "Install in Steam" by `steam://install/<appid>` (untested).
- **Suggested command**: /impeccable colorize

### 5. [P2] Adding a game starts from a wrong name and can end without a sign
- **What**: the name is the file's ProductName (`Library.cs:1632`): "Microsoft Windows Operating System" for charmap.exe; it is not selected. RAWG is asked by that name once, and a rename does not ask again. Under a search, a genre or another view the new game does not appear and nothing is said (from the source, `LibraryViewModel.cs:377-386`). Launch arguments and Working folder are always open; the icon that will be the cover is not shown.
- **Why it matters**: the only door for games that are not from Steam.
- **Fix**: select the name on open; instead of generic product names take the file's description or the folder's name; after Add open the new game's page; put arguments and the working folder in an `Expander`.
- **Suggested command**: /impeccable distill

## Persona Red Flags

**Alex (power user, closest to the author)**: types "eld" right after the start and nothing happens; Esc leaves the search text; the order is by name again tomorrow; hiding twelve games takes twelve menus. Works: Ctrl+F, Enter, Enter; double-click.

**Sam (keyboard, screen reader)**: Enter on a tile starts the game, Space opens its page, and nothing says so; the hours on a tile cannot be seen by keyboard; eight Tabs from the search to the tiles, no access keys; the accessible names of Reset and of both Browse buttons do not contain the visible word, so a voice command fails (both languages). Works: tiles are named with their hours, the focus ring is plain.

**Riley (stress tester)**: searches for a game just hidden and reads there is none; presses Play twice and reads it is running; presses Save on an empty key and the key is gone. Works: a duplicate and an unreadable cover are refused inside the dialog.

## Minor Observations

- P2: Save with an empty field silently deletes the key (`LibraryViewModel.cs:595`); disable the button.
- P2: the failed-refresh bar mentions the log folder without a link to it (`MainWindow.xaml:205`).
- P2: after the one import from Steam the hours grow only by starts from the launcher, and the interface never says so.
- Of the 40 units between commands and grid, 20 belong to six closed bars (`MainWindow.xaml:198`).
- A tile without a cover says its name twice; in the light theme it is a white card with a grey slab.
- The focus ring on the first tile at the start reads as a selection.
- Rail labels are 10.5, under Windows' 12; "Библиотека" at 12 is 64.4 wide for 64.
- A change of language needs a restart and offers no button for it.
- `Manual` reads as a handbook; `Added` is closer.
- Details: 565 units between a label and its field; the path is cut at its useful end.
- At 500 wide Show not installed is inside "...", so its state cannot be seen.
- Light theme: headings are pure black, controls #1A1A1B.

## Questions to Consider

1. Why does a launcher, whose job is to get you back into a game, open on the letter A?
2. What would the page be if nobody had to be persuaded: last session, hours by week, the description last?
3. A Steam cover nearly always has the name on it. Should the strip say what the cover cannot?
4. The launcher stays out of the way "until the game ends". Then what?

Not seen: a real start of a game, motion, high contrast, touch, a screen reader's speech, thousands of games, states with saved keys. On these the source or a calculation is the only evidence.
