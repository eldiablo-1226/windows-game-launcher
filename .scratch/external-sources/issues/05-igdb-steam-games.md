# 05 — Core: IGDB for Steam games, metadata, genres in queries

Status: done
Blocked by: 03

> 2026-12-15: IGDB was replaced (`spec.md`, C13, C14). Ticket 16 takes its step out of the code, and ticket 17 gets a
> Steam game's information from Steam's own files. The pass, the stamp, the failure classes, the genre tables and the
> genre filter built here stay. The rest of this file says what was built then.

Spec: `.scratch/external-sources/spec.md` — acceptance criteria 4, 5 (IGDB), 6, 11 (data), 14 (core), 15 (core), 16,
18, 24; C7
Design: `.scratch/external-sources/design.md` — D3, D5; The Pass (start and triggers, order step 2); Fetched-once
failure classes; The whole link stamp; IGDB request shapes; Events and Notices; Logging; Test Plan (`IgdbTests`,
`GenreTests`, `PassTests`, the fetched-once cases for 05)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/05-igdb-steam-games`, in numeric order.

## What to build

Steam games are linked to IGDB by app id, their description, genres, developer and release date are stored, and the
grid can be filtered by genre.

- New `src/GameLauncher.Core/Igdb.cs`: `ExternalGames`, `Games`, JSON parsing into
  `(igdbId, steamAppId, summary, developer, released, genres, ratings)`, and C7's pick (most `total_rating_count`; on
  a tie, the lowest id). Request shapes exactly as design "IGDB request shapes"; the token from ticket 03.
- `Library.Online.cs`, the IGDB step for Steam games (order step 2), while IGDB is usable and not stopped:
  - pending games ordered by `failed_runs, game_id`; chunks of ≤ 250 uids to `/v4/external_games` with
    `external_game_source = 1`, quoted uids and `limit 500`; then `/v4/games` by id in chunks of ≤ 250 ids, without
    `external_games.*`; never a name search (AC 18);
  - **halving** only when an answer's count reaches its `limit` (R4: nothing in it is stored as "none"; a single uid
    at the limit keeps the entries it got) or goes over the 16 MB cap (down to single games; a single game over the
    cap is class 2);
  - **the three failure classes** (item 2): a certain none is stored (`link_rule = 'none'`); an unreadable answer or
    a 400/422 is never stored as "none": the games stay pending, join the per-run skip set, and get
    `failed_runs + 1` once per start, which only orders the queue and goes back to 0 on a success; three class-2
    failures in a row stop IGDB for the start with `Error` (the breaker); class 3 stops the source;
  - **writes**: ≤ 100 games per transaction, via `INSERT … SELECT … WHERE EXISTS` (R3), each only if the game's
    whole link stamp `(generation, link_rule, igdb_id)` is unchanged since it was read before the request, a game with
    no `online` row reading as `(0, null, null)` (item 1); a game's link and its data in the same transaction under
    one stamp check (3b); genres into `genres` and `game_genres`;
  - `OnlineDataChanged(ids written)` after each written chunk, raised outside `_gate`; metadata-only writes never
    raise `Changed` (K5, S3).
- **Triggers** (D1): `Ask` starts a pass when the refresh saved new or changed games (`changed > 0`,
  `Library.cs:878-884`, N16); a `finally` in `GetCovers` (`Library.cs:893-927`) records "Steam covers settled" for the
  run and starts a pass (S12); a key that checks as `Working` starts a pass.
- `CountPending(Igdb)` counts what this step would ask now; 0 when IGDB is stopped.
- `GetInfo(Game)`: summary, developer, `released` read as a UTC `DateOnly` (N10), genres, `LinkState`; only what is
  known. `GetGenres()`: the genres at least one game has.
- `Library.cs:540-582`: `GetGames(..., long? genre = null)`; the `EXISTS` clause on `game_genres` appended to the
  `WHERE` at `:552-553` only when a genre is set; its parameter at `:557-559` (D3).
- Log lines, as design "Logging": `Online: IGDB linked … of … Steam game(s) in … request(s); … have no IGDB record.`;
  `… may be cut short (500 entries); asked again in halves.`; `… could not be read (400 from api.igdb.com
  /v4/games); asked again at the next start, after the others.`; `Online: IGDB stopped for this start: 3 answers in a
  row could not be read (…).`
- The never-throw contract (R7) holds for every request of the step.

## Acceptance criteria

- [x] `IgdbTests.cs`:
  - **AC 18:** by app id, ≤ 250 uids per request, `external_game_source = 1` and quoted uids, never `search`;
  - **AC 11:** summary, developer, date and genres stored; `released` 1999-12-31 23:30 UTC reads as 1999-12-31 in any
    local zone (N10);
  - **no record:** stays unlinked, not asked again;
  - **pacing:** starts ≥ 275 ms apart (the clock helper);
  - **token:** 401 → one new token and one retry; a second 401 → Refused; a cached token reused after reopen and
    replaced a day before expiry;
  - **AC 16:** a fully fetched library sends nothing at reopen;
  - **AC 4/5:** IGDB alone sends nothing to SteamGridDB hosts;
  - **R3:** a game removed while its chunk is in flight: the others are written, no row for it, no foreign-key
    failure;
  - **the stamp check:** an answer whose game's stamp changed while its request was in flight (changed through an
    `internal` seam, since Link and Refresh data land in ticket 11) is not written. The plan's two public-call cases,
    "Refresh data during a chunk" and "relink of a row-less game", are written in ticket 11;
  - **K5/S3:** `OnlineDataChanged` carries exactly the written ids; a metadata-only chunk raises no `Changed`.

  *(`IgdbTests.cs`, 21 cases. The exact query strings: 250 + 50 uids, all quoted, `external_game_source = 1`,
  `limit 500`, POST, no `search` and no `external_games.` anywhere; then `/v4/games` by 250 + 50 ids. A Theory over
  UTC, UTC+14, UTC−12 and UTC+5 (`FakeTimeProvider.SetLocalTimeZone`) reads 1999-12-31 23:30 UTC as 1999-12-31.
  Developers are the companies marked `developer`, not the publisher; genres are stored and listed. An unknown app id
  is `NoMatch`, and the next start sends nothing. Seven requests for 600 games, each ≥ 275 ms after the last
  (`Sent.At`). A reopen of a fully asked library sends nothing, not even a token. With `Forbid(SteamGridDb)`, IGDB
  alone links every game. R3: a game deleted while `external_games` is held gets no `online` or `game_genres` row,
  the other two are written, and no "a pass failed". Stamp check: a Theory, a player link (`'player'`, 4242) or a
  generation bump written into the row while the request is held; that game is left exactly as written, and the
  others are written. K5/S3: 250 games give events of 100, 100 and 50 ids, exactly the written ones, and `Changed` is
  never raised. Token cases: not repeated here. `KeyTests` already has
  `A_401_from_IGDB_gets_one_new_token_and_one_more_try`, `A_second_401_from_IGDB_with_a_new_token_refuses_the_keys`
  and `IGDB_asks_Twitch_for_a_token_once_and_reuses_it_also_after_a_reopen_until_a_day_before_it_lapses`, as the
  brief said. The pass's own requests go through the same `AskIgdbAsync`.)*
- [x] `GenreTests.cs`:
  - **AC 14:** `GetGenres` lists only present genres; `GetGames(genre:)` combines with view, search, sort and not
    installed;
  - **AC 15 (S8):** `EXPLAIN QUERY PLAN` of the filtered query shows `game_genres` searched by its primary key, and
    the unfiltered query has no `game_genres` at all;
  - **AC 11:** `GetInfo` returns only what is known.

  *(Three tests. Of four genres, the one no game has is not listed. The filter is checked within the Steam, Manual,
  Favorites and Hidden views, a search, the time-played sort and not installed; with no genre, every game, as before.
  S8: the plan's step for `gg` is a `SEARCH` on both key columns, never a scan, and the unfiltered query has no
  `game_genres` in its text or plan. The bundled SQLite picks the covering index `game_genres_game (game_id=? AND
  genre_id=?)`, not the primary key; see Comments. `GetInfo` maps every `link_rule` (null, `appid`, `exact`, `first`,
  `none`, `player`, `unlinked`, and a row with only `failed_runs`). An empty text reads as null. It returns neutral
  values after `Dispose`, and `GetGenres` returns empty.)*
- [x] `PassTests.cs`:
  - **K1:** 600 Steam games, with a stub SteamGridDB step: every IGDB request precedes the first SteamGridDB request;
    `CountPending(Igdb)` reaches 0 before it;
  - **R7 for a pass request:** `Dispose` while `FakeWeb` holds an IGDB request, then release: no exception, no log
    line after `Dispose`, no crash marker, nothing unobserved (the non-parallel collection);
  - **N2** stays true with the IGDB step: every host unreachable → one `OnlineFailed` for IGDB, nothing written.

  *(K1: 600 Steam games and a stand-in `SteamGridDbStep` that asks for one grid. Six IGDB requests, all before the
  SteamGridDB request, and `CountPending(Igdb)` is 0 when the stand-in runs. R7: a Theory on `seesCancel`, `Dispose`
  while `external_games` is held, then release. The pass ends without an exception, the log is unchanged, there is no
  `crashed` marker, no `online` row and no unobserved exception after two GC passes, in the `Alone` collection. N2:
  two Steam games, every host unreachable. The pass sends one Twitch request; one `OnlineFailed(Igdb, Unreachable)`;
  no `online` or `game_genres` rows. Also: the pending-count and source-stop tests now use Steam games (see
  Comments). New trigger tests: a refresh with a new game starts a pass and its covers' `finally` another, and
  `CoversSettled("Steam")` holds; a refresh with nothing new starts the covers' pass alone; a key check that finds
  `Working` starts a pass, a `Refused` one does not.)*
- [x] The fetched-once cases for IGDB (design "Test Plan"):
  - **truncation (R4):** an `external_games` answer of exactly 500 entries for 250 uids → asked again in halves; no
    game of it recorded `none` from the first answer;
  - **over the cap in a chunk:** an answer over 16 MB for 250 ids → halving isolates one game; the other 249 are
    written; that game stays pending;
  - **never final:** one game whose answer cannot be read → skipped for the rest of the start, `failed_runs = 1`, no
    "none" stored; the next start asks it after the others; a success then stores its data and puts `failed_runs`
    back to 0;
  - **systematic failure across starts:** a 400 to every IGDB request across 10 starts with 300 Steam games: no game
    is settled, every one still pending, each start sends IGDB at most 3 data requests (ticket 06 adds the 20
    hand-added games);
  - **certain none:** an empty answer shorter than its limit is stored at once and never asked again.

  *(Truncation: 500 entries for 250 uids gives requests of 250, 125 and 125 uids and no `none` row; each game is
  linked from the halves' answers, not the first one. Also, a single uid with 500 entries keeps them and asks
  `/v4/games` 250 ids at a time. Over the cap: `WebTests.Zeros(Cap + 1)` for any `/v4/games` query naming one game's
  IGDB id. The halving ends at that id alone; 249 games are written with their data; that game has no link,
  `failed_runs = 1`, and no `OnlineFailed`. Never final: an HTML 200 for game 1. It is skipped on a second pass of the
  same start, with `failed_runs = 1` and `NotAsked`. At the next start it is asked after two newer games (`"4","5","1"`),
  then linked with `failed_runs = 0`. Systematic: 300 games, a 400 to everything, 10 starts. Each start sends 1–3 IGDB
  requests (two in fact: 250, then 50). No link is stored, all 300 are pending, `failed_runs = 10`. Certain none:
  `[]` for three uids gives three `NoMatch`, and the next start sends nothing. The breaker: 800 games, 422s. Three
  requests, one `OnlineFailed(Igdb, Error)`, the key still `Unchecked`, 750 games with `failed_runs = 1`, and all 800
  pending again after a reopen.)*
- [x] Every log line above is asserted by substring in a test; no key, secret or token appears in any.

  *(Asserted: `IGDB linked … in … request(s); … have no IGDB record.` (three tests), `… may be cut short (500
  entries); asked again in halves.`, `… was over 16 MB; asked again in halves.` (new, see Comments), `an IGDB answer
  about "Game 137" could not be read (an answer over 16 MB from api.igdb.com /v4/games); …`, `… about "Game 1" … (200
  from api.igdb.com /v4/external_games) …`, `… about 250 Steam game(s) … (400 from api.igdb.com /v4/external_games);
  asked again at the next start, after the others.`, and `Online: IGDB stopped for this run: 3 answers in a row could
  not be read (422 from api.igdb.com /v4/external_games).` The breaker test also checks with `KeyTests.FilesContaining`
  that no file under `logs` holds the client id, the secret or the Bearer token that was sent.)*
- [x] `dotnet test` passes.

  *(`dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`: 388 passed, 0 failed (359
  before: 29 new cases; three tests changed).)*

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- The SteamGridDB step comes in ticket 08; until then the pass stops after the IGDB steps.
- Line numbers date from `89950c2`; find the code by name if they moved.

## Comments

### What was done

- **`Igdb.cs`** (new): `IgdbGame` (id, name, Steam app id, summary, developer, release seconds, genres, ratings).
  It has the two query builders, `ExternalGames` and `Games`, word for word as in "IGDB request shapes", with uids
  quoted and `"` and `\` dropped from them. It reads both answers (`ReadExternalGames`, `ReadGames`) and holds C7's
  `Pick`: the most `total_rating_count`, and on a tie the lowest id. A reader returns null for anything that is not an
  array of readable entries, and the step takes that as class 2.
