# 10 — Search, sort and game count

Status: done
Blocked by: 02
Spec: `.scratch/launcher-v1/spec.md` — user stories 6, 39, 40

## What to build

The player finds a game in a large library in seconds.

- Core: queries accept search text (case-insensitive match anywhere in the name) and a sort order — by name,
  by last played, or by time played. Games never played come last in the last two orders.
- App: the search box in the navigation pane filters as the player types, a sort selector sits above the
  grid, and the view title shows how many games the current view contains.

## Acceptance criteria

- [x] Test: search matches regardless of case and position in the name; an empty search returns everything.
- [x] Test: each of the three sort orders returns the expected sequence, with never-played games last where it applies.
- [x] Test: search and sort combine.
- [x] By hand: typing filters the grid immediately with 5,000 games; the count follows the filter. *(On the published build with a generated library; the keys were sent and the delay measured by a script, not felt by hand — see Comments.)*

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-11 — implemented on branch `feat/10-search-sort-count`

**What exists now**

- Core. `Library.GetGames` takes two optional arguments, `search` and `sort`.
  - `search` is matched anywhere in the name, whatever the case of the letters, in any alphabet: "ведьмак" finds
    "ВЕДЬМАК". Spaces around it are dropped, and an empty search finds every game. `%` and `_` are ordinary
    characters.
  - `sort` is the new public `SortOrder`: `Name` (the default), `LastPlayed`, `TimePlayed`.
    - By name: as a dictionary would, and the same on every machine. A capital stands next to its small letter and
      "Ё" next to "Е", Latin comes before Cyrillic, and digits count as the number they spell ("Game 2" before
      "Game 10").
    - By last played: the most recent first. By time played: the longest first. In both, games never played come
      last.
    - Games that tie come in the order of their names, and two games of one name in the order they were added. No
      two games ever compare as equal, so the same question always gets the same order and the grid does not
      jump.
  - Both are done in C# after one read of the table and not by SQLite, whose `LIKE`, `lower()` and `NOCASE` know
    the case of ASCII letters only.
  - No schema change and no new dependency.
- The library asked for with no arguments now comes by name. It used to come in the order the games were added.
- App.
  - The search box is the navigation pane's own (`NavigationView.AutoSuggestBox`). The grid follows every
    character: the text is bound on each change, not through the box's delayed `TextChanged`. Ctrl+F puts the
    cursor in it from anywhere in the window.
  - The sort selector is a combo box above the grid, to the left of Refresh: By name, By last played, By time
    played.
  - The count stands next to the view title: "Games: 5,012" / «Игр: 5,012». It is the number of games in the
    current view, so it follows the search.
  - A look at the library (a search, a game added, a cover that arrived, a session that ended) changes the list
    the grid shows in place: games that left are removed, new ones are inserted where they belong, a game whose
    record changed is replaced, and a game that moved is taken out and put back. The tiles of games that stay are
    not built again and their covers are not read again, and the selected game stays selected while it is in the
    view.
  - A new sort order moves every tile, so it gets a new list: the grid starts from the top and the selected game
    stays selected.
  - What a search finds is shown from its start: the grid goes back to the top in the same frame as the tiles.
  - Names for a screen reader: "Search games" / «Поиск игр» for the box, "Sort" / «Сортировка» for the selector.
- Seven new strings, each in both languages.
- `dotnet build`, `dotnet test` (91 tests: the 73 from before and 18 for the query) and `dotnet publish -c
  Release`, all with `-p:Platform=x64`, pass with no warnings.

**Tests behind the acceptance criteria** (`tests/GameLauncher.Tests/QueryTests.cs`, through the Core interface, real
SQLite in a temporary folder; the process adapter and the clock are the stand-ins the session tests use. The names
are made up, about half of them Cyrillic.)

- search — `Search_matches_regardless_of_case_and_position_in_the_name_and_an_empty_search_returns_everything`
  (14 cases: Latin and Cyrillic typed in the other case, found at the start, in the middle and at the end of a
  name; "ёж"; a search with spaces around it; `%` and `_` as themselves; "w%h" and a name longer than any game's
  finding nothing; the empty search and one of spaces only returning all six games)
