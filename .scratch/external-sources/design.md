# External sources — design

Status: in progress

How the requirements in `spec.md` are met. A consensus plan (RALPLAN-DR, deliberate mode; Planner, Architect and
Critic, iterations 1–3 and 3b), approved by the author on 2026-12-14 with every clarification C1–C12 accepted as
recommended (`spec.md`, "Decided"). The plan and its reviews stay out of git, in the main checkout's
`.omc/plans/ralplan-external-sources.md` and `.omc/state/ralplan-external-sources-{architect,critic}-{1,2}.md`. The
tickets are in `issues/`; each names the sections below that it builds.

On 2026-12-15 RAWG took IGDB's place, and a Steam game's information comes from Steam itself (`spec.md`, C13–C18;
D8, D9 below). This design says what holds now. The code of tickets 03–06 was built for IGDB: ticket 16 puts RAWG in
its place and ticket 17 adds Steam's own files; what went with IGDB is in the Changelog.

Line numbers date from `89950c2` (`main` on 2026-12-14; the code is as at `72105b8`). Earlier tickets move them, so
find the code by name. A tag in parentheses (R1, K6, N14, item 2, 3b …) names the review item that asked for a rule;
"Review items" near the end says what each is.

## Requirements Summary

| Component | AC | What must hold | Tickets |
|---|---|---|---|
| Access & settings | 1 | An "Online sources" section in Settings: a SteamGridDB key field and a RAWG key field, each with a link to where it is obtained, all named for screen readers | 04, 16 |
| | 2 | Saving a key sends one check request. The state then shows beside the key: working, refused, or could not be checked | 03, 04, 16 |
| | 3 | Keys are DPAPI-encrypted for the current user. A test scans the stored bytes. No key appears in any log | 02, 03, 16 |
| | 4 | A source without a key sends nothing to that source's hosts. With no keys at all, nothing goes beyond today's requests (C1) | 03, 08, 10, 11, 16, 17 |
| | 5 | SteamGridDB works on its key alone: Steam games by app id, other games by name. RAWG works on its key alone | 08, 16 |
| | 6 | Refused key, rate limit, timeout, unreachable: one notice per source per session. Everything else keeps working, and the log names the cause | 03, 04, 08, 10 (C12), 12, 16 |
| SteamGridDB | 7 | A game with no cover, or with an icon cover, gets a 600×900 cover. A cover the player chose is never replaced | 06, 08 |
| | 8 | Hero art: for a Steam game, Steam's own (cache, then CDN) comes first and SteamGridDB after it. Games added by hand show hero art | 08, 12 |
| | 9 | Static pictures only. No NSFW, humour or epilepsy risk. The highest score wins | 08 |
| | 10 | Every download passes `Pictures.Check`. Each is kept as the launcher's own copy, so later starts make no request | 08 |
| Game information | 11 | The page shows description, genres, developer and release date when known. Nothing is shown for what is unknown. The page of a game linked to RAWG links to its page there | 12, 16, 17 |
| | 12 | A Steam game's description comes from the Steam store in the interface's language, fetched when the page first opens and then kept. Other games get RAWG's English description, marked English for screen readers | 10, 12, 16 |
| | 13 | Genre names appear in the interface's language | 12, 14 |
| | 14 | A Genre button beside Sort lists the genres present, Steam games' and other games' in one list. It combines with view, sort and search. One item clears it | 05, 14, 17 |
| | 15 | Filtering 5,000 games by genre: no visible pause, and the scroll after it does not stutter | 05, 14 |
| | 16 | A linked or already-fetched game causes no request at a later start | 08, 10, 16 |
| | 17 | Refresh data asks again for that one game | 11, 12 |
| Matching | 18 | A Steam game's genres, developer and release date come from Steam's own files: no key, no request, no link, no search by name | 17 |
| | 19 | A game added by hand: exact normalised name, a year in brackets at the end of RAWG's left out (most ratings wins), else the first search result if its name is alike (C19), else no link | 06, 16, 18 |
| | 20 | SteamGridDB finds a Steam game by its own app id, and a game added by hand by its RAWG entry's name; without a RAWG key, by the game's own name | 08, 11 |
| | 21 | "Not this game", for a game added by hand, opens a search with release years and relinks, replacing the old link's data (SteamGridDB art too, never player art). Unlink removes the link and its data | 11, 12, 13 |
| | 22 | Linking never renames the game | 06, 11, 13, 16 |
| Whole | 23 | With 5,000 games and keys set: first frame within 1 s (never later than 2 s), and no stutter. One benchmark run (here: one run of each switch, see "The benchmark") | 14, 15 |
| | 24 | Everything is testable in Core, with fake HTTP handlers | 02, 03, 05, 06, 08, 10, 11, 16, 17 |

## RALPLAN-DR Summary

### Principles
1. **The library is never at risk** (`PRODUCT.md:92`).
   - The schema only grows, in one migration guarded by `VACUUM INTO` and `LibraryTooNewException`
     (`Library.cs:1430-1458`). A tested way back (`--undo-schema-9`) exists from the first App ticket.
   - One owner of cover origin: every statement that writes `games.cover` sets where it came from, and decides from
     the row as it is under the same `_gate` hold, never from an older snapshot.
   - Every write of fetched data is conditional on the whole link stamp it was fetched under (`generation`,
     `link_rule`, `rawg_id`).
   - Failures stay inside their source, and no new public call throws.
2. **No key, no request; fetched once; a "none" is only stored when it is certain.**
   - A source is asked nothing without its key, except the Steam store (C1), and nothing while its key is refused or
     unreadable (C10).
   - Every definitive answer is stored, so a restart costs no request (AC 16).
   - A possibly truncated or unreadable answer, or a 400/422, is never stored as "none"; it stays pending and never
     settles (see "Fetched-once failure classes").
3. **Fast at five thousand** (`PRODUCT.md:93`).
   - No network work before the first frame; the pass starts on the thread pool.
   - What Steam knows of its games is read from its files with them: no request, however many games there are.
   - RAWG for every pending game added by hand first, SteamGridDB after it.
   - Metadata-only writes do not cause a library look; short `_gate` holds (≤ 100 games per transaction).
   - An indexed genre filter, checked with `EXPLAIN QUERY PLAN`.
4. **Small and dependency-free** (`PRODUCT.md:95`).
   - No NuGet package. BCL `HttpClient`, `System.Text.Json`, P/Invoke for DPAPI.
   - All behaviour lives in Core and is tested with fake HTTP handlers (AC 24).
5. **Native and accessible** (`PRODUCT.md:91`, `:99`): `PasswordBox`, `AppBarButton` + `RadioMenuFlyoutItem`,
   `ContentDialog`, screen reader names, EN/RU, `Language="en-US"` on English text.

### Decision Drivers
1. **Containment and safety**: the player's data, choices and secrets stay safe when a service misbehaves, when the
   player acts while a fetch is in flight, and when an agent checks the app (AC 3, 6, 7, 21).
2. **Startup and scroll at 5,000 games**, within each service's rate limit (AC 15, 16, 23).
3. **Code and dependency weight, and testability without UI** (AC 24; `PRODUCT.md:38`, `:95`).

### Decisions

**D1 — Where fetching lives relative to the store-integration refresh**
- **A. A separate online pass inside `Library` (chosen).**
  - `Library` becomes `partial` (`Library.cs:209`). `Library.Online.cs` holds the SQL and the orchestration of one
    background pass at a time, driven by the database: "pending" = no definitive answer stored for that source.
  - The pass starts only after `StartOnlineSources()`. Later triggers set an "again" flag while a pass runs, and the
    pass repeats only while that flag is set (N1). The triggers: a refresh that saved new or changed games
    (`changed > 0` at `Library.cs:878-884`, N16); the end of `GetCovers`; `AddManualGame`; a key that checks as
    working; a page asking for a game.
  - The Steam refresh's 30 s boundary and result (`Library.cs:284`, `:855-888`) do not change. Games added by hand are
    covered. Restarts resume from the database. The cost: a new background actor, which needs conditional writes and
    its own disposal (below).
- **B. Extend `IIntegration`/`FoundGame` with what online sources say. Rejected**: network latency would count against
  `IntegrationTimeout` (30 s, `Library.cs:284`), turning a slow service into "Steam refresh TimedOut"
  (`Library.cs:863-876`); games added by hand have no integration; `FoundGame` is per refresh and in memory
  (`Library.cs:155`). What Steam's own files say is another matter: no network is in it, and it comes with the games
  (D8).
