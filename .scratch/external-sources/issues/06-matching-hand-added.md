# 06 — Core: matching games added by hand

Status: done
Blocked by: 05

> 2026-12-15: IGDB was replaced by RAWG (`spec.md`, C13). Ticket 16 changes what is asked; the normalisation, the pick,
> the step and the priority set built here stay. The rest of this file says what was built then.

Spec: `.scratch/external-sources/spec.md` — acceptance criteria 5 (IGDB, games added by hand), 7 (the trigger after
the cover), 19, 22, 24; C6
Design: `.scratch/external-sources/design.md` — The Pass (order steps 1 and 3; triggers); IGDB request shapes
(search, matching, name normalisation); Fetched-once failure classes; The whole link stamp; Who writes `games.cover`
(`AddManualGame`); Logging; Test Plan (`MatchingTests`, the fetched-once cases for 06)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/06-matching-hand-added`, in numeric order.

## What to build

A game added by hand is linked to one IGDB entry by its name, and a game a page waits for is served first.

- `Igdb.cs`:
  - `Search`: `search "<name>"; fields name,summary,first_release_date,genres.name,involved_companies.developer,
    involved_companies.company.name,total_rating_count,external_games.uid,external_games.external_game_source;
    limit 10;`, with `"` and `\` stripped from the name; never sorted;
  - `Normalise`: NFKC; drop `™ ® ©` and apostrophes; other punctuation and symbols become spaces; lower-case
    (invariant); collapse spaces and trim;
  - `Pick` (AC 19): the results whose normalised name equals the game's; of several, the most `total_rating_count`,
    ties keeping search order; with none equal, the first result; with no result, none. `link_rule` records
    `'exact'`, `'first'` or `'none'`.
- `Library.Online.cs`:
  - the IGDB step for games added by hand (order step 3), while IGDB is usable and not stopped: one search each, 20
    per chunk, written as in ticket 05: under the whole link stamp, link and data in one transaction (3b),
    `INSERT … SELECT … WHERE EXISTS`, the failure classes, the skip set, `failed_runs`, the breaker, and
    `OnlineDataChanged` per chunk;
  - the priority set (K6, order step 1): games a page is waiting for, one at a time, served before each next chunk. A
    game in this start's skip set does not rejoin the priority set when its page is opened again in the same start
    (3b). Ticket 08's hero rule adds games to it.
- `Library.cs:648-657`: `AddManualGame` triggers a pass **after** its cover is written (after `:657`, R1). The
  conditional cover write itself comes in ticket 08.
- `Library.cs:673-718`: a comment in `EditManualGame`: a rename does not relink.
- The log line per game: `Online: "Doom" linked to IGDB 7351 "DOOM" (2016): exact name, 3 candidate(s).` /
  `…: first result.` / `…: no result.` (gate 07 reads these).
- Linking never renames the game (AC 22).

## Acceptance criteria

