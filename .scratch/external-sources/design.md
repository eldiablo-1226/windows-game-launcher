# External sources — design

Status: in progress

How the requirements in `spec.md` are met. A consensus plan (RALPLAN-DR, deliberate mode; Planner, Architect and
Critic, iterations 1–3 and 3b), approved by the author on 2026-12-14 with every clarification C1–C12 accepted as
recommended (`spec.md`, "Decided"). The plan and its reviews stay out of git, in the main checkout's
`.omc/plans/ralplan-external-sources.md` and `.omc/state/ralplan-external-sources-{architect,critic}-{1,2}.md`. The
tickets are in `issues/`; each names the sections below that it builds.

Line numbers date from `89950c2` (`main` on 2026-12-14; the code is as at `72105b8`). Earlier tickets move them, so
find the code by name. A tag in parentheses (R1, K6, N14, item 2, 3b …) names the review item that asked for a rule;
"Review items" near the end says what each is.

## Requirements Summary

| Component | AC | What must hold | Tickets |
|---|---|---|---|
| Access & settings | 1 | An "Online sources" section in Settings: a SteamGridDB key field, Twitch Client ID and Client Secret fields, each with a link to where it is obtained, all named for screen readers | 04 |
| | 2 | Saving a key sends one check request. The state then shows beside the key: working, refused, or could not be checked | 03, 04 |
| | 3 | Keys are DPAPI-encrypted for the current user. A test scans the stored bytes. No key, secret or token appears in any log | 02, 03 |
| | 4 | A source without a key sends nothing to that source's hosts. With no keys at all, nothing goes beyond today's requests (C1) | 03, 05, 08, 10, 11 |
| | 5 | SteamGridDB works on its key alone: Steam games by app id, other games by name. IGDB works on its keys alone | 05, 06, 08 |
| | 6 | Refused key, rate limit, timeout, unreachable: one notice per source per session. Everything else keeps working, and the log names the cause | 03, 04, 05, 08, 10 (C12), 12 |
| SteamGridDB | 7 | A game with no cover, or with an icon cover, gets a 600×900 cover. A cover the player chose is never replaced | 06, 08 |
| | 8 | Hero art: for a Steam game, Steam's own (cache, then CDN) comes first and SteamGridDB after it. Games added by hand show hero art | 08, 12 |
| | 9 | Static pictures only. No NSFW, humour or epilepsy risk. The highest score wins | 08 |
| | 10 | Every download passes `Pictures.Check`. Each is kept as the launcher's own copy, so later starts make no request | 08 |
| IGDB metadata | 11 | The page shows description, genres, developer and release date when known. Nothing is shown for what is unknown | 05, 12 |
| | 12 | A Steam game's description comes from the Steam store in the interface's language, fetched when the page first opens and then kept. Other games get IGDB's English description, marked English for screen readers | 10, 12 |
| | 13 | Genre names appear in the interface's language | 12, 14 |
| | 14 | A Genre button beside Sort lists the genres present. It combines with view, sort and search. One item clears it | 05, 14 |
| | 15 | Filtering 5,000 games by genre: no visible pause, and the scroll after it does not stutter | 05, 14 |
| | 16 | A linked or already-fetched game causes no request at a later start | 05, 08, 10 |
| | 17 | Refresh data asks again for that one game | 11, 12 |
| Matching | 18 | A Steam game is linked by its app id through `external_games`, never by name search | 05 |
| | 19 | A game added by hand: exact normalised name (most ratings wins), else the first search result, else no link | 06 |
| | 20 | SteamGridDB follows the link: by the Steam app id IGDB records, else by name. Without IGDB keys: by the game's own name or app id | 08, 11 |
| | 21 | "Not this game" opens a search with release years and relinks, replacing the old link's data (SteamGridDB art too, never player or Steam art). Unlink removes the link and its data | 11, 12, 13 |
| | 22 | Linking never renames the game | 06, 11, 13 |
| Whole | 23 | With 5,000 games and keys set: first frame within 1 s (never later than 2 s), and no stutter. One benchmark run (here: one run of each switch, see "The benchmark") | 14, 15 |
| | 24 | Everything is testable in Core, with fake HTTP handlers | 02, 03, 05, 06, 08, 10, 11 |

## RALPLAN-DR Summary

### Principles
1. **The library is never at risk** (`PRODUCT.md:92`).
   - The schema only grows, in one migration guarded by `VACUUM INTO` and `LibraryTooNewException`
     (`Library.cs:1430-1458`). A tested way back (`--undo-schema-9`) exists from the first App ticket.
   - One owner of cover origin: every statement that writes `games.cover` sets where it came from, and decides from
     the row as it is under the same `_gate` hold, never from an older snapshot.
   - Every write of fetched data is conditional on the whole link stamp it was fetched under (`generation`,
     `link_rule`, `igdb_id`).
   - Failures stay inside their source, and no new public call throws.
2. **No key, no request; fetched once; a "none" is only stored when it is certain.**
   - A source is asked nothing without its key, except the Steam store (C1), and nothing while its key is refused or
     unreadable (C10).
   - Every definitive answer is stored, so a restart costs no request (AC 16).
   - A possibly truncated or unreadable answer, or a 400/422, is never stored as "none"; it stays pending and never
     settles (see "Fetched-once failure classes").
3. **Fast at five thousand** (`PRODUCT.md:93`).
   - No network work before the first frame; the pass starts on the thread pool.
   - IGDB for every pending game first (~40 requests for 5,000 Steam games), SteamGridDB after it.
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
- **B. Extend `IIntegration`/`FoundGame` with external data. Rejected**: network latency would count against
  `IntegrationTimeout` (30 s, `Library.cs:284`), turning a slow IGDB into "Steam refresh TimedOut"
  (`Library.cs:863-876`); games added by hand have no integration; `FoundGame` is per refresh and in memory
  (`Library.cs:155`).
