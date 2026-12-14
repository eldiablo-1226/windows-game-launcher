# 02 — Core: schema 9, the way back, keys at rest

Status: ready-for-agent
Blocked by: 01
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 3, 24; Notes (the way back)
Design: `.scratch/external-sources/design.md` — D2, D7; Data Model: Schema 9 (settings rows, migration safety,
migration 9 amendable until ticket 15 closes); The way back; Core API (ticket 02); Keys (at rest); Test Plan
(`KeyTests`, `SchemaTests`)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/02-schema-9-and-keys`, in numeric order.

## What to build

The library grows to schema 9, can be taken back to 8 by a tested call, and keeps the player's keys encrypted. No
network yet.

- `Library.cs:209`: `Library` becomes `partial`.
- `Library.cs:212-268`: migration 9 appended to `Migrations`, exactly the SQL in design "Data Model: Schema 9"
  (`games.cover_from_sgdb`, `online`, `steam_descriptions`, `genres`, `game_genres`, the index `game_genres_game`).
  `Migrations` becomes `internal` for the shape test. Migration safety as today (`Library.cs:1430-1458`):
  `PRAGMA user_version` first, `VACUUM INTO library.v8.db`, migration and version bump in one transaction.
- `public static SchemaUndo UndoSchema9(string dataFolder)`: static, its own connection, never `Library.Open`. The
  steps of design "The way back":
  1. `PRAGMA user_version`: 8 → `NothingToUndo`; above 9 → `TooNew`; both leave the file untouched;
  2. `VACUUM INTO library.v9.db` (kept);
  3. one transaction: Steam games whose cover is a SteamGridDB stand-in (`cover_from_sgdb = 1`) get `cover = NULL`;
     `DROP TABLE game_genres`, `DROP TABLE genres`, `DROP TABLE steam_descriptions`, `DROP TABLE online` (children
     first, N15); `ALTER TABLE games DROP COLUMN cover_from_sgdb`; `PRAGMA user_version = 8`;
  4. after the commit, the stand-in files are deleted, with a log line.

  Covers of games added by hand, settings and keys are kept. Anything else that goes wrong → `Failed`, never a throw.
- New `src/GameLauncher.Core/Online.cs` (part):
  - the enums of design "Core API": `OnlineSource`, `OnlineKey`, `KeyState`, `OnlineFailure`, `StoreLanguage`,
    `LinkState`, `SchemaUndo`;
  - `Secrets`: `LibraryImport` of `crypt32!CryptProtectData`/`CryptUnprotectData` and `kernel32!LocalFree`;
    `CRYPTPROTECT_UI_FORBIDDEN`, user scope, a fixed app entropy; the output blob freed with `LocalFree` in a
    `finally`; plaintext byte buffers zeroed with `CryptographicOperations.ZeroMemory` in a `finally` (D2). No
    package, no `FrameworkReference`.
- New `src/GameLauncher.Core/Library.Online.cs` (part):
  - `SetKey(OnlineKey, string?)`: encrypts the value into its `settings` row (base64 of the DPAPI blob), or removes
    the row for null or blank; sets `sgdb_key_state`/`igdb_key_state` to `Unchecked` or `Missing`; sends nothing;
  - setting or removing either Twitch key deletes `igdb_token` and `igdb_token_expires` (R10);
  - `HasKey(OnlineKey)`, `GetKeyState(OnlineSource)`; a blob DPAPI cannot read gives `Unreadable`, never a crash
    (C10).
  - The key generation bump in `Online` comes with ticket 03.
- Nothing writes `cover_from_sgdb = 1` yet; the cover writers change in ticket 08.

## Acceptance criteria

- [ ] `SchemaTests.cs` (extends `LibraryTests.cs:97-137`):
  - a v8 library migrates to v9 keeping games, sessions, covers and imports; `library.v8.db` is kept; a v99 library
    is refused untouched;
  - **R9:** `UndoSchema9` on a v9 library with online rows, genres, store texts, a hand-added game's SteamGridDB
    cover and a Steam stand-in → `Done`; tables, columns and indexes (`PRAGMA table_info`, `index_list`) equal a
    database built by `Migrations[0..8]`; every game, session, hour, favourite and the hand-added cover kept; the
    stand-in `NULL` and its file gone; `library.v9.db` present; `Library.Open` migrates it to 9 again and the keys
    still read;
  - v8 → `NothingToUndo`, v10 → `TooNew`, both byte-identical after;
  - **S7:** every column of `PRAGMA table_info(online)` is classified as bookkeeping, link data or art data; an
    unclassified column fails the test.
- [ ] `KeyTests.cs`:
  - **at rest (AC 3):** after saving, the key and the secret are found in no file of the data folder, in UTF-8 or
    UTF-16LE;
  - **DPAPI:** round trip; a damaged blob → `Unreadable`, no crash; an empty value removes the key;
  - **R10 rows:** setting or removing either Twitch key deletes `igdb_token` and its expiry.
- [ ] No key, secret or token appears in any log line written by this ticket's code.
- [ ] `dotnet test` passes.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- Migration 9 may be amended until ticket 15 closes (design, "Data Model: Schema 9"); after that `Library.cs:211`
  applies.
- `ALTER TABLE … DROP COLUMN` works with the bundled `Microsoft.Data.Sqlite` 10.0.16 (`ImportTests.cs:237-238`). A v8
  database for the tests is built by SQL, as `ImportTests.cs:230-239` does.
- Line numbers date from `89950c2`; find the code by name if they moved.