- **C. Everything lazy, on page open.** Rejected for metadata and covers: the genre filter needs genres for every game
  (AC 14), tiles need covers (AC 7). **Kept for heroes and Steam store descriptions** (heroes are 0.5–3 MB; eager
  heroes were rejected in store-ux's D1-B; AC 12 fetches descriptions on page open).
- **D. A sidecar process or a second database.** Rejected: one transactional store (spec, Constraints), and
  `PRODUCT.md:95`.

**D2 — Where the secrets are stored**
- **A. DPAPI blobs, base64, in `settings` rows of `library.db` (chosen).** `settings` exists (`Library.cs:246-251`);
  writes are transactional; `--data-folder` isolation holds. `--undo-schema-9` keeps them; a copy rollback to
  `library.v8.db` loses them (the player enters them again).
- **B. A DPAPI file `keys.dat`.** Rejected: its own temp-and-move write and corruption handling for no gain to the
  player (`--benchmark-steam` deleting `library.db*`, `Benchmark.cs:72-75`, is answered by setting keys after each
  open).
- **C. Windows Credential Manager. Invalidated**: outside the data folder, and shared by every data folder of the
  Windows user, so an agent run with `--data-folder <temp>` would read and write the player's real keys.
- The API is in "Keys at rest". The `ProtectedData` package (a dependency), a `FrameworkReference` to
  WindowsDesktop.App (WPF/WinForms in a self-contained build) and WinRT `DataProtectionProvider` (no projection in
  Core's TFM) are rejected.

**D3 — The genre filter query**
- **A. SQL `EXISTS` on `game_genres (genre_id, game_id)` inside `GetGames` (chosen)**, appended to the `WHERE` at
  `Library.cs:552-553` only when a genre is set. Verified by `EXPLAIN QUERY PLAN` (S8); wall time by `genre-ms`.
- **B. An in-memory game-to-genres map in the view model.** Rejected: a second source of truth, untestable in Core.
- **C. A denormalised `genres TEXT` column with `LIKE`.** Rejected: not indexable.

**D4 — The HTTP seam for tests**
- **A. `HttpMessageHandler? web = null` on `Library.Open` (chosen).** Production: one `SocketsHttpHandler
  { AllowAutoRedirect = false, UseCookies = false }` per service, created lazily (S10), as `SteamCdn` does
  (`Steam.cs:293-297`). Tests: `FakeWeb`, a handler that routes by host with typed builders per service. `fetchCover`
  (`Library.cs:409-413`) stays; moving `SteamCdn` behind the same seam is a follow-up.
- **B. A `Func<Uri, Task<byte[]>>` per service.** Rejected: no headers, status codes (401/429) or bodies of a refusal.

**D5 — Pass order (K1)**
- **A. Per chunk: the RAWG step, then the SteamGridDB step. Rejected.** SteamGridDB may have thousands of covers to look
  for (every Steam game whose cover Steam's CDN did not give, at 4/s), so the genres of games added by hand would
  arrive minutes late, between covers.
- **B. RAWG for every pending game first, then SteamGridDB (chosen).** RAWG is asked only about games added by hand,
  two requests each at 4/s: 100 games in under a minute. A SteamGridDB lookup for a game added by hand needs its link
  anyway (AC 20), so it loses nothing.
- **C. One worker per service side by side.** Faster for libraries mostly added by hand; needs a hand-off queue.
  **Deferred**: principle 4.

**D6 — Where the non-database online state lives**
- **A. Fields on the partial `Library`.** Rejected: ~1,000 new lines sharing every private field behind one lock;
  invariants of stops, pacing and single-flight would hold only by convention.
- **B. An `internal sealed class Online` owned by `Library` (chosen).** It owns everything that is not in the
  database: the three `WebSource`s, per-run stops and the once-per-run notice, key generations, the pass's
  running/again flags, the priority set (K6), the per-run skip set (R5), and the `CancellationTokenSource`.
  `Library.Online.cs` is SQL and orchestration only. What several may ask for at once is shared by `Library.Fetched`:
  hero art and descriptions, whose failures it also remembers for the run (tickets 08 and 10), and the searches of the
  link dialog, of which nothing is remembered (ticket 11).
- **C. A separate `OnlineSources` class with its own database access.** Rejected: it would need `_gate`/`_db`
  (`Library.cs:298-310`) or a second connection, against one transactional store.

**D7 — The way back from schema 9 (R9)**
- **A. A copy of `library.v8.db` only.** Rejected as the main path: it loses every session, hour, favourite and game
  since the upgrade.
- **B. A tested down-script run by the new launcher itself, `GameLauncher.exe --undo-schema-9` (chosen)**, with the
  copy kept as the path for when the new launcher cannot start. No `sqlite3` CLI is assumed.

**D8 — Where a Steam game's information comes from (C14; the author, 2026-12-15)**
- **A. Steam's own files on this PC, read with the games at every refresh (chosen).** `appcache\appinfo.vdf`, which the
  refresh reads already for an app's type and cover (`Steam.cs`, `AppCache`), has the genres of 97 % of the games in
  the author's file, a developer of 99 % and a release date of 93 % (counted 2026-12-15, "Service facts"). No key, no
  request, no link, nothing to go stale; a change in Steam is taken over at the next refresh.
- **B. The Steam store, per game (`appdetails`).** Rejected for what the genre filter needs: about 200 requests in
  5 minutes, so two hours for 5,000 games, to learn what is on the disk. The description, which is not on the disk,
  still comes from there, when a page opens (D1-C).
- **C. RAWG by name, as for games added by hand.** Rejected: a search by name links some games wrongly, and Steam says
  exactly which game its own is.

**D9 — What takes IGDB's place (C13; the author, 2026-12-15)**
- **A. RAWG, with the player's own key (chosen).** An account takes an email address and a password, and the key is free
  for personal use, 20,000 requests a month. It knows games Steam does not sell. The costs: the key travels in the
  address of every request; two requests per game, since a search has no description and no developer; English only; a
  link to RAWG wherever its data is shown.
- **B. IGDB.** Not to be had: its keys come with a Twitch application, which Twitch registers only for an account with
  two-factor sign-in.
- **C. Both.** Rejected: two clients, two lists of genres and two kinds of link for one purpose, and no one to check
  IGDB's. Principle 4.
- **D. Wikidata, or the Steam store searched by name.** Rejected: the one has no descriptions, the other none of the
  games Steam does not sell.

## Data Model: Schema 9

**Version 8 → 9.** One migration is appended to `Migrations` (`Library.cs:212-268`; today `Migrations.Length == 8`).
Additive only.

```sql
-- Where a cover came from: SteamGridDB's alone gives way when the link changes or the store's own cover arrives.
ALTER TABLE games ADD COLUMN cover_from_sgdb INTEGER NOT NULL DEFAULT 0;
CREATE TABLE online (
    game_id INTEGER PRIMARY KEY REFERENCES games (id) ON DELETE CASCADE,
    -- bookkeeping
    generation INTEGER NOT NULL DEFAULT 0,        -- bumped by Link, Unlink, Refresh data: older work is not written
    failed_runs INTEGER NOT NULL DEFAULT 0,       -- orders the retry queue only; 0 again on a success or new generation
    -- link data (RAWG), for games added by hand: cleared together by ClearLinkData. A Steam game has no link: its
    -- developer and released are Steam's own (C14), and the rest stays null
    link_rule TEXT,      -- null: not asked; pass: 'exact' | 'first' | 'none'; player: 'player' | 'unlinked'
    rawg_id INTEGER,
    rawg_name TEXT,                               -- the entry's name there
    summary TEXT,                                 -- RAWG's description as plain text, English
    developer TEXT,                               -- the developers' names, ", "-joined
    released INTEGER,                             -- the day of the release: its midnight in UTC, Unix seconds (N10)
    -- art data (SteamGridDB): link data for games added by hand; by app id, and kept, for Steam games (C11)
    sgdb_id INTEGER,                              -- SteamGridDB's game id, once found by name
    sgdb_cover_asked INTEGER NOT NULL DEFAULT 0,  -- the cover slot was settled: filled, not needed, or none to have
    sgdb_hero TEXT                                -- file in heroes/; '' SteamGridDB has none; null not asked
) STRICT;
-- Store data: belongs to the Steam game's own app id, kept across link changes (C3). No row: not asked.
CREATE TABLE steam_descriptions (
    game_id INTEGER NOT NULL REFERENCES games (id) ON DELETE CASCADE,
    language TEXT NOT NULL,                       -- 'english' | 'russian', the store's own names
    text TEXT NOT NULL,                           -- '' the store has none
    PRIMARY KEY (game_id, language)
) STRICT, WITHOUT ROWID;
CREATE TABLE genres (
    id INTEGER PRIMARY KEY,                       -- RAWG's genre id; Steam's genres are mapped onto them (C16)
    name TEXT NOT NULL                            -- RAWG's English name, shown when no translation exists
) STRICT;
CREATE TABLE game_genres (
    genre_id INTEGER NOT NULL REFERENCES genres (id),
    game_id INTEGER NOT NULL REFERENCES games (id) ON DELETE CASCADE,
    PRIMARY KEY (genre_id, game_id)
) STRICT, WITHOUT ROWID;
CREATE INDEX game_genres_game ON game_genres (game_id)
```

- **One column decides the link** (S7). Pending = a game added by hand with `link_rule IS NULL`; set by the player =
  `link_rule IN ('player','unlinked')`. `LinkState` is read from it: null → `NotAsked`; `'exact'`, `'first'` →
  `Linked`; `'none'` → `NoMatch`; `'player'` → `LinkedByPlayer`; `'unlinked'` → `UnlinkedByPlayer`. A Steam game's is
  always null.
- **Lifecycles are separate.** Store texts have their own table and no language is hard-coded in a column name. In
  `online`, a test lists `PRAGMA table_info(online)` and fails on any column not classified as bookkeeping, link data
  or art data (S7); `ClearLinkData` is written once, from that classification (ticket 11).
- **Indexes**: the genre filter probes `game_genres` by its primary key; `GetGenres` uses the same key; per-game reads
  and cascades use `game_genres_game`; pending scans join `games` to `online` on its primary key (~2 ms at 5,000).
- **Rows are created lazily and only for games that exist** (R3). Under the lock of the write, either the game was found
  to be the same one still ("The whole link stamp"), or the statement looks by itself: `INSERT INTO online (…) SELECT …
  WHERE EXISTS (SELECT 1 FROM games WHERE id = $id) ON CONFLICT (game_id) DO UPDATE …`, as for Steam's own facts, for
  `game_genres` and for `steam_descriptions`. A game removed mid-chunk is skipped, not a foreign-key failure
  (`ForeignKeys = true` at `Library.cs:332`) that would roll back the chunk. Only games added by hand can be removed
  (`Library.cs:726-744`).
- **Settings rows** (`settings`, `Library.cs:246-251`; `Setting`/`Set` at `:1460-1471`); no migration is needed:

  | Key | Value | Encrypted |
  |---|---|---|
  | `sgdb_key` | the SteamGridDB key | DPAPI, base64 |
  | `rawg_key` | the RAWG key | DPAPI, base64 |
  | `sgdb_key_state`, `rawg_key_state` | `KeyState` | plain |

- **Files**: SteamGridDB covers go through `StoreCover` (`Library.cs:817-825`) like every cover, the row marked
  `cover_from_sgdb = 1`. SteamGridDB heroes go in `heroes/` as `{id}-{guid}{ext}`, named by `online.sgdb_hero`;
  Steam's own `heroes/steam-{key}.jpg` is unchanged. Written to `.tmp`, moved into place under `_gate`, as
  `DownloadHero` does (`Library.cs:1055-1097`). A write that changes 0 rows deletes its file (R3). Deleting an old hero
  file is tolerant of a file the page still holds open, as `DeleteCover` is (`Library.cs:829-840`).
- **Migration safety** (`Library.cs:1430-1458`): `PRAGMA user_version` is checked first; `VACUUM INTO library.v8.db`;
  migration and version bump in one transaction. A v9 library opened by today's launcher throws
  `LibraryTooNewException` untouched (`Library.cs:1434`; test `LibraryTests.cs:129-137`).

**Migration 9 may be amended until ticket 15 closes** (S11). No real library is migrated before then: agents never
open `%LOCALAPPDATA%\GameLauncher`, and the author's first real open comes after ticket 15. A seeded or test folder
made before an amendment keeps the old shape, since its `user_version` is already 9. Once ticket 15 closes,
`Library.cs:211` ("append a migration, never edit one") applies to it as to the others.

### The way back (R9, D7)

`public static SchemaUndo UndoSchema9(string dataFolder)` in Core (ticket 02), run by `GameLauncher.exe
--undo-schema-9 [--data-folder <path>]` (ticket 04) before any `Library.Open`, inside the one-instance mutex
(`App.xaml.cs:127-132`), so the launcher of that folder is not running. Its own connection; never `Library.Open`.
1. `PRAGMA user_version`: 8 → `NothingToUndo`; above 9 → `TooNew`; both leave the file untouched.
2. `VACUUM INTO library.v9.db` (kept).
3. One transaction: Steam games whose cover is a SteamGridDB stand-in get `cover = NULL` (the earlier launcher asks
   Steam for them again); four statements, children first: `DROP TABLE game_genres`, `DROP TABLE genres`,
   `DROP TABLE steam_descriptions`, `DROP TABLE online` (N15); `ALTER TABLE games DROP COLUMN cover_from_sgdb`;
   `PRAGMA user_version = 8`.
4. After the commit, the stand-in files are deleted; a log line says so.

Kept: every game, session, hour, favourite and hidden flag, covers of games added by hand, settings and keys (an
upgrade later finds the keys again). `SchemaUndo { Done, NothingToUndo, TooNew, Failed }` picks the message box text.

- **What an undo does to hand-added games' SteamGridDB covers** (N23): they stay, as the games' covers. After an undo
  and a later upgrade they read as the player's own, because `cover_from_sgdb` comes back as 0, so a relink keeps
  them.
- **The switch's future** (N23): `--undo-schema-9` is removed, or generalised to undo the latest migration, when
  migration 10 lands.
- The copy fallback for when the new launcher cannot start is in `spec.md`, Notes.

## Core API

The only entry point stays `Library` (`Library.cs:208-209`).

```csharp
public enum OnlineSource { SteamGridDb, Rawg, SteamStore }
public enum OnlineKey { SteamGridDb, Rawg }
public enum KeyState { Missing, Unchecked, Working, Refused, CouldNotCheck, Unreadable }
public enum OnlineFailure { KeyRefused, RateLimited, TimedOut, Unreachable, Error }
public enum StoreLanguage { English, Russian }
public enum LinkState { NotAsked, Linked, NoMatch, LinkedByPlayer, UnlinkedByPlayer }   // from link_rule
public enum SchemaUndo { Done, NothingToUndo, TooNew, Failed }
public sealed record Genre(long Id, string Name);
public sealed record GameInfo(string? Summary, string? Developer, DateOnly? Released, IReadOnlyList<Genre> Genres,
    LinkState Link, RawgEntry? Entry);                 // Entry: what the game is linked to
public sealed record RawgEntry(long Id, string Name, int? Year)
{
    public string Title { get; }                       // "Portal 2 (2011)"; "DOOM (2016)", whose name has its year
    public Uri Page { get; }                           // https://rawg.io/games/{Id} (C17)
}

// ticket 02
public void SetKey(OnlineKey key, string? value);  // null/blank removes; no network
public bool HasKey(OnlineKey key);
public KeyState GetKeyState(OnlineSource source);
public static SchemaUndo UndoSchema9(string dataFolder);
// ticket 03 — Library.Open(..., HttpMessageHandler? web = null)
public Task<KeyState> CheckKeyAsync(OnlineSource source);         // one request; never throws
public event Action<OnlineSource, OnlineFailure>? OnlineFailed;   // once per source per run (reset by a new key)
public event Action<IReadOnlyCollection<long>>? OnlineDataChanged; // ids whose online data was written (K5)
public void StartOnlineSources();                                 // returns at once; never throws (R7, R8)
internal int CountPending(OnlineSource source);   // what the next pass would ask; 0 for a stopped source (K1)
// ticket 05
public GameInfo GetInfo(Game game);
public IReadOnlyList<Genre> GetGenres();                          // genres at least one game has
public IReadOnlyList<Game> GetGames(..., long? genre = null);
// ticket 17 — what a store's own files say of its games, by the store's key (D8); null: they could not be read
sealed record GameFacts(string? Developer, DateOnly? Released, IReadOnlyList<Genre> Genres);
sealed record Findings(..., IReadOnlyDictionary<string, GameFacts>? Facts = null);
// ticket 10
public Task<string?> GetSteamDescriptionAsync(Game game, StoreLanguage language);  // "" none, null not had; never throws
// ticket 11
public Task<IReadOnlyList<RawgEntry>?> SearchRawgAsync(string name);  // null: RAWG not usable, or no answer; never throws
public Task<bool> LinkAsync(Game game, long rawgId);                  // false: nothing changed (C14, C21); never throws
public bool Unlink(Game game);                                        // false for a Steam game; never throws
public Task<bool> RefreshDataAsync(Game game, StoreLanguage language); // the page's language, for the store; false:
                                                                      // a source did not answer; never throws
// ticket 14 — for the benchmark only
internal void ForgetOnlineData();    // online, game_genres, genres and steam_descriptions emptied; covers untouched
```

`CountPending` and `ForgetOnlineData` are `internal`; ticket 03 adds `InternalsVisibleTo("GameLauncher")` (the App's
assembly name) to `GameLauncher.Core.csproj`, beside the test project's (`GameLauncher.Core.csproj:18`).

`Game` (`Library.cs:29-31`) is **unchanged**: external data never enters the grid's records, so
`LibraryViewModel.ShowChanges` (`LibraryViewModel.cs:427-465`) diffs as today and only a cover change reaches tiles.
Because of that, a page cannot learn of new information through `Opened` (`LibraryViewModel.cs:459` reassigns an equal
record): it listens to `OnlineDataChanged` (K5).

**The never-throw contract (R7).** Every new public async member catches everything: after `Dispose`
(`OperationCanceledException`, `ObjectDisposedException`) it returns quietly; otherwise it writes one log line while
the library is open and returns `null`/`false`/a `KeyState`. `StartOnlineSources` queues the pass and returns; the pass
loop has a catch-all like `GetCovers`'s (`Library.cs:923-926`). Nothing reaches `TaskScheduler.UnobservedTaskException`
(`App.xaml.cs:40`) or an `async void` handler on the interface thread, whose exception would end the process
(`App.xaml.cs:100-112`). Sync members (`Unlink`, `GetInfo`) return a neutral value after `Dispose`.

## Network Clients

`WebSource` in `Online.cs`, modelled on `SteamCdn` (`Steam.cs:281-304`).
- One `WebSource` per service, each with a fixed host set; the `HttpClient` is made on first use (S10), so a run
  without keys creates none:

  | Service | Hosts |
  |---|---|
  | RAWG | `api.rawg.io` |
  | SteamGridDB | `www.steamgriddb.com`, `cdn2.steamgriddb.com` (confirmed at gate 09, heroes included, N18) |
  | Steam store | `store.steampowered.com` |

- A request is refused before it is sent unless it is `https`, on the default port, to a host in the set. Any 3xx is a
  failure. No cookies, no User-Agent (every host answers without one, live). Headers are only the service's
  credentials. Production handlers: `SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }`.
- **RAWG takes its key in the address**, `?key=…`, and in no other way. The key is escaped; a `WebAnswer` keeps the
  address it came from without its query, so that nothing after the request can log one; and RAWG's answers, whose
  `next` links repeat the key, are never logged or kept as they came.
- The body of a 200 is read, and that of RAWG's 401, which says whether the key is wrong ("Keys"). No other is.
- Timeouts: 20 s for API calls (as `Steam.cs:295`), 30 s for pictures. Caps: **16 MB for JSON** (R5) and 16 MB for
  pictures; `Pictures.Check` caps decoding at 64 MB (`Pictures.cs:15`).

**Pacing and the priority lane (S5)**
- One request per service in flight. Request starts at least 250 ms apart for RAWG and for SteamGridDB (self-imposed:
  neither documents a limit per second), 1.5 s for the Steam store (~200 per 5 min).
- **Interactive** requests (a key check, a page's hero or description, the link dialog's search, Link and Refresh
  data) go ahead of the pass: while one waits, the pass does not take the next slot.
- On a 429: wait for `Retry-After`, **capped at 10 s**, else 1 s, then 2 s; at the third 429 in a row the source stops
  with `RateLimited` and sends nothing more this start (the test: three 429s → `RateLimited`, one event). The plan's
  backoff list also names 4 s; see the Changelog.
- Pacing uses the library's `TimeProvider` (`Library.cs:301`).

## Keys

**At rest (D2-A).** P/Invoke (`LibraryImport`) of `crypt32!CryptProtectData`/`CryptUnprotectData` and
`kernel32!LocalFree`, in a `Secrets` class in `Online.cs`: `CRYPTPROTECT_UI_FORBIDDEN`, user scope, a fixed app
entropy; the output blob is freed with `LocalFree` in a `finally`, and plaintext byte buffers are zeroed with
`CryptographicOperations.ZeroMemory` in a `finally`. `System.Security.Cryptography.ProtectedData.dll` ships only in
`Microsoft.WindowsDesktop.App`, which Core does not reference, so DPAPI goes through P/Invoke as `Pictures.cs:127-132`
does for WIC. Blobs are stored base64 in the `settings` rows above.

**One predicate, "RAWG usable"** (item 3): the RAWG key is stored **and** `rawg_key_state` is neither `Refused` nor
`Unreadable`. It alone decides the RAWG step, whether a hand-added game's SteamGridDB art waits for its link, the hero
rule, and whether `SearchRawgAsync` asks anything. "SteamGridDB usable" is the same test on its own key and state.

**Saving and checking (R10, C10)**
- `SetKey` encrypts or removes the row and, **in the same `_gate` hold**, sets the state to `Unchecked`/`Missing` and
  bumps the source's key generation in `Online`; it clears that source's stop for the run. `SetKey` sends nothing.
- `CheckKeyAsync` sends one request. SteamGridDB: one GET `/api/v2/search/autocomplete/{term}`, `Bearer` only, the term
  being "key check" and a random number: 200, whatever was found, and 404, no such game, → `Working`; 401, 403 →
  `Refused`; anything else → `CouldNotCheck`. RAWG: one GET `/api/genres`: 200 → `Working`; a refused key (below) →
  `Refused`; anything else → `CouldNotCheck`.
  - **No two checks of SteamGridDB's key ask for one address** (ticket 19): Cloudflare may answer an address that was
    asked for before from its cache, whatever the key ("Service Facts"). RAWG's has the key in it.
- `CheckKeyAsync` captures the key generation; its result is recorded only if the generation is still the same. A pass
  request that fails under an older generation sets nothing and fires no `OnlineFailed`.
- A refused key at run time (SteamGridDB: 401/403; RAWG: below) also sets `KeyState = Refused` if the key generation
  did not change since the request began, and nothing is sent to that source until the key is saved again (C10).
- A blob DPAPI cannot read → `Unreadable` (an admin password reset, a library copied to another account); Settings
  says "The saved key can't be read on this Windows account. Enter it again." No request is sent (C10).

**A RAWG key is refused only when RAWG says so.** `Refused` is kept, and stops RAWG until the player saves a key
again (C10), so it must not be read into an answer that means something else, and RAWG documents no status for a month
whose requests are used up. A 401 whose JSON has `error` "The API key is not found" or "The key parameter is not
provided" is a refused key. Any other 401, and a 403, stop RAWG for this start as `RateLimited`, with the key's state
as it was.

## The Pass

`Library.Online.cs`; the non-database state is in `Online` (D6).

**Start and triggers**
- Nothing runs before `StartOnlineSources()`; triggers before it only set a flag. `StartOnlineSources` queues the pass
  on the thread pool and returns at once, so the pending scan, `_gate` and DPAPI never run on the caller's thread
  (R8).
- Triggers (D1): `Ask` when the refresh saved new or changed games (`changed > 0`, `Library.cs:878-884`, N16); a
  `finally` in `GetCovers` (`Library.cs:893-927`) that records "Steam covers settled" for the run and starts a pass
  (S12); `AddManualGame`, after its cover is written (after `Library.cs:657`, R1); a key that checks as `Working`; a
  page asking for a game (the hero rule). Steam's own facts are no trigger: the refresh writes them itself (D8).
- A trigger during a pass sets the again-flag; the pass repeats only while it is set (N1). Stopped sources and skipped
  games are not pending.

**Order** (D5-B, K1)
1. **Priority games** (K6): games a page is waiting for, one at a time, before each next chunk of step 2 and before each
   next cover of step 3. A game that gets no link there, because RAWG stopped, or failed at it, or is not usable any
   more, is named by `OnlineDataChanged` all the same: its page asks again, and its art then goes by the game's own
   name. A game skipped for this start does not rejoin the priority set when its page is opened again in the same start
   (3b).
2. **RAWG step** (RAWG usable; not stopped): the pending games added by hand, ordered by `failed_runs, game_id`, 20 per
   chunk; for each one search and, when it found a game, that game's details ("RAWG request shapes"). A chunk is written
   in one transaction, each game only while it is still in the library, the same one by its `source_key` (R3), and its
   **whole link stamp** is unchanged since it was read (R2). A game's link and its data are written in the same
   transaction under one such check, so the data write never sees the pass's own link write as a changed stamp (3b).
3. **SteamGridDB cover step** (key stored, SteamGridDB usable, not stopped), only after step 2 found nothing pending:
   - a fillable slot: `cover IS NULL OR cover_is_icon = 1`, or `cover_from_sgdb = 1 AND sgdb_cover_asked = 0` (after
     Refresh data, C8);
   - a Steam game also needs Steam's covers settled in this run (recorded in the `finally` in `GetCovers`, S12) and
     not to be in `_awaitingCover` (`Library.cs:307`);
   - a game added by hand waits for its link (`link_rule IS NOT NULL`), so its art follows the link (AC 20, K6),
     **only while all three hold: RAWG is usable, RAWG is not stopped in this start, and the game's
     `failed_runs = 0`**. Otherwise its art goes by its own name (AC 5), the same path as when RAWG is not usable, so
     a RAWG failure never holds back SteamGridDB art (3b; AC 6);
   - games with a cover they keep are settled in one statement with no request (an upsert: a game added by hand may have
     no `online` row yet). A cover that is settled stays so when the player puts the icon in its place: their choice;
   - the pending games are read again before each cover, so a link, a cover or a removal that came meanwhile counts.
4. Repeat only if the again-flag was set during the pass (N1).

`CountPending(source)` counts what steps 2–3 would ask now, and 0 for a stopped source (the benchmark reads it, K1).

### Fetched-once failure classes

(Item 2, option b; R4, R5, R6, N6.) Three classes, and only the first is ever stored as "none":

| Class | Examples | What happens | Stored |
|---|---|---|---|
| 1. Certain none | a RAWG search with 0 results, or whose first result has another name (C19), or a name with nothing to search by; of SteamGridDB the same, and a 404 (the search term is the normalised name, K7), an empty list, or one of nothing but flagged pictures and other formats; store `success:false` or empty text; every candidate picture (at most 3) **failed** as defined below | Final | `link_rule = 'none'`, `sgdb_cover_asked = 1`, `sgdb_hero = ''`, text `''` |
| 2. Retry later | an API answer that cannot be read, one over the 16 MB JSON cap, any status of an API that is not in class 3, such as a 400 or 422 (RAWG's 404 too); a SteamGridDB list whose pictures are all on other hosts or cannot be read; a cover that could not be written to the disk; any failure of a page-open request (hero, description) | **Never stored as "none".** The games stay pending and are skipped for the rest of this start (the per-run skip set, N1), so each is asked at most once per start; at the next start they are asked after the others (`ORDER BY failed_runs, game_id`). `failed_runs + 1` once per start; it only orders the queue and goes back to 0 on a success and when `generation` is bumped | `failed_runs` |
| 3. Source stops for this start | timeout, unreachable, 5xx, 3xx of an API, 429 after retries; a refused key (SteamGridDB 401/403; RAWG as "Keys" says; **a Steam store 403 is `RateLimited`, never `KeyRefused`**, N6); **three class-2 failures in a row** (the breaker, `Error`) | One `OnlineFailed` (the Steam store only logs, C12); pending games stay pending for the next start. A refused key also sets `KeyState = Refused` (see "Keys"), and nothing is sent until the key is saved again (C10) | nothing, or the key state |

- **The breaker counts games, not answers.** RAWG takes two requests per game. A search that was answered does not
  clear the failure of the details before it: only a game with all its answers does. Otherwise a fault in the details
  alone would never trip it, and would cost two requests per game at every start.
- **Both sources count in one `failed_runs`.** A game at which both failed in a start has one more, not two. A success
  of SteamGridDB's puts it back to 0, except for a game RAWG has still to be asked about: the count is RAWG's then, and
  the game keeps its place after the others there.
- **A hero or a description that failed is its page's alone.** It is remembered for the run (`_failedDownloads`), and
  nothing else is done for it: the game's cover is asked for all the same, `failed_runs` and the breaker do not count
  it, and only a refused key or a rate limit stops the source. A source that is stopped is no failure of the game: its
  page asks again with another key, or, of the store, which has none, at the next start.
- **A command of the player's** (the dialog's search, Link, Refresh data; C21) is sent to a source that stopped for the
  run, too, unless its key is not usable: "asked again at the next start", as the notice has it, is about what the
  launcher asks by itself. A failure of it is the command's alone: the breaker and `failed_runs` do not count it, and it
  stops a source only with a refused key or a rate limit. An answer to it does not start a stopped source again. A
  refused key that it finds at a source that had stopped for another reason is kept as refused all the same, with no
  second notice.
- **A picture candidate counts as failed** (3b) only when its whole body arrived with a 200 and either
  `Pictures.Check` rejected those bytes or the body went over the picture cap. Anything else is not the picture's
  fault and never counts toward the certain "none": a transport error, a timeout or a 5xx is class 3; any other
  non-200 status is class 2; so is a failure to create the WIC factory (`CoCreateInstance`, `Pictures.cs:33-34`), a
  fault of the machine's setup. Ticket 08 makes that failure throw `InvalidOperationException` instead of the
  decoder's `COMException`, so the step can tell it apart; today's callers (`Library.cs:789`, `:801`, `:967`,
  `:1064`) catch any exception and are unchanged.
- **Why 400, 404 and 422 never settle.** Both requests are built by the launcher, the search from the player's free text
  (`AddManualGame` stores any tidied name, `Library.cs:627-637`). A request bug, or an address RAWG retires, answers
  them to every game; storing that as "none" would make it permanent under "fetched once". Kept pending, a systematic
  failure costs three games' requests per start and settles nothing; a fixed launcher then fetches everything. RAWG
  says "nothing found" with a 200 and an empty list.
- **Why a picture's failure does settle.** It is judged on the downloaded bytes by `Pictures.Check`, not on an answer
  the launcher may have asked for wrongly, so a launcher bug cannot make it systematic; asking again each start would
  download the same rejected pictures.

### The whole link stamp

(R2, K6; item 1.) Before any request about a game, the pass, a page or a one-game step of Link or Refresh data reads
the game's stamp `(generation, link_rule, rawg_id)`; **a game with no `online` row reads as `(0, null, null)`**. Every
RAWG and SteamGridDB write about that game (metadata, genres, the link itself, the cover, `sgdb_id`, `sgdb_hero`), for
Steam games and games added by hand alike, first reads the stamp again under the same `_gate` hold and is dropped,
with its file deleted, unless all three values are unchanged. Steam's own facts need no stamp: no request is behind
them, and no link. So:
- Link, Unlink and Refresh data bump `generation`, the first two in the transaction that writes them, Refresh data before
  it asks for anything; anything fetched under the old stamp is
  dropped, even when the cover column did not change (icon → icon), and an automatic answer that arrives after the
  player relinked is dropped;
- the one-game steps that follow, Link's cover and everything of Refresh data, read the new stamp (for example
  `(g + 1, 'player', 7351)`) and their writes go through, so Refresh data on a player's link (C5) writes its new data;
- the pass's own automatic link write changes `link_rule` and `rawg_id`, so a SteamGridDB lookup begun before it is
  dropped and asked again under the link.

There is no rule "RAWG writes require `link_rule IS NULL`": it would refuse those one-game steps.

Every such write, RAWG's and SteamGridDB's, also needs the game's `source_key` to be the one read with the stamp
(tickets 08 and 11): SQLite gives the id of the last game, once that is removed, to the next one added, and both may
read `(0, null, null)`. So does counting a failure against the game.
`RemoveManualGame` takes the id out of the skip sets, the priority set and `_failedDownloads` for the same reason.

The pass's link write also clears `sgdb_id`, which was found by the game's own name. A cover, a hero or a "none" that
was settled by that name stays: fetched once. Refresh data asks again (ticket 11).

### Who writes `games.cover` (R1)

Every writer sets `cover_is_icon` and `cover_from_sgdb` in the same `UPDATE` and decides from the row under the same
`_gate` hold. All of them go through one method, `PutCover(game, file, isIcon, fromSgdb, when, seen)`, whose `when` is
the condition below; it returns the file no game has afterwards, for the caller to delete after the lock:

| Writer | Statement and rule |
|---|---|
| `AddManualGame` (`Library.cs:648-657`) | `SET cover, cover_is_icon, cover_from_sgdb = 0 WHERE id = $id AND cover IS NULL`. If 0 rows (a SteamGridDB cover landed first): a picture the player gave wins (second, unconditional `UPDATE`; the SteamGridDB file is deleted); an icon gives way (the icon file is deleted). The pass is triggered **after** `:657` |
| `EditManualGame` (`Library.cs:696-713`) | "Did the caller change the cover?" is decided from the caller's own snapshot (`game.Cover`, `game.CoverIsIcon`) against `coverImage`, not from the row read at `:683`. Unchanged means `coverImage == null` with a snapshot that was the icon **or had no cover** (`MainWindow.xaml.cs:309` passes null for both, N14), or `coverImage` equal to a snapshot picture that was not the icon. Unchanged: the cover columns are not written, so a cover that arrived since the page's snapshot (`MainWindow.xaml.cs:309`) survives; only the icon of an executable that changed is read again, for a game that had the icon or no cover, written `WHERE cover IS $coverWas`. Changed: written with `cover_from_sgdb = 0`, and the file the row held at that moment is deleted after the lock |
| `GetCover` (`Library.cs:939`) | `SET cover, cover_from_sgdb = 0 WHERE id = $id AND (cover IS NULL OR cover_from_sgdb = 1)`; a replaced stand-in's file is deleted after the lock; 0 rows deletes its own file |
| `GetCovers` selection (`Library.cs:903`) | `source = $source AND (cover IS NULL OR cover_from_sgdb = 1)` — parenthesised |
| SteamGridDB cover step | `SET cover, cover_is_icon = 0, cover_from_sgdb = 1 WHERE id = $id AND cover IS $seen`, only with the whole link stamp unchanged; 0 rows deletes the file; a replaced icon or stand-in file is deleted after the lock |
| `ClearLinkData` (games added by hand) | the SteamGridDB cover gives way to the icon: `SaveCover(id, name, exe, null)` outside the lock (`Library.cs:783-811`), then `SET cover = $icon, cover_is_icon = 1, cover_from_sgdb = 0 WHERE id = $id AND cover IS $sgdbFile`; else the icon file is deleted. When there is no icon (`SaveCover` returns none, `Library.cs:806-810`): `cover = NULL, cover_is_icon = 0, cover_from_sgdb = 0` under the same condition (N14) |
| `UndoSchema9` | Steam stand-ins → `NULL` |

A Core test reads `Library.cs` and `Library.Online.cs`, takes each **whole SQL string** (a statement may span lines, as
`:705-706` does), and fails if any `UPDATE games SET` that names `cover` does not also name `cover_from_sgdb`, so a
future writer cannot skip the rule (N14).

### RAWG request shapes

Base `https://api.rawg.io/api`; GET only; the key as the first parameter of every request, and no header ("Network
Clients").
- Search (the pass, and the link dialog): `/games?key=…&search={name}&page_size=40`, the name as the player typed it,
  escaped with `Uri.EscapeDataString`. Of each result: `id`, `name`, `released`, `ratings_count`. Forty, the size RAWG's
  own site asks for, since a game is not always near the top of a search for its own name: the first seven for "Mortal
  Kombat" there are other games of the series (2026-12-15).
- Details: `/games/{id}?key=…`: `name`, `description` (HTML), `released` (`"2011-04-18"`, or null),
  `genres[] { id, name }`, `developers[] { name }`.
- So two requests for a game added by hand, once; 20,000 a month are free.

**What is kept of the details.** `rawg_name` is `name` as it came, its year included, without spaces around it.
`released` becomes the Unix seconds of that day's midnight in UTC; one that is no date is none. `developer` is the
developers' names, ", "-joined. Details about another id than the one asked for, or with a text that is no text (half of
a surrogate pair), cannot be read (class 2). `summary` is the description as plain text, or null when nothing is left of
it:
- A paragraph is set apart by an empty line, as a browser shows it; `<br>`, and the end of a heading or a list item,
  become line breaks, as does the start of one of these in the middle of a line ("Features:`<ul><li>`Coop"); every other
  tag goes, and one that is never closed takes the rest of the text with it, as in a browser; the source's own white
  space is one space, also where it is a line break; `WebUtility.HtmlDecode`; each line trimmed; never more than one
  empty line together, and none at the ends. One walk over the text, never back, and no regular expression: 16 MB of it
  may be made to be slow. The helper, `Html.PlainText` in `Online.cs`, is shared with the Steam store's text (ticket
  10), where it comes to the one line that text is.
- Some descriptions are followed by the same text in Spanish, under a line that says only `Español`: the text ends
  before such a line. English is what the page marks it as (AC 12).

**Matching a game added by hand** (AC 19, C6, C15, C19): of the search results, those whose normalised name equals the
game's, as it stands or without the year in brackets at its end, `(19xx)` or `(20xx)`, which RAWG tells games of one
name apart by: "DOOM (2016)" is the name "DOOM". Of several, the most `ratings_count`, ties keeping search order; with
none equal, the first result, if its name is **alike** (C19); with no result, or that one not alike,
`link_rule = 'none'`. `link_rule` records which rule linked it (`'exact'`, `'first'`, `'none'`). A name that normalises
to nothing sends no request, and is `'none'`.

**Names that are alike** (C19, `Rawg.Alike`): both normalised, RAWG's with its year or without, all the words of one are
in the other, or they differ in their spaces alone ("eldenring"). A number is the same word as its Roman numeral, from
2 (`ii`) to 16 (`xvi`); `i` is a word of its own. Only the first result is looked at: a game further down that shares a
word or two is no better a guess. RAWG's search takes any word of a name, so without this a program it does not know is
given another game's data (gate 09).

**Name normalisation** (AC 19, C6, K7): drop `™ ® ©`; NFKC; drop apostrophes; every other character that is not a
letter, a mark or a digit becomes a space; lower-case (invariant); collapse spaces and trim. U+FFFE, which is no
character, becomes a space before NFKC: .NET throws at it there, and one such name, RAWG's or the player's, would end
the pass at the same game at every start.

### Steam's own files

(D8, C14; ticket 17.) `Steam.AppCache` reads `appcache\appinfo.vdf` for the type and the cover of each installed app and,
for every app in the file, what `Findings.Facts` carries by app id:

| Value | Where in an app's entry | Becomes |
|---|---|---|
| Genres | `common.genres`: numbers, under keys `"0"`, `"1"`, … | `game_genres`, through the map below; a genre that is not in it is left out |
| Developer | `common.associations`: the `name` of each entry whose `type` is `developer`, in their order, each once; with none, `extended.developer`. As RAWG's: without spaces around it, and a blank one is none | `online.developer`, ", "-joined |
| Release date | `common.original_release_date`, the first release anywhere; without it, `common.steam_release_date`: Unix seconds, where 0 or less is no date | `online.released`: the day in Pacific time, as the Steam store shows it, stored as that day's midnight in UTC |

- **Every app, not only the installed ones**: a game that is no longer installed stays in the library and keeps its
  page. An app the file does not have keeps what was stored.
- **One walk per app**, for all the values together, text and 32-bit numbers alike. A value of an unexpected kind is
  passed over. An entry with a surprise inside costs that app alone: its size leads to the next one. Reading every entry
  must not lose the tools filter to an app nobody has installed. The walk never leaves the entry, and keeps its own list
  of the blocks it is in: the zeros that a power loss leaves in a file read as blocks inside blocks, deeper than a stack
  goes.
- `Facts` is null when the file is missing, has another layout or cannot be read: nothing stored changes. It cannot be
  read when its table of strings has fewer than it says (the last key would be cut short, and its values would look gone),
  or when an entry is smaller than its 60 bytes of bookkeeping or reaches into that table. Nothing of the file is used
  then, not even for the tools filter and the covers, as with another layout.
- **Saved by the refresh** (`Ask`), after `Save` and after `Changed` is raised, and before the refresh reports its
  result: whether or not a game was new or changed, only for games whose stored developer, date or genres differ,
  ≤ 100 games per transaction, rows as R3 says. Then `OnlineDataChanged(ids)` per transaction, never `Changed`. No pass
  is started for it, and `StartOnlineSources` is not waited for: nothing is sent.
- Pacific time, because the store's dates are: of 16 public games checked on 2026-12-15, a date read in UTC was a day
  late for two whose release fell in the evening there (Forza Horizon 5, Cyberpunk 2077).

**Steam's genres onto RAWG's** (C16), by Steam's genre id:

| Steam | RAWG |
|---|---|
| 1 Action | 4 Action |
| 2 Strategy | 10 Strategy |
| 3 RPG | 5 RPG |
| 4 Casual | 40 Casual |
| 9 Racing | 1 Racing |
| 18 Sports | 15 Sports |
| 23 Indie | 51 Indie |
| 25 Adventure | 3 Adventure |
| 28 Simulation | 14 Simulation |
| 29 Massively Multiplayer | 59 Massively Multiplayer |

Everything else Steam files under genres is left out: 37 Free To Play and 70 Early Access, which are no genres, and the
kinds of software. A Steam id is never used as it is: Steam's 59 is Web Publishing.

### SteamGridDB request shapes

- Covers: `?dimensions=600x900&types=static&nsfw=false&humor=false&epilepsy=false&mimes=image/png,image/jpeg`.
  Heroes: `dimensions=1920x620,3840x1240`, 1920×620 preferred (S6). `Authorization: Bearer <key>`; base
  `https://www.steamgriddb.com/api/v2`.
- Which address: a Steam game, by its own app id (C11): `/grids/steam/{key}`, `/heroes/steam/{key}`. A game added by
  hand: `/search/autocomplete/{term}`, where the term is `rawg_name` without the year at its end (C15), or the game's
  own name when it has no link; picked as C6 and C19, the id kept in `sgdb_id`, then `/grids/game/{id}` /
  `/heroes/game/{id}`.
- **The search term is the normalised name** (K7), then `Uri.EscapeDataString`, so it holds no `/`, `%2F`, `?` or
  `#`: "AC/DC" is sent as `ac%20dc`, never as a path that misses the route and answers a 404, which would be stored as
  a certain "none". A name that normalises to nothing sends no request and gets no SteamGridDB art.
- Candidates (S6): drop items flagged `nsfw`, `humor` or `epilepsy`, mimes other than png/jpeg, and **URLs not https
  on an allowed host — before choosing**; then the highest `score` (heroes: 1920×620 first), ties in API order. At
  most 3 candidates are tried.
- When nothing is left of a list that had pictures: flagged ones and other formats alone make a certain none; if any was
  dropped for its host, or could not be read, the answer is class 2. A CDN that moves to another host must not settle a
  whole library as having no covers.
- Download, `Pictures.Check`, then the conditional write in "Who writes `games.cover`".

### Hero order

`GetHeroAsync` (`Library.cs:981-1026`, extended; its doc comment `:972-980` updated in ticket 08):

| Game | Order |
|---|---|
| Steam game | 1. `heroes/steam-{key}.jpg` 2. Steam's cache (`Library.cs:1033-1050`) 3. a saved SteamGridDB hero (only ever saved after a CDN 404) 4. Steam's CDN, unless it failed this run 5. **only if the CDN answered 404** (R6): SteamGridDB `/heroes/steam/{key}` (key usable, `sgdb_hero IS NULL`). A timeout or any other CDN failure returns null for this run and asks SteamGridDB nothing 6. null |
| Game added by hand | 1. a saved SteamGridDB hero (`''` → null) 2. **`link_rule IS NULL`, RAWG usable, RAWG not stopped in this start, and `failed_runs = 0`: the game joins the priority set, a pass is started, and null is returned** (K6; 3b); the page asks again on `OnlineDataChanged`, which names the game also when no link will come in this run 3. SteamGridDB by the link, or by the game's own name while the link is undecided, written under the stamp; when the stamp changed meanwhile, this starts again from 1 4. null |

- `DownloadHero` (`Library.cs:1081-1095`) tells a 404 (`HttpRequestException { StatusCode: NotFound }`, "Steam has
  none") from other failures; both stay in `_failedDownloads` for the run, and only the 404 opens step 5.
- One fetch per game at a time through `Fetched` and its `_downloads`, keyed `game-{id}` for SteamGridDB.
- A saved SteamGridDB hero whose file is gone counts as not asked yet. One that SteamGridDB does not have raises no
  event: the page that asked has its answer.
- Steam's folder is looked up for a Steam game alone: without a folder in the settings that is a look into the registry.
- `RemoveManualGame` (`Library.cs:726-744`) deletes the game's SteamGridDB hero file.

### Steam store

`SteamStore` in `Steam.cs`, beside `SteamCdn`.
- `GET /api/appdetails?appids={key}&l=english|russian`, nothing else. `short_description` goes through the plain-text
  helper ("RAWG request shapes"); text or `''` into `steam_descriptions`.
- `''` only for `success:false` and for a text that is there and has nothing in it. Anything else cannot be read and
  stores nothing: no JSON object, no entry of the app asked about, a `success` that is neither true nor false, no
  `data`, no `short_description`, or one that is no text.
- One request per key and language at a time, through `Fetched`, as a hero ("Hero order"); failures remembered for the
  run, logged only (C12); a game added by hand never asks the store.
- Refresh data sends a request of its own, whatever is kept or on its way for a page. Its failure is not remembered: the
  page still gets what is kept. A text it got takes away a failure of the page's that was remembered meanwhile.
- The row is written only while the game is the one that was asked about, by its id and its `source_key`: no row for a
  game that went, nor for the next one with its id. Then `OnlineDataChanged([id])`, also after a `''`.
- The page gets the text; `''` when the store has none; null when it could not be had, for a game added by hand, and
  once the library is closed.
- The language comes from the interface (`StoreLanguage`, a resource string, ticket 12).

### Correcting the link

(AC 17, 21, 22; C20, C21; ticket 11.) Games added by hand only: a Steam game has no link (C14), and only Refresh data is
for both. The search, Link and Refresh data are the player's commands: see "A command of the player's" under
"Fetched-once failure classes".
- **`SearchRawgAsync(name)`** asks nothing and returns null unless RAWG is usable (item 3); results carry release
  years. A name with nothing to search by has no results, and sends nothing. Calls for the same name at the same time
  share one request; nothing is kept, so that a search that failed can be tried again at once.
- **`LinkAsync(game, rawgId)`**: the details of the entry first, with no search; then one transaction: `generation + 1`,
  the link with `link_rule = 'player'`, the entry's name and its data, and the old link's art cleared, if the entry is
  another one than before. Files are deleted after the commit. Then SteamGridDB's cover by the entry's name, under the
  new stamp; the hero is for the page to ask. The name never changes (AC 22).
  - **All or nothing** (C21): when the details cannot be had, nothing changes, and it returns false. A link with nothing
    behind it would leave an empty page that no pass fills, since a player's link is not pending.
  - The write needs the `generation` and the `source_key` read before the request, not the whole stamp: the player's
    word goes over a link the pass wrote meanwhile. What another command of theirs wrote meanwhile, an Unlink for one,
    stands, and this one returns false: of two Links at once, the first to be written wins.
  - A cover that could not be had does not make it false. The slot is not settled then, and the next pass asks again.
  - The icon that takes the old cover's place is read before the transaction, outside the lock. When the game's row
    changed meanwhile (a cover of the pass's landed), it is read again, and the link is written over what is there by
    then.
- **`Unlink(game)`**: in one transaction, `generation + 1`, `link_rule = 'unlinked'`, `ClearLinkData`. The game's icon
  comes back and its SteamGridDB cover and hero are settled to none (C9): no later pass undoes it, and "Find this game"
  links again. It asks nobody anything.
- **`RefreshDataAsync(game, language)`**: first `generation + 1`, which drops what is in flight, and what the run
  remembers of the game's failures is forgotten (the skip sets, `_failedDownloads`). Then every source of that game alone
  (C8), each answer written as it comes:
  - a game added by hand: RAWG, with a player's link the details of that entry (C5), otherwise a search again and what it
    finds; then SteamGridDB, by the link as it is by then;
  - a Steam game: the Steam store text in the language its page hands over, which Core does not know by itself, and
    SteamGridDB by app id, its cover only once Steam's own are settled (S12). Steam's own files are read at every refresh
    of the library, not here;
  - SteamGridDB for a cover that is its own, an icon, or none, and for a hero it was asked for before; never for the
    player's art or Steam's. A hero nobody asked for yet is the page's;
  - a game the player unlinked: nothing is asked, and nothing changes (C20).
- **Refresh data leaves no less than there was.** A failure takes nothing away, and neither does an answer that there is
  no such picture or store text: what is there stays until something takes its place. Only a link that changed takes its
  art with it, as with Link, also when the new search comes to no game.
- What `RefreshDataAsync` returns: true when every source it is for answered, with something or with none; false when
  one did not, or has a key that is not usable. A source without a key is not one it is for, and neither is SteamGridDB
  for a game it has nothing to be asked about, as one whose cover is the player's and whose hero art nobody asked for
  yet.
- When SteamGridDB does not answer about the cover, it is not asked about the hero art either. After an answer that
  cannot be used it is: that says nothing of the next one.
- A command given about the game while Refresh data waits for an answer stands: what comes is dropped, and nothing more
  is asked of SteamGridDB.
- **`ClearLinkData`** is written once, from the S7 classification, for games added by hand: it leaves bookkeeping,
  clears link data and the game's genres, and clears art data.

## Events and Notices

- **`OnlineDataChanged(ids)`** (K5, S3/N13): after each written RAWG chunk, and after each transaction of Steam's own
  facts, with the ids written; after each SteamGridDB cover, `Changed` (a tile changes) and `OnlineDataChanged([id])`;
  after each hero or description write and each Link/Unlink/Refresh data, `OnlineDataChanged([id])`. Refresh data says
  it once more at its end, also when no source answered: what the run remembered of the game's failures is gone, so its
  page may ask again. Link, Unlink and Refresh data raise `Changed` too when they take a SteamGridDB cover away. Events
  are raised outside `_gate`.
- **Metadata-only writes never raise `Changed`**, so they cost no library look (~12 ms each on the interface thread,
  `look-median-ms=12.4` in the baseline). `Changed`'s doc comment (`Library.cs:519-523`) says what it no longer
  carries (ticket 03).
- **The view model** forwards `OnlineDataChanged` on the interface thread and coalesces it as it does `Changed`
  (`LibraryViewModel.cs:34-37`), taking the **union** of the id sets (N17). The grid re-queries on it only while a
  genre is set (S3/N13, ticket 14).
- **`OnlineFailed(source, failure)`**: once per source per run (reset by a new key); the Steam store never raises it
  (C12).
- **Notices**: one `InfoBar` per source per run, in the library's bar stack (`MainWindow.xaml:183-194`) and on the
  game page (`GamePage.xaml:124-125`), both bound to the same view-model state (TwoWay), so closing one closes both.
  Ticket 04 names that state; the plan calls it `OnlineFailures` in ticket 04's brief and `OnlineFailed` in its
  observability notes. Texts: `OnlineFailed_{KeyRefused|RateLimited|TimedOut|Unreachable|Error}` with `{0}` for the
  source (pattern `RefreshFailed_*`). Saving or removing a key takes its source's line away, and closes the notice when
  no other is left: the source may be asked again then.
- **Settings** shows the persisted key state: `Missing`, `Unchecked`, `Working`, `Refused`, `CouldNotCheck`,
  `Unreadable`.

## Disposal and Lock Order

- `Dispose` (`Library.cs:1401-1409`) sets `_disposed` inside `_gate` first, disposes the timers and the connection as
  today, and only then disposes `Online` (cancel, then the clients) (R7). `System.Threading.Lock` is reentrant, so a
  cancellation callback that runs synchronously and takes `_gate` sees `_disposed` and returns. Every continuation
  checks `_disposed` under `_gate` before writing or logging, as `Library.cs:947-951` does.
- Lock order: `_gate` may be held while briefly taking `Online`'s own lock; never the other way, and no `await` under
  either (D6). No request is ever sent under `_gate`.

## Logging

No keys, no queries of addresses (RAWG's has the key) and no bodies. Lines are built from status codes, hosts and
paths, and single values read from an answer. Every line below is asserted by substring in at least one Core test.
- `Refresh: Steam's files gave the genres, developer or release date of 12 game(s) anew.` — only when there were any.
- `Refresh: what Steam's files say of its games could not all be kept; the next refresh tries again: …`, with the
  exception.
- `Steam's app cache could not be read for app 620, which may be a tool listed as a game: …` — an installed app whose
  entry has a surprise inside, at each refresh; an app nobody has installed gets no line.
- `Online: "Doom" linked to RAWG 2454 "DOOM (2016)" (2016): exact name, 3 candidate(s); has a description, a
  developer, a release date, 2 genre(s).` / `…: first result; has …` / `Online: "Made-up Game" not linked to RAWG: no
  result.` / `…: its first result, "Broken Age (2014)", has another name.` — what it has, so
  that gate 09 sees which values RAWG's details bring; `has nothing more` with none.
- `Online: a RAWG answer about "Doom" could not be read (400 from api.rawg.io /api/games); asked again at the next
  start, after the others.`
- `Online: RAWG stopped for this run: 3 games in a row could not be read (404 from api.rawg.io /api/games/2454).`
- `Online: RAWG stopped for this run: it asked for fewer requests (401 from api.rawg.io /api/games, which does not say
  that the key is wrong).`
- `Online: "Doom" has a cover from SteamGridDB (/api/v2/grids/game/5247): score 12, the highest of its 3 candidate(s) of
  600x900 is 12.` — one for each cover kept. The candidates are the pictures left to choose from (S6) that have the
  picked one's size. The two scores differ only when a better one could not be shown, which has a line of its own.
- `Online: "Doom" has hero art from SteamGridDB (/api/v2/heroes/game/5247): score 3, the highest of its 2 candidate(s)
  of 1920x620 is 3.`
- `Online: SteamGridDB gave 37 cover(s) from cdn2.steamgriddb.com; 4 game(s) have none.` — once a pass, with the hosts
  the covers came from; without `from …` when it gave none, and no line when it settled nothing.
- `Online: SteamGridDB has no cover for "Made-up Game".` / `Online: SteamGridDB has no hero art for "Made-up Game".` /
  `…: its first result, "Broken Age", has another name.`
- `Online: a picture SteamGridDB has for "Doom" cannot be shown (200 from cdn2.steamgriddb.com /grid/a.png): …`, with
  what is wrong with it, or `… (an answer over 16 MB from cdn2.steamgriddb.com /grid/a.png).`
- `Online: some of SteamGridDB's pictures for "Doom" were refused, as not on its own hosts: https://images.example.com.`
  — scheme and host only; when all of them are, the next line says so in its brackets.
- `Online: a SteamGridDB answer about "Doom" could not be read (403 from cdn2.steamgriddb.com /grid/a.png); asked again
  at the next start, after the others.`
- `Online: SteamGridDB stopped for this run: the key was refused (401 from www.steamgriddb.com /api/v2/grids/steam/570).`
- `Steam has no hero art for "Portal 2" (https://shared.steamstatic.com/…/library_hero.jpg).` — its CDN's 404. After any
  other failure, and after one of SteamGridDB's: `"Portal 2" has no hero art; it is not asked for again until the
  launcher is next started (…)`.
- `The picture 12-….png is no longer used and could not be deleted: …` — a cover or hero art still open somewhere.
- `Online: Steam store description of "Portal 2" (russian): kept.` / `…: the store has none.` / `…: could not be had; it
  is not asked for again until the launcher is next started (503 from store.steampowered.com /api/appdetails).` — the
  last once for each game and language in a run; a `200` in it is an answer that could not be read.
- `Online: the Steam store stopped for this run: it asked for fewer requests (403 from store.steampowered.com
  /api/appdetails).` — once, and no line for the games whose pages are opened after it.
- The player's commands (ticket 11), each beside the lines above of what it found:
  - `Online: "Doom" linked to RAWG 2454 "DOOM (2016)" (2016): chosen by the player; has …` — also when Refresh data
    wrote such a link's data anew. `Online: "Doom" unlinked by the player.`
  - `Online: "Doom" could not be linked to RAWG 2454, and stays as it is (no answer in time from api.rawg.io
    /api/games/2454).` / `… (another command came first, or the game was removed).`
  - `Online: RAWG could not be searched for "Doom" (503 from api.rawg.io /api/games).`
  - `Online: RAWG's data of "Doom" could not be had anew (…).` / `Online: a cover for "Doom" could not be had from
    SteamGridDB (…).` / `Online: hero art for "Doom" could not be had from SteamGridDB (…).` / `Online: Steam store
    description of "Portal 2" (english): could not be had anew (…).`
  - In the brackets, when there was no key that may be used: `nothing was sent: the RAWG key is Refused`, or the
    SteamGridDB key. A search has no line then, and a missing key has one with Link alone, since Refresh data does not
    ask a source without a key.
  - What nobody foresaw, with the whole exception: `Online: "Doom" could not be linked to RAWG 2454: …`, `Online: "Doom"
    could not be unlinked: …`, `Online: the data of "Doom" could not be asked for again: …`, `Online: RAWG could not be
    searched for "Doom": …`.
- `Setting: the SteamGridDB key was saved; check: Working (200 from www.steamgriddb.com
  /api/v2/search/autocomplete/key%20check%205577006791947779410).` Until ticket 19 it counted the hosts and the sizes of
  some hero art, for gate 09 (N18).
- `Setting: the RAWG key was saved; check: Working (19 genres: 1 Racing, 2 Shooter, …).` — every genre id and name in
  the check's answer, so that gate 09 can compare them with "Genre names". A 200 says that the key works, whatever is in
  it: `… check: Working (its answer has no genres that could be read).`
- `Setting: the RAWG key was saved; check: CouldNotCheck (403 from api.rawg.io /api/genres, which does not say that the
  key is wrong).` — and the same for a 401 that does not.

Two lines that the gates read were not worded in the plan; tickets 03 and 08 worded them in the same style, as above:
- each key check's line carries, for a failed check, the status, host and path;
- each SteamGridDB pick's line names the picked candidate's score and the highest score among its candidates (gate 09
  checks the ordering from it).

## App Changes

**Settings** (ticket 04): an "Online sources" heading (Level2, like `AboutHeader` at `MainWindow.xaml:484`) between
the Logs card and About (`MainWindow.xaml:469-484`):
- SteamGridDB card: `PasswordBox` "SteamGridDB API key"; `HyperlinkButton` "Get a key"
  (`https://www.steamgriddb.com/profile/preferences/api`); Save, Remove; a state line with
  `AutomationProperties.LiveSetting="Polite"`.
- RAWG card (ticket 16, in place of ticket 04's IGDB card): `PasswordBox` "RAWG API key"; `HyperlinkButton` "Get a key"
  (`https://rawg.io/apidocs`); Save, Remove, state line; a hint: "Descriptions, genres, developers and release dates of
  games that are not from Steam".
- A hint line ("Steam store: descriptions of Steam games, no key needed") and an attribution line (RAWG, SteamGridDB,
  the Steam store, with links).
- Fields never show a saved secret; the placeholder reads "A key is saved". `Unreadable` and `Refused` have their own
  texts (C10): "Refused: save a new key"; "The saved key can't be read on this Windows account. Enter it again."
- An empty Save removes a key (since 2026-12-19 it cannot be: Save is disabled while its field is empty). Save and
  Remove run off the interface thread (`SaveKeyAsync`/`RemoveKeyAsync`, as `HeroOf`, `LibraryViewModel.cs:278`).

**Start after the first frame** (ticket 04, R8): on the **second** `CompositionTarget.Rendering` tick (the benchmark's
first frame, `Benchmark.cs:191-192`), `MainWindow.xaml.cs` calls `ViewModel.StartOnline()` once, then unsubscribes. No
`App.xaml.cs` option.

**`--undo-schema-9`** (ticket 04): `App.xaml.cs:119-150` (`OpenLibrary`) runs `Library.UndoSchema9(DataFolder)` after
the mutex and before `Library.Open`, shows the outcome in a message box (as `Refuse` does), and exits; it is ignored
beside the benchmark switches. Texts `UndoSchema9_{Done|NothingToUndo|TooNew|Failed}`.

**The game page** (ticket 12):
- `GamePage.xaml:27-35`: a third row; an "About" section (Level2) in row 1: the description `TextBlock` (wrapping,
  selectable, `MaxWidth` 1000); Genres, Developer, Released pairs, each collapsed when unknown (AC 11); a command row
  (K8, N22):
  - for a game added by hand, "Not this game" when linked, "Find this game" otherwise (`NotAsked`, `NoMatch`,
    `UnlinkedByPlayer`; C4), both opening the link dialog, and Unlink when linked: shown **whenever a RAWG key is
    stored**, usable or not, so a refused key still reaches the dialog and its explanation. Never for a Steam game
    (C14);
  - Refresh data: shown for a Steam game always (the store needs no key), and for a game added by hand when a RAWG or a
    SteamGridDB key is stored, unless the player unlinked it (C20).
- **A command that did not work** (C21): an `InfoBar` of the page's own, beside `LaunchFailedBar`, when `LinkAsync` or
  `RefreshDataAsync` returns false while the page still shows the game. One line for each refused or unreadable key among
  those the game's sources need (RAWG's and SteamGridDB's for a game added by hand, SteamGridDB's for a Steam game);
  with no such key, that not everything could be had, and that the details are in the log folder. It closes when the
  command is given again.
- **One command at a time**: the command row is disabled while one is on its way, since of two that overlap one comes to
  nothing ("Correcting the link").
- With an `Entry`, a `HyperlinkButton` to its `Page`, "RAWG: {Title}", beside what came from there (C17): the link RAWG
  asks for, and how the player sees which game this one was taken for.
- The section is collapsed when nothing is known and no command shows. `Details` moves to row 2 (`:133`).
- The description is a Steam game's store text, or RAWG's with `Language="en-US"` (AC 12, C2).
- `GamePage.xaml.cs`: `Info` and `Description` beside `Hero` (`:99`), applied only if the page still shows the game (the
  `ShowHero` pattern). `Info` returns the `GameInfo` together with which keys are saved, for the command row goes by
  both. Every `await` in an `async void` path sits in a `try` that drops `COMException` and `ObjectDisposedException`,
  as `Motion.Glow` does since store-ux (R7).
- `ShowHero` (`:204-231`) drops `game.Manual is not null` at `:210`, so games added by hand show hero art; the
  blurred-cover fallback stays.
- The page re-asks all three when the shown game is in an `OnlineDataChanged` set (K5), and explicitly after a command
  returns: the hero of a Steam game too, since Refresh data may bring other art of SteamGridDB's for it. What the page
  shows stays until an answer differs from it: a hero that takes the place of another does not fade in, and one that
  went fades out over the fallback. A cover that takes the place of another goes into the bitmap that shows
  (`UriSource`), which keeps its picture until the new one is decoded; an `Image` given a new bitmap is empty until then
  (Windows App SDK 2.7.2).
- The page opens at its top. Folded away, it keeps the place it was scrolled to, and the texts make it long.
- `StoreLanguage` comes from a resource string `StoreLanguage` (`english`/`russian`), so it follows the resolved
  language (`App.xaml.cs:53-65`).

**The language of the texts** (ticket 12): `Root.Language` in both `Resources.resw`, on the window's content, and the
same for each dialog, which is not inside it (`AddGameDialog.Language`, `LinkDialog.Language`). An element that is told
none says that it is in the first language of Windows, whatever the launcher is shown in, and a screen reader goes by
that. RAWG's texts are marked English. Three kinds of element take no language from what they are in, and are told
theirs: a picture with a name (`CoverPreview.Language`), a link within a text (`AutomationProperties.Culture`, the
language's number), and the popup that a dialog is in, which has the dialog's title for its name: `MainWindow.Ask`
tells it, so every dialog is shown through that.

**The link dialog** (ticket 13): `LinkDialog.xaml(.cs)` (pattern `GameDialog.xaml`), a `ContentDialog` with a search
`TextBox` prefilled with the name and a Search button; a `ListView` of the entries' `Title`s with accessible names; Link
and Cancel. Link closes the dialog → `LinkAsync` → the page re-asks (K5), or says that it did not work (C21).
- **Nothing is sent until the player searches**, with the button or with Enter in the box: RAWG counts the requests of a
  key. One search at a time: Search is disabled until the answer is there, and an answer that comes once the dialog has
  closed is dropped.
- **Under the box is one thing at a time.** Before the first search it is nothing; while one is on its way, a line that
  says so; then what it brought. The next search takes that away, and the choice with it. All of it is said aloud, since
  the keyboard stays where it is.
  - The games found. How many there are is only said aloud.
  - An empty list is no failure: a line says that RAWG found nothing, and to try the game's English name.
  - `SearchRawgAsync` returned null: an `InfoBar`, its text from `GetKeyState(Rawg)` (K8): `Refused` → "The RAWG key was
    refused. Check it in Settings."; `Unreadable` → "The saved RAWG key can't be read. Enter it again in Settings.";
    otherwise "RAWG could not be reached."
- **One size from the start**, so that it does not jump when the games come: 520 high, or as high as the window where
  that is less. The list alone gets shorter then, and scrolls by itself; the buttons stay in sight. An element with
  nothing to see, in the list's place, asks for the height: `FullSizeDesired` leaves the buttons right under the box
  until something moves them (Windows App SDK 2.7.2).
- **Enter in the box searches and goes no further, and one held down counts once in the whole dialog.** A button of
  WinUI's takes the first press and leaves the rest to the dialog, which presses its default button, Link.
- **It links the game it was opened for.** Nothing behind an open dialog hears a key, a click or the mouse's back
  button, so the page shows that game until the dialog has closed.

**The Genre button** (ticket 14): `GenreButton` after `SortButton` (`MainWindow.xaml:162-173`), its `MenuFlyout` built
on `Opening`: "All genres", then one `RadioMenuFlyoutItem` per present genre sorted by display name in the current
culture (`GroupName="Genre"`); its label "Genre" or the chosen name; collapsed while `ViewModel.HasGenres` is false. A
genre that disappears clears the filter. `Empty_NoGenre` in `ShowEmptyState`.

### Genre names

`Genre_{id}` in both `Resources.resw`, by RAWG's id; a lookup returns the stored English name when the resource is
missing, with no exception escaping. These are all the genres RAWG has (read from its public pages, 2026-12-15);
Steam's are mapped onto them ("Steam's own files").

| Id | English | Russian |
|---|---|---|
| 1 | Racing | Гонки |
| 2 | Shooter | Шутер |
| 3 | Adventure | Приключения |
| 4 | Action | Экшен |
| 5 | RPG | Ролевая |
| 6 | Fighting | Файтинг |
| 7 | Puzzle | Головоломка |
| 10 | Strategy | Стратегия |
| 11 | Arcade | Аркада |
| 14 | Simulation | Симулятор |
| 15 | Sports | Спорт |
| 17 | Card | Карточная |
| 19 | Family | Семейная |
| 28 | Board games | Настольная |
| 34 | Educational | Обучающая |
| 40 | Casual | Казуальная |
| 51 | Indie | Инди |
| 59 | Massively multiplayer | Массовая многопользовательская |
| 83 | Platformer | Платформер |

## Agent Runs of the App

(K4; a hard safety rule.) A fresh data folder reads the author's real Steam (registry) at its first refresh. With
online sources that would send the author's app ids to Valve's store and, with fake keys, to SteamGridDB, and print the
author's game names into the session. Store-ux ticket 06 avoided it by setting the copy's Steam to a made-up Steam
before the first start (`.scratch/store-ux/issues/06-tile.md:405-406`). `make-covers.ps1`, used by earlier tickets for
the made-up Steam's covers, is no longer on disk, so ticket 04 writes these scripts and commits them under
`.scratch/external-sources/check/`:

- `make-covers.ps1 <steam folder> <app id>…` — Windows PowerShell 5.1 with `System.Drawing`: for each id a 600×900
  `library_600x900.jpg` and a 1920×620 `library_hero.jpg` in `steam\appcache\librarycache\<id>\` (the paths
  `Steam.cs:171-181` and `Library.cs:1033-1050` read), plain colour with the id drawn on it.
- `seed.ps1 <folder>` — refuses a folder that exists, one outside `$env:TEMP` or `C:\Temp\gl-*`, one inside the
  repository, and `%LOCALAPPDATA%\GameLauncher` or anything inside it; that last test compares the full path **as text,
  before any file-system call**, as `Library.cs:396-401` does (N20). It makes `<folder>\steam\steamapps\
  libraryfolders.vdf` and manifests (the format `Benchmark.cs:101-108` writes) for **public** app ids only: 620
  (Portal 2), 220 (Half-Life 2), 570, 730, 440; runs `make-covers.ps1` for all of them; then runs the seed tool
  `seed.cs` (`dotnet run seed.cs -- <folder>`, a file-based app with `#:project` to Core plus `#:property
  TargetFramework=net10.0-windows` and `#:property Platform=x64` to match `GameLauncher.Core.csproj:4-5` (N19), or a
  throwaway console project if the directives fail). The seed tool checks the folder with `Library.ChooseDataFolder`
  (`Library.cs:376-402`), opens `Library.Open(folder)`, sets `SteamFolderOverride = <folder>\steam`
  (`Library.cs:465-473`) **before any refresh**, and adds games by hand: `Character Map (test)` (`charmap.exe`, the
  only one that may ever be launched), `Broken Game (test)` (a missing file), and stand-ins named after public games
  (`DOOM`, `Portal`) whose executables do not exist. It writes `seeded.txt` last.
- `start.ps1 <folder> [arguments]` — first refuses `%LOCALAPPDATA%\GameLauncher` or anything inside it, compared as
  text before any file-system call (N20); then refuses unless `<folder>\library.db` and `<folder>\seeded.txt` exist;
  starts the published `GameLauncher.exe --data-folder <folder>` with the arguments.
- Since ticket 17 the made-up Steam also has an `appcache\appinfo.vdf` with the genres, developer and release date of
  its five public games as the Steam store shows them, so that a seeded launcher has genres without a key.

Rules, for every ticket that runs the app:
- Every agent start of the app goes through `start.ps1` on a seeded folder, or uses `--benchmark`/`--benchmark-steam`.
- Agents use fake keys only (`x` for SteamGridDB, `x` for RAWG; live these are refused and cost nothing).
- Never press Settings' Steam-folder Reset (it returns to the real Steam); never Play, Enter or double-click a Steam
  tile (it opens `steam://`); only `Character Map (test)` may be launched.
- `%LOCALAPPDATA%\GameLauncher` is never touched: no read, write, rename, move or delete through an agent's tools.
- Agents never turn the network off (it cuts their own connection and changes a system setting); the offline run is
  the author's, in ticket 15, and `PassTests` covers the agent side (N2).
- Gate folders (`C:\Temp\gl-g09`, `C:\Temp\gl-final`) are seeded the same way and hold the author's real keys: agents
  never start the app on them, and read only `logs\` there. Because they are seeded, those logs name only public or
  made-up games.
- **Real keys are the author's alone.** They are never committed, never typed by an agent, never written to a log
  (the Core tests above check it), and after gate 09 and ticket 15 the author removes them in Settings or deletes the
  gate folder (N11).

## Verification

### Light verification (K2)

- Every ticket: `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else.
  It builds only Core and the tests; no `.slnx` build or test line.
- Tickets that run the app (04, 12, 13, 14, 15, 16, 17) and the gate's preparation (09) add **one**
  `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`, the build every earlier hand check ran. Every app
  start then follows "Agent runs of the app".
- Ticket 01 changes Markdown only: its diff is read, and nothing is built.
- The benchmark runs only in ticket 14.

### The benchmark

(Ticket 14 only; K3, N12, N24.)
- **Stored baselines.** `--benchmark`: the two steady lines of the current main build in
  `%TEMP%\GameLauncher.Benchmark\results.txt`, `2026-12-14 17:33:51` and `2026-12-14 17:37:47`
  (`version=1.0.0+72105b8`); the `17:33:04` line is a preparing run (`first-frame-ms=23282`,
  `prepared-in-this-run-s=22`) and is not used. `--benchmark-steam`: `results.txt` has **no** line today (its three
  lines are all `--benchmark`), so ticket 14 stores one first: one run from the existing publish folder (ticket 13's
  build of main) before its first edit. That baseline already holds the online code, without keys and with a made-up
  Steam that has no `appinfo.vdf`, so it measures what the keys and Steam's own facts add; a regression from the rest
  of the feature shows in `--benchmark` against the `72105b8` lines (N24).
- **Runs.** One run of each switch after the change. A run that misses a budget is rerun once; nothing else. With the
  baseline capture that is three runs (four or five with reruns), and this is the only ticket that runs the benchmark.
  This is how AC 23's "one benchmark run" is read.
- **Budgets**, `--benchmark`, from the higher of the two named lines:

  | Figure | 17:33:51 / 17:37:47 | Budget |
  |---|---|---|
  | `first-frame-ms` | 403 / 392 | ≤ 1000 |
  | `frames-over-33ms` | 0 / 0 | ≤ 0 |
  | `frame-p95-ms` | 7.0 / 6.8 | ≤ 9.0 |
  | `looking-frames-over-33ms` | 0 / 1 | ≤ 1 |
  | `looking-frame-p95-ms` | 17.8 / 18.6 | ≤ 20.6 |
  | `hover-frames-over-33ms` | 0 / 0 | ≤ 0 |
  | `hover-frame-p95-ms` | 8.2 / 12.8 | ≤ 14.8 |

- `--benchmark-steam`, against its stored line: `first-frame-ms` ≤ 1000; `frames-over-33ms` ≤ baseline;
  `frame-p95-ms` ≤ baseline + 2 ms; the new `genre-ms` ≤ 100; the new `genre-` pass: frames over 33 ms ≤ the
  baseline's `frames-over-33ms`, p95 ≤ the baseline's `frame-p95-ms` + 2 ms. The line also records
  `sgdb-pending-at-scroll-start` (`CountPending(SteamGridDb)` when the first scroll pass begins; above 0 shows the pass
  overlapped it), and the run fails if a source raised `OnlineFailed` (N16).
- If the first `--benchmark` run migrates its kept library to schema 9 (the log line of `Library.cs:1447-1448`) and
  misses `first-frame-ms`, the one rerun is used.
- **How it was done** (ticket 14): the baseline was the second of two runs of `c0b0e40`'s publish, the first having
  prepared its folder. After the change the folder was made again by itself (it had no `appinfo.vdf`), and that run
  was not used. A run counted only when started with nobody at the machine for 60 s, no full-screen program, no build
  and the processor under 20 %: rows of tiles cost the interface thread a third more while the machine is busy, which is
  what made the first runs after the change miss three budgets (ticket 14's Comments). The `--benchmark` run migrated
  its library to schema 9 and met every budget all the same.

## Service Facts

Checked 2026-12-14 by two research passes over the current docs, and RAWG and Steam's own files on 2026-12-15. Live
requests were made **without real keys**: no key, or obviously fake values. VERIFIED means seen in current official
docs or in a live answer. An UNVERIFIED fact has a default in this design and, where it can change code, a check.

**RAWG** (`https://rawg.io/apidocs`; `https://api.rawg.io/docs/`; `https://rawg.readme.io/reference/errors`)

| Fact | Status | Source | Checked by |
|---|---|---|---|
| Base `https://api.rawg.io/api`; the key goes in the query parameter `key`. Without one: 401 `{"error":"The key parameter is not provided"}`; with a wrong one: 401 `{"error":"The API key is not found"}`; on `/genres`, `/games` and `/games/{id}` alike, as JSON, without a User-Agent, and not from Cloudflare's cache (`cf-cache-status: DYNAMIC`) | VERIFIED (live) | live probe; the errors page | — |
| A valid key gets a 200 on these three | VERIFIED (live, gate 09) | the gate's log | — |
| The free plan: 20,000 requests a month, for non-commercial projects (RAWG's reference page says 50,000) | VERIFIED (documented) | rawg.io/apidocs | — |
| What RAWG answers once a month's requests are used up | UNVERIFIED (undocumented: the errors page lists only 200, 401 and 404) | — | default only: a 401 that does not name the key, a 403 and a 429 are `RateLimited` |
| A limit per second | UNVERIFIED (none documented) | — | default only: 4/s |
| `/games` takes `search` and `page_size`; a result has `id`, `slug`, `name`, `released`, `ratings_count`, `genres[] { id, name }` and no description or developer | VERIFIED (documented; a published Go SDK; the answers RAWG's own site loads; live, gate 09) | api.rawg.io/docs; rawg.io/search | — |
| `page_size=40` is taken | VERIFIED: a search with it gets a 200 (live, gate 09); how many games come back was not logged | rawg.io/search; the gate's log | — |
| `/games/{id}` has `name`, `description` (HTML), `released` (`"2011-04-18"`), `genres[]`, `developers[] { id, name }` | VERIFIED in the data RAWG's own game pages load, and live for DOOM and Portal (gate 09) | rawg.io/games/portal-2; the gate's log | — |
| 19 genres, with the ids and names of "Genre names" | VERIFIED (live, gate 09) | RAWG's public pages; the key check's line | — |
| Games of one name are told apart by a year in brackets: "DOOM (2016)", "God of War (2018)", "Mortal Kombat (2011)" | VERIFIED (live) | RAWG's public pages | — |
| A description may go on with the same text in Spanish, under a line "Español" | VERIFIED (live: Grand Theft Auto V) | the same | — |
| `https://rawg.io/games/{id}` opens the game's page | VERIFIED (live: 3498) | — | — |
| Terms: attribute RAWG, with "an active hyperlink from every page where the data of RAWG is used" | VERIFIED | rawg.io/apidocs | C17 |
| The key is at `https://rawg.io/apidocs`, for an account made with an email address and a password | VERIFIED | that page; rawg.io/signup | — |

What was found out about IGDB and Twitch is in this file's history (`git show af210ad:.scratch/external-sources/
design.md`, "Service Facts").

**Steam's own files** (no published format; read on 2026-12-15 from the author's `appinfo.vdf`, for counts only)

| Fact | Status | Source |
|---|---|---|
| `common.genres`, `common.associations`, `extended.developer`, `common.original_release_date` and `common.steam_release_date` are where "Steam's own files" says; genres and dates are 32-bit numbers | VERIFIED | the author's file |
| Of the apps of type game in it, 97 % have genres, 99 % a developer (98 % an association, 99 % `extended.developer`), 93 % a date (92 % Steam's, 17 % the original one) | VERIFIED | the same |
| Steam's genre ids 1, 2, 3, 4, 9, 18, 23, 25, 28, 29 and 37 mean what the map says | VERIFIED | the store's `appdetails` of public games |
| The store shows release dates in Pacific time | VERIFIED (16 public games; two of them tell it from UTC) | the same |
| No date for Portal 2 (620), though the store has one | VERIFIED | the same |

**SteamGridDB API v2** (`https://www.steamgriddb.com/static/openapi.yml` 2.10.0; SDK `node-steamgriddb/src/index.ts`)

| Fact | Status | Source | Checked by |
|---|---|---|---|
| Base `https://www.steamgriddb.com/api/v2`, `Authorization: Bearer <key>`. Envelope `{"success":true,"data":…}` / `{"success":false,"errors":[…]}`. A bad key gets 401 `"Invalid API key"` (live on `/heroes/steam/220`) | VERIFIED | openapi.yml; live | — |
| Paths: `/games/steam/{appId}`, `/search/autocomplete/{term}`, `/grids/steam/{appId}`, `/grids/game/{id}`, `/heroes/steam/{appId}`, `/heroes/game/{id}` | VERIFIED | openapi.yml; SDK | — |
| Grid `dimensions` include `600x900`. Hero `dimensions`: `1920x620`, `3840x1240`, `1600x650`. `types` static/animated. `nsfw`/`humor`/`epilepsy` default false. `mimes` png, jpeg, webp. `limit` defaults to 50 | VERIFIED | openapi.yml | — |
| Image objects carry `id, score, style, url, thumb, width, height, mime, nsfw, humor, epilepsy, lock, …` (live, a cached answer for Half-Life 2) | VERIFIED (live) | live probe | — |
| Results are sorted by score. Live: the first 50 grids of Half-Life 2 all score 0. The launcher takes the max client-side; ties keep the API order | Still UNVERIFIED: at gate 09 all 34, 50 and 50 covers of three games score 0 too, so the first in the API's order was taken | the gate's log | — |
| Image URLs are on `cdn2.steamgriddb.com` (live: all 50); `200 image/*`, no redirect, no User-Agent needed | VERIFIED (live), heroes too (gate 09: 50 heroes of Half-Life 2, 31 of 1920x620 and 19 of 3840x1240) | live probe; the key check's line (N18) | — |
| **Cloudflare answers an address that was asked for before from its cache, 200 whatever the key**, for hours, though the answer itself says `no-store`. `/games/steam/220` and `/grids/steam/220?dimensions=600x900` are answered so without any key. The hero list that the author's key got at gate 09 (2026-12-15, 18:23) was given to the fake key `x` at 20:53 and at 21:28 (`cf-cache-status: HIT`, `Age: 11136`), and the launcher, which checked keys with it, called `x` working | VERIFIED (live, tickets 12 and 19) | live probes; the app | — |
| A search for a name that nobody has asked for is not answered from that cache: with the fake key `x`, 401 `"Invalid key format"` (`BYPASS`), twice | VERIFIED (live, ticket 19) | live probe | — |
| What a valid key gets for a search that finds nothing: a 200 with an empty list, or a 404. Either counts as a working key, for a fake one gets a 401 there | UNVERIFIED which | — | 15, step 2 |
| Rate limits: none documented. The launcher paces itself at 4/s | UNVERIFIED | — | default only |
| Terms: "personal, non-commercial use", no "unreasonable … load". Launchers are listed among the API's users | VERIFIED | steamgriddb.com/terms; openapi.yml | — |
| The key is obtained at `https://www.steamgriddb.com/profile/preferences/api` | VERIFIED | that page | — |

**Steam store `appdetails`** (undocumented; community docs)

| Fact | Status | Source | Checked by |
|---|---|---|---|
| `GET https://store.steampowered.com/api/appdetails?appids=<id>&l=english` / `l=russian`. One id per request | VERIFIED (live) | wiki.teamfortress.com/wiki/User:RJackson/StorefrontAPI; github.com/Revadike/InternalSteamWebAPI/wiki/Get-App-Details | — |
| `{"<id>":{"success":true,"data":{…,"short_description":…}}}`; `short_description` has HTML entities (`&quot;` live) | VERIFIED (live) | live (app 620) | — |
| `short_description` occasionally has tags | UNVERIFIED | — | tags are stripped anyway |
| An unknown id gets `200 {"<id>":{"success":false}}`. No age gate, no redirect. It sets cookies. It answers without a User-Agent | VERIFIED (live) | live | — |
| Rate limit about 200 requests per 5 minutes; 429 or 403 beyond that (both count as `RateLimited`, never `KeyRefused`) | UNVERIFIED (community) | Revadike wiki | ticket 15 |
| Not part of the Steam Web API; it "may change at any time" | VERIFIED | RJackson page | — |

**Platform**

| Fact | Status | Source |
|---|---|---|
| `System.Security.Cryptography.ProtectedData.dll` ships only in `Microsoft.WindowsDesktop.App\10.0.8`, not in `Microsoft.NETCore.App\10.0.8`. Core is `net10.0-windows` and references neither. DPAPI goes through P/Invoke, as `Pictures.cs:127-132` does for WIC | VERIFIED (on disk) | `C:\Program Files\dotnet\shared\*` |
| `HttpClient`, `System.Text.Json` and `WebUtility.HtmlDecode` are in `Microsoft.NETCore.App`: no package is needed | VERIFIED | shared framework |
| SQLite `ALTER TABLE … DROP COLUMN` works with the bundled `Microsoft.Data.Sqlite` 10.0.16 (used already at `ImportTests.cs:237-238`) | VERIFIED | repository |
| SDK 10.0.204 runs file-based C# apps (`dotnet run seed.cs`, `#:project`), used by the seed tool | VERIFIED (installed SDK); the directives are checked when ticket 04 writes the tool | `dotnet --version` |

## Test Plan

**Unit tests** (Core, xUnit, fake HTTP)
- `tests/GameLauncher.Tests/FakeWeb.cs` (ticket 03): an `HttpMessageHandler` that routes by host and path, records
  method, URI, headers and body, can fail every host of a source, can block a request until released, and has typed
  builders (`Rawg.Search(...)`, `Rawg.Game(...)`, `Rawg.Genres()`, `Sgdb.Grids(...)`, `Store.AppDetails(...)`).
- A clock helper (S9, ticket 03): pacing and backoff tests use `FakeTimeProvider` (`HeroTests.cs:13`) and
  `RunWithClock(task)`, which advances the clock 50 ms per yield (or another step, for a pass of many requests) until
  the task completes, with a 10 s real-time cap that fails the test instead of hanging. Other tests use
  `TimeProvider.System`.
- Pictures from `CoverTests.Png` (`CoverTests.cs:199-216`); the made-up Steam of `HeroTests.cs:24-28` /
  `SteamTests.WriteLibraryFoldersOf`.

| File (ticket) | Cases |
|---|---|
| `KeyTests.cs` (02, 03, 16, 19) | **At rest (AC 3):** a key is found in no file of the data folder, UTF-8 or UTF-16LE, the logs after answers and refusals of RAWG's included. **DPAPI:** round trip; damaged blob → `Unreadable`, no crash; empty value removes. **R10:** a 401 for a request begun under the old key leaves the new key `Unchecked` and fires no `OnlineFailed`. **Checks (AC 2):** SteamGridDB: one search for a made-up name, Bearer only, another address each time; 200 and 404 → Working, 401 and 403 → Refused, anything else and a timeout → CouldNotCheck. RAWG: one GET `/api/genres` with the key in the query and no header; 200 → Working, its log line with the genres; 401 naming the key → Refused; any other 401, a 403, a 5xx → CouldNotCheck. **C10:** a `Refused` or `Unreadable` source sends nothing at the next start |
| `SchemaTests.cs` (02) | v8 → v9 keeps games, sessions, covers and imports; `library.v8.db` kept; v99 refused untouched (extends `LibraryTests.cs:97-137`). **R9:** `UndoSchema9` on a v9 library with online rows, genres, store texts, a hand-added game's SteamGridDB cover and a Steam stand-in → `Done`; tables, columns and indexes (`PRAGMA table_info`, `index_list`) equal a database built by `Migrations[0..8]`; every game, session, hour, favourite and the hand-added cover kept; the stand-in `NULL` and its file gone; `library.v9.db` present; `Library.Open` migrates it to 9 again and the keys still read. v8 → `NothingToUndo`, v10 → `TooNew`, both byte-identical after. **S7:** every column of `PRAGMA table_info(online)` is in the classification |
| `WebTests.cs` (03) | **Refused before sending:** http, another host, another port; a 3xx; an answer over 16 MB. **Headers:** no User-Agent or Cookie, only the service's credentials. **429:** `Retry-After: 60` waits 10 s; three 429s → `RateLimited`, one event. **Priority lane:** an interactive request queued behind a running pass is sent before the pass's next request. **Lazy clients:** a run without keys creates no `HttpClient` |
| `PassTests.cs` (03, 05, 08, 10, 11) | **R8:** nothing is sent before `StartOnlineSources`; it returns within 50 ms while another thread holds `_gate` (made `internal` for this test) for 500 ms. **N1:** a trigger during a pass runs it once more, then it stops; stopped sources and skipped games are not pending. **R7:** for each in-flight call (`CheckKeyAsync`, a pass request, a SteamGridDB download, `GetHeroAsync`, `GetSteamDescriptionAsync`, `SearchRawgAsync`, `LinkAsync`, `RefreshDataAsync`), `Dispose` while `FakeWeb` holds it, then release: the call completes without an exception, no log line is written after `Dispose`, no crash marker exists, and `TaskScheduler.UnobservedTaskException` sees nothing after a forced GC (these run in a non-parallel test collection, so another test's tasks cannot be seen). Each ticket adds the case for the calls it brings. **K1:** 60 games added by hand: every RAWG request precedes the first SteamGridDB request; `CountPending(Rawg)` reaches 0 before it. **N2:** every host unreachable: one `OnlineFailed` per keyed source, the Steam store only logged (C12), the library and its queries work, nothing written |
| `RawgTests.cs` (16, 11; in place of `IgdbTests.cs`) | **Requests:** exactly `/api/games?key=…&search=…&page_size=40`, then `/api/games/{id}?key=…`; a key or a name with `&`, `#`, `+` or Cyrillic arrives escaped; no header. **AC 11:** description, developers, date, genres and the entry's name stored; `released` reads as the same day in any local zone (N10); a null or broken date is none. **The text (theory):** paragraphs, `<br>`, headings and lists as lines, entities, an attribute with `>`, no more than one empty line together; cut before a line "Español" and not at the word inside a line; nothing left → null. **No Steam game** is ever asked about. **Refused:** a 401 naming the key → `Refused`, one notice; any other 401, and a 403 → `RateLimited`, the key's state unchanged. **The key:** in no log line, also after a 401, a 400, an unreadable answer and a timeout. **Details fail:** a search answered and details that cannot be read: nothing stored, one failure for the game. **Pacing:** starts ≥ 250 ms apart. **AC 16:** a fully fetched library sends nothing at reopen. **AC 4/5:** RAWG alone sends nothing to SteamGridDB's hosts. **R3:** a game removed while its chunk is in flight: the others are written, no row for it, no foreign-key failure. **R2 (ticket 11):** Refresh data on an automatic link during its chunk: the stale answer is not written. **Whole stamp, missing row (item 1; ticket 11):** a pass chunk is in flight for a game that has no `online` row (stamp `(0, null, null)`); the player links it meanwhile; the automatic answer is dropped and the player's link and its data stay. **K5/S3:** `OnlineDataChanged` carries exactly the written ids; a metadata-only chunk raises no `Changed` |
| `SteamFactsTests.cs` (17) | **AC 18:** with no key and a handler that fails every host, a refresh gives Steam games their genres, developers and date. **The map (theory):** each of the ten genres; Free To Play, Early Access and an unknown id leave nothing. **Developer:** several associations in their order, not the publisher; else `extended.developer`; else none. **Date:** the original before Steam's; 2021-11-09 04:58 UTC reads as 2021-11-08; none when both are missing. **Every app:** a game no longer installed has its facts. **Kept:** a missing file, another layout and a damaged one change nothing stored, and cost no game; an entry with a surprise inside costs that app alone, tools still left out. **Writes:** the second refresh writes nothing and raises nothing; a changed genre is written alone; 250 games in transactions of at most 100, `OnlineDataChanged` with exactly the written ids and no `Changed`; the facts are there when `Refresh()` returns. **R7:** a close while they are written throws nothing |
| `GenreTests.cs` (05) | **AC 14:** `GetGenres` lists only present genres; `GetGames(genre:)` combines with view, search, sort and not installed. **AC 15 (S8):** `EXPLAIN QUERY PLAN` of the filtered query shows `game_genres` searched by its primary key, and the unfiltered query has no `game_genres` at all. **AC 11:** `GetInfo` returns only what is known |
| `MatchingTests.cs` (06, 16, 18) | **Normalisation (theory):** "DOOM"/"Doom", "Half-Life 2"/"Half Life 2", "Baldur's Gate"/"Baldurs Gate", "Portal™"/"Portal". **The year (C15):** "DOOM" equals "DOOM (2016)" and "DOOM (1993)"; "Resident Evil 4 (2005)" equals that entry alone; "DOOM (25th anniversary)" and "Cyberpunk 2077" keep all of their names. **Most ratings** among exact names; ties keep search order. **Fallbacks (C19, ticket 18):** the first result when its name is alike, and no other; another name, or no result → `none`, not asked again. **Alike (theory):** words of one in the other, either way; "2" and "II"; no spaces; not "Broken Age" for "Broken Game (test)". **AC 22:** never renames. **Scope:** adding a game asks RAWG for it alone; editing a name does not relink. **K6:** a priority game is searched before the next chunk |
| `SteamGridDbTests.cs` (08, 18) | **AC 5/7/20 without RAWG:** a hand-added game with its icon gets a 600×900 static cover by name. **AC 5 with a refused RAWG key (item 3):** the RAWG key stored but `Refused`, and a SteamGridDB key: a hand-added game gets a cover by its own name, and nothing goes to RAWG. **By app id:** a Steam game by its own app id (C11). **Following the link:** a hand-added game by its entry's name, without the year at its end; with RAWG usable and the link undecided, nothing is asked (K6). **K7:** a game named "AC/DC Live" sends `/search/autocomplete/ac%20dc%20live`: the term holds no `%2F` and no `/`. **AC 9/S6:** every filter in the query; flagged items, other mimes and other hosts dropped before the max score; ties keep order. **C19:** the first game found only when its name is alike. **AC 10:** a picture that arrives whole with a 200 and is rejected by `Pictures.Check`, or is over the cap → the next candidate, at most 3, then none. **Picture condition (3b):** a candidate that times out, answers 503, or answers 403 or 404 is not counted as failed: nothing is stored, `sgdb_cover_asked` stays 0, and the game is asked again at the next start. **AC 16:** a reopened library asks nothing. **Stand-in:** Steam's own cover replaces a SteamGridDB stand-in and clears the flag; the stand-in file goes. **Order:** a Steam game waits for its covers to settle. **AC 4:** without the key nothing goes to its hosts |
| `CoverOriginTests.cs` (08, 11) | **R1:** a cover landing between a page snapshot and a rename (`EditManualGame` with the snapshot's icon) survives; a picture given at add wins over a SteamGridDB cover that landed first, whose file goes; an icon given at add gives way to it; a changed cover written by the player clears `cover_from_sgdb`. **R2 (ticket 11):** relink during a SteamGridDB fetch with an unchanged (icon) cover: the old download is not written and its file is deleted, the new link's cover is fetched. **R3:** a removed game's cover file is not left behind. **Source rule:** every `UPDATE games SET … cover` in `Library*.cs` names `cover_from_sgdb` |
| `HeroTests.cs` (08, 11) | **AC 8:** a hand-added game gets SteamGridDB's hero, 1920×620 preferred. **R6:** a Steam game asks SteamGridDB after a CDN 404, and not after a CDN timeout (null, asked again next start). **K6:** an undecided link returns null without a request; after the pass writes, `OnlineDataChanged` names the game and the next call fetches by the link. **C9 (ticket 11):** after Unlink, null with no request. **Remembered:** "none" survives reopen. **Clean-up:** removing a hand-added game deletes its hero file; a file still open is left for later without an exception. **Shared fetch:** concurrent calls share one fetch (extends `:40-51`) |
| `SteamStoreTests.cs` (10) | **AC 12/16:** asked once per language with only `appids` and `l`; kept. **Decoding:** entities, tags. **Unknown app:** `success:false` → `''`, and so an empty text. **Never none:** an answer that cannot be read stores nothing. **N6:** 403 → `RateLimited`, never `KeyRefused`. **C12:** failures logged, no `OnlineFailed`, remembered for the run only. **Shared request:** concurrent opens share one. **Scope:** a hand-added game never asks; no row for a game that went meanwhile. **C1:** without keys the store and Steam's picture CDN are all that is asked |
| `LinkTests.cs` (11) | **Search:** results with release years, and a `Title` that names a year once. **AC 21/22, relink:** RAWG data, genres and SteamGridDB art replaced; player art and the name kept; the same entry again keeps the art. **All or nothing (C21):** RAWG's details not had, or a write that fails halfway: link, data, art and files as they were; a link the pass wrote meanwhile gives way. **A stopped source (C21):** the commands are sent, a page's own request is not; failed commands stop nothing and count nowhere. **Unlink:** link data cleared, the game's icon back, cover and hero settled to none (C9), no later pass undoes it. **C14:** Link and Unlink on a Steam game return false, send nothing and change nothing. **AC 17/C8:** Refresh data sends only that game's requests: RAWG and SteamGridDB for a game added by hand, SteamGridDB and the store for a Steam game, whose own facts stay; a player link is kept (C5); an automatic one matched again; nothing for a game the player unlinked (C20). **No less than there was:** every source failing, and every source answering "none". **Whole stamp (item 1):** Refresh data on a player's link writes the new summary, genres and date (the one-game step reads the bumped stamp); a stale automatic write that lands after a relink is dropped. **S7:** `ClearLinkData` leaves bookkeeping, clears link data and art data. **K5:** Link, Unlink and Refresh data raise `OnlineDataChanged([id])` |
| `ResourceTests.cs` (12) | **AC 13 (N8):** both `Resources.resw` files parse and hold a non-empty `Genre_{id}` for all 19 ids; every key in one exists in the other; every dialog with a title says its language (13) |

Cases marked "(ticket 11)" need `LinkAsync`, `Unlink` or `RefreshDataAsync`, which land in ticket 11: tickets 16 and 08
test their stamp checks with a stamp changed in the database under an in-flight request, and ticket 11 adds these cases
through the public calls.

**Fetched-once failure classes** (each a test in the ticket named)
- **Over the cap (16):** an answer over 16 MB about one game: class 2; the others are written.
- **Never final (item 2; 16, 08):** one game whose answer cannot be read → skipped for the rest of the start,
  `failed_runs = 1`, no "none" stored; the next start asks it after the others; a success then stores its data and
  puts `failed_runs` back to 0; a Refresh data (new generation) also puts it back to 0 (that last part in ticket 11).
- **Systematic failure across starts (item 2; 16):** a 400 to every RAWG request, and then one to every request for
  details alone, each **across 10 starts** (the library opened and the pass run 10 times, 30 games added by hand):
  **no game is settled**, every one is still pending, and each start asks RAWG about at most 3 games before the breaker
  stops it for that start.
- **RAWG's failure does not block SteamGridDB art (3b; 08):** a 400 to every RAWG request and a working SteamGridDB
  key, across **two starts**, 20 hand-added games: in each start every hand-added game without a cover gets one by its
  own name (`/search/autocomplete/` with its normalised name), and no game is settled in RAWG (`link_rule` stays
  null). Its page's hero, asked while RAWG is stopped, is fetched by name, not held back.
- **Certain none (16, 08, 10):** 404 / empty / `success:false` stored at once and never asked again.
- **Source stops (03):** timeout, unreachable, 5xx → nothing stored, everything pending at the next start.
- **Hero fallback (R6, 08):** 404 vs timeout, as above.

**Integration** (Core, real SQLite in a temp folder): `OnlineFlowTests.cs` (ticket 11). 30 Steam and 10 hand-added
games, a fake world:
1. **No keys (AC 4, C1, N4):** a refresh, then for one Steam and one hand-added game `GetInfo`, `GetHeroAsync` and
   `GetSteamDescriptionAsync`, with a handler that fails any RAWG or SteamGridDB host: only Valve's hosts are asked, and
   the Steam game has its genres.
2. Keys set → `StartOnlineSources` → genres filter the grid.
3. A hand-added game gets a SteamGridDB cover and hero after its link.
4. Relink, unlink, Refresh data.
5. `Dispose`, reopen, refresh, every page lookup → zero requests to RAWG, SteamGridDB and the store (AC 16). Valve's
   CDN is asked for a cover again only where Steam had none, as at every refresh ("Risks and Mitigations").
6. A `RecordCrash` (`Library.cs:439-450`) after 401s and timeouts, then every file under the data folder is scanned for
   both keys in UTF-8 and UTF-16LE (AC 3). Process memory and full-memory dumps are out of scope.

**End to end, by hand** (tickets 04, 12–17; gate 09), always on a seeded folder through `start.ps1`:
- **Without keys:** library, a Steam page and a hand-added page work; Settings shows the section and links; the log
  has no SteamGridDB or RAWG line; a Steam game's page has its genres, developer and date; the Portal 2 page (app 620)
  shows its store description (C1; from ticket 12).
- **Fake keys:** Save → "Refused" beside each; the library still works. A key stored as refused is sent nothing at
  the next start, so no notice follows (C10); a live notice is seen in the author's offline run.
- **Offline with keys** (the author only, ticket 15; N2): one notice per keyed source, once a game is added by hand: the
  pass asks nothing about games whose data was fetched, and Refresh data says on its page alone that it failed (C21). No
  crash; start time unchanged.
- **The author's real keys:** gate 09, and ticket 15.

## Tickets

**Ticket rules** (every ticket refers here):
- Each ticket is worked by an Opus subagent of the main session, one at a time, in the main checkout, on its own
  branch `external-sources/NN-slug` (the ticket's file name). A verified branch merges into local `main` without
  asking; pushing asks.
- The run order is the order of the table below. `Blocked by` lists real dependencies, but 02, 03, 05, 06, 08, 10, 11,
  16, 17, 18 and 19 all edit `Library.cs`/`Library.Online.cs`, so none runs early even where its blockers would allow.
  A ticket can start when every ticket it lists is `Status: done`.
- Verification is light (see "Light verification"). Every app run follows "Agent runs of the app".
- The ticket's report goes under `## Comments` at the bottom of its file; a finished ticket gets `Status: done`
  (`docs/agents/issue-tracker.md`).
- A fix ticket found at a gate takes the next free number (18, 19, …) and is added to the `Blocked by:` line of the
  ticket after the gate.
- Gate 09, and the author part of 15, are the author's: the main session prepares the folder, the author runs it with
  real keys and removes them afterwards, and agents read only that folder's `logs\`.

| # | Ticket | Status | Blocked by |
|---|---|---|---|
| 01 | Documents first | done | none |
| 02 | Core: schema 9, the way back, keys at rest | done | 01 |
| 03 | Core: web layer, key checks, notices, pass skeleton | done | 02 |
| 04 | App: Settings, notices, start after first frame, `--undo-schema-9`, check scripts | done | 03 |
| 05 | Core: IGDB for Steam games, genres in queries | done; its IGDB part replaced by 16 and 17 | 03 |
| 06 | Core: matching games added by hand | done; its IGDB part replaced by 16 | 05 |
| 07 | Gate: live IGDB check | wontfix: never run, replaced by gate 09 | 04, 06 |
| 16 | RAWG in place of IGDB | done | 04, 06 |
| 17 | Core: a Steam game's information from Steam's own files | done | 16 |
| 08 | Core: SteamGridDB covers and heroes | done | 16 |
| 10 | Core: Steam store descriptions | done | 03, 16 |
| 09 | Gate: live check of both keys | done | 08, 16, 17 |
| 18 | Core: only a result whose name is alike | done | 09 |
| 11 | Core: correcting the link | done | 08, 09, 10, 18 |
| 12 | App: the game page | done | 04, 11, 17 |
| 19 | Core: a wrong SteamGridDB key is never called working | done | 12 |
| 13 | App: the link dialog | done | 12, 19 |
| 14 | App: Genre button, benchmark online world | done | 08, 12, 13, 17 |
| 15 | The check pass | ready-for-human: the agent part done 2026-12-18, the author's part left | every other one but 07 |

**Documents to update**
- `PRODUCT.md`: `:47`, `:49-59` (`:54`, `:58`), `:64` (ticket 01); RAWG and Steam's own files in `:47`, `:58`, `:59`
  (2026-12-15).
- Superseded notes: `.scratch/launcher-v1/spec.md:258`, `.scratch/game-page/spec.md:118`,
  `.scratch/store-ux/spec.md:55` (ticket 01).
- Doc comments in code: `Library.Open` (`Library.cs:409-413`) and `Changed` (`:519-523`) in 03; `GetHeroAsync`
  (`:972-980`) in 08; `SteamCdn` (`Steam.cs:281-286`) in 10.

## Review Items

What the tags in this design and the tickets stand for. R = Architect review 1, K = Critic review 2's blocking items,
S = suggestions, N = Critic notes, items 1–3 = Architect review 2, 3b = the Architect's check of iteration 3. The rules
are as they stand with RAWG.

| Tag | Rule | Where |
|---|---|---|
| R1 | Cover origin: every cover writer sets `cover_from_sgdb`, decided from the row under the same lock | "Who writes `games.cover`" |
| R2 | `generation`; since item 1 the whole link stamp on every write | "The whole link stamp" |
| R3 | Rows only for games that exist (`INSERT … SELECT … WHERE EXISTS`); a 0-row write deletes its file | "Data Model" |
| R4 | Gone with IGDB's lists of app ids: their size, halving, truncated answers | Changelog |
| R5 | The three failure classes (option b since item 2); 16 MB JSON cap; the skip set | "Fetched-once failure classes" |
| R6 | A Steam game's SteamGridDB hero only after a CDN 404 | "Hero order" |
| R7 | The never-throw contract; `Dispose` order; guarded page handlers | "Core API", "Disposal" |
| R8 | Start on the second rendering tick; `StartOnlineSources` hops to the pool | "The Pass", "App Changes" |
| R9 | `UndoSchema9`, `--undo-schema-9`, the corrected copy note | "The way back"; `spec.md` Notes |
| R10 | Key generations: what failed under an old key says nothing of the new one | "Keys" |
| K1 | RAWG for all pending first; `CountPending` | D5, "Order" |
| K2 | Light verification | "Light verification" |
| K3 | Benchmark budgets against named baseline lines | "The benchmark" |
| K4 | The made-up Steam, scripts and refusals | "Agent runs of the app" |
| K5 | `OnlineDataChanged(ids)`; the page re-asks | "Events and Notices" |
| K6 | Hero vs link: priority set, wait for the link (with 3b's three conditions) | "Order", "Hero order" |
| K7 | The SteamGridDB search term is the normalised name | "SteamGridDB request shapes" |
| K8 | Link commands whenever a RAWG key is stored; the dialog's refused/unreadable bar | "App Changes" |
| S3 / N13 | Metadata writes raise no `Changed`; the grid re-queries only under a genre filter | "Events and Notices" |
| S5 | Pacing, the priority lane, `Retry-After` ≤ 10 s | "Network Clients" |
| S6 | Candidates filtered before the score; 1920×620 heroes first | "SteamGridDB request shapes" |
| S7 | `link_rule` alone; the `online` column classification; `ClearLinkData` from it | "Data Model", "Correcting the link" |
| S8 | `EXPLAIN QUERY PLAN` for the genre filter | D3, `GenreTests` |
| S9 | The clock helper | "Test Plan" |
| S10 | Lazy clients | "Network Clients" |
| S11 | Doc comments assigned; migration 9 amendable until 15 closes | "Data Model", "Tickets" |
| S12 | "Steam covers settled" in a `finally` in `GetCovers` | "The Pass" |
| N1 | The again-flag; stopped sources and skipped games are not pending | "The Pass" |
| N2 | Offline: the author's run plus a Core test | "Agent runs", `PassTests` |
| N4 | AC 4's test opens pages | `OnlineFlowTests` |
| N6 | A Steam store 403 is `RateLimited`, never `KeyRefused` | "Fetched-once failure classes" |
| N7 | `ForgetOnlineData` at each `--benchmark` open | ticket 14 |
| N8 | `ResourceTests` for the 19 genre names | `ResourceTests` |
| N10 | `released` is a day, kept as its midnight in UTC and read as a UTC `DateOnly` | "Data Model" |
| N11 | Real keys removed after each gate and ticket 15 | "Agent runs of the app" |
| N12 / N24 | The stored baselines, and what the `--benchmark-steam` one measures | "The benchmark" |
| N14 | `EditManualGame`'s "unchanged"; `ClearLinkData` without an icon; the scan reads whole SQL strings | "Who writes `games.cover`" |
| N15 | Four `DROP TABLE`s in the undo | "The way back" |
| N16 | `Ask` starts a pass when it saved games; `sgdb-pending-at-scroll-start`; fail on any `OnlineFailed` | "The Pass", "The benchmark" |
| N17 | The union of id sets when coalescing | "Events and Notices" |
| N18 | The key check logs hero hosts and sizes; gate 09 reads them | "Logging"; read, and gone with ticket 19 |
| N19 | `seed.cs` properties | "Agent runs of the app" |
| N20 | Scripts compare the forbidden path as text first | "Agent runs of the app" |
| N21 | Ticket 14 blocked by 13; ticket 15's explicit list; gate 09's "no cover" | "Tickets" |
| N22 | Refresh data visibility | "App Changes" |
| N23 | The undo's effect on hand-added SteamGridDB covers; the switch's future | "The way back" |
| item 1 | The whole link stamp; a missing row is `(0, null, null)` | "The whole link stamp" |
| item 2 | Systematic failures never settle (option b) | "Fetched-once failure classes" |
| item 3 | One "RAWG usable" predicate | "Keys" |
| 3b | A RAWG failure never holds back SteamGridDB art; the picture-candidate rule; link and data in one transaction; a skipped game does not rejoin the priority set | "Order", "Fetched-once failure classes", "Hero order" |

## Risks and Mitigations

| Risk | Mitigation |
|---|---|
| RAWG's answers differ from what its site and documents show (UNVERIFIED without a key) | Gate 09, before the page is built on them; the log names every link and every answer that could not be read; nothing is stored from one |
| RAWG's key in a log, by way of an address or a `next` link | A `WebAnswer` keeps its address without the query; bodies are never logged; `RawgTests` and `KeyTests` scan the log and every file for it |
| A month's requests used up looks like a wrong key | Only a 401 that names the key refuses it; anything else stops RAWG for the start, and the next start asks again |
| A search for a name RAWG does not know finds something else (its search takes any word) | Gate 09: both made-up names were given another game's data. The first result is taken only when its name is alike (C19, ticket 18); the page names the entry and links to it (C17), with "Not this game" and Unlink beside it |
| Steam changes `appinfo.vdf` | Stored facts stay; the log says the file could not be read, as today; the tools filter has the same weakness already |
| Cloudflare answers what was asked for before without SteamGridDB checking the key | Each check asks for an address of its own (ticket 19); any 401 at run time sets `Refused` |
| Scores are mostly 0, so "highest score" is mostly API order | Max client-side, ties in API order. At gate 09 every score was 0 |
| A picture larger than the cap | 16 MB; the next candidate, then none |
| The pass contends `_gate` with the interface thread | ≤ 100 games per transaction; no request under `_gate`; metadata writes cause no library look; measured by ticket 14's overlapping passes |
| Work before the first frame | `StartOnlineSources` on the second rendering tick, on the thread pool; tested |
| A race between a pass write and the player's relink, cover choice or edit | The cover-origin rule (R1) and the link stamp (R2); a losing download deletes its file |
| A wrong "none" made permanent | The fetched-once failure classes: only a certain "none" is stored; the SteamGridDB term is the normalised name (K7) |
| A systematic request failure (a launcher bug, an address RAWG retires) | Never stored; costs ≤ 3 games per source per start through the breaker, which counts games and not answers; a fixed launcher then fetches everything |
| A Steam game's transient cover failure leaves a SteamGridDB stand-in for good | `GetCovers` keeps asking Steam for `cover_from_sgdb = 1` rows, as it asks for missing covers today; Steam's cover replaces the stand-in |
| The player's "Use the icon" refilled by Refresh data | By spec an icon is a fillable slot; automatic passes settle the slot once. Recorded as a consequence |
| The Steam store endpoint changes or blocks | One request per page and language, 1.5 s spacing, logged only (C12), kept texts stay |
| RAWG's terms | The player's own key, personal use; a link on every page its data is used on (C17), and in Settings |
| SteamGridDB terms | The player's own key; 4/s; fetched once |
| A secret in memory or a crash dump | Out of scope, documented; nothing secret in exception messages or logs; tested |
| An agent run leaks the author's library | The scripts and rules of "Agent runs of the app" |
| The author's real keys left in a gate folder | Removed or the folder deleted after each gate and ticket 15; agents never start the app there |
| 1,000 hand-added games take ~10 min for RAWG, then SteamGridDB, and a tenth of a month's free requests | Background, persisted per chunk, resumed after a restart; asked once; follow-up: D5-C |
| Orphan SteamGridDB hero files after a library rebuild (benchmark only) | A `ponytail:` note; `online.sgdb_hero` names files |
| Lock-order deadlock between `_gate` and `Online`'s lock | One order only: `_gate` → `Online`; no `await` under either (D6) |

## ADR: External sources in GameLauncher

**Decision.**
- Three online sources behind one background pass in Core:
  - RAWG, with the player's own key, for games added by hand: the link, description, genres, developer, release date;
  - SteamGridDB, with the player's own key: covers (in the pass) and heroes (on page open);
  - the Steam store, with no key: Steam descriptions in the interface's language, on page open.
- A Steam game's genres, developer and release date come from Steam's own files with every refresh: no source, no key,
  no link (D8).
- The pass asks RAWG for every pending game before SteamGridDB, starts on the second rendering tick on the thread
  pool, and writes only while the whole link stamp `(generation, link_rule, rawg_id)` it read before asking is
  unchanged (a game with no row reads `(0, null, null)`).
- RAWG is used only while it is usable: its key stored and neither refused nor unreadable; until then a hand-added
  game's art goes by its own name.
- Non-database state lives in an `Online` object owned by `Library`; `Library.Online.cs` holds SQL and orchestration.
- Each service has its own host-locked, lazily created client in the manner of `SteamCdn`. Keys are DPAPI-encrypted in
  `settings` through P/Invoke.
- Schema 9: `online` (with `generation`, `failed_runs` and one `link_rule`), `steam_descriptions`, `genres`,
  `game_genres` and `games.cover_from_sgdb`, set by every cover writer. A tested `--undo-schema-9` is the way back.
- "Fetched once" stores "none" only when certain. Three failure classes: a certain "none" (stored); retry later (an
  unreadable answer, a 400, 404 or 422 from RAWG: never stored, skipped for the start, asked last at the next;
  `failed_runs` only orders that queue); the source stops for the start (transient failures, a refused key, three
  class-2 failures in a row). Steam heroes fall back only after a CDN 404; the SteamGridDB term is the normalised name.
- One list of genres, RAWG's, with Steam's mapped onto it.
- The genre filter is an indexed `EXISTS` inside `GetGames`. No package is added.

**Drivers.** 1. Containment and safety of the player's data, choices and secrets, including during agent checks.
2. Startup and scroll at 5,000 games, within each service's rate limit. 3. Code and dependency weight; testable
without UI.

**Alternatives considered.**
- Fetching inside the store integrations (D1-B): rejected (the 30 s refresh boundary, no integration for hand-added
  games, transient state). Everything lazy (D1-C): rejected for genres and covers, kept for heroes and descriptions.
  A sidecar (D1-D): rejected.
- Secrets: a DPAPI file (D2-B), Credential Manager (D2-C, invalidated by `--data-folder` isolation), `ProtectedData`
  or WinRT: rejected.
- Genre filter: an in-memory map, a denormalised column: rejected.
- HTTP seam: delegates per service: rejected.
- IGDB (chosen first, dropped on 2026-12-15 because its keys could not be had), both, Wikidata, a search of the Steam
  store (D9); for Steam games, the store or RAWG instead of Steam's own files (D8): rejected.
- Pass order: per-chunk RAWG-then-SteamGridDB (D5-A): rejected (K1); workers per service (D5-C): deferred.
- Online state: fields on the partial `Library` (D6-A), a class with its own database access (D6-C): rejected.
- Rollback: the `library.v8.db` copy alone (D7-A): kept only as the fallback.
- Failure settling: 400/422 as a certain "none" at once (Critic review 1), and settling after the third failing start
  (iteration 2): both rejected, because a request bug or a retired field would make every game permanently "none" under
  "fetched once".
- The link stamp as `generation` plus `link_rule IS NULL` (iteration 2): rejected; it refused Refresh data on a
  player's link and missed a relink of a game with no row.

**Why chosen.** The smallest design that meets the 24 criteria and survives the reviews' failure cases: one new
background actor with its state in one object, four new Core files (`Online.cs`, `Library.Online.cs`, `Rawg.cs`,
`SteamGridDb.cs`) and `SteamStore` beside `SteamCdn` in `Steam.cs`, one new dialog, one additive migration with a
tested way back, no dependency. Every source fails alone; the player's art and links are protected by one cover-origin
rule and one link stamp; everything is tested in Core with fake handlers.

**Consequences.**
- About 30 code and test files change across Core, App and tests (6 Core, 11 App including two `.resw`, ~13 test
  files), plus ~25 documents and check scripts, in 15 tickets and one gate.
- `Library` becomes partial; schema 9; older launchers refuse the library until `--undo-schema-9` is run.
- The undocumented Steam store becomes a dependency of the page; a failure costs only descriptions and is logged.
- `heroes/` grows by one SteamGridDB picture per opened game that needs one.
- Genres, developers, dates and the genre filter work for Steam games with no key at all.
- A Steam game that has left the store has no description, and one whose date Steam's files lack has none (C2, C18).
- The first pass of a large hand-added library takes minutes in the background; genres arrive first.
- An answer that cannot be read, or a 400, 404 or 422 from RAWG, never settles: the game stays pending and is asked
  once at every start, after the others; a systematic failure costs up to three games' requests per source per start
  and shows as an `Error` notice until the launcher is fixed.
- A RAWG failure never holds back SteamGridDB art: a hand-added game waits for its link only while RAWG is usable, not
  stopped in this start, and the game has not failed (`failed_runs = 0`); otherwise its cover and hero go by its own
  name.
- SteamGridDB art a hand-added game got by its own name (RAWG not usable, stopped, or failing for that game) stays
  after a later link; Refresh data asks again by the link.
- A picture candidate counts toward a certain "none" only when its whole body arrived with a 200 and was rejected by
  `Pictures.Check` or was over the cap; transport errors, other statuses and a failed WIC factory stay pending.
- Refresh data may fill an icon cover the player chose with "Use the icon" (by spec).
- A Steam game's SteamGridDB hero, saved after a CDN 404, keeps showing if Steam later adds its own.
- The benchmark gains a made-up online world; the repository gains check scripts that make agent runs safe.

**Follow-ups.**
- Workers per service (D5-C).
- `SteamCdn` behind the same `WebSource` seam.
- The release date, genres and developer of a Steam game that Steam's files lack them for (about one date in fourteen,
  Portal 2's among them), from the store's answer that brings its description: the same request, but a date written in
  words of the interface's language (C18).
- Pruning orphan hero files; more grid pages for games with over 50 grids.

## Changelog

- 2026-12-14: the consensus plan (iterations 1–3 and 3b) approved by the author, with C1–C12 accepted as recommended.
  `spec.md`, this design and tickets 01–15 written from it. Where the plan disagreed with itself, these files follow
  its latest iteration, or settle it as follows:
  - The rollback note: the plan has both ticket 01 and the approval write it into the spec. It is in `spec.md`'s
    Notes from approval; ticket 01 checks it against the plan's text.
  - Each ticket's `Spec:` line lists the union of the ACs in its brief and in the plan's Requirements Summary (which
    adds, for example, AC 4 and 6 to ticket 05).
  - Test cases the plan files under tickets 05 and 08 but that need ticket 11's calls (`LinkAsync`, `Unlink`,
    `RefreshDataAsync`) are written in ticket 11; 05 and 08 test their stamp checks through an `internal` seam.
  - `PassTests`' R7 list names calls that land in 05, 08 and 10, whose briefs omitted the case; each of those tickets
    adds the case for its own calls, as the plan's R7 row (tickets 03, 05, 08, 10, 11, 12, 13) says. Ticket 13 guards
    its `async void` paths as the page does.
  - The 429 backoff: the plan lists waits of 1 s, 2 s and 4 s and a test of "three 429s → `RateLimited`". The test
    governs: the source stops at the third 429 in a row.
  - Gates 07 and 09 read two log lines that no brief words (a failed key check's status; each SteamGridDB pick's
    score); tickets 03 and 08 write them ("Logging").
  - The notice's view-model state is named `OnlineFailures` in one place of the plan and `OnlineFailed` in another;
    ticket 04 picks one name for both bars.
  - The plan's end-to-end list expected "one notice per source at the next pass" after fake keys were saved; C10 (a
    key stored as refused is sent nothing until saved again) rules that out. C10 governs: agents check that nothing
    is sent and no notice follows; the live notice is the author's offline run in ticket 15.
  - The ADR's "five new Core files" counted `SteamStore` inside `Steam.cs` as one: four new files and one new class.
  - `InternalsVisibleTo("GameLauncher")` is added in ticket 03 (its brief), which ticket 14 then uses.
- 2026-12-15, ticket 05:
  - The breaker's log line says "stopped for this run", as every other stop line does (ticket 03's `Stop`), not
    "for this start". The two mean the same here: one start of the launcher.
  - A line for an answer over the 16 MB cap that is asked again in halves, beside the cut-short line ("Logging").
  - "Indexes": the bundled SQLite runs the genre filter through the covering index `game_genres_game (game_id=? AND
    genre_id=?)`, which in a `WITHOUT ROWID` table carries the whole primary key: the same one-row probe. S8's test
    accepts either index on both columns and refuses a scan.
  - `CountPending(Igdb)` counts Steam games only until ticket 06 adds the hand-added games' step.
  - The stamp check's tests change the row through the database while the request is held, not through an
    `internal` member.
- 2026-12-15, ticket 06:
  - The link line of a search that found nothing reads `Online: "Made-up Game" not linked to IGDB: no result.`
    ("Logging"). In `exact name, 3 candidate(s)` the candidates are the games found with the game's own name, among
    which the most ratings won.
  - Name normalisation takes ™ ® © out before NFKC, which would make ™ the letters "TM"; every character that is not a
    letter, a mark or a digit becomes a space.
  - A name that is nothing but `"` and `\`, which a search drops, sends no request and is stored as `'none'`.
  - The priority set is served before each chunk of both IGDB steps, the Steam games' too, so that a page does not
    wait behind every Steam chunk.
  - A search result's Steam app id (its first `external_games` record with `external_game_source = 1`) is kept in
    `online.steam_app_id`, for SteamGridDB to follow (AC 20).
  - `CountPending(Igdb)` counts games added by hand.
- 2026-12-15, RAWG in place of IGDB (the author; `spec.md`, C13–C18; D8, D9):
  - Gate 07 was never run: the author could not have Twitch's keys. It is `wontfix`; what it was to show is asked of
    RAWG at gate 09, one session with both keys, after tickets 16, 17, 08 and 10.
  - Ticket 16 replaces IGDB in the code of 03–06. With IGDB go: Twitch's token, with its rows, renewal and tests; the
    step that linked Steam games by app id, with its lists of 250, the halving of cut-short or too large answers and
    their log lines (R4); `link_rule = 'appid'`; `online.steam_app_id`, since RAWG's search does not give a game's
    Steam app id; C7's pick; the Twitch half of the Settings card.
  - What stays of 05 and 06: the pass, the stamp, the failure classes, the skip and priority sets, the genre tables and
    queries, name normalisation and the pick.
  - New: RAWG takes two requests per game, so the breaker counts games; a 401's body is read, because RAWG's status
    alone does not say whether the key is wrong; the key is in the address, so an answer forgets its query; a year in
    brackets is no part of a RAWG name (C15); descriptions arrive as HTML.
  - Ticket 17 reads a Steam game's genres, developer and release date from `appinfo.vdf`, mapped onto RAWG's genres.
  - Migration 9 changes in place (S11): `igdb_id` is `rawg_id`, `rawg_name` is new, `steam_app_id` is gone. Folders
    seeded before are made again.
  - Tickets run in the order of the table in "Tickets", no longer by number; a fix ticket takes 18 or later.
- 2026-12-15, ticket 16:
  - "The Pass": a chunk of 20 games is one transaction. The batches of at most 100 went with the Steam step's chunks of
    250, which alone needed them.
  - "Fetched-once failure classes": class 2 is every status of RAWG's that class 3 does not name, not only a 400, 404 or
    422.
  - "RAWG request shapes": what the plain-text helper does where the rule was silent (a paragraph, a heading or a list
    item that starts in the middle of a line, the source's own white space, a tag never closed); `rawg_name` is without
    spaces around it; details about another id, or with a text that is no text, cannot be read.
  - "Name normalisation": U+FFFE becomes a space. Ticket 06's `Normalise` threw at it, which ended the pass at the same
    game at every start.
  - "Logging": the two lines of a RAWG key check that names no genre or no reason.
  - "Settings": with one key to a source, the view model saves and removes one key, `SaveKeyAsync`/`RemoveKeyAsync`.
- 2026-12-15, ticket 17:
  - "Steam's own files": when the file cannot be read, with a check of its table of strings that was not there before.
    What was read ahead of the damage used to serve the tools filter and the covers; now nothing of such a file is used,
    since a reading can also take a stored value away.
  - The same place: the walk keeps its own list of blocks, since every entry is walked now; a developer is cleaned as
    RAWG's is; a number of 0 or less is no date, and an original one that is none gives way to Steam's.
  - "Logging": the line of an installed app whose entry could not be read, and the one of facts that could not be
    written.
- 2026-12-15, ticket 08:
  - "The Pass": games a page waits for are served between covers too, and `OnlineDataChanged` names one that gets no
    link, so that its page does not wait for the rest of the run. Covers that stay are settled by an upsert: a game
    added by hand may have no `online` row.
  - "Fetched-once failure classes": a list of nothing but flagged pictures and other formats is a certain none; one
    whose pictures are all on other hosts, or cannot be read, is class 2, and so is a cover the disk does not take. A
    3xx stops a source only as an answer of its API. How `failed_runs` is counted for two sources, and what a failed
    hero costs.
  - "The whole link stamp": SteamGridDB's writes check `source_key` too, since SQLite gives the id of a removed game to
    the next one added. A link clears `sgdb_id`.
  - "Who writes `games.cover`": one method, `PutCover`. A game with no cover takes the icon of its new executable, as
    one with an icon does.
  - "SteamGridDB request shapes": what is left of a list, and what it means when nothing is.
  - "Hero order": a changed stamp starts the search again; a saved file that is gone is looked for again; Steam's folder
    is looked up for Steam games alone.
  - "Logging": the lines of the picks, of what SteamGridDB does not have, of refused and unusable pictures, of hero art,
    and of a file that could not be deleted.
- 2026-12-15, ticket 10:
  - D6 and "Steam store": descriptions share their requests, and remember their failures for the run, through
    `Library.Fetched`, as heroes do, and not in a map of their own in `Online`. Its two fields are no longer named for
    heroes: `_downloads` and `_failedDownloads`.
  - "Steam store": which answers are no description, and which cannot be read; the write that also looks at
    `source_key`; the event after a `''`; what the page gets.
  - "Logging": the lines of a description the store does not have, of one that could not be had, and of the store's stop.
  - "Test Plan": what `SteamStoreTests` checks besides.
- 2026-12-15, after ticket 10, for ticket 11:
  - "Core API" and "Correcting the link": `RefreshDataAsync` is handed the language of the page, which Core does not know.
  - "The whole link stamp": RAWG's writes get the `source_key` check that SteamGridDB's and the store's have.
- 2026-12-15, gate 09 (the author, with both real keys): passed. "Service Facts": what it settled, and that every score of
  SteamGridDB's was 0.
- 2026-12-15, after gate 09 (the author; `spec.md`, C19): "Matching a game added by hand" takes the first result only when
  its name is alike; "Names that are alike"; the log's line for one that is not; ticket 18, before 11.
- 2026-12-15, before ticket 11 (the main session; `spec.md`, C20, C21):
  - "Correcting the link": Link asks for the entry's details before it changes anything, and is all or nothing; Refresh
    data leaves no less than there was; art goes only with a link that changed; what the two return.
  - "Fetched-once failure classes": a command of the player's goes to a stopped source too, and its failure is its own.
  - "App Changes": no Refresh data on the page of a game the player unlinked; the page's own bar for a command that did
    not work; the dialog closes at Link.
- 2026-12-15, ticket 11:
  - "The whole link stamp", "The Pass" and "Data Model": RAWG's writes check `source_key` too, and so does counting a
    failure; a link's row is written after that check, with no `WHERE EXISTS` of its own.
  - "Correcting the link": of two Links at once the first to be written wins, where the text had the later one go over
    the earlier: both need the `generation` from before, and the first to write moves it on. What happens when the row
    changes while an icon is read; a link stands without a cover; when SteamGridDB is not one Refresh data is for; what
    is asked after a cover that was not had.
  - "Fetched-once failure classes": a refused key found at a source that had stopped already is kept.
  - "Steam store": Refresh data's request beside a page's own, and whose failure is remembered.
  - D6: the dialog's searches share their requests through `Library.Fetched`, and not in a map of their own in `Online`.
  - "Events and Notices": Refresh data's last word, and `Changed` when a cover goes.
  - "Logging": the lines of the player's commands. "Test Plan": what `LinkTests` checks besides, whom step 5 of the
    integration test is about, and what makes the notices show in the author's offline run.
- 2026-12-15, after ticket 11 (the main session), for tickets 12, 13 and 15:
  - "App Changes": whose keys the page's bar names; one command at a time; what the dialog says when RAWG finds nothing.
  - Ticket 15's steps 6 and 11 go by C20 and C21: Refresh data before Unlink, and a game added offline for the notices.
- 2026-12-15, ticket 12:
  - "App Changes": `Info` says which keys are saved, too; the page asks again for the hero of every game, not only of
    one added by hand; what stays while it asks; it opens at its top. After the review: the language of the texts.
    After the check in the app: how a cover takes the place of another, and what takes no language from what it is in.
  - "Keys" and "Service Facts": the check of a SteamGridDB key can be answered from Cloudflare's cache, whatever the key,
    where the text said that it cannot.
- 2026-12-15, ticket 19 (the main session): "Keys", "Logging", "Service Facts", "Risks": what the check of a SteamGridDB
  key asks for, and why it is another address each time.
- 2026-12-15, ticket 13: "App Changes", the link dialog: what is under the box before, during and after a search, and
  what is only said aloud; its one size; what Enter does, also held down; which game it links. "Test Plan": each dialog
  is asked for its language. After the check in the app: what gives the dialog its height, and "Events and Notices":
  when a line of the notice goes. Ticket 15's steps 5, 6a, 9 and 10 have what is left to the author.
- 2026-12-15, the check of ticket 12 in the app (the main session): "RAWG request shapes": an empty line between the
  paragraphs of a description, which ran into one another on the page.
- 2026-12-18, ticket 14: "The benchmark": how its runs were done and counted, and that a busy machine, not the code,
  made the first runs after the change miss. The Genre button's order goes by the interface's language, as "App
  Changes" says of the names; a look at the library asks for the genres only when its view finds nothing.
- 2026-12-18, ticket 15 (agent part): "Tickets": 15 is ready for the author. "Agent Runs of the App": nothing changed;
  the check found that Settings shows the real Steam's folder on a seeded folder, read from the registry at every start
  (ticket 15's Comments, finding 1), and that a guard cannot give back a foreground nobody had. No code changed.