- **The step** (`Library.Online.cs`, `LinkSteamGamesAsync`): the pending Steam games (`failed_runs, id`), 250 at a
  time, each asked at most once per pass. `external_games` first, then `games` by the distinct candidate ids, 250 at a
  time. Halving happens on an answer at its limit (more than one game) or over the cap, down to one game or one id. A
  single game over the cap, an unreadable body, or any status other than 401/403 is class 2. Class 3 is what
  `AskIgdbAsync` already stops on. Writes are ≤ 100 games per transaction under `_gate`. Each write first compares the
  game's whole stamp with the one read with the pending row. The link, the data and the genres go in together; a
  failure is written only as `failed_runs + 1`, under the same check. `OnlineDataChanged` is raised outside the lock
  per transaction, with the games linked or found to have none.
- **The pass** is now async (`RunPassesAsync`): the IGDB step, then `SteamGridDbStep`, a no-op slot for ticket 08.
  The `#pragma warning disable CS0067` on `OnlineDataChanged` is gone.
- **Triggers**: `Ask` calls `AskOnlineAgain()` when `changed > 0`. `GetCovers` has a `finally` that calls
  `Online.SettleCovers(source)` and `AskOnlineAgain()`. `CheckKeyAsync` calls `AskOnlineAgain()` after the lock when
  it kept `Working`. Before `StartOnlineSources` each of these only sets the flag, as before.
