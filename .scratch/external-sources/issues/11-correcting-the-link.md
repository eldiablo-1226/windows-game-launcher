# 11 — Core: correcting the link

Status: ready-for-agent
Blocked by: 08, 09, 10, 18
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 4, 17, 20, 21, 22 (core), 24; C5, C8, C9, C11, C14, C20,
C21
Design: `.scratch/external-sources/design.md` — Correcting the link; The whole link stamp; Fetched-once failure
classes (A command of the player's); Data Model (the S7
classification); Who writes `games.cover` (`ClearLinkData`); Keys (RAWG usable); Events and Notices; Test Plan
(`LinkTests`, `OnlineFlowTests`, `PassTests`, and the cases marked "(ticket 11)" in `RawgTests`, `CoverOriginTests`,
`HeroTests` and the fetched-once list)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/11-correcting-the-link`, in the order of the design's table: after ticket 18.

## What to build

The calls behind "Not this game", "Find this game", Unlink and Refresh data, safe against everything the pass may
have in flight.

- `Library.Online.cs`:
  - **The player's commands** (C21): the search, Link and Refresh data are sent to a source that stopped for the run, too,
    unless its key is not usable. A failure is the command's alone: not counted by the breaker or in `failed_runs`, and
    it stops a source only with a refused key or a rate limit.
  - **`SearchRawgAsync(name)`**: asks nothing and returns null unless RAWG is usable (item 3); otherwise one search in
    the priority lane (the search shape of ticket 16), single-flight, results as `RawgEntry(Id, Name, Year)` with
    release years. A name with nothing to search by has no results, and sends nothing.
  - **`LinkAsync(game, rawgId)`**: the entry's details, no search; then, in one transaction, `generation + 1`, the link
    with `link_rule = 'player'`, the entry's name and data, and the art of the old link cleared, if the entry is another
    one than before; files deleted after the commit. All or nothing (C21): false, and nothing changed, when the details
    cannot be had. The write needs the `generation` and `source_key` read before the request, not the whole stamp, so a
    link the pass wrote meanwhile gives way. Then the SteamGridDB cover by the entry's name, under the new stamp. Never
    renames (AC 22).
  - **`Unlink(game)`**: in one transaction, `generation + 1`, `link_rule = 'unlinked'`, `ClearLinkData`. The game's
    icon comes back and its SteamGridDB cover and hero are settled to none (C9), so no later pass asks SteamGridDB or
    RAWG for it; "Find this game" links again.
  - **A Steam game has no link** (C14): `LinkAsync` and `Unlink` return false for one, send nothing and change nothing.
  - **`RefreshDataAsync(game, language)`**: `generation + 1` (which also puts `failed_runs` back to 0), and the run
    forgets the game's failures; then that game alone, from every source it has (C8), as design "Correcting the link"
    lists them: RAWG with a player's link kept (C5) and any other matched again; SteamGridDB for art of its own, an icon
    or an empty slot, never the player's or Steam's; the store text in the page's language. A Steam game's own facts are
    left alone. Nothing for a game the player unlinked (C20).
  - **Refresh data leaves no less than there was**: neither a failure nor an answer that there is no such picture or
    store text takes anything away. Only a link that changed takes its art with it. False when a source did not answer.
  - **`ClearLinkData`**, written once from the S7 classification of `online`'s columns, for games added by hand: leaves
    bookkeeping; clears link data and the game's genres; clears art data. Its cover write is the one in design "Who
    writes `games.cover`": `SaveCover(id, name, exe, null)` outside the lock, then `SET cover = $icon,
    cover_is_icon = 1, cover_from_sgdb = 0 WHERE id = $id AND cover IS $sgdbFile`, else the icon file deleted; with no
    icon, `cover = NULL, cover_is_icon = 0, cover_from_sgdb = 0` under the same condition (N14).
  - Link, Unlink and Refresh data raise `OnlineDataChanged([id])` (K5).
- **RAWG's writes check `source_key` beside the stamp**, as SteamGridDB's do (`IsStill`): SQLite gives the id of a
  removed game to the next one added, and both have the stamp `(0, null, null)`, so an answer about the first could be
  written to the second (found in ticket 08, left there).
- The never-throw contract (R7) on all four calls.

## Acceptance criteria

- [ ] `LinkTests.cs`:
  - **search:** results with release years; nothing asked while RAWG is not usable;
  - **AC 21/22, relink:** RAWG data, genres and SteamGridDB art replaced; player art and the name kept; the same entry
    again keeps the art;
  - **C21, all or nothing:** details that time out, answer 404 or cannot be read: `LinkAsync` is false, and link, data,
    art and files are as they were; a link the pass wrote while the details were on their way gives way to the player's;
  - **C21, a stopped source:** after a timeout of the pass, the search, Link and Refresh data are sent all the same, and
    a page's hero is not; with a refused key nothing is sent; three commands that fail stop nothing;
  - **Unlink:** link data cleared, the game's icon back, cover and hero settled to none (C9), no later pass undoes it;
  - **C14:** Link and Unlink on a Steam game: false, nothing sent, nothing changed;
  - **AC 17/C8:** Refresh data sends only that game's requests: RAWG and SteamGridDB for a game added by hand,
    SteamGridDB and the store for a Steam game, whose genres, developer and date stay; a player link is kept (C5); an
    automatic one matched again;
  - **Refresh data leaves no less than there was:** with every source failing, and with every source answering "none",
    the cover, the hero, the store text and a player's link with its data stay, and only the failures return false; an
    automatic link that comes to another entry, or to none, takes its art with it;
  - **C20:** Refresh data on a game the player unlinked sends nothing and changes nothing;
  - **whole stamp (item 1):** Refresh data on a player's link writes the new summary, genres and date (the one-game
    step reads the bumped stamp); a stale automatic write that lands after a relink is dropped;
  - **S7:** `ClearLinkData` leaves bookkeeping, clears link data and art data;
  - **K5:** Link, Unlink and Refresh data raise `OnlineDataChanged([id])`.
- [ ] The cases of tickets 16 and 08 that need these calls:
  - `RawgTests` **R2:** Refresh data on an automatic link during its chunk: the stale answer is not written;
  - `RawgTests` **whole stamp, missing row (item 1):** a pass chunk is in flight for a game with no `online` row
    (stamp `(0, null, null)`); the player links it meanwhile; the automatic answer is dropped, and the player's link
    and its data stay;
  - `CoverOriginTests` **R2:** relink during a SteamGridDB fetch with an unchanged (icon) cover: the old download is
    not written and its file is deleted; the new link's cover is fetched;
  - `HeroTests` **C9:** after Unlink, null with no request;
  - fetched-once **never final:** a Refresh data (new generation) puts `failed_runs` back to 0.
- [ ] `RawgTests`, **an id given again:** a game is removed while RAWG is asked about it, and the next one added gets its
      id: neither the late answer nor a late failure is written to it, and it is asked about by its own name.
- [ ] `OnlineFlowTests.cs` (real SQLite in a temp folder; 30 Steam and 10 hand-added games; a fake world):
  1. **no keys (AC 4, C1, N4):** a refresh, then for one Steam and one hand-added game `GetInfo`, `GetHeroAsync` and
     `GetSteamDescriptionAsync`, with a handler that fails any RAWG or SteamGridDB host: only Valve's hosts are asked,
     and the Steam game has its genres;
  2. keys set → `StartOnlineSources` → genres filter the grid;
  3. a hand-added game gets a SteamGridDB cover and hero after its link;
  4. relink, unlink, Refresh data;
  5. `Dispose`, reopen, refresh, every page lookup → zero requests (AC 16);
  6. after 401s, timeouts and a `RecordCrash` (`Library.cs:439-450`), every file under the data folder is scanned for
     both keys in UTF-8 and UTF-16LE: none is found (AC 3).
- [ ] `PassTests.cs`: **R7** for `SearchRawgAsync`, `LinkAsync` and `RefreshDataAsync`: `Dispose` while `FakeWeb`
      holds the request, then release: no exception, no log line after `Dispose`, no crash marker, nothing unobserved.
      `Unlink` after `Dispose` returns `false` quietly.
- [ ] `dotnet test` passes.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- The page's commands (ticket 12) and the link dialog (ticket 13) call these.
- Line numbers date from `89950c2`; find the code by name if they moved.
