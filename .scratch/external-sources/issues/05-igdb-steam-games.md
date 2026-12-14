# 05 — Core: IGDB for Steam games, metadata, genres in queries

Status: ready-for-agent
Blocked by: 03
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

- [ ] `IgdbTests.cs`:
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
- [ ] `GenreTests.cs`:
  - **AC 14:** `GetGenres` lists only present genres; `GetGames(genre:)` combines with view, search, sort and not
    installed;
  - **AC 15 (S8):** `EXPLAIN QUERY PLAN` of the filtered query shows `game_genres` searched by its primary key, and
    the unfiltered query has no `game_genres` at all;
  - **AC 11:** `GetInfo` returns only what is known.
- [ ] `PassTests.cs`:
  - **K1:** 600 Steam games, with a stub SteamGridDB step: every IGDB request precedes the first SteamGridDB request;
    `CountPending(Igdb)` reaches 0 before it;
  - **R7 for a pass request:** `Dispose` while `FakeWeb` holds an IGDB request, then release: no exception, no log
    line after `Dispose`, no crash marker, nothing unobserved (the non-parallel collection);
  - **N2** stays true with the IGDB step: every host unreachable → one `OnlineFailed` for IGDB, nothing written.
- [ ] The fetched-once cases for IGDB (design "Test Plan"):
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
- [ ] Every log line above is asserted by substring in a test; no key, secret or token appears in any.
- [ ] `dotnet test` passes.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- The SteamGridDB step comes in ticket 08; until then the pass stops after the IGDB steps.
- Line numbers date from `89950c2`; find the code by name if they moved.