- **C. Everything lazy, on page open.** Rejected for metadata and covers: the genre filter needs genres for every game
  (AC 14), tiles need covers (AC 7). **Kept for heroes and Steam store descriptions** (heroes are 0.5–3 MB; eager
  heroes were rejected in store-ux's D1-B; AC 12 fetches descriptions on page open).
- **D. A sidecar process or a second database.** Rejected: one transactional store (spec, Constraints), and
  `PRODUCT.md:95`.

**D2 — Where the secrets are stored**
- **A. DPAPI blobs, base64, in `settings` rows of `library.db` (chosen).** `settings` exists (`Library.cs:246-251`);
  writes are transactional; `--data-folder` isolation holds; the cached token sits beside the keys, encrypted.
  `--undo-schema-9` keeps them; a copy rollback to `library.v8.db` loses them (the player enters them again).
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
- **B. A `Func<Uri, Task<byte[]>>` per service.** Rejected: no POST bodies, headers or status codes (401/429).

**D5 — Pass order (K1)**
- **A. Per chunk: IGDB step, then SteamGridDB step. Rejected.** In `--benchmark-steam` every Steam game gets a
  `CoverSource` (`Steam.cs:171-181`) whose fetch throws (`Benchmark.cs:88-90`), so all 5,000 end with `cover IS NULL`
  and the first chunk's SteamGridDB step makes ~500 requests (~2 min at 4/s) before the second IGDB chunk; the
  benchmark's watchdog ends the run at 2 min (`Benchmark.cs:76`). For players, genres of a large library would arrive
  minutes late.
- **B. IGDB for every pending game first, then SteamGridDB (chosen).** 5,000 Steam games take ~40 IGDB requests
  (~11 s at 275 ms), then covers stream at 4/s. A SteamGridDB lookup for a game added by hand needs its link anyway
  (AC 20), so it loses nothing. The benchmark waits on `CountPending(OnlineSource.Igdb) == 0`.
- **C. One worker per service side by side.** About 3× faster for libraries mostly added by hand; needs a hand-off
  queue. **Deferred**: principle 4.

**D6 — Where the non-database online state lives**
- **A. Fields on the partial `Library`.** Rejected: ~1,000 new lines sharing every private field behind one lock;
  invariants of stops, pacing and single-flight would hold only by convention.
- **B. An `internal sealed class Online` owned by `Library` (chosen).** It owns everything that is not in the
  database: the three `WebSource`s, per-run stops and the once-per-run notice, key generations, the in-memory token,
  the pass's running/again flags, the priority set (K6), the per-run skip set (R5), single-flight maps for
  descriptions and searches, and the `CancellationTokenSource`. `Library.Online.cs` is SQL and orchestration only.
- **C. A separate `OnlineSources` class with its own database access.** Rejected: it would need `_gate`/`_db`
  (`Library.cs:298-310`) or a second connection, against one transactional store.

**D7 — The way back from schema 9 (R9)**
- **A. A copy of `library.v8.db` only.** Rejected as the main path: it loses every session, hour, favourite and game
  since the upgrade.
- **B. A tested down-script run by the new launcher itself, `GameLauncher.exe --undo-schema-9` (chosen)**, with the
  copy kept as the path for when the new launcher cannot start. No `sqlite3` CLI is assumed.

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
    failed_runs INTEGER NOT NULL DEFAULT 0,       -- orders the retry queue only; 0 again on a success or a new generation
    -- link data (IGDB): cleared together by ClearLinkData
    link_rule TEXT,      -- null: not asked; pass: 'appid' | 'exact' | 'first' | 'none'; player: 'player' | 'unlinked'
    igdb_id INTEGER,
    steam_app_id TEXT,                            -- the Steam app id IGDB records for the entry
    summary TEXT,                                 -- IGDB's, English
    developer TEXT,                               -- the developers' names, ", "-joined
    released INTEGER,                             -- first_release_date, Unix seconds, read as a UTC date (N10)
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
    id INTEGER PRIMARY KEY,                       -- IGDB's genre id
    name TEXT NOT NULL                            -- IGDB's English name, shown when no translation exists
) STRICT;
CREATE TABLE game_genres (
    genre_id INTEGER NOT NULL REFERENCES genres (id),
    game_id INTEGER NOT NULL REFERENCES games (id) ON DELETE CASCADE,
    PRIMARY KEY (genre_id, game_id)
) STRICT, WITHOUT ROWID;
CREATE INDEX game_genres_game ON game_genres (game_id)
```

- **One column decides the link** (S7). Pending = `link_rule IS NULL`; set by the player = `link_rule IN
  ('player','unlinked')`. `LinkState` is read from it: null → `NotAsked`; `'appid'`, `'exact'`, `'first'` → `Linked`;
  `'none'` → `NoMatch`; `'player'` → `LinkedByPlayer`; `'unlinked'` → `UnlinkedByPlayer`.
- **Lifecycles are separate.** Store texts have their own table and no language is hard-coded in a column name. In
  `online`, a test lists `PRAGMA table_info(online)` and fails on any column not classified as bookkeeping, link data
  or art data (S7); `ClearLinkData` is written once, from that classification (ticket 11).
- **Indexes**: the genre filter probes `game_genres` by its primary key; `GetGenres` uses the same key; per-game reads
  and cascades use `game_genres_game`; pending scans join `games` to `online` on its primary key (~2 ms at 5,000).
- **Rows are created lazily and only for games that exist** (R3): `INSERT INTO online (…) SELECT … WHERE EXISTS
  (SELECT 1 FROM games WHERE id = $id) ON CONFLICT (game_id) DO UPDATE …`, and the same for `game_genres` and
  `steam_descriptions`. A game removed mid-chunk is skipped, not a foreign-key failure (`ForeignKeys = true` at
  `Library.cs:332`) that would roll back the chunk. Only games added by hand can be removed (`Library.cs:726-744`).
- **Settings rows** (`settings`, `Library.cs:246-251`; `Setting`/`Set` at `:1460-1471`); no migration is needed:

  | Key | Value | Encrypted |
  |---|---|---|
  | `sgdb_key` | the SteamGridDB key | DPAPI, base64 |
  | `twitch_client_id` | the Twitch Client ID | DPAPI, base64 |
  | `twitch_secret` | the Twitch Client Secret | DPAPI, base64 |
  | `igdb_token` | the cached app token; deleted whenever either Twitch key is set or removed (R10) | DPAPI, base64 |
  | `igdb_token_expires` | Unix seconds; deleted with the token | plain |
  | `sgdb_key_state`, `igdb_key_state` | `KeyState` | plain |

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
public enum OnlineSource { SteamGridDb, Igdb, SteamStore }
public enum OnlineKey { SteamGridDb, TwitchClientId, TwitchClientSecret }
public enum KeyState { Missing, Unchecked, Working, Refused, CouldNotCheck, Unreadable }
public enum OnlineFailure { KeyRefused, RateLimited, TimedOut, Unreachable, Error }
public enum StoreLanguage { English, Russian }
public enum LinkState { NotAsked, Linked, NoMatch, LinkedByPlayer, UnlinkedByPlayer }   // from link_rule
public enum SchemaUndo { Done, NothingToUndo, TooNew, Failed }
public sealed record Genre(long Id, string Name);
public sealed record GameInfo(string? Summary, string? Developer, DateOnly? Released, IReadOnlyList<Genre> Genres,
    LinkState Link);
public sealed record IgdbEntry(long Id, string Name, int? Year);

// ticket 02
public void SetKey(OnlineKey key, string? value);  // null/blank removes; Twitch keys drop the token; no network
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
// ticket 10
public Task<string?> GetSteamDescriptionAsync(Game game, StoreLanguage language);  // never throws
// ticket 11
public Task<IReadOnlyList<IgdbEntry>?> SearchIgdbAsync(string name);  // null: IGDB not usable now; never throws
public Task<bool> LinkAsync(Game game, long igdbId);                  // never throws
public bool Unlink(Game game);                                        // never throws
public Task<bool> RefreshDataAsync(Game game);                        // never throws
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
  | IGDB | `id.twitch.tv`, `api.igdb.com` |
  | SteamGridDB | `www.steamgriddb.com`, `cdn2.steamgriddb.com` (gate 09 confirms, heroes included, N18) |
  | Steam store | `store.steampowered.com` |

- A request is refused before it is sent unless it is `https`, on the default port, to a host in the set. Any 3xx is a
  failure. No cookies, no User-Agent (all five hosts answer without one, live). Headers are only the service's
  credentials. Production handlers: `SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }`.
- Timeouts: 20 s for API calls (as `Steam.cs:295`), 30 s for pictures. Caps: **16 MB for JSON** (R5) and 16 MB for
  pictures; `Pictures.Check` caps decoding at 64 MB (`Pictures.cs:15`).

**Pacing and the priority lane (S5)**
- One request per service in flight. Request starts at least 275 ms apart for IGDB (4/s with margin), 250 ms for
  SteamGridDB (self-imposed), 1.5 s for the Steam store (~200 per 5 min).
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

**One predicate, "IGDB usable"** (item 3): both Twitch keys are stored **and** `igdb_key_state` is neither `Refused`
nor `Unreadable`. It alone decides the IGDB steps, whether a hand-added game's SteamGridDB art waits for its link, the
hero rule, and whether `SearchIgdbAsync` asks anything. "SteamGridDB usable" is the same test on its own key and
state.

**Saving and checking (R10, C10)**
- `SetKey` encrypts or removes the row and, **in the same `_gate` hold**, sets the state to `Unchecked`/`Missing` and
  bumps the source's key generation in `Online`; it clears that source's stop for the run. Either Twitch key deletes
  `igdb_token` and `igdb_token_expires` and the in-memory token. `SetKey` sends nothing.
- `CheckKeyAsync` sends one request. SteamGridDB: one GET `/api/v2/heroes/steam/220` plus the filter params (a hero
  request's, "SteamGridDB request shapes"), `Bearer` only (not edge-cached; see "Service facts"): 200 → `Working`,
  401 → `Refused`, a timeout → `CouldNotCheck`. IGDB: one form POST to `id.twitch.tv/oauth2/token`: 200 → `Working`, the token stored encrypted;
  400/403 → `Refused`; 5xx → `CouldNotCheck`.
- `CheckKeyAsync` captures the key generation; its result is recorded only if the generation is still the same. A pass
  request that fails under an older generation sets nothing and fires no `OnlineFailed`.
- A refused key at run time (401/403; a Twitch token 400/403) also sets `KeyState = Refused` if the key generation did
  not change since the request began, and nothing is sent to that source until the key is saved again (C10).
- A blob DPAPI cannot read → `Unreadable` (an admin password reset, a library copied to another account); Settings
  says "The saved key can't be read on this Windows account. Enter it again." No request is sent (C10).

**The Twitch token** (ticket 03 owns it; ticket 05 uses it)
- `POST https://id.twitch.tv/oauth2/token` with `client_id`, `client_secret`, `grant_type=client_credentials` as a
  **form body**, so the secret never sits in a URL.
- Requested before the first IGDB request of a run that needs one; cached encrypted in `igdb_token` with
  `igdb_token_expires`; reused while it has more than one day to live. On a 401, one new token and one retry; a second
  401 is `KeyRefused`. Setting or removing either Twitch key deletes it (R10).

## The Pass

`Library.Online.cs`; the non-database state is in `Online` (D6).

**Start and triggers**
- Nothing runs before `StartOnlineSources()`; triggers before it only set a flag. `StartOnlineSources` queues the pass
  on the thread pool and returns at once, so the pending scan, `_gate` and DPAPI never run on the caller's thread
  (R8).
- Triggers (D1): `Ask` when the refresh saved new or changed games (`changed > 0`, `Library.cs:878-884`, N16); a
  `finally` in `GetCovers` (`Library.cs:893-927`) that records "Steam covers settled" for the run and starts a pass
  (S12); `AddManualGame`, after its cover is written (after `Library.cs:657`, R1); a key that checks as `Working`; a
  page asking for a game (the hero rule).
- A trigger during a pass sets the again-flag; the pass repeats only while it is set (N1). Stopped sources and skipped
  games are not pending.

**Order** (D5-B, K1)
1. **Priority games** (K6): games a page is waiting for, one at a time, before each next chunk. A game skipped for this
   start does not rejoin the priority set when its page is opened again in the same start (3b).
2. **IGDB step, Steam games** (IGDB usable; not stopped): pending ordered by `failed_runs, game_id`; chunks of
   ≤ 250 uids: `external_games` (limit 500, R4), then `games` by id in chunks of ≤ 250 ids, without
   `external_games.*`. C7 picks among several entries per app id. Writes ≤ 100 games per transaction, each only if the
   game's **whole link stamp** is unchanged since it was read (R2), via `INSERT … SELECT … WHERE EXISTS` (R3). A
   game's link and its data are written in the same transaction under one stamp check, so the data write never sees
   the pass's own link write as a changed stamp (3b).
3. **IGDB step, games added by hand** (IGDB usable; not stopped): one `search` each, 20 per chunk, written the same
   way.