- [x] `MatchingTests.cs`:
  - **normalisation (theory):** "DOOM"/"Doom", "Half-Life 2"/"Half Life 2", "Baldur's Gate"/"Baldurs Gate",
    "Portal™"/"Portal";
  - **most ratings** among exact names; ties keep search order;
  - **fallbacks:** first result; no result → `none`, not asked again;
  - **AC 22:** never renames;
  - **escaping:** quotes and backslashes sent safely;
  - **scope:** adding a game asks IGDB for it alone; editing a name does not relink;
  - **K6:** a priority game is searched before the next chunk; a game skipped in this start does not rejoin the
    priority set.

  *(`MatchingTests.cs`, 14 cases. Normalisation: a Theory over the four pairs, each pair giving the same text
  ("doom", "half life 2", "baldurs gate", "portal"), plus "Baldur’s Gate" with a typographic apostrophe. Most
  ratings: for "Doom", IGDB finds "Doom II" (999 ratings), "Doom" (500), "DOOM" (900), "doom" (900) and "DOOM 3"; the
  link is "DOOM" (7351), rule `exact`, ahead of "doom" with as many ratings, with its summary, developer (not the
  publisher), 2016-05-13, its genre and the Steam app id among its other stores' records (`steam_app_id = 379720`, a
  GOG record left out); the one request is `search "Doom"; fields …; limit 10;` with no `sort`. First result: "Quake
  Champions Beta" is linked to the first found, rule `first`. No result: `none`, `failed_runs = 0`, and a reopened
  library sends nothing. AC 22: "Doom" and "quake 2" keep their names, in `GetGames` and in `games.name`. Escaping:
  `The "Quoted" \Back\slash; Game` is sent as `search "The Quoted Backslash; Game"; …`, and a name of `"` and `\`
  alone sends nothing and is `NoMatch`. Scope: with two games linked, a game added after `StartOnlineSources` gets a
  pass that sends exactly one request (its search, no token) and one `OnlineDataChanged` with its id; a rename after
  it sends nothing, also on the next pass, and keeps `exact|7351`. K6: 25 games; while the first search is held,
  `Online.Prioritise` takes game 24; the searches go 1–20, 24, 21–23, 25, and the events carry 20, 1 (game 24) and 4
  ids. Skipped: a game whose answer could not be read is refused by `Prioritise` and the next pass sends nothing.)*
- [x] The fetched-once cases for games added by hand:
  - **never final:** one hand-added game whose answer cannot be read → skipped for the start, `failed_runs = 1`, no
    "none"; asked after the others at the next start; a success puts `failed_runs` back to 0;
  - **systematic failure across starts:** ticket 05's test gains the 20 hand-added games: a 400 to every IGDB request
    across 10 starts (300 Steam and 20 hand-added games) settles no game, and each start sends IGDB at most 3 data
    requests.

  *(Never final: "Hand 1" answered with an HTML 200; a second pass of the same start does not search it again;
  `failed_runs = 1`, `NotAsked`, nothing pending, no `OnlineFailed`. At the next start, with two newer games, the
  searches go "Hand 4", "Hand 5", "Hand 1", and "Hand 1" is linked with `failed_runs = 0`. Systematic:
  `IgdbTests.A_400_to_every_request_across_10_starts_…` now adds 20 games by hand. Each start sends 1–3 IGDB requests
  (three in fact: 250 and 50 app ids, then one search, which trips the breaker). After 10 starts no `link_rule` is
  stored, `CountPending(Igdb)` is 320, the 300 Steam games have `failed_runs = 10`, and ten games added by hand have
  `failed_runs = 1`: each start searched a different one, since one that failed goes after the others.)*
- [x] Each link line above is asserted by substring in a test.

  *(`Online: "Doom" linked to IGDB 7351 "DOOM" (2016): exact name, 3 candidate(s).`, `Online: "Quake Champions Beta"
  linked to IGDB 10 "Quake Champions" (2017): first result.`, `Online: "Made-up Game (test)" not linked to IGDB: no
  result.`, and `… not linked to IGDB: no result (its name has nothing to search by).`; also `Online: an IGDB answer
  about "Hand 1" could not be read (200 from api.igdb.com /v4/games); asked again at the next start, after the
  others.` and the same with a 400.)*
- [x] `dotnet test` passes.

  *(`dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`: 402 passed, 0 failed (388
  before: 14 new cases in `MatchingTests.cs`; one test changed, the systematic one in `IgdbTests.cs`).)*

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- After this ticket comes gate 07, the author's live check of IGDB's Steam source id and quoted uids. A fix it finds
  becomes ticket 16, before 08.
- Line numbers date from `89950c2`; find the code by name if they moved.

## Comments

### What was done

- **`Igdb.cs`**: `Search(name)` builds `search "<name>"; fields name,summary,first_release_date,genres.name,
  involved_companies.developer,involved_companies.company.name,total_rating_count,external_games.uid,
  external_games.external_game_source; limit 10;` with `"` and `\` taken out, never sorted; it is null for a name of
  nothing else. `Normalise(name)`: ™ ® © out, NFKC, apostrophes (`'`, `‘`, `’`, `ʼ`) out, every character that is not a
  letter, a mark or a digit a space, lower case (invariant), one space between words and none at the ends.
  `Pick(name, found)` (AC 19) returns the entry, the rule (`exact`, `first`, `none`) and how many found had the game's
  name; of several, the most `total_rating_count`, ties in IGDB's order. `ReadGames` now also reads the first Steam uid
  (`external_game_source = 1`) of a game's `external_games`, which only a search asks for.
- **The step** (`Library.Online.cs`, `LinkHandAddedGamesAsync`), after the Steam games' step: the pending games added
  by hand (`failed_runs, id`), 20 at a time, one search each through `AskForStepAsync`, then one `Write` for the chunk:
  the whole stamp read with the pending row, link and data in one transaction, `INSERT … SELECT … WHERE EXISTS`,
  `failed_runs + 1` and the skip set for class 2, the shared breaker, `OnlineDataChanged` per chunk. A search answer is
  about one game, so an unreadable one, a 400/422 or one over the cap is class 2 at once, with no halving. Each link's
  log line is written in `Write`, under the lock, only for a game whose answer was written.
- **The priority set** (K6) is in `Online`: `Prioritise(id)` (false, and nothing changes, for a game IGDB skips this
  run) and `NextPriority()` (which lets go of games skipped since). `SearchWaitedForAsync` serves it one game at a
  time, each written in its own transaction with its own `OnlineDataChanged([id])`, before every chunk of **both**
  IGDB steps. A game searched in this pass already, or no longer pending, is let go.
- **Shared code, generalised**: `PendingGame` is the base of `SteamPending` and the new `HandAddedPending`; `Outcome`
  carries the rule and the log line; `WriteLink(game, entry, rule)` takes the rule ('none' whenever there is no
  entry); `About` takes any pending games. `CountPending(Igdb)` adds the games added by hand.
- **`Library.cs`**: `AddManualGame` calls `AskOnlineAgain()` after its cover is written and the lock is let go (R1);
  its doc says so. `EditManualGame` has the comment that a new name does not link the game again.