- **Reading**: `GetInfo`, `GetGenres`, and `GetGames(..., long? genre = null)` built from `Library.GamesQuery(byGenre)`.
  The `EXISTS` clause is added only with a genre; `$genre` is always bound, `DBNull` without one.
- Commits on `external-sources/05-igdb-steam-games`: the code and tests (`feat: IGDB for Steam games …`), then this
  docs commit.

### Judgement calls

- **"For this run", not "for this start".** `Stop` has one wording for every source, "stopped for this run", which
  ticket 03 settled. The breaker goes through `Stop` with its own reason, so its line is `Online: IGDB stopped for
  this run: 3 answers in a row could not be read (…).` The design's Logging line is changed to match, with a
  Changelog entry; this ticket's brief above keeps the old words.
- **The breaker's count** lives in `Online` (`AnswerUnusable`, `AnswerRead`), per source, for the run. Any answer that
  was read resets it, and so does a new key (`KeySaved`). The stop is sent under the key generation read just before
  the third request (`AskForStepAsync` reads `Online.Generation` before sending, since `AskIgdbAsync` does not return
  it). So a key saved meanwhile is not stopped by an old key's answers.
- **A new log line.** `Online: the IGDB answer for 250 Steam game(s) was over 16 MB; asked again in halves.` The design
  had a line for the limit case only; the cap case would otherwise halve silently. Added to the design's Logging list.