4. **SteamGridDB cover step** (key stored, SteamGridDB usable, not stopped), only after steps 2–3 found nothing
   pending:
   - a fillable slot: `cover IS NULL OR cover_is_icon = 1`, or `cover_from_sgdb = 1 AND sgdb_cover_asked = 0` (after
     Refresh data, C8);
   - a Steam game also needs Steam's covers settled in this run (recorded in the `finally` in `GetCovers`, S12) and
     not to be in `_awaitingCover` (`Library.cs:307`);
   - a game added by hand waits for its link (`link_rule IS NOT NULL`), so its art follows the link (AC 20, K6),
     **only while all three hold: IGDB is usable, IGDB is not stopped in this start, and the game's
     `failed_runs = 0`**. Otherwise its art goes by its own name (AC 5), the same path as when IGDB is not usable, so
     an IGDB failure never holds back SteamGridDB art (3b; AC 6);
   - games with a cover they keep are settled in one `UPDATE` with no request.
5. Repeat only if the again-flag was set during the pass (N1).

`CountPending(source)` counts what steps 2–4 would ask now, and 0 for a stopped source (the benchmark waits on it, K1).

### Fetched-once failure classes

(Item 2, option b; R4, R5, R6, N6.) Three classes, and only the first is ever stored as "none":

| Class | Examples | What happens | Stored |
|---|---|---|---|
| 1. Certain none | `external_games` has no entry for a uid in an answer **shorter than its limit**; a search with 0 results; SteamGridDB 404 (the search term is the normalised name, K7) or an empty list; store `success:false` or empty text; every candidate picture (at most 3) **failed** as defined below | Final | `link_rule = 'none'`, `sgdb_cover_asked = 1`, `sgdb_hero = ''`, text `''` |
| 2. Retry later | an API answer that cannot be read, one over the 16 MB JSON cap for a single game, a 400 or 422; any failure of a page-open request (hero, description) | **Never stored as "none".** The games stay pending and are skipped for the rest of this start (the per-run skip set, N1), so each is asked at most once per start; at the next start they are asked after the others (`ORDER BY failed_runs, game_id`). `failed_runs + 1` once per start; it only orders the queue and goes back to 0 on a success and when `generation` is bumped | `failed_runs` |
| 3. Source stops for this start | timeout, unreachable, 5xx, 3xx, 429 after retries; a refused key (401/403; Twitch token 400/403; **a Steam store 403 is `RateLimited`, never `KeyRefused`**, N6); **three class-2 failures in a row** (the breaker, `Error`) | One `OnlineFailed` (the Steam store only logs, C12); pending games stay pending for the next start. A refused key also sets `KeyState = Refused` (see "Keys"), and nothing is sent until the key is saved again (C10) | nothing, or the key state |

- **Halving** happens only when an answer's count reaches the request's `limit` (R4: possibly truncated, so nothing in
  it is stored as "none"; a single uid at the limit keeps the entries it got) or when it goes over the size cap (down
  to single games; a single game over the cap is class 2). An unreadable answer or a 400/422 for a chunk makes the
  whole chunk class 2, and counts once toward the breaker.
- **A picture candidate counts as failed** (3b) only when its whole body arrived with a 200 and either
  `Pictures.Check` rejected those bytes or the body went over the picture cap. Anything else is not the picture's
  fault and never counts toward the certain "none": a transport error, a timeout or a 5xx is class 3; any other
  non-200 status is class 2; so is a failure to create the WIC factory (`CoCreateInstance`, `Pictures.cs:33-34`), a
  fault of the machine's setup. Ticket 08 makes that failure throw `InvalidOperationException` instead of the
  decoder's `COMException`, so the step can tell it apart; today's callers (`Library.cs:789`, `:801`, `:967`,
  `:1064`) catch any exception and are unchanged.
- **Why 400/422 never settle.** Both requests are built by the launcher from the player's free text (`AddManualGame`
  stores any tidied name, `Library.cs:627-637`). A request bug, or a field IGDB retires, answers 400 to every game;
  storing that as "none" would make it permanent under "fetched once". Kept pending, a systematic failure costs three
  requests per start and settles nothing; a fixed launcher then fetches everything.
- **Why a picture's failure does settle.** It is judged on the downloaded bytes by `Pictures.Check`, not on an answer
  the launcher may have asked for wrongly, so a launcher bug cannot make it systematic; asking again each start would
  download the same rejected pictures.

### The whole link stamp

(R2, K6; item 1.) Before any request about a game, the pass, a page or a one-game step of Link or Refresh data reads
the game's stamp `(generation, link_rule, igdb_id)`; **a game with no `online` row reads as `(0, null, null)`**. Every
IGDB and SteamGridDB write about that game (metadata, genres, the link itself, the cover, `sgdb_id`, `sgdb_hero`), for
Steam games and games added by hand alike, first reads the stamp again under the same `_gate` hold and is dropped,
with its file deleted, unless all three values are unchanged. So:
- Link, Unlink and Refresh data bump `generation` in their own transaction; anything fetched under the old stamp is
  dropped, even when the cover column did not change (icon → icon), and an automatic answer that arrives after the
  player relinked is dropped;
- the one-game steps that follow Link and Refresh data read the new stamp (for example `(g + 1, 'player', 7351)`) and
  their writes go through, so Refresh data on a player's link (C5) writes its new data;
- the pass's own automatic link write changes `link_rule` and `igdb_id`, so a SteamGridDB lookup begun before it is
  dropped and asked again under the link.

There is no rule "IGDB writes require `link_rule IS NULL`": it would refuse those one-game steps.

### Who writes `games.cover` (R1)

Every writer sets `cover_is_icon` and `cover_from_sgdb` in the same `UPDATE` and decides from the row under the same
`_gate` hold:

| Writer | Statement and rule |
|---|---|
| `AddManualGame` (`Library.cs:648-657`) | `SET cover, cover_is_icon, cover_from_sgdb = 0 WHERE id = $id AND cover IS NULL`. If 0 rows (a SteamGridDB cover landed first): a picture the player gave wins (second, unconditional `UPDATE`; the SteamGridDB file is deleted); an icon gives way (the icon file is deleted). The pass is triggered **after** `:657` |
| `EditManualGame` (`Library.cs:696-713`) | "Did the caller change the cover?" is decided from the caller's own snapshot (`game.Cover`, `game.CoverIsIcon`) against `coverImage`, not from the row read at `:683`. Unchanged means `coverImage == null` with a snapshot that was the icon **or had no cover** (`MainWindow.xaml.cs:309` passes null for both, N14), or `coverImage` equal to a snapshot picture that was not the icon. Unchanged: the cover columns are not written, so a cover that arrived since the page's snapshot (`MainWindow.xaml.cs:309`) survives; only an icon whose executable changed is read again, written `WHERE cover IS $coverWas`. Changed: written with `cover_from_sgdb = 0`, and the file the row held at that moment is deleted after the lock |
| `GetCover` (`Library.cs:939`) | `SET cover, cover_from_sgdb = 0 WHERE id = $id AND (cover IS NULL OR cover_from_sgdb = 1)`; a replaced stand-in's file is deleted after the lock; 0 rows deletes its own file |
| `GetCovers` selection (`Library.cs:903`) | `source = $source AND (cover IS NULL OR cover_from_sgdb = 1)` — parenthesised |
| SteamGridDB cover step | `SET cover, cover_is_icon = 0, cover_from_sgdb = 1 WHERE id = $id AND cover IS $seen`, only with the whole link stamp unchanged; 0 rows deletes the file; a replaced icon or stand-in file is deleted after the lock |
| `ClearLinkData` (games added by hand) | the SteamGridDB cover gives way to the icon: `SaveCover(id, name, exe, null)` outside the lock (`Library.cs:783-811`), then `SET cover = $icon, cover_is_icon = 1, cover_from_sgdb = 0 WHERE id = $id AND cover IS $sgdbFile`; else the icon file is deleted. When there is no icon (`SaveCover` returns none, `Library.cs:806-810`): `cover = NULL, cover_is_icon = 0, cover_from_sgdb = 0` under the same condition (N14) |
| `UndoSchema9` | Steam stand-ins → `NULL` |

A Core test reads `Library.cs` and `Library.Online.cs`, takes each **whole SQL string** (a statement may span lines, as
`:705-706` does), and fails if any `UPDATE games SET` that names `cover` does not also name `cover_from_sgdb`, so a
future writer cannot skip the rule (N14).

### IGDB request shapes

- Steam linking: `fields game,uid; where external_game_source = 1 & uid = ("620","220",…); limit 500;` on
  `/v4/external_games`, ≤ 250 uids.
- Data: `fields name,summary,first_release_date,genres.name,involved_companies.developer,
  involved_companies.company.name,total_rating_count; where id = (…); limit 500;` on `/v4/games`, ≤ 250 ids.
- Search (games added by hand, and the link dialog): `search "<name>"; fields name,summary,first_release_date,
  genres.name,involved_companies.developer,involved_companies.company.name,total_rating_count,external_games.uid,
  external_games.external_game_source; limit 10;`. `"` and `\` are stripped from the name. A search is never sorted.
- Headers: `Client-ID` and `Authorization: Bearer <token>`; `POST https://api.igdb.com/v4/{endpoint}` with an
  Apicalypse body.
- 5,000 Steam games: 20 + ~20 requests, ~11 s.

**Matching a game added by hand** (AC 19, C6): of the search results, those whose normalised name equals the game's
normalised name; of several, the most `total_rating_count`, ties keeping search order; with none equal, the first
result; with no result, `link_rule = 'none'`. `link_rule` records which rule linked it (`'exact'`, `'first'`,
`'none'`).

**Name normalisation** (AC 19, C6, K7): NFKC; drop `™ ® ©` and apostrophes; other punctuation and symbols become
spaces; lower-case (invariant); collapse spaces and trim.

### SteamGridDB request shapes

- Covers: `?dimensions=600x900&types=static&nsfw=false&humor=false&epilepsy=false&mimes=image/png,image/jpeg`.
  Heroes: `dimensions=1920x620,3840x1240`, 1920×620 preferred (S6). `Authorization: Bearer <key>`; base
  `https://www.steamgriddb.com/api/v2`.
