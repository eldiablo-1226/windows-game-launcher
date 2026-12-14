# 02 — Core: schema 9, the way back, keys at rest

Status: done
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

- [x] `SchemaTests.cs` (extends `LibraryTests.cs:97-137`):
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

  *(`A_version_8_library_migrates_to_9_…`: a v8 file built from `Migrations[..8]` in WAL mode, two games with
  sessions, covers, flags and an import; every `Game` record equal after the open, `library.v8.db` at 8 with the
  v8 shape. `A_library_from_a_newer_launcher_is_refused_…` for 10 and 99: `LibraryTooNewException`, the file
  byte-identical, no other file. `Undoing_schema_9_takes_out_…`: `Done`; the shape (`pragma_table_list`,
  `table_info`, `index_list`/`index_info`, `foreign_key_list`, views and triggers) equal to a fresh
  `Migrations[..8]` file; sessions and settings rows identical; the stand-in and its `.tint` gone, Steam's own cover
  and the hand-added SteamGridDB cover kept; `library.v9.db` at 9; reopened, every `Game` equal but the stand-in's
  null cover, the three keys read back and both states `Unchecked`.
  `Undoing_schema_9_of_a_library_at_another_version_…` for 8 and 10: byte-identical, no new file.
  `Every_column_of_the_online_table_is_…`: the column set equals the classification exactly, each column in one
  class.)*