- the three orders —
  - `By_name_games_come_in_the_order_of_a_dictionary_whatever_their_case_and_alphabet` ("anno 1800", "Banner
    Saga", "Game 2", "Game 10", "Zeus", "арбуз", "Борщ", "Егерь", "ёлка", "Ёрш", "Жук", "Яблоко")
  - `By_last_played_the_most_recent_game_comes_first_and_games_never_played_come_last_by_name`
  - `By_time_played_the_most_played_game_comes_first_equal_times_by_name_and_games_never_played_last`
- together — `Search_and_sort_combine` (a search in each of the three orders, Latin and Cyrillic, and one that
  finds nothing)
- One line of an older test changed: `SteamTests.AssertManualGamesWork` compared names in the order the games were
  added, and now compares them sorted.
- Each rule was seen failing once. Eleven deliberate breaks of `Library.cs` each made the tests that should notice
  fail: a search that minds the case (8 tests failed), one that is not trimmed (2), one that is ignored (13);
  names in the order of their code points (4), the same with the case ignored (1), digits not read as numbers
  (1); last played oldest first (2); time played least first (2); ties by the order added (2); the sort order
  ignored (3); the order added in place of the order by name (3). A twelfth, the name order without an "ignore
  case" flag, broke nothing: the culture's order already puts a capital next to its small letter, so the flag was
  removed.

**Checked by hand** (display at 150 %, Windows in English and dark. The library is made up: 5,000 games with
invented names, 1,674 of them Cyrillic, 3,000 with a generated cover, 2,000 played. Keys are real key presses, sent
one at a time by a script.)

- Core alone, 30 runs of each query on the 5,000 games: all of them by name 8.6 ms (median; slowest 14.8 ms), by
  last played 7.8 ms, by time played 7.5 ms; "a" (2,718 games) 5.4 ms; "ar" (889) 3.1 ms; "лес" (72) 2.8 ms; a
  search that finds nothing 2.4 ms.
- **The real published build** on that library, with the machine's 12 Steam games added by its own refresh: 5,012
  games. Timed from outside, from the key press to the pixels changing on screen. One look at the screen takes
  11–14 ms, so each number is too long by up to that much. No tile was clicked, no screenshot was kept and no name
  was read.
  - 30 keys ("z", "ze", "zep" and back, "т", "тё" and back, three times over): the count changed on screen 56 ms
    after the key (median; worst 90 ms). The first row of tiles, for the 18 keys that change it: 63 ms (worst
    92 ms).
  - A new sort order: the first row changed after 37–49 ms.
  - The counts: "z" 274, "ze" 188, "zep" 84, "т" 752, "тё" 80 (the names are "Тёмный …"), cleared 5,012.
  - The window was up after 0.3 s, Ctrl+F put the cursor in the search box, the exit code was 0 and there was no
    crash marker.
- Where the time goes, on a *check build*: the same sources, copied outside the repository and published with the
  data folder taken from an environment variable, Steam and launching switched off, and time stamps written from
  inside. 19 keys, started from the middle of the library:
  - from the key press to the list being ready: 18 ms (median; worst 39 ms, for clearing a search that had found
    nothing: 5,000 insertions);
  - to the tiles laid out and bound: 24 ms (worst 53 ms);
  - to the last new cover shown: about 80 ms (worst 98 ms).
  - The parts of a typical key: it reaches the box after 1 ms, the look starts 5 ms later, the query takes
    3–8 ms, removing 2,282 games 7–11 ms, removing 4,726 about 21 ms, inserting 4,920–5,000 games 14–28 ms.
  - Typed at speed ("lantern", a key every 40 ms): the list was ready 10–13 ms after each key (worst 25 ms), no
    key was lost and the count ended at 89.
  - The screen captured in bursts: 67 ms after a key the box shows the letter and the grid is still the old one;
    at 79 ms the new grid and count are there with covers still arriving; at 185 ms every cover is shown.
- Tiles are kept. A key after which every visible tile stays bound no tile and made no picture; a key that changes
  the visible ones bound about 65 tiles (the 15 visible ones and the grid's buffer) and made 37–43 pictures.
- The selection stayed on one game through "a", "am" and so on and the backspaces; it went when the search no
  longer found the game and did not come back when the box was cleared; it survived the game scrolling out of
  sight, and a change of the sort order and back.
- The sort selector by keyboard, Down, Down, Up, Up: by last played puts the most recent game first; by time
  played reads 102 h 37, 96 h 40, 92 h 53 and so on downwards, inside a search as well. A new order took 7–16 ms
  until the list was ready and 25–35 ms until the visible tiles were bound.
- A game played while the order is "By last played" (on the check build, where playing starts nothing): it moved
  to the first place, still selected, as one removal and one insertion.
- Russian and the light theme (check build): «Библиотека», «Игр: 5,000», «Поиск», «По названию», «По последнему
  запуску», «По времени в игре», and for a screen reader «Поиск игр» and «Сортировка».
- Scrolling the 5,000 games (check build) for 8 s at 4,000 px/s and at 8,000 px/s: interface-thread frames of
  6.2 ms (median) and 6.6–6.8 ms (95th percentile), the longest 13.2 ms, none over 33 ms; 216–230 MB of memory.
- So there is no pause after a key, nothing had to be made faster, and no delay was put on the input to hide
  one. Each look still reads the whole library: the 3–9 ms above.
- **A mistake made during this check, and undone.** A program the agent starts sees a private copy of
  `%LOCALAPPDATA%\GameLauncher`, laid over the real folder: the test library. To give the real build the 5,000
  games, that private folder was renamed out of the way first. With it gone the same path led to the player's
  real data folder, and the generator wrote there: it migrated that library from schema 3 to 4 and added its 5,000
  games, 3,000 cover files and nine log files. It was noticed a few minutes later, before the launcher had been
  started. Put back: everything the generator added was removed after checking, item by item, that it was the
  generator's, and `library.db` was restored from `library.v3.db`, the copy the migration makes of the library as
  it was (14 games, no sessions). A listing taken from outside the agent's view shows the folder as before:
  `library.db`, `library.v1.db` and one log file, the two older files with their times unchanged. For the run
  above the 5,000 games were then put into the private storage itself, and the real folder was listed again
  afterwards: unchanged.

**Left for a human to check**

- Your own data folder, because of the mistake above: start the launcher as you normally do and see that your
  library is as you left it. A copy of the folder as it was found, and of the library from before it was touched,
  is kept outside the repository until you say it can go.
- Type in the search box by hand, on your own library. Whether it feels immediate is a judgement; the numbers
  above are from generated keys.
- The look of it: the count next to the title and the sort selector next to Refresh, in both themes and both
  languages, and at a display scale other than 150 %.
- A screen reader. The names are there ("Search games", "Sort"); nobody listened to how the count and a changing
  grid are announced.
- Adding a game while a search is typed: the new game appears at its place if the search finds it and is not
  shown otherwise. This was read in the code and not tried in the window.

**Decided here — veto freely**

- **The sort order is not remembered between runs.** The spec names two settings, the Steam folder and the
  interface language, and the order is neither. The launcher starts by name.
- **The count needs no grammar**: "Games: 5,012" / «Игр: 5,012». A resource file knows no plural forms, and
  «1 игра», «2 игры», «5 игр» would need three. The number is written the way the machine's regional format
  writes numbers, whatever the language of the interface.
- **Search and sort in C#, not in SQL.** SQLite folds case for ASCII only; the alternatives were its ICU extension
  or a function registered on the connection. One read of 5,000 rows and a sort take under 10 ms.
- **Names are ordered by the invariant culture**, with numbers read as numbers: the same list on a Russian and on
  an English Windows. A player who expects the order of their own language (Swedish "å" after "z") does not get
  it.
- **The search goes by the letters as typed.** "е" does not find "ё" and "u" does not find "ü", and a search is
  one piece of text, not words in any order.
- **By time played, a game whose sessions have no length counts as never played.** Both show no time on the tile.
- **A game the search no longer finds loses the selection**, and clearing the box does not select it again.
- **A search scrolls the grid to the top**; a look at the library for any other reason leaves it where it is.
- **Ctrl+F** leads to the search box, and the tooltip Windows makes for a shortcut is switched off there: it
  opened over the box two seconds after the cursor arrived and stayed while typing.
- **The library's order with nothing asked for changed from "as added" to by name.** Nothing in the spec wanted
  the order added, and a newly added game now appears at its place in the alphabet and not at the end.
- **Enter in the search box does nothing.** There is nothing to submit: the grid has already followed.

**Not done, for later tickets**

- Every look at the library reads all of it and compares it with what is shown: 3–9 ms of query at 5,000 games and
  18 ms in all for a typical key. It is the same full read every `Changed` causes; ticket 14 measures whether it
  has to become narrower.
- A game that moves down the order costs two list steps for every game it passes (`LibraryViewModel.ShowChanges`,
  marked `ponytail:`). Only a new name moves a game down: Steam renaming a game today, the player doing it in
  ticket 12.
- What a search that finds nothing shows: an empty grid under "Games: 0". The empty state is ticket 15's.
- The count and the order belong to "the current view", and there is one view. Favorites, Recent, the sources and
  Hidden (ticket 11) get both by going through the same query.
- The order is not kept between runs (see above). If it should be, it is one more key for ticket 13's settings.
