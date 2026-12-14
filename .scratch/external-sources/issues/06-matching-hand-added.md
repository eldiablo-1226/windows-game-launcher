# 06 — Core: matching games added by hand

Status: ready-for-agent
Blocked by: 05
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

- [ ] `MatchingTests.cs`:
  - **normalisation (theory):** "DOOM"/"Doom", "Half-Life 2"/"Half Life 2", "Baldur's Gate"/"Baldurs Gate",
    "Portal™"/"Portal";
  - **most ratings** among exact names; ties keep search order;
  - **fallbacks:** first result; no result → `none`, not asked again;
  - **AC 22:** never renames;
  - **escaping:** quotes and backslashes sent safely;
  - **scope:** adding a game asks IGDB for it alone; editing a name does not relink;
  - **K6:** a priority game is searched before the next chunk; a game skipped in this start does not rejoin the
    priority set.
- [ ] The fetched-once cases for games added by hand:
  - **never final:** one hand-added game whose answer cannot be read → skipped for the start, `failed_runs = 1`, no
    "none"; asked after the others at the next start; a success puts `failed_runs` back to 0;
  - **systematic failure across starts:** ticket 05's test gains the 20 hand-added games: a 400 to every IGDB request
    across 10 starts (300 Steam and 20 hand-added games) settles no game, and each start sends IGDB at most 3 data
    requests.
- [ ] Each link line above is asserted by substring in a test.
- [ ] `dotnet test` passes.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- After this ticket comes gate 07, the author's live check of IGDB's Steam source id and quoted uids. A fix it finds
  becomes ticket 16, before 08.
- Line numbers date from `89950c2`; find the code by name if they moved.