- [x] `KeyTests.cs`:
  - **at rest (AC 3):** after saving, the key and the secret are found in no file of the data folder, in UTF-8 or
    UTF-16LE;
  - **DPAPI:** round trip; a damaged blob → `Unreadable`, no crash; an empty value removes the key;
  - **R10 rows:** setting or removing either Twitch key deletes `igdb_token` and its expiry.

  *(`Saved_keys_are_in_no_file_…`: the three keys in no file of the folder, `logs\` included, while the library is
  open (WAL) and after; a game's name is found in `library.db*` by the same scan, so the scan reads the database.
  Round trip, also with Cyrillic and after a reopen; the stored row is base64 of a blob without the key's bytes.
  Damaged blob (a flipped byte, not base64, empty, cut short) → `Unreadable`, `HasKey` true, `ReadKey` null, the
  other source untouched, a new save readable again. `null`, `""` and spaces remove the row; the state row says
  `Missing`. R10: all four cases (either key, set or removed) delete both token rows; the SteamGridDB key does not.)*
- [x] No key, secret or token appears in any log line written by this ticket's code. *(The lines name the key, never
  its value: "Setting: the SteamGridDB key was saved.", "…; the IGDB token was dropped.", the undo's lines. The at-rest
  scan, the R10 test (the token) and the undo test (the three keys) read every file under the data folder, the logs
  included.)*
- [x] `dotnet test` passes. *(`dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`: 298
  passed, 0 failed; 272 before the ticket.)*

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- Migration 9 may be amended until ticket 15 closes (design, "Data Model: Schema 9"); after that `Library.cs:211`
  applies.
- `ALTER TABLE … DROP COLUMN` works with the bundled `Microsoft.Data.Sqlite` 10.0.16 (`ImportTests.cs:237-238`). A v8
  database for the tests is built by SQL, as `ImportTests.cs:230-239` does.
- Line numbers date from `89950c2`; find the code by name if they moved.

## Comments

### 2026-12-14 — schema 9, the way back and keys at rest, on branch `external-sources/02-schema-9-and-keys`

The library grows to schema 9, goes back to 8 by `Library.UndoSchema9`, and keeps the keys DPAPI-encrypted. Nothing
is sent anywhere. Tests: 272 → 298, all passing (17 in `KeyTests.cs`, 9 in `SchemaTests.cs`).

- `Library.cs`: `partial`; `Migrations` `internal`; migration 9 appended, the design's SQL word for word (its `--`
  comments included, so `sqlite_schema` keeps them), with a C# comment that it may be amended until ticket 15 closes.
  `Migrate` is unchanged: its version check, `VACUUM INTO library.v8.db` and one transaction per migration already
  hold for 9, and the tests show it.
- `Online.cs`: the seven enums of "Core API", with doc comments; `Secrets` (`LibraryImport` of
  `CryptProtectData`/`CryptUnprotectData`/`LocalFree`, `CRYPTPROTECT_UI_FORBIDDEN`, user scope, a fixed entropy;
  the input bytes zeroed and the output blob freed in `finally`, and `Unprotect`'s plaintext output zeroed before
  `LocalFree`). No package, no `FrameworkReference`.
- `Library.Online.cs`: `SetKey`, `HasKey`, `GetKeyState`, `UndoSchema9`, and an `internal ReadKey` (below).
- `ImportTests.cs:236-245`: its version 7 library, built from a current one by SQL, now takes schema 9 out too
  (the four tables and `cover_from_sgdb`); without it the reopen failed on a duplicate column.

Judgement calls:

- **`internal string? ReadKey(OnlineKey)`** is added though the ticket does not list it: "the keys still read" and
  the round trip need a way to read a key back, and ticket 03 needs one to send it. Null for a missing or unreadable
  key.
- **`Unreadable` is not stored.** `GetKeyState` decrypts the source's blobs at each call and says `Unreadable` when
  one fails; the stored state row holds only `Missing`, `Unchecked` and what a check writes. Precedence: any key
  missing → `Missing`; any blob unreadable → `Unreadable`; else the stored `Working`/`Refused`/`CouldNotCheck`, and
  `Unchecked` for anything else. A `ponytail:` note gives the ceiling (cache it per key generation if it is ever
  asked often).
- **IGDB's state** is `Unchecked` only once both Twitch keys are saved; one alone writes `Missing`.
- **`GetKeyState(SteamStore)` is `Missing`** (it has no key), documented, rather than a throw: the design says no new
  public call throws. Nothing should ask it.
- **`SetKey` trims** spaces and line breaks around a key (a pasted key often has them); blank still removes.
- **A key Windows cannot encrypt** (`CryptProtectData` fails) is not saved, nothing changes, and the log says why
  (the Windows error text only): `SetKey` does not throw. Not tested: there is no way to make DPAPI refuse in a test.
- **After `Dispose`**, `SetKey` does nothing, `HasKey` is false and `GetKeyState` is `Missing`, as R7 asks of sync
  members.
- **`UndoSchema9`**:
  - a missing `library.db` is `NothingToUndo`, with nothing created, not even a log (the connection is also opened
    `ReadWrite`, never `ReadWriteCreate`); any version below 9 is `NothingToUndo` too, not only 8;
  - the stand-ins are `source <> 'Manual' AND cover_from_sgdb = 1`: every store's games, of which Steam is the only
    one today; their `.tint` files go with them, as `DeleteCover` does;
  - the connection has `ForeignKeys = true`, as the library's has, so the drop order (N15) matters and is exercised;
  - an earlier `library.v9.db` is replaced, as `Migrate` replaces its copy;
  - it logs a line for every outcome but a missing library, with the time of `TimeProvider.System` (the signature
    has no clock);
  - `Failed` is tested by a view that names `cover_from_sgdb`, which makes the `DROP COLUMN` fail inside the
    transaction: the library stays at 9 with the same shape and data.
- **The S7 classification lives in `SchemaTests.cs`** (three arrays), not in Core: nothing in Core reads it yet.
  Ticket 11 writes `ClearLinkData` from it and may move it into Core then.
- **The R9 test writes `cover_from_sgdb = 1` by SQL**, since nothing in Core writes it until ticket 08.
- **Byte-identical** is checked on `library.db` itself, and that no file appears beside it; the undo's log line goes
  into `logs\`.

Left open:

- `KeyTests`' scan reads every file while the library is open, `-shm` and `-wal` included, with `FileShare.ReadWrite`;
  a process memory or crash dump is out of scope (design, "Risks"), and the `ponytail:` in `Secrets.Unprotect` says
  where the key still lives as a string.
- `Library.Open`'s doc comment, `Changed`'s, the key generations, `CheckKeyAsync` and the "IGDB usable" predicate
  are ticket 03's.