- Which address: a Steam game, by its own app id (C11): `/grids/steam/{key}`, `/heroes/steam/{key}`. A game added by
  hand: by the link's `steam_app_id` if any; else `/search/autocomplete/{term}` (the entry's name, or the game's own
  when the pass found no match or IGDB is not usable), picked as C6, the id kept in `sgdb_id`, then `/grids/game/{id}`
  / `/heroes/game/{id}`.
- **The search term is the normalised name** (K7), then `Uri.EscapeDataString`, so it holds no `/`, `%2F`, `?` or
  `#`: "AC/DC" is sent as `ac%20dc`, never as a path that misses the route and answers a 404, which would be stored as
  a certain "none". A name that normalises to nothing sends no request and gets no SteamGridDB art.
- Candidates (S6): drop items flagged `nsfw`, `humor` or `epilepsy`, mimes other than png/jpeg, and **URLs not https
  on an allowed host — before choosing**; then the highest `score` (heroes: 1920×620 first), ties in API order. At
  most 3 candidates are tried.
- Download, `Pictures.Check`, then the conditional write in "Who writes `games.cover`".

### Hero order

`GetHeroAsync` (`Library.cs:981-1026`, extended; its doc comment `:972-980` updated in ticket 08):

| Game | Order |
|---|---|
| Steam game | 1. `heroes/steam-{key}.jpg` 2. Steam's cache (`Library.cs:1033-1050`) 3. a saved SteamGridDB hero (only ever saved after a CDN 404) 4. Steam's CDN, unless it failed this run 5. **only if the CDN answered 404** (R6): SteamGridDB `/heroes/steam/{key}` (key usable, `sgdb_hero IS NULL`). A timeout or any other CDN failure returns null for this run and asks SteamGridDB nothing 6. null |
| Game added by hand | 1. a saved SteamGridDB hero (`''` → null) 2. **`link_rule IS NULL`, IGDB usable, IGDB not stopped in this start, and `failed_runs = 0`: the game joins the priority set, a pass is started, and null is returned** (K6; 3b); the page asks again on `OnlineDataChanged` 3. SteamGridDB by the link, or by the game's own name while the link is undecided, written under the stamp 4. null |

- `DownloadHero` (`Library.cs:1081-1095`) tells a 404 (`HttpRequestException { StatusCode: NotFound }`, "Steam has
  none") from other failures; both stay in `_heroFailures` for the run, and only the 404 opens step 5.
- One fetch per game at a time through `_heroDownloads` (`Library.cs:309`), keyed `game-{id}` for SteamGridDB.
- `RemoveManualGame` (`Library.cs:726-744`) deletes the game's SteamGridDB hero file.

### Steam store

`SteamStore` in `Steam.cs`, beside `SteamCdn`.
- `GET /api/appdetails?appids={key}&l=english|russian`, nothing else. `short_description`: `WebUtility.HtmlDecode`,
  tags stripped (`<[^>]+>`), whitespace trimmed; text or `''` into `steam_descriptions`.
- One request per key and language at a time (single-flight in `Online`); failures remembered for the run, logged only
  (C12); a game added by hand never asks the store.
- The language comes from the interface (`StoreLanguage`, a resource string, ticket 12).

### Correcting the link

(AC 17, 21, 22; ticket 11.)
- **`LinkAsync(game, igdbId)`**: in one transaction, `generation + 1`, `link_rule = 'player'`, `igdb_id`; the old
  link's data cleared by `ClearLinkData`. Files are deleted after the commit (`DeleteCover`, `Library.cs:829-840`).
  Then the one-game steps run in the priority lane, reading the bumped stamp, so their writes go through (item 1). The
  name never changes (AC 22).
- **`Unlink(game)`**: in one transaction, `generation + 1`, `link_rule = 'unlinked'`, `ClearLinkData`. For a game
  added by hand its icon comes back and its SteamGridDB cover and hero are settled to none (C9): no later pass undoes
  it, and "Find this game" links again.
- **`RefreshDataAsync(game)`**: `generation + 1`; all three sources for that game alone (C8): IGDB with a player's
  link kept (C5) and an automatic link matched again; SteamGridDB art that came from SteamGridDB (and an empty or icon
  slot), never player or Steam art; the Steam store text in the current language, replaced only when a new answer
  arrives.
- **`ClearLinkData`** is written once, from the S7 classification: it leaves bookkeeping and store data, clears link
  data, and clears art data for games added by hand only. A Steam game's SteamGridDB art is not link data (C11), and
  its store description stays (C3).
- **`SearchIgdbAsync(name)`** asks nothing and returns null unless IGDB is usable (item 3); results carry release
  years.

## Events and Notices

- **`OnlineDataChanged(ids)`** (K5, S3/N13): after each written IGDB chunk, with the ids written; after each
  SteamGridDB cover, `Changed` (a tile changes) and `OnlineDataChanged([id])`; after each hero or description write
  and each Link/Unlink/Refresh data, `OnlineDataChanged([id])`. Events are raised outside `_gate`.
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
  source (pattern `RefreshFailed_*`).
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

No keys, secrets, tokens or bodies; the secret travels in a form body, never a URL. Lines are built from status codes,
hosts and paths. Every line below is asserted by substring in at least one Core test.
- `Online: IGDB linked 4812 of 5000 Steam game(s) in 40 request(s); 188 have no IGDB record.`
- `Online: the IGDB answer for 250 Steam game(s) may be cut short (500 entries); asked again in halves.`
- `Online: an IGDB answer about "Doom" could not be read (400 from api.igdb.com /v4/games); asked again at the next
  start, after the others.`
- `Online: the IGDB answer for 250 Steam game(s) was over 16 MB; asked again in halves.`
- `Online: IGDB stopped for this run: 3 answers in a row could not be read (400 from api.igdb.com /v4/games).`
- `Online: "Doom" linked to IGDB 7351 "DOOM" (2016): exact name, 3 candidate(s).` / `…: first result.` /
  `Online: "Made-up Game" not linked to IGDB: no result.`
- `Online: SteamGridDB gave 37 cover(s) from cdn2.steamgriddb.com; 4 game(s) have none.`
- `Online: SteamGridDB stopped for this run: the key was refused (401 from www.steamgriddb.com /api/v2/grids/steam/570).`
- `Online: Steam store description of "Portal 2" (russian): kept.`
- `Setting: the SteamGridDB key was saved; check: Working (heroes of 220 on cdn2.steamgriddb.com: 1920x620 ×12,
  3840x1240 ×3).` — the hosts and sizes in the check's own answer, counted, never its body (N18).

Two lines that the gates read are not worded in the plan; tickets 03 and 08 word them in the same style:
- each key check's line carries, for a failed check, the status, host and path (gate 07 reads the wrong secret's
  status from it);
- each SteamGridDB pick's line names the picked candidate's score and the highest score among its candidates (gate 09
  checks the ordering from it).

## App Changes

**Settings** (ticket 04): an "Online sources" heading (Level2, like `AboutHeader` at `MainWindow.xaml:484`) between
the Logs card and About (`MainWindow.xaml:469-484`):
- SteamGridDB card: `PasswordBox` "SteamGridDB API key"; `HyperlinkButton` "Get a key"
  (`https://www.steamgriddb.com/profile/preferences/api`); Save, Remove; a state line with
  `AutomationProperties.LiveSetting="Polite"`.
- IGDB card: `TextBox` "Twitch Client ID", `PasswordBox` "Twitch Client Secret"; "Register an application"
  (`https://dev.twitch.tv/console/apps`) and "How" (`https://api-docs.igdb.com/#account-creation`); Save, Remove,
  state line.
- A hint line ("Steam store: descriptions of Steam games, no key needed") and an attribution line (IGDB.com,
  SteamGridDB, the Steam store, with links; Twitch DSA attribution).
- Fields never show a saved secret; the placeholder reads "A key is saved". `Unreadable` and `Refused` have their own
  texts (C10): "Refused: save a new key"; "The saved key can't be read on this Windows account. Enter it again."
- An empty Save removes a key. Save and Remove run off the interface thread (`SaveKeysAsync`/`RemoveKeys`, as
  `HeroOf`, `LibraryViewModel.cs:278`).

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
  - "Not this game" when linked, "Find this game" otherwise (`NotAsked`, `NoMatch`, `UnlinkedByPlayer`; C4), both
    opening the link dialog, and Unlink when linked: shown **whenever both Twitch keys are stored**, usable or not, so
    a refused key still reaches the dialog and its explanation;
  - Refresh data: shown for a Steam game always (the store needs no key), and for any game when both Twitch keys or a
    SteamGridDB key are stored.

  The section is collapsed when nothing is known and no command shows. `Details` moves to row 2 (`:133`).
- The description is the store text, else IGDB's summary with `Language="en-US"` (AC 12, C2).
- `GamePage.xaml.cs`: `Func<Game, Task<GameInfo?>> Info` and `Func<Game, Task<string?>> Description` beside `Hero`
  (`:99`), applied only if the page still shows the game (the `ShowHero` pattern). Every `await` in an `async void`
  path sits in a `try` that drops `COMException` and `ObjectDisposedException`, as `Motion.Glow` does since store-ux
  (R7).
- `ShowHero` (`:204-231`) drops `game.Manual is not null` at `:210`, so games added by hand show hero art; the
  blurred-cover fallback stays.
- The page re-asks Info, Description, and the hero of a hand-added game when the shown game is in an
  `OnlineDataChanged` set (K5), and explicitly after Refresh data returns.
- `StoreLanguage` comes from a resource string `StoreLanguage` (`english`/`russian`), so it follows the resolved
  language (`App.xaml.cs:53-65`).

