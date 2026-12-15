# 17 — Core: a Steam game's information from Steam's own files

Status: done
Blocked by: 16
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 4, 11 (data of Steam games), 14 (Steam games' genres),
18, 24; C14, C16, C18
Design: `.scratch/external-sources/design.md` — D8; Steam's own files; Data Model; Core API (`GameFacts`, `Findings`);
Events and Notices; Logging; Service Facts (Steam's own files); Agent Runs of the App (the made-up Steam); Test Plan
(`SteamFactsTests`)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/17-steam-games-own-information`, in the order of the design's table: after 16, before 08.

## What to build

A refresh of the library gives every Steam game its genres, developer and release date from Steam's `appinfo.vdf`, with
no key, no request and no link.

- **`Library.cs`**: `GameFacts` and `Findings.Facts` as design "Core API" has them, documented as `Played` is: by the
  store's key, for every game the store's files speak of, installed or not; null when they could not be read.
- **`Steam.cs`**, `AppCache` and `Find`:
  - one walk of an app's entry for everything wanted of it: today's type and cover, and the genres, the developer and
    the two dates of design "Steam's own files"; text and 32-bit numbers alike. Other kinds of value are passed over,
    as far as their length is known;
  - every app of the file, not only the installed ones;
  - an entry with a surprise inside costs that app alone, since its size leads to the next one; for an installed app the
    log says so, as it does today for the file. A wrong header, a table of strings that cannot be read or an impossible
    size still ends the reading: nothing is known then, and `Facts` is null;
  - the date is the day in Pacific time (`"Pacific Standard Time"`, which Windows always has); a number that is no date
    is none;
  - the ten genres of the map, by Steam's id, with RAWG's id and English name; any other is left out.
- **The library** writes them in `Ask`, after `Changed` is raised and before the refresh reports its result, whether or
  not a game was new or changed:
  - what is stored is read once, and compared; only games whose developer, date or genres differ are written, ≤ 100 per
    transaction, the lock let go between them; rows only for games that exist (R3); `link_rule`, `rawg_id`, `summary`,
    the art columns and the bookkeeping stay as they are;
  - a game the file does not have keeps what it had; one whose entry no longer has a value loses it;
  - `OnlineDataChanged` with the ids of each transaction, outside the lock; never `Changed`; no pass is started;
  - whatever goes wrong here is logged and costs the facts alone: the refresh still reports the games it saved;
  - the log line of design "Logging", only when something was written.
- **The check scripts**: the made-up Steam of `seed.ps1` gets an `appcache\appinfo.vdf` with its five public games'
  genres, developers and dates as the Steam store shows them: Portal 2 (Action, Adventure; Valve; no date, as in Steam's
  own file), Half-Life 2, Dota 2, Counter-Strike 2 and Team Fortress 2. `seed.cs` is the easier place to write it.

## Acceptance criteria

- [x] `SteamFactsTests.cs` holds the cases of design "Test Plan": no key and no request; the map (theory); the
      developer; the date, in Pacific time; every app; kept; writes; R7.

  *(49 cases. With every source forbidden, the facts are there when `Refresh()` returns and nothing was sent. The map:
  the ten, and 37, 70, 59, 51, 5, 0 and -1, which leave nothing. Ten developers and eight dates: 1636433880 is
  8 November 2021, kept as 1636329600, and a date in July is seven hours behind UTC, not eight. Eight ways a file can be
  missing or damaged, the damaged ones with something new ahead of the damage. The second refresh leaves another
  connection's `PRAGMA data_version` as it was; 250 games go in 100, 100 and 50.)*
- [x] Today's behaviour stands: tools are left out, covers are found, play time is imported, and every earlier test of
      `SteamTests.cs` passes unchanged but for how it makes its `appinfo.vdf`.

  *(Its 59 cases pass, against the Core of `main` too. What changed in the file is the writer of `appinfo.vdf`, and
  `Eventually`, which is `internal` now.)*
- [x] **Not more fragile than before:** an app nobody has installed whose entry holds a value of an unknown kind costs
      neither the tools filter nor the covers nor the facts of any other app.

  *(`An_app_nobody_has_installed_with_a_surprise_in_its_entry_…`, with that app first in the file: the tool after it is
  left out, the next game's cover is asked for where its entry says, its facts are stored and the log says nothing. Five
  surprises: the unknown kind, a key the table does not have, a text and a block that never end, and a megabyte of the
  zeros a power loss leaves.)*
- [x] `GetInfo` of a Steam game has its developer, date and genres, `LinkState.NotAsked` and no `Entry`; the genre
      filter of `GetGames` finds Steam games and games added by hand under one genre. (AC 14, 18)

  *(Most cases read the facts through one helper, `Known`, which asks `GetInfo` and asserts `NotAsked`, no `Entry` and no
  description. `With_a_working_RAWG_key_…`: genre 4 finds Portal 2 and DOOM, which was added by hand and has its genre
  from RAWG.)*
- [x] With ticket 16's RAWG step and a working key, no Steam game is asked about, and its facts stay.

  *(The same test: three requests in all, the key's check and DOOM's two. Portal 2 keeps what Steam says, though the
  made-up RAWG knows another Portal 2.)*
- [x] The log line is asserted by substring; it counts games and names none.

  *(With 1, 2 and 250 games; `A_second_refresh_…` also looks for the games' names in the whole log.)*
- [x] `dotnet test` passes.

  *(`dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`: 559 passed, 0 failed, 0 skipped
  (509 on `main` before).)*

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`.
- One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
- Then one folder made by `seed.ps1` and two starts of it through `start.ps1` (design "Agent Runs of the App"; no keys
  at all; never Settings' Steam-folder Reset; never Play, Enter or double-click a Steam tile;
  `%LOCALAPPDATA%\GameLauncher` is never touched): after the first, the log says that the files gave the facts of 5
  games; the second says nothing of them.
- The author's own Steam files are never read: every `appinfo.vdf` in a test or a check is made up.
- No benchmark: ticket 14 measures the refresh of 5,000 games with facts.

## Notes

- Nothing shows genres before tickets 12 and 14; the log and the tests are what there is to see.
- `SteamTests.WriteAppCache` has the file's layout: header, entries with their 60 bytes of bookkeeping, the table of
  strings. It writes no 32-bit numbers under `common` yet, and no blocks under `extended`.

## Comments

### What was done

- **`Library.cs`**: `GameFacts` and `Findings.Facts`; `SaveFacts`, which `Ask` calls once `Changed` was raised and the
  covers were started.
- **`Library.Online.cs`**: `WriteGenres(game, genres)` and `SecondsOf(day)`, out of `WriteLink` now that each has a second
  user.
- **`Steam.cs`**: `AppCache` gives a `CachedApp` (type, cover, facts) for every app of the file, each read by `ReadApp` in
  one walk. `Find` is gone. The map is `SteamIntegration.Genres`.
- **Tests**: `SteamFactsTests.cs`; in `SteamTests.cs` one writer, `WriteAppCacheOf`, that takes whatever values a test
  gives an app, under the old `WriteAppCache`; in `PassTests.cs`, that facts start no pass.
- **Check scripts**: `seed.cs` writes `steam\appcache\appinfo.vdf`. The five games' genres, developer and dates are what
  the store's `appdetails` answered on 2026-12-15, but for Portal 2's date, which Steam's own file does not have.
- Commits on `external-sources/17-steam-games-own-information`: `f291c7e` the tests' writer alone; `2e4aef6` the facts;
  `aac452a` the check scripts; then this docs commit.

### Decisions

Those the design left open are in it now (Changelog, "2026-12-15, ticket 17").
- **A file that cannot be read gives nothing at all.** Before, what was read ahead of an impossible size still served the
  tools filter and the covers. A reading can also take a stored value away now, so half a file counts for nothing.
- **The table of strings is checked against its own count.** In a file cut short there, every app would still read well,
  but the last key would not be what it was: the values under it would look gone and be deleted.
- **The walk keeps its own list of the blocks it is in**, in place of calls inside calls. A megabyte of zeros is 200,000
  blocks inside one another, and a stack that runs out ends the launcher, whatever is caught. Until now only an installed
  app's entry could do that.
- **An installed app whose entry cannot be read has a log line of its own**, with the app id, at every refresh, as a file
  that cannot be read has.
- **A developer is cleaned as RAWG's is**: without spaces around the name, blank ones passed over, each once. **A number of
  0 or less is no date**, and an original date that is none gives way to Steam's.
- **The facts are written after the covers were started**, so that a first refresh of a large library does not hold them
  back.
- **Whether genres differ goes by their ids.** The name kept is RAWG's ("Massively Multiplayer"); the App has its own.

### That the tests can fail

Each rule was broken once in a copy of the Core outside the repository, and this ticket's tests and `SteamTests.cs` run
against it: 29 rules, 28 noticed, two of them (genres in another order than the stored ones; a walk that leaves its
entry) only after a test was sharpened for it. Those that matter most:

| Broken | What failed |
|---|---|
| an odd entry ends the reading of the file | `An_app_nobody_has_installed_with_a_surprise_…` and `An_installed_app_with_a_surprise_…`, all ten cases |
| the day in UTC; the day eight hours behind UTC all year | `The_day_is_the_one_in_Pacific_time_…` |
| everything is written at every refresh; genres compared in the file's order, or with one of them twice | `A_second_refresh_writes_nothing_…` |
| `link_rule` and `generation`, `summary`, or `sgdb_hero` written over | `Everything_else_in_a_games_online_row_stays_as_it_is` |
| what was read ahead of the damage is used; a cut table is taken as it is; an entry may reach past the apps | `A_file_that_is_missing_or_cannot_be_read_…` |
| an app the file does not have loses its facts; a value that is gone stays | `An_app_the_file_does_not_have_keeps_…` |
| only installed apps are read | `A_game_that_is_no_longer_installed_has_its_facts_too` |
| Steam's genre ids are stored as they are | 36 cases |
| `Changed` raised for facts; the event raised under the lock, before the commit; 1,000 games in one go | `Two_hundred_and_fifty_games_…` |
| a failed write ends the refresh | `Facts_that_cannot_be_written_cost_nothing_else_…` |
| a pass is started for facts | `PassTests.What_Steams_own_files_say_of_its_games_starts_no_pass` |

The one not noticed: no look at `_disposed` before each transaction. The closed connection throws then, and a closed
library logs nothing, so it comes to the same. The look stays, as R7 has it everywhere.

### The app check

One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64` (no warnings), then `seed.ps1` and two starts through
`start.ps1` on `$env:TEMP\gl-17`, each closed through `WindowPattern.Close`. No keys; nothing in the window was pressed.
Nine tiles and no TCP connection both times.

The first start:

    15:40:48 Refresh: Steam has 5 game(s) installed, 5 of them new or changed; 0 no longer installed; 0 folder(s) could not be looked into.
    15:40:48 Refresh: Steam's files gave the genres, developer or release date of 5 game(s) anew.

The second, where nothing follows:

    15:41:02 Refresh: Steam has 5 game(s) installed, 0 of them new or changed; 0 no longer installed; 0 folder(s) could not be looked into.

In a copy of the library after that: Valve for all five; 2012-08-21, 2013-07-09, 2004-11-16 and 2007-10-10, and no date
for Portal 2; Action for all, Strategy too for Dota 2 and Adventure too for Portal 2; no link, no description.

### For later tickets

- **08**: nearly every Steam game has an `online` row from its first refresh on, with the `sgdb_*` columns as a new row has
  them. What is pending goes by those columns, and a write has to expect the row.
- **10**: `online.summary` stays null for a Steam game: its description is `steam_descriptions`' alone. The store's answer
  has the date that Steam's file lacks for Portal 2 ("Apr 18, 2011", in words of the language asked for); it stays unused
  (C18).
- **11**: `WriteGenres(game, [])` takes a game's genres away. Nothing of 11 may do that to a Steam game, nor touch its
  `developer` and `released`: they would be missing until the next refresh of the library.
- **12**: a Steam game's developers, day and genres are in `GetInfo` by the time `Refresh()` returns, with `Link` `NotAsked`
  and `Entry` and `Summary` null. `OnlineDataChanged` tells of them after `Changed`, from a background thread, with up to
  100 ids at a time. Nothing in the App listens to it yet. On a seeded folder Portal 2 is the page without a date.
- **14**:
  - The first refresh of 5,000 Steam games raises `OnlineDataChanged` 50 times in a row: the union of N17 is needed.
  - `WriteAppCache` in `seed.cs` is the short writer to copy for the benchmark; `SteamTests.WriteAppCacheOf(steam, apps)`
    is the one for tests.
  - Every app of the file is walked at every refresh now. `--benchmark-steam` is the first thing that shows what it costs.

### Not verified

- **A real `appinfo.vdf`**: none was read, as the rules ask. Where the values are is design "Service Facts", counted in the
  author's file before this ticket. Values of the kinds 3, 4, 6 and 10 are passed over by the lengths that Steam's binary
  key-values give them elsewhere; whether this file ever has one is not known. A wrong length would cost that app alone.
- **How long a real file takes**: all its apps are walked, not only the installed ones, within the 30 s a refresh waits for
  an integration. Nothing was measured here (no benchmark in this ticket).
