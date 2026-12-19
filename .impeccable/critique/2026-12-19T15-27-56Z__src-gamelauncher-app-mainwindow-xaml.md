---
target: "repeat after the fixes: library, game page, settings, dialogs"
total_score: 27
max_score: 40
na_heuristics: 
p0_count: 0
p1_count: 3
target_identity: "file:C:\\Users\\el-diablo\\Documents\\Projects\\GameLauncher\\src\\GameLauncher.App\\MainWindow.xaml"
target_fingerprint: "sha256:5f871b56584b9670e006f33d489d8e4e540f01cffece2885126454ebcbfc4ef4"
target_path: "C:\\Users\\el-diablo\\Documents\\Projects\\GameLauncher\\src\\GameLauncher.App\\MainWindow.xaml"
timestamp: 2026-12-19T15-27-56Z
slug: src-gamelauncher-app-mainwindow-xaml
closed: true
---
# Critique: GameLauncher, second run (library, game page, Settings, dialogs)

Method: dual-agent (A: design review of source and screenshots · B: detector and measurements). Native WinUI 3 app; no browser overlay. Commit `a51719e`, after the five priority issues of the run of 2026-12-19T09-09-50Z were worked on. Test library of 86 games (72 with real Steam covers), dark and light, English and Russian, windows 1600, 900 and 500 wide. The main claims were checked again in the source, and the one on search by a replay of its rule over 80 names. A knew the total of the run before from the project's notes, not its content.

## Design Health Score

| # | Heuristic | Before | Score | Key Issue |
|---|-----------|--------|-------|-----------|
| 1 | Visibility of System Status | 2 | 3 | "Starting" nearly melts into the page's art; hiding and saving say nothing |
| 2 | Match System / Real World | 3 | 3 | "Recent" is everything ever played: 53 of 80 |
| 3 | User Control and Freedom | 3 | 3 | No undo anywhere |
| 4 | Consistency and Standards | 3 | 3 | A favorite has a star on its tile and a crossed star on its page |
| 5 | Error Prevention | 3 | 3 | A broken game looks healthy until Play is pressed |
| 6 | Recognition Rather Than Recall | 3 | 2 | Names cut, secondary commands hidden |
| 7 | Flexibility and Efficiency | 2 | 2 | A fast lane to one game, none for twenty |
| 8 | Aesthetic and Minimalist Design | 3 | 3 | The loudest thing in the window is a switched-on view command |
| 9 | Error Recovery | 2 | 3 | A failed start ends with the diagnosis, without a button |
| 10 | Help and Documentation | 1 | 2 | Hints exist, help does not |
| **Total** | | **25** | **27/40** | **Acceptable (20-27)** |

1, 9 and 10 rose with the work done since. 6 fell because this reviewer judges it more strictly, not because the interface got worse.

Cognitive load: 4 of 8 items fail, each mildly (chunking: 7 rail items, 5 commands in one row; hierarchy: the switch shouts while the genre in force whispers; minimal choices; working memory: filters in force are easy to miss). Most of it goes with issue 2.

## Design Specificity Verdict

Half is the product's own. The rail, the grid and the page would serve a film library unchanged. What nobody else could take over is the behaviour: a fruitless search that counts the ways out, starting, running and late as separate states with "no time is being counted", "Install in Steam" in place of Play, the return to the same tile. The Store talks to a stranger, a library to its owner: the page gives the hours the place of a price.

Detector: exit 2, 6 findings, all false: `overused-font` at line 498 of six copies of Microsoft's `map.html` under `src/GameLauncher.App/bin`. It cannot judge XAML: a XAML file made wrong on purpose came out clean too. Measured instead:

- Play's fill against the page: 3.09 at its lowest point, 4.3 to 12.6 by page in dark, 3.2 to 7.7 in light (it was 1.10 to 7.72).
- **Starting and Running on the page: 1.19 against the art, at most 1.65 (need 3).** The label passes (5.9).
- Every text in the dark theme passes 4.5 but selected text in a field (2.13, the system's colour with the author's green accent). In the light theme the same accent gives white labels 2.79 (Add, a switched-on command): also the system's.
- Names on covers: 6.9 at the worst. No interactive element without a name. Five text sizes, none below 12.
- Names cut on tiles: 23 of 80 at 1600 wide, about 28 at the app's own first size. Civilization V and VI read the same at every width.

Overlays: not applicable, there is no web page.

## Overall Impression

Calm, native and truthful. The single biggest opportunity: a search that understands how players really call their games.

## What's Working

1. A search that fails well: it names the cause and gives the way out as one click with its count ("Show 3 in all genres").
2. It tells the truth about starting: late starts are not counted as play time, a second press is answered, the keyboard comes back to the same tile.
3. Native discipline with measured legibility: names readable on every cover, high contrast and switched-off animations honoured, one ramp of type.

## Priority Issues

### 1. [P1] Search says "no" to games that are there
- **What**: it wants the letters as stored (`src/GameLauncher.Core/Library.cs:794`). Sixteen everyday forms tried over the 80 names, each of a game that is there, all found nothing: dark souls 3, civilization 6, civ 5, heroes 3, gta 5, gta v, grand theft auto 5, europa 4, elder scrolls 5, готика 2, tf2, cs2, dmc5, rdr2, poe, l4d2. Nine of the 80 names carry a Roman numeral. Results are in the grid's order, not by nearness: "war" puts Dwarf Fortress first, and Enter goes to the first (`src/GameLauncher.App/MainWindow.xaml.cs:634`).
- **Why it matters**: finding a game within seconds is the first job, typing is its fast lane, and a player who reads "no games" believes it.
- **Fix**: a Roman numeral and its number are one word (the table is there, for RAWG only: `src/GameLauncher.Core/Rawg.cs:148`); initials of consecutive words, split at signs too, so that Counter-Strike 2 is "cs2"; while searching, first the names that start with it, then those with a word that does, then initials, then the rest.
- **Suggested command**: /impeccable harden