**The link dialog** (ticket 13): `LinkDialog.xaml(.cs)` (pattern `GameDialog.xaml`), a `ContentDialog` with a search
`TextBox` prefilled with the name and a Search button; a `ListView` of "Name (Year)" with accessible names; Link and
Cancel. Link → `LinkAsync` → the page re-asks (K5). One `InfoBar` when `SearchIgdbAsync` returns null, its text from
`GetKeyState(Igdb)` (K8): `Refused` → "The IGDB key was refused. Check it in Settings."; `Unreadable` → "The saved IGDB
key can't be read. Enter it again in Settings."; otherwise "IGDB could not be reached."

**The Genre button** (ticket 14): `GenreButton` after `SortButton` (`MainWindow.xaml:162-173`), its `MenuFlyout` built
on `Opening`: "All genres", then one `RadioMenuFlyoutItem` per present genre sorted by display name in the current
culture (`GroupName="Genre"`); its label "Genre" or the chosen name; collapsed while `ViewModel.HasGenres` is false. A
genre that disappears clears the filter. `Empty_NoGenre` in `ShowEmptyState`.

### Genre names

`Genre_{id}` in both `Resources.resw`; a lookup returns IGDB's name when the resource is missing, with no exception
escaping. IGDB's ids are corroborated; its exact English strings are not all confirmed (see "Service facts"), so these
are the launcher's own.

| Id | English | Russian |
|---|---|---|
| 2 | Point-and-click | Point-and-click |
| 4 | Fighting | Файтинг |
| 5 | Shooter | Шутер |
| 7 | Music | Музыкальная |
| 8 | Platform | Платформер |
| 9 | Puzzle | Головоломка |
| 10 | Racing | Гонки |
| 11 | Real-time strategy | Стратегия в реальном времени |
| 12 | Role-playing | Ролевая |
| 13 | Simulator | Симулятор |
| 14 | Sport | Спорт |
| 15 | Strategy | Стратегия |
| 16 | Turn-based strategy | Пошаговая стратегия |
| 24 | Tactical | Тактика |
| 25 | Hack and slash / Beat 'em up | Слэшер / Beat 'em up |
| 26 | Quiz / Trivia | Викторина |
| 30 | Pinball | Пинбол |
| 31 | Adventure | Приключения |
| 32 | Indie | Инди |
| 33 | Arcade | Аркада |
| 34 | Visual novel | Визуальная новелла |
| 35 | Card and board game | Карточная и настольная |
| 36 | MOBA | MOBA |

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

Rules, for every ticket that runs the app:
- Every agent start of the app goes through `start.ps1` on a seeded folder, or uses `--benchmark`/`--benchmark-steam`.
- Agents use fake keys only (`x` for SteamGridDB, `x`/`y` for Twitch; live these are refused and cost nothing).
- Never press Settings' Steam-folder Reset (it returns to the real Steam); never Play, Enter or double-click a Steam
  tile (it opens `steam://`); only `Character Map (test)` may be launched.
- `%LOCALAPPDATA%\GameLauncher` is never touched: no read, write, rename, move or delete through an agent's tools.
- Agents never turn the network off (it cuts their own connection and changes a system setting); the offline run is
  the author's, in ticket 15, and `PassTests` covers the agent side (N2).
- Gate folders (`C:\Temp\gl-g07`, `C:\Temp\gl-g09`, `C:\Temp\gl-final`) are seeded the same way and hold the author's
  real keys: agents never start the app on them, and read only `logs\` there. Because they are seeded, those logs name
  only public or made-up games.
- **Real keys are the author's alone.** They are never committed, never typed by an agent, never written to a log
  (the Core tests above check it), and after gate 07, gate 09 and ticket 15 the author removes them in Settings or
  deletes the gate folder (N11).

## Verification

### Light verification (K2)

- Every ticket: `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else.
  It builds only Core and the tests; no `.slnx` build or test line.
- Tickets that run the app (04, 12, 13, 14, 15) and the gates' preparation (07, 09) add **one**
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
  build of main) before its first edit. That baseline already holds the online code without keys, so it measures only
  what keys add; a regression from the rest of the feature shows in `--benchmark` against the `72105b8` lines (N24).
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
  `igdb-pending-at-scroll-start` (`CountPending(Igdb)` when the first scroll pass begins; above 0 shows the pass
  overlapped it), and the run fails if IGDB raised `OnlineFailed` (N16).
- If the first `--benchmark` run migrates its kept library to schema 9 (the log line of `Library.cs:1447-1448`) and
  misses `first-frame-ms`, the one rerun is used.

## Service Facts

Checked 2026-12-14 by two research passes over the current docs. Live requests were made **without real keys**: no
key, or obviously fake values. VERIFIED means seen in current official docs or in a live answer. An UNVERIFIED fact has
a default in this design and, where it can change code, a check.

**Twitch / IGDB** (`https://api-docs.igdb.com/`, one page; Twitch docs as named)

| Fact | Status | Source | Checked by |
|---|---|---|---|
| Token: `POST https://id.twitch.tv/oauth2/token`, params `client_id`, `client_secret`, `grant_type=client_credentials`. Twitch documents a form body; IGDB shows a query string; Twitch accepts both (live). The launcher uses the form body | VERIFIED | dev.twitch.tv/docs/authentication/getting-tokens-oauth/#client-credentials-grant-flow; api-docs.igdb.com/#authentication | — |
| The answer carries `access_token`, `expires_in` (seconds; "active for 60 days") and `token_type: "bearer"`. App tokens are not refreshed: a new one is requested. At most 25 active tokens per app | VERIFIED | api-docs.igdb.com/#technical-related-faq; dev.twitch.tv/docs/authentication/refresh-tokens/ | — |
| A wrong client id gets `400 {"message":"invalid client"}` (live, also without a User-Agent) | VERIFIED | live probe | — |
| A wrong secret with a valid id gets `403 "invalid client secret"` | UNVERIFIED (forum only) | — | gate 07; else ticket 15 |
| Requests: `POST https://api.igdb.com/v4/{endpoint}`, Apicalypse body, headers `Client-ID` and `Authorization: Bearer <token>`. An invalid token gets 401 (live) | VERIFIED | #requests; live | — |
| A valid token with the wrong Client-ID gets 401 | UNVERIFIED | — | default only: any 401 → one new token, then `KeyRefused` |
| Rate limit: 4 requests/s, at most 8 open; beyond that, `429` | VERIFIED | #rate-limits | — |
| `limit` defaults to 10, maximum 500. Lists: `where id = (1,2,3)`. `search` combines with `where`; results come in similarity order | VERIFIED | #pagination, #filters, #search-1 | — |
| `search` combined with `sort` | UNVERIFIED | — | not used: a search is never sorted |
| A cap on ids per `where` list | UNVERIFIED (none documented) | — | default only: ≤ 250 per list |
| Multiquery: `/v4/multiquery`, at most 10 queries | VERIFIED | #multi-query | not used (a follow-up) |
| `external_games`: `game`, `uid` (a string), `external_game_source`. `category` is DEPRECATED | VERIFIED | #external-game, #what-is-changing | — |
| `external_game_source = 1` is Steam (inferred from the old enum, the popularity docs and third-party maps) | **UNVERIFIED** | #popularity-type | gate 07 |
| Quoted strings in a list: `uid = ("570","730")` | **UNVERIFIED** | — | gate 07 |
| Game fields: `name`, `summary`, `first_release_date` (Unix s), `genres.name`, `involved_companies.company.name`, `involved_companies.developer`, `total_rating_count`. Expansion uses dots | VERIFIED | #game, #involved-company, #expander | — |
| Genre ids 2, 4, 5, 7–16, 24, 25, 26, 30–36 (23 genres); the exact English strings are not all confirmed | ids corroborated; names UNVERIFIED | zenodo.org/records/10797761 | the launcher's own names ("Genre names"); IGDB's name only when a resource is missing |
| Terms: free for non-commercial use under the Twitch Developer Services Agreement ("appropriately attribute"). IGDB's FAQ allows storing and caching data locally, which overrides the general 24-hour clause | VERIFIED | #account-creation, #business-related-faq; legal.twitch.com/legal/developer-agreement/ | attribution in Settings |
| The Twitch app console is at `https://dev.twitch.tv/console/apps` | VERIFIED | #account-creation | — |

**SteamGridDB API v2** (`https://www.steamgriddb.com/static/openapi.yml` 2.10.0; SDK `node-steamgriddb/src/index.ts`)

| Fact | Status | Source | Checked by |
|---|---|---|---|
| Base `https://www.steamgriddb.com/api/v2`, `Authorization: Bearer <key>`. Envelope `{"success":true,"data":…}` / `{"success":false,"errors":[…]}`. A bad key gets 401 `"Invalid API key"` (live on `/heroes/steam/220`) | VERIFIED | openapi.yml; live | — |
| Paths: `/games/steam/{appId}`, `/search/autocomplete/{term}`, `/grids/steam/{appId}`, `/grids/game/{id}`, `/heroes/steam/{appId}`, `/heroes/game/{id}` | VERIFIED | openapi.yml; SDK | — |
| Grid `dimensions` include `600x900`. Hero `dimensions`: `1920x620`, `3840x1240`, `1600x650`. `types` static/animated. `nsfw`/`humor`/`epilepsy` default false. `mimes` png, jpeg, webp. `limit` defaults to 50 | VERIFIED | openapi.yml | — |
| Image objects carry `id, score, style, url, thumb, width, height, mime, nsfw, humor, epilepsy, lock, …` (live, a cached answer for Half-Life 2) | VERIFIED (live) | live probe | — |
| Results are sorted by score. Live: the first 50 grids of Half-Life 2 all score 0. The launcher takes the max client-side; ties keep the API order | UNVERIFIED | — | gate 09 |
| Image URLs are on `cdn2.steamgriddb.com` (live: all 50); `200 image/*`, no redirect, no User-Agent needed | VERIFIED (live) for grids; heroes UNVERIFIED | live probe | gate 09, from the key check's log line (N18) |
| Some keyless GETs (`/games/steam/220`, `/grids/steam/220?dimensions=600x900`) answer **200 from Cloudflare's edge cache**. The same grid URL with filter params, and `/heroes/…`, answer 401 | VERIFIED (live) | live probe | — |
| The key check uses `/heroes/steam/220` plus the filter params: not edge-cached; 401 for a fake key; 200 for a valid key | 401 VERIFIED; 200 UNVERIFIED | live probe | gate 09 |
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
  builders (`Twitch.Token()`, `Igdb.ExternalGames(...)`, `Sgdb.Grids(...)`, `Store.AppDetails(...)`).