- **Tests**: `MatchingTests.cs` (new); `FakeWeb.Igdb.Game` gains `External` (other stores' records), `FakeWeb.Igdb`
  gains `SearchTerm`, and `AnswerIgdb` answers searches from an optional dictionary of names; the systematic test in
  `IgdbTests.cs` gains 20 games added by hand.
- Commits on `external-sources/06-matching-hand-added`: the code and tests (`feat: games added by hand linked to IGDB
  …`), then this docs commit.

### Judgement calls

- **The "no result" line.** The design gives `…: no result.` after a prefix that names an IGDB game. With none, the
  line is `Online: "Made-up Game" not linked to IGDB: no result.` The design's Logging list now shows it whole.
- **"3 candidate(s)"** counts the games found whose name equals the game's (the ones the most-ratings rule chose
  among), not every game the search found. The "first result" line has no count.
- **™ ® © go before NFKC.** NFKC makes ™ the letters "TM", so "Portal™" would not equal "Portal" with the design's
  order read literally. **"Other punctuation and symbols"** is read as everything that is not a letter, a mark or a
  digit (spaces, controls and format characters too), which all become one space.
- **A name with nothing to search by** (only `"` and `\`, which the search drops) sends no request and is stored as
  `none` with the line `… not linked to IGDB: no result (its name has nothing to search by).` Sending `search "";`
  would cost a request at every start, or a "none" from an answer to nothing. A `ponytail:` comment says how to change
  it.
- **The priority set is served before each chunk of the Steam step too**, not only of the hand-added step: a page
  waiting for a game added by hand would otherwise wait behind every Steam chunk (~11 s for 5,000 Steam games).
- **A name normalised to nothing never equals one**: a game named "!!!" is not an exact match for an IGDB game named
  "???"; the first result is taken.
- **The Steam app id of a search result** is the first `external_games` record with `external_game_source = 1`, kept
  in `online.steam_app_id` for ticket 08 to follow (AC 20). It rests on the same unverified source id that gate 07
  checks.
- **The predicate "a hand-added game waits for its link"** (IGDB usable, not stopped, `failed_runs = 0`) was not built:
  this ticket does not ask for it. `IsUsable(Igdb)` and `Online.IsStopped(Igdb)` exist; the row's `failed_runs` is
  08's to read.
- **No summary line** for the step: each game has its own line, which gate 07 reads.

### For later tickets

- **Gate 07** (the author, on `C:\Temp\gl-g07`): once the keys check as Working, a pass runs at once (no Refresh
  needed): the 5 Steam games, then the 4 games added by hand, one search each, a few seconds in all. In `logs\`
  look for:
  - `Online: IGDB linked N of 5 Steam game(s) in … request(s); … have no IGDB record.` — N > 0 settles
    `external_game_source = 1` and the quoted uids;
  - `Online: "DOOM" linked to IGDB <id> "<name>" (<year>): exact name, <n> candidate(s).` and the same for `"Portal"`
    — the search shape works. IGDB has more than one DOOM; the one with most ratings wins, so any DOOM is right;
  - `Character Map (test)` and `Broken Game (test)` are searched too (their names go to IGDB; both are made up): a
    `first result` or a `no result` line for them is the rule working, not a failure;
  - a failure looks like `Online: an IGDB answer about "DOOM" could not be read (400 from api.igdb.com /v4/games); …`
    (the search query is refused: a fix ticket), or `Online: IGDB stopped for this run: 3 answers in a row could not
    be read (…)`. A second start sends nothing for these games (AC 16).
  - If the wrong secret is saved while the first pass still runs, the pass's next token request is refused and IGDB
    stops for the run with a notice; saving the right secret clears the stop and its check starts a pass again.
- **08**: `Igdb.Normalise` is the SteamGridDB term (K7). `Igdb.Pick(name, found)` works on `IgdbGame`s; the
  autocomplete pick (C6, no ratings) needs its own few lines. `online.steam_app_id` is filled for a game added by hand
  whenever IGDB records a Steam uid for its entry. The hero rule calls `Online.Prioritise(game.Id)` (it returns false
  for a skipped game: then the hero goes by the game's own name) and `AskOnlineAgain()`. The priority set is served
  only between IGDB chunks: a page that starts waiting while the SteamGridDB step runs is searched in the next pass
  (the again-flag), after that step ends; serve `SearchWaitedForAsync` between covers too if that wait shows. The
  cover write in `AddManualGame` is still unconditional; its R1 form is 08's, and the trigger already follows it.
- **11**: `WriteLink(game, entry, rule)` writes any rule; Link writes `'player'`. Refresh data on an automatic link of
  a game added by hand is one `SearchAsync` + `Write` under the bumped stamp; `SearchIgdbAsync` can reuse
  `Igdb.Search` and `Igdb.ReadGames` (`Released` gives the year) with `interactive: true` (`AskForStepAsync` is the
  pass's, not interactive). A name with nothing to search by gets `null` from `Igdb.Search`.