- **`CountPending(Igdb)` counts Steam games only.** It counts exactly what this step would ask now, as the brief says.
  Games added by hand join it in ticket 06, with their step. The 03 test
  `Games_are_pending_for_each_usable_source_…` and the source-stop Theory used hand-added games and expected IGDB to
  count them. They now add Steam games, through the same SQL helper the IGDB tests use, and assert the same numbers.
- **The stamp-check seam is the database, not a new `internal` member.** The tests change the row from a second
  connection while `FakeWeb` holds the request, as ticket 11's `LinkAsync` and Refresh data will, in their own
  transaction. Two shapes: a player link (`generation 1, 'player', 4242`) and a generation-only bump on a row-less
  game. Nothing was added to Core for it.
- **S8's plan.** The bundled SQLite (Microsoft.Data.Sqlite) runs the filter as `SEARCH gg EXISTS USING COVERING INDEX
  game_genres_game (game_id=? AND genre_id=?)`, not `USING PRIMARY KEY`. In a `WITHOUT ROWID` table the secondary
  index carries the primary key's columns, so this is the same one-row probe on the whole key. The test accepts either
  index with both columns bound and refuses a scan. No `INDEXED BY` or `NOT INDEXED` was forced on the planner. The
  design's index note is corrected in the Changelog.
- **Unreadable entries.** One `external_games` entry without a numeric `game` or a string `uid` makes the whole answer
  class 2 (a `ponytail:` comment in `Igdb.cs`): no "none" is stored from an answer the launcher could not fully read.
  A `/v4/games` element without a numeric id does the same.
- **Candidates IGDB says nothing on.** If `/v4/games` was answered but omitted a candidate, that candidate competes in
  C7 with ratings −1. If it omitted every candidate, the game is linked with the lowest candidate id and no data, not
  stored as "none": IGDB did name its app id.
- **Failures and the stamp.** A class-2 game is added to the skip set at once. Its `failed_runs + 1` is also written
  under the stamp check, so a game the player linked meanwhile is not touched. Only linked and none games appear in
  `OnlineDataChanged`: a failure changes nothing a page shows.
- **The log line of a step** is written only while the library is open (`NoteIfOpen`). The step's summary line is
  written when it asked about at least one game, so an idle pass logs nothing.

### For later tickets

- **06**: `PendingSteamGames` and `CountPending(Igdb)` are Steam-only. Add the hand-added games' query to both, and
  their step after `LinkSteamGamesAsync` in `RunPassesAsync`. `WriteLink(game, entry)` writes `'appid'` or `'none'`;
  give it the rule. Reuse `LinkStamp`/`StampOf`, `Write`'s stamp check, `Unusable` (the shared breaker; it counts
  across both steps), `AskForStepAsync` and `NoteIfOpen`. The systematic-failure case adds the 20 hand-added games.
- **08**: set the real step in place of `SteamGridDbStep` (an `internal Func<Task>` the K1 test stubs). Steam's covers
  are settled when `Online.CoversSettled("Steam")` is true; the store's `GetCovers` `finally` sets it and starts a
  pass.
- **10**: nothing of the store here. `GameInfo` and `GetInfo` are ready for the page.
- **11**: Link, Unlink and Refresh data must change the stamp's fields (`generation`, `link_rule`, `igdb_id`) in their
  own transaction, so that the pass's write is dropped. The two public-call stamp cases are still to be written
  there. `GetInfo` already maps `'player'` and `'unlinked'`.