- A clock helper (S9, ticket 03): pacing and backoff tests use `FakeTimeProvider` (`HeroTests.cs:13`) and
  `RunWithClock(task)`, which advances the clock 50 ms per yield until the task completes, with a 10 s real-time cap
  that fails the test instead of hanging. Other tests use `TimeProvider.System`.
- Pictures from `CoverTests.Png` (`CoverTests.cs:199-216`); the made-up Steam of `HeroTests.cs:24-28` /
  `SteamTests.WriteLibraryFoldersOf`.

| File (ticket) | Cases |
|---|---|
| `KeyTests.cs` (02, 03) | **At rest (AC 3):** key and secret found in no file of the data folder, UTF-8 or UTF-16LE. **DPAPI:** round trip; damaged blob → `Unreadable`, no crash; empty value removes. **R10:** setting or removing either Twitch key deletes `igdb_token` and its expiry; a 401 for a request begun under the old key leaves the new key `Unchecked` and fires no `OnlineFailed`. **Checks (AC 2):** SteamGridDB: one GET `/heroes/steam/220` with filters, Bearer only; 200 → Working, 401 → Refused, timeout → CouldNotCheck. IGDB: one form POST to `id.twitch.tv`; 200 → Working, token stored encrypted; 400/403 → Refused; 5xx → CouldNotCheck. **C10:** a `Refused` or `Unreadable` source sends nothing at the next start |
| `SchemaTests.cs` (02) | v8 → v9 keeps games, sessions, covers and imports; `library.v8.db` kept; v99 refused untouched (extends `LibraryTests.cs:97-137`). **R9:** `UndoSchema9` on a v9 library with online rows, genres, store texts, a hand-added game's SteamGridDB cover and a Steam stand-in → `Done`; tables, columns and indexes (`PRAGMA table_info`, `index_list`) equal a database built by `Migrations[0..8]`; every game, session, hour, favourite and the hand-added cover kept; the stand-in `NULL` and its file gone; `library.v9.db` present; `Library.Open` migrates it to 9 again and the keys still read. v8 → `NothingToUndo`, v10 → `TooNew`, both byte-identical after. **S7:** every column of `PRAGMA table_info(online)` is in the classification |
| `WebTests.cs` (03) | **Refused before sending:** http, another host, another port; a 3xx; an answer over 16 MB. **Headers:** no User-Agent or Cookie, only the service's credentials. **429:** `Retry-After: 60` waits 10 s; three 429s → `RateLimited`, one event. **Priority lane:** an interactive request queued behind a running pass is sent before the pass's next request. **Lazy clients:** a run without keys creates no `HttpClient` |
| `PassTests.cs` (03, 05, 08, 10, 11) | **R8:** nothing is sent before `StartOnlineSources`; it returns within 50 ms while another thread holds `_gate` (made `internal` for this test) for 500 ms. **N1:** a trigger during a pass runs it once more, then it stops; stopped sources and skipped games are not pending. **R7:** for each in-flight call (`CheckKeyAsync`, a pass request, a SteamGridDB download, `GetHeroAsync`, `GetSteamDescriptionAsync`, `SearchIgdbAsync`, `LinkAsync`, `RefreshDataAsync`), `Dispose` while `FakeWeb` holds it, then release: the call completes without an exception, no log line is written after `Dispose`, no crash marker exists, and `TaskScheduler.UnobservedTaskException` sees nothing after a forced GC (these run in a non-parallel test collection, so another test's tasks cannot be seen). Each ticket adds the case for the calls it brings. **K1:** 600 Steam games: every IGDB request precedes the first SteamGridDB request; `CountPending(Igdb)` reaches 0 before it. **N2:** every host unreachable: one `OnlineFailed` per keyed source, the Steam store only logged (C12), the library and its queries work, nothing written |
| `IgdbTests.cs` (05, 11) | **AC 18:** by app id, ≤ 250 uids per request, `external_game_source = 1` and quoted uids, never `search`. **AC 11:** summary, developer, date and genres stored; `released` 1999-12-31 23:30 UTC reads as 1999-12-31 in any local zone (N10). **No record:** stays unlinked, not asked again. **Pacing:** starts ≥ 275 ms apart. **Token:** 401 → one new token and one retry; a second 401 → Refused; a cached token reused after reopen and replaced a day before expiry. **AC 16:** a fully fetched library sends nothing at reopen. **AC 4/5:** IGDB alone sends nothing to SteamGridDB hosts. **R3:** a game removed while its chunk is in flight: the others are written, no row for it, no foreign-key failure. **R2 (ticket 11):** Refresh data on an automatic link during its chunk: the stale answer is not written. **Whole stamp, missing row (item 1; ticket 11):** a pass chunk is in flight for a game that has no `online` row (stamp `(0, null, null)`); the player links it meanwhile; the automatic answer is dropped and the player's link and its data stay. **K5/S3:** `OnlineDataChanged` carries exactly the written ids; a metadata-only chunk raises no `Changed` |
| `GenreTests.cs` (05) | **AC 14:** `GetGenres` lists only present genres; `GetGames(genre:)` combines with view, search, sort and not installed. **AC 15 (S8):** `EXPLAIN QUERY PLAN` of the filtered query shows `game_genres` searched by its primary key, and the unfiltered query has no `game_genres` at all. **AC 11:** `GetInfo` returns only what is known |
| `MatchingTests.cs` (06) | **Normalisation (theory):** "DOOM"/"Doom", "Half-Life 2"/"Half Life 2", "Baldur's Gate"/"Baldurs Gate", "Portal™"/"Portal". **Most ratings** among exact names; ties keep search order. **Fallbacks:** first result; no result → `none`, not asked again. **AC 22:** never renames. **Escaping:** quotes and backslashes sent safely. **Scope:** adding a game asks IGDB for it alone; editing a name does not relink. **K6:** a priority game is searched before the next chunk |
| `SteamGridDbTests.cs` (08) | **AC 5/7/20 without IGDB:** a hand-added game with its icon gets a 600×900 static cover by name. **AC 5 with a refused IGDB key (item 3):** both Twitch keys stored but `Refused`, and a SteamGridDB key: a hand-added game gets a cover by its own name, and nothing goes to IGDB hosts. **By app id:** a Steam game by its own app id, even when linked to another entry (C11). **Following the link:** a hand-added game by the entry's Steam app id, else the entry's name; with IGDB usable and the link undecided, nothing is asked (K6). **K7:** a game named "AC/DC Live" sends `/search/autocomplete/ac%20dc%20live`: the term holds no `%2F` and no `/`. **AC 9/S6:** every filter in the query; flagged items, other mimes and other hosts dropped before the max score; ties keep order. **AC 10:** a picture that arrives whole with a 200 and is rejected by `Pictures.Check`, or is over the cap → the next candidate, at most 3, then none. **Picture condition (3b):** a candidate that times out, answers 503, or answers 403 or 404 is not counted as failed: nothing is stored, `sgdb_cover_asked` stays 0, and the game is asked again at the next start. **AC 16:** a reopened library asks nothing. **Stand-in:** Steam's own cover replaces a SteamGridDB stand-in and clears the flag; the stand-in file goes. **Order:** a Steam game waits for its covers to settle. **AC 4:** without the key nothing goes to its hosts |
| `CoverOriginTests.cs` (08, 11) | **R1:** a cover landing between a page snapshot and a rename (`EditManualGame` with the snapshot's icon) survives; a picture given at add wins over a SteamGridDB cover that landed first, whose file goes; an icon given at add gives way to it; a changed cover written by the player clears `cover_from_sgdb`. **R2 (ticket 11):** relink during a SteamGridDB fetch with an unchanged (icon) cover: the old download is not written and its file is deleted, the new link's cover is fetched. **R3:** a removed game's cover file is not left behind. **Source rule:** every `UPDATE games SET … cover` in `Library*.cs` names `cover_from_sgdb` |
| `HeroTests.cs` (08, 11) | **AC 8:** a hand-added game gets SteamGridDB's hero, 1920×620 preferred. **R6:** a Steam game asks SteamGridDB after a CDN 404, and not after a CDN timeout (null, asked again next start). **K6:** an undecided link returns null without a request; after the pass writes, `OnlineDataChanged` names the game and the next call fetches by the link. **C9 (ticket 11):** after Unlink, null with no request. **Remembered:** "none" survives reopen. **Clean-up:** removing a hand-added game deletes its hero file; a file still open is left for later without an exception. **Shared fetch:** concurrent calls share one fetch (extends `:40-51`) |
| `SteamStoreTests.cs` (10) | **AC 12/16:** asked once per language with only `appids` and `l`; kept. **Decoding:** entities, tags. **Unknown app:** `success:false` → `''`. **N6:** 403 → `RateLimited`, never `KeyRefused`. **C12:** failures logged, no `OnlineFailed`, remembered for the run only. **Shared request:** concurrent opens share one. **Scope:** a hand-added game never asks |
| `LinkTests.cs` (11) | **Search:** results with release years. **AC 21/22, relink:** IGDB data and genres replaced; a hand-added game's SteamGridDB art replaced; player art, Steam art, Steam games' SteamGridDB art (C11), the store text (C3) and the name kept. **Unlink:** link data cleared, a hand-added game's icon back, cover and hero settled to none (C9), no later pass undoes it. **AC 17/C8:** Refresh data sends only that game's requests to all three sources; a player link is kept (C5); an automatic one matched again. **Whole stamp (item 1):** Refresh data on a player's link writes the new summary, genres and date (the one-game step reads the bumped stamp); a stale automatic write that lands after a relink is dropped. **S7:** `ClearLinkData` leaves bookkeeping and store data, clears link data, clears art data for hand-added games only. **K5:** Link, Unlink and Refresh data raise `OnlineDataChanged([id])` |
| `ResourceTests.cs` (12) | **AC 13 (N8):** both `Resources.resw` files parse and hold a non-empty `Genre_{id}` for all 23 ids; every key in one exists in the other |

Cases marked "(ticket 11)" need `LinkAsync`, `Unlink` or `RefreshDataAsync`, which land in ticket 11: tickets 05 and 08
test their stamp checks with a stamp changed under an in-flight request through an `internal` seam (the test project
already sees Core's internals), and ticket 11 adds these cases through the public calls.

**Fetched-once failure classes** (each a test in the ticket named)
- **Truncation (R4, 05):** an `external_games` answer of exactly 500 entries for 250 uids → the chunk is asked again in
  halves; no game of it is recorded `none` from the first answer.
- **Over the cap in a chunk (05):** an answer over 16 MB for 250 ids → halving isolates one game; the other 249 are
  written; that game stays pending (class 2).
- **Never final (item 2; 05, 06, 08):** one game whose answer cannot be read → skipped for the rest of the start,
  `failed_runs = 1`, no "none" stored; the next start asks it after the others; a success then stores its data and
  puts `failed_runs` back to 0; a Refresh data (new generation) also puts it back to 0 (that last part in ticket 11).
- **Systematic failure across starts (item 2; 05, 06):** a 400 to every IGDB request, **across 10 starts** (the
  library opened and the pass run 10 times, 300 Steam and 20 hand-added games): **no game is settled**, every one is
  still pending, and each start sends IGDB at most 3 data requests before the breaker stops it for that start. Ticket
  05 writes it with the Steam games; ticket 06 adds the 20 hand-added games.
- **IGDB's failure does not block SteamGridDB art (3b; 08):** a 400 to every IGDB request and a working SteamGridDB
  key, across **two starts**, 20 hand-added games: in each start every hand-added game without a cover gets one by its
  own name (`/search/autocomplete/` with its normalised name), and no game is settled in IGDB (`link_rule` stays
  null). Its page's hero, asked while IGDB is stopped, is fetched by name, not held back.
- **Certain none (05, 08, 10):** 404 / empty / `success:false` stored at once and never asked again.
- **Source stops (03):** timeout, unreachable, 5xx → nothing stored, everything pending at the next start.
- **Hero fallback (R6, 08):** 404 vs timeout, as above.

**Integration** (Core, real SQLite in a temp folder): `OnlineFlowTests.cs` (ticket 11). 30 Steam and 10 hand-added
games, a fake world:
1. **No keys (AC 4, C1, N4):** a refresh, then for one Steam and one hand-added game `GetInfo`, `GetHeroAsync` and
   `GetSteamDescriptionAsync`, with a handler that fails any IGDB or SteamGridDB host: only Valve's hosts are asked.
2. Keys set → `StartOnlineSources` → genres filter the grid.
3. A hand-added game gets a SteamGridDB cover and hero after its link.
4. Relink, unlink, Refresh data.
5. `Dispose`, reopen, refresh, every page lookup → zero requests (AC 16).
6. A `RecordCrash` (`Library.cs:439-450`) after 401s and timeouts, then every file under the data folder is scanned for
   the key, secret and token in UTF-8 and UTF-16LE (AC 3). Process memory and full-memory dumps are out of scope.

**End to end, by hand** (tickets 04, 12, 13, 14, 15; gates 07, 09), always on a seeded folder through `start.ps1`:
- **Without keys:** library, a Steam page and a hand-added page work; Settings shows the section and links; the log
  has no SteamGridDB or IGDB line; the Portal 2 page (app 620) shows its store description (C1; from ticket 12).
- **Fake keys:** Save → "Refused" beside each; the library still works. A key stored as refused is sent nothing at
  the next start, so no notice follows (C10); a live notice is seen in the author's offline run.
- **Offline with keys** (the author only, ticket 15; N2): one notice per keyed source; no crash; start time unchanged.
- **The author's real keys:** gates 07 and 09, and ticket 15.

## Tickets

**Ticket rules** (every ticket refers here):
- Each ticket is worked by an Opus subagent of the main session, one at a time, in the main checkout, on its own
  branch `external-sources/NN-slug` (the ticket's file name). A verified branch merges into local `main` without
  asking; pushing asks.
- The run order is the numeric order. `Blocked by` lists real dependencies, but 02, 03, 05, 06, 08, 10 and 11 all edit
  `Library.cs`/`Library.Online.cs`, so none runs early even where its blockers would allow. A ticket can start when
  every ticket it lists is `Status: done`.
- Verification is light (see "Light verification"). Every app run follows "Agent runs of the app".
- The ticket's report goes under `## Comments` at the bottom of its file; a finished ticket gets `Status: done`
  (`docs/agents/issue-tracker.md`).
- A fix ticket found at a gate takes the next free number (16, 17, …) and is added to the `Blocked by:` line of the
  ticket after the gate.
- Gates 07 and 09, and the author part of 15, are the author's: the main session prepares the folder, the author runs
  it with real keys and removes them afterwards, and agents read only that folder's `logs\`.

| # | Ticket | Status | Blocked by |
|---|---|---|---|
| 01 | Documents first | done | none |
| 02 | Core: schema 9, the way back, keys at rest | done | 01 |
| 03 | Core: web layer, key checks, notices, pass skeleton | done | 02 |
| 04 | App: Settings, notices, start after first frame, `--undo-schema-9`, check scripts | done | 03 |
| 05 | Core: IGDB for Steam games, genres in queries | done | 03 |
| 06 | Core: matching games added by hand | done | 05 |
| 07 | Gate: live IGDB check | ready-for-human | 04, 06 |
| 08 | Core: SteamGridDB covers and heroes | ready-for-agent | 06, 07 |
| 09 | Gate: live SteamGridDB check | ready-for-human | 08 |
| 10 | Core: Steam store descriptions | ready-for-agent | 03 |
| 11 | Core: correcting the link | ready-for-agent | 08, 10 |
| 12 | App: the game page | ready-for-agent | 04, 09, 11 |
| 13 | App: the link dialog | ready-for-agent | 12 |
| 14 | App: Genre button, benchmark online world | ready-for-agent | 08, 12, 13 |
| 15 | The check pass | ready-for-agent, then ready-for-human | 01, 02, 03, 04, 05, 06, 07, 08, 09, 10, 11, 12, 13, 14 |

**Documents to update**
- `PRODUCT.md`: `:47`, `:49-59` (`:54`, `:58`), `:64` (ticket 01).
- Superseded notes: `.scratch/launcher-v1/spec.md:258`, `.scratch/game-page/spec.md:118`,
  `.scratch/store-ux/spec.md:55` (ticket 01).
- Doc comments in code: `Library.Open` (`Library.cs:409-413`) and `Changed` (`:519-523`) in 03; `GetHeroAsync`
  (`:972-980`) in 08; `SteamCdn` (`Steam.cs:281-286`) in 10.

## Review Items

What the tags in this design and the tickets stand for. R = Architect review 1, K = Critic review 2's blocking items,
S = suggestions, N = Critic notes, items 1–3 = Architect review 2, 3b = the Architect's check of iteration 3.

| Tag | Rule | Where |
|---|---|---|
| R1 | Cover origin: every cover writer sets `cover_from_sgdb`, decided from the row under the same lock | "Who writes `games.cover`" |
| R2 | `generation`; since item 1 the whole link stamp on every write | "The whole link stamp" |
| R3 | Rows only for games that exist (`INSERT … SELECT … WHERE EXISTS`); a 0-row write deletes its file | "Data Model" |
| R4 | ≤ 250 uids, `limit 500`, halving at the limit, no "none" from a truncated answer | "Fetched-once failure classes" |
| R5 | The three failure classes (option b since item 2); 16 MB JSON cap; the skip set | "Fetched-once failure classes" |
| R6 | A Steam game's SteamGridDB hero only after a CDN 404 | "Hero order" |
| R7 | The never-throw contract; `Dispose` order; guarded page handlers | "Core API", "Disposal" |
| R8 | Start on the second rendering tick; `StartOnlineSources` hops to the pool | "The Pass", "App Changes" |
| R9 | `UndoSchema9`, `--undo-schema-9`, the corrected copy note | "The way back"; `spec.md` Notes |
| R10 | A Twitch key change deletes the token; key generations | "Keys" |
| K1 | IGDB for all pending first; `CountPending` | D5, "Order" |
| K2 | Light verification | "Light verification" |
| K3 | Benchmark budgets against named baseline lines | "The benchmark" |
| K4 | The made-up Steam, scripts and refusals | "Agent runs of the app" |
| K5 | `OnlineDataChanged(ids)`; the page re-asks | "Events and Notices" |
| K6 | Hero vs link: priority set, wait for the link (with 3b's three conditions) | "Order", "Hero order" |
| K7 | The SteamGridDB search term is the normalised name | "SteamGridDB request shapes" |
| K8 | Link commands whenever both Twitch keys are stored; the dialog's refused/unreadable bar | "App Changes" |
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
| N8 | `ResourceTests` for the 23 genre names | `ResourceTests` |
| N10 | `released` read as a UTC `DateOnly` | "Data Model" |
| N11 | Real keys removed after each gate and ticket 15 | "Agent runs of the app" |
| N12 / N24 | The stored baselines, and what the `--benchmark-steam` one measures | "The benchmark" |
| N14 | `EditManualGame`'s "unchanged"; `ClearLinkData` without an icon; the scan reads whole SQL strings | "Who writes `games.cover`" |
| N15 | Four `DROP TABLE`s in the undo | "The way back" |
| N16 | `Ask` starts a pass when it saved games; `igdb-pending-at-scroll-start`; fail on IGDB's `OnlineFailed` | "The Pass", "The benchmark" |
| N17 | The union of id sets when coalescing | "Events and Notices" |
| N18 | The key check logs hero hosts and sizes; gate 09 reads them | "Logging" |
| N19 | `seed.cs` properties | "Agent runs of the app" |
| N20 | Scripts compare the forbidden path as text first | "Agent runs of the app" |
| N21 | Ticket 14 blocked by 13; ticket 15's explicit list; gate 09's "no cover" | "Tickets" |
| N22 | Refresh data visibility | "App Changes" |
| N23 | The undo's effect on hand-added SteamGridDB covers; the switch's future | "The way back" |
| item 1 | The whole link stamp; a missing row is `(0, null, null)` | "The whole link stamp" |
| item 2 | Systematic failures never settle (option b) | "Fetched-once failure classes" |
| item 3 | One "IGDB usable" predicate | "Keys" |
| 3b | An IGDB failure never holds back SteamGridDB art; the picture-candidate rule; link and data in one transaction; a skipped game does not rejoin the priority set | "Order", "Fetched-once failure classes", "Hero order" |

## Risks and Mitigations

| Risk | Mitigation |
|---|---|
| IGDB's Steam source id or the quoted-uid list is wrong (UNVERIFIED) | Gate 07 after ticket 06; the log counts links; the written fallback via `external_game_sources` |
| SteamGridDB's edge cache answers some URLs without checking the key | The check uses `/heroes/…` with filters (not cached live); gate 09 confirms the 200; any 401 at run time sets `Refused` |
| Scores are mostly 0, so "highest score" is mostly API order | Max client-side, ties in API order; gate 09 records it |
| A picture larger than the cap | 16 MB; the next candidate, then none |
| The pass contends `_gate` with the interface thread | ≤ 100 games per transaction; no request under `_gate`; metadata writes cause no library look; measured by ticket 14's overlapping passes |
| Work before the first frame | `StartOnlineSources` on the second rendering tick, on the thread pool; tested |
| A race between a pass write and the player's relink, cover choice or edit | The cover-origin rule (R1) and the link stamp (R2); a losing download deletes its file |
| A wrong "none" made permanent | The fetched-once failure classes: only a certain "none" is stored; the SteamGridDB term is the normalised name (K7) |
| A systematic request failure (a launcher bug, a retired IGDB field) | Never stored; costs ≤ 3 requests per source per start through the breaker; a fixed launcher then fetches everything |
| A Steam game's transient cover failure leaves a SteamGridDB stand-in for good | `GetCovers` keeps asking Steam for `cover_from_sgdb = 1` rows, as it asks for missing covers today; Steam's cover replaces the stand-in |
| The player's "Use the icon" refilled by Refresh data | By spec an icon is a fillable slot; automatic passes settle the slot once. Recorded as a consequence |
| The Steam store endpoint changes or blocks | One request per page and language, 1.5 s spacing, logged only (C12), kept texts stay, C2's fallback |
| Twitch DSA 24-hour storage vs IGDB's FAQ | IGDB-specific permission (VERIFIED); attribution in Settings |
| SteamGridDB terms | The player's own key; 4/s; fetched once |
| A secret in memory or a crash dump | Out of scope, documented; nothing secret in exception messages or logs; tested |
| An agent run leaks the author's library | The scripts and rules of "Agent runs of the app" |
| The author's real keys left in a gate folder | Removed or the folder deleted after each gate and ticket 15; agents never start the app there |
| 1,000 hand-added games take ~5 min for IGDB, then SteamGridDB | Background, persisted per chunk, resumed after a restart; follow-ups: multiquery, D5-C |
| Orphan SteamGridDB hero files after a library rebuild (benchmark only) | A `ponytail:` note; `online.sgdb_hero` names files |
| Lock-order deadlock between `_gate` and `Online`'s lock | One order only: `_gate` → `Online`; no `await` under either (D6) |

## ADR: External sources in GameLauncher

**Decision.**
- Three online sources behind one background pass in Core:
  - IGDB, through the player's own Twitch app: the link, description, genres, developer, release date;
  - SteamGridDB, with the player's own key: covers (in the pass) and heroes (on page open);
  - the Steam store, with no key: Steam descriptions in the interface's language, on page open.
- The pass asks IGDB for every pending game before SteamGridDB, starts on the second rendering tick on the thread
  pool, and writes only while the whole link stamp `(generation, link_rule, igdb_id)` it read before asking is
  unchanged (a game with no row reads `(0, null, null)`).
- IGDB is used only while it is usable: both Twitch keys stored and the key neither refused nor unreadable; until then
  a hand-added game's art goes by its own name.
- Non-database state lives in an `Online` object owned by `Library`; `Library.Online.cs` holds SQL and orchestration.
- Each service has its own host-locked, lazily created client in the manner of `SteamCdn`. Keys are DPAPI-encrypted in
  `settings` through P/Invoke.
- Schema 9: `online` (with `generation`, `failed_runs` and one `link_rule`), `steam_descriptions`, `genres`,
  `game_genres` and `games.cover_from_sgdb`, set by every cover writer. A tested `--undo-schema-9` is the way back.
- "Fetched once" stores "none" only when certain. Three failure classes: a certain "none" (stored); retry later (an
  unreadable answer, a 400/422: never stored, skipped for the start, asked last at the next; `failed_runs` only orders
  that queue); the source stops for the start (transient failures, a refused key, three class-2 failures in a row).
  Truncated answers are halved; Steam heroes fall back only after a CDN 404; the SteamGridDB term is the normalised
  name.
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
- Pass order: per-chunk IGDB-then-SteamGridDB (D5-A): rejected by `--benchmark-steam` (K1); workers per service
  (D5-C): deferred.
- Online state: fields on the partial `Library` (D6-A), a class with its own database access (D6-C): rejected.
- Rollback: the `library.v8.db` copy alone (D7-A): kept only as the fallback.
- Failure settling: 400/422 as a certain "none" at once (Critic review 1), and settling after the third failing start
  (iteration 2): both rejected, because a request bug or a retired field would make every game permanently "none" under
  "fetched once".
- The link stamp as `generation` plus `link_rule IS NULL` (iteration 2): rejected; it refused Refresh data on a
  player's link and missed a relink of a game with no row.

**Why chosen.** The smallest design that meets the 24 criteria and survives the reviews' failure cases: one new
background actor with its state in one object, four new Core files (`Online.cs`, `Library.Online.cs`, `Igdb.cs`,
`SteamGridDb.cs`) and `SteamStore` beside `SteamCdn` in `Steam.cs`, one new dialog, one additive migration with a
tested way back, no dependency. Every source fails alone; the player's art and links are protected by one cover-origin
rule and one link stamp; everything is tested in Core with fake handlers.

**Consequences.**
- About 30 code and test files change across Core, App and tests (6 Core, 11 App including two `.resw`, ~13 test
  files), plus ~25 documents and check scripts, in 13 tickets and 2 gates.
- `Library` becomes partial; schema 9; older launchers refuse the library until `--undo-schema-9` is run.
- The undocumented Steam store becomes a dependency of the page; a failure costs only descriptions and is logged.
- `heroes/` grows by one SteamGridDB picture per opened game that needs one.
- The first pass of a large hand-added library takes minutes in the background; genres arrive first.
- An answer that cannot be read, or a 400/422, never settles: the game stays pending and is asked once at every start,
  after the others; a systematic failure costs up to three requests per source per start and shows as an `Error`
  notice until the launcher is fixed.
- An IGDB failure never holds back SteamGridDB art: a hand-added game waits for its link only while IGDB is usable,
  not stopped in this start, and the game has not failed (`failed_runs = 0`); otherwise its cover and hero go by its
  own name.
- SteamGridDB art a hand-added game got by its own name (IGDB not usable, stopped, or failing for that game) stays
  after a later link; Refresh data asks again by the link.
- A picture candidate counts toward a certain "none" only when its whole body arrived with a 200 and was rejected by
  `Pictures.Check` or was over the cap; transport errors, other statuses and a failed WIC factory stay pending.
- Refresh data may fill an icon cover the player chose with "Use the icon" (by spec).
- A Steam game's SteamGridDB hero, saved after a CDN 404, keeps showing if Steam later adds its own.
- The benchmark gains a made-up online world; the repository gains check scripts that make agent runs safe.

**Follow-ups.**
- IGDB multiquery (10 searches per request) and workers per service (D5-C).
- `SteamCdn` behind the same `WebSource` seam.
- Steam store `genres`/`developers` as a no-key fallback (needs a spec).
- Pruning orphan hero files; more grid pages for games with over 50 grids.
- An `external_game_sources` lookup instead of the constant, if gate 07 or later runs show it drifting.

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