### 2. [P1] The library does not say what it leaves out, and shouts the wrong thing
- **What**: with genre RPG on, 57 of 80 games are gone; the signs are "Genre" reading "RPG", as pale as its neighbours, and "Games: 23", never "of 80" (`src/GameLauncher.App/LibraryViewModel.cs:851`). "Show not installed" adds five games and becomes a solid accent block, the loudest thing in the window, and stays so in later runs (`MainWindow.xaml:194`). At 500 wide both are inside "...". A favorite uninstalled in Steam leaves Favorites without a word (`Library.cs:827`).
- **Why it matters**: "where did my games go?" ends trust in a library.
- **Fix**: "23 of 80" and a "Clear" link beside the count; one "Filter" command in place of two (not installed, then the genres with their counts), which in force reads "Filter: RPG" in the accent's text colour; links that only offer a look do not change the remembered switch.
- **Suggested command**: /impeccable distill

### 3. [P1] When a game does not start, the app stops at the diagnosis
- **What**: "Could not start {0}: its executable file was not found." and a close button (`MainWindow.xaml:237`), though the page has Browse for that very file. The same for a missing folder and for Steam. For up to two minutes (`Library.cs:389`) the only sign is the word "Starting", on a plate like "Not installed"'s (`MainWindow.xaml:404`) or almost lost in the art (`GamePage.xaml.cs:199-201`). The file is looked for only at Play (`Library.cs:1800`).
- **Why it matters**: the launcher fails at its one job here, and moving a games folder to another drive breaks every hand-added game at once.
- **Fix**: `InfoBar.ActionButton` with "Choose the file", "Choose the folder", "Open Steam"; a `ProgressRing` and a solid plate for Starting; "File not found" on the tile, looked for at refresh.
- **Suggested command**: /impeccable harden

### 4. [P2] The page knows the game, not the player
- **What**: the hours are a caption inside Play, then one date, the publisher's text, and about 40 % of the window empty. A hand-added game shows an always open form of paths instead, with the file's own name cut off. Sessions are stored one by one, yet only their sum and last date are read.
- **Why it matters**: "how much have I played" is one of the product's three jobs, and this is the page where it could stop looking like the Store.
- **Fix**: "Your time" as the first section: the total, the last session and its length, the last weeks, what came from Steam. "Details" in an `Expander`, open after adding or when the file is missing. A had not seen the mock-ups in `.omc/artifacts/game-page/` and proposed nearly variant A, without its chart.
- **Suggested command**: /impeccable shape

### 5. [P2] Upkeep is one game at a time, without a net
- **What**: hiding removes a game without a word (`MainWindow.xaml.cs:871`), a changed detail is saved without a sign (`GamePage.xaml.cs:682`), the grid selects one tile: hiding twenty games is forty presses.
- **Why it matters**: at a thousand games order is made in bulk.
- **Fix**, in this order: "X is hidden" with Undo; "Saved" beside the field, spoken; F5, Delete and F2, shown in the menus; a "Select" command with `SelectionMode="Multiple"`.
- **Suggested command**: /impeccable harden

## Persona Red Flags

**Alex (power user)**: "tf2" and "gta5" find nothing; "war" and Enter lands on Dwarf Fortress; Refresh, Sort and Genre have no shortcut; no bulk hide or favorite. Works: "eld", Enter, Enter, and the game starts; order and window are remembered.

**Sam (keyboard, screen reader)**: Enter on a tile starts the game while a click opens its page, and only Settings says so; hiding and saving are not spoken; no access keys. Works: tiles are named with hours and state, the ring is clear in both themes, focus returns to the same tile.

**Riley (stress tester)**: a program already in the library is refused only at the end, without the name of that game; "Show not installed" can change nothing in Added manually; Civilization V and VI cannot be told apart on their tiles. Works: a second start, a wrong folder and a fruitless search get a plain answer.

## Minor Observations

- Favorite on the page: a filled star when on, an outline when off, never crossed (`GamePage.xaml.cs:207`).
- A tile without a cover carries the sign of the Steam view (`MainWindow.xaml:112`, `385`).
- The art's parallax is not switched off with Windows' animations (`GamePage.xaml:18`).
- The language chosen in Settings also sets the format of dates and numbers (`App.xaml.cs:64`).
- The path in Details is cut at the file's name.
- The link on the refresh bar also clears the search and the genre (`LibraryViewModel.cs:678`).
- "Recent" has no end: group it by month, or stop it somewhere.
- "Refresh" and "Refresh data" are two things with one verb.
- The line under the name may fall to 4.1 over Arma 3's art in Russian and light (estimated, not pictured).
- Notices push the grid down by 55 to 57 units.
- "139 h 0 min": drop the minutes at such totals.

## Questions to Consider

1. When the game closes, why is the launcher silent? What if it said "You played 1 h 20 min"?
2. Is the Store the right model for things one already owns?
3. Does a cover that prints its own name need it printed again?

Not seen: a real start through Steam, high contrast, touch, a screen reader's speech, thousands of games on the screen, states with saved keys. On these the source or a calculation is the only evidence.
