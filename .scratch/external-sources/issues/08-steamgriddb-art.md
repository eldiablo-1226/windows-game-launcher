# 08 — Core: SteamGridDB covers and heroes

Status: ready-for-agent
Blocked by: 16
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 4, 5 (SteamGridDB), 6, 7, 8 (core), 9, 10, 16, 20,
24; C6, C11, C15
Design: `.scratch/external-sources/design.md` — D5; The Pass (order step 3, triggers); Fetched-once failure classes
(the picture-candidate rule); The whole link stamp; Who writes `games.cover`; SteamGridDB request shapes; Hero order;
Events and Notices; Logging; Test Plan (`SteamGridDbTests`, `CoverOriginTests`, `HeroTests`, `PassTests`, the
fetched-once cases for 08)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/08-steamgriddb-art`, in the order of the design's table: after 17, before 10.

## What to build

Games with no cover, or an icon cover, get a static 600×900 cover from SteamGridDB in the pass; heroes come from
SteamGridDB on page open where Steam has none; every cover writer keeps track of where a cover came from.

- New `src/GameLauncher.Core/SteamGridDb.cs`:
  - query building: covers `?dimensions=600x900&types=static&nsfw=false&humor=false&epilepsy=false&mimes=image/png,
    image/jpeg`; heroes `dimensions=1920x620,3840x1240`, 1920×620 preferred (S6); `Bearer` only;
  - the address: a Steam game by its own app id (C11), `/grids/steam/{key}`, `/heroes/steam/{key}`; a game added by
    hand by `/search/autocomplete/{term}`: the entry's name (`rawg_name`) without the year at its end (ticket 16's
    `WithoutYear`, C15), or the game's own name when it has no link; picked as C6 (exact normalised name, else the first
    result), the id kept in `sgdb_id`, then `/grids/game/{id}` / `/heroes/game/{id}`;
  - **the search term** is the normalised name (ticket 06's `Normalise`), then `Uri.EscapeDataString`: no `/`,
    `%2F`, `?` or `#` (K7). A name that normalises to nothing sends no request and gets no SteamGridDB art;
  - candidates (S6): drop items flagged `nsfw`, `humor` or `epilepsy`, mimes other than png/jpeg, and URLs not https
    on an allowed host, **before** choosing; then the highest `score` (heroes: 1920×620 first), ties in API order;
  - download, `Pictures.Check`, at most 3 candidates.
- `Library.Online.cs`, **the cover step** (order step 3), only after the RAWG step found nothing pending, while
  SteamGridDB is usable and not stopped:
  - a fillable slot: `cover IS NULL OR cover_is_icon = 1`, or `cover_from_sgdb = 1 AND sgdb_cover_asked = 0`;
  - a Steam game also needs Steam's covers settled in this run (ticket 05's `finally`) and not to be in
    `_awaitingCover` (`Library.cs:307`);
  - **a game added by hand waits for its link (`link_rule IS NOT NULL`) only while all three hold: RAWG is usable,
    RAWG is not stopped in this start, and the game's `failed_runs = 0`. Otherwise its art goes by its own name** (the
    same path as when RAWG is not usable), so a RAWG failure never holds back SteamGridDB art (item 3, K6, 3b; AC 5,
    AC 6);
  - games with a cover they keep are settled in one `UPDATE` with no request;
  - every SteamGridDB write (the cover, `sgdb_id`, `sgdb_hero`) is dropped, its file deleted, unless the whole link
    stamp `(generation, link_rule, rawg_id)` is unchanged since it was read before the request (item 1); a game with
    no `online` row reads `(0, null, null)`. The pass's own link write changes the stamp, so a lookup begun before it
    is dropped and asked again under the link;
  - the cover write: `SET cover, cover_is_icon = 0, cover_from_sgdb = 1 WHERE id = $id AND cover IS $seen`; 0 rows
    deletes the file; a replaced icon or stand-in file is deleted after the lock;
  - after each cover, `Changed` and `OnlineDataChanged([id])`, outside `_gate`;
  - `CountPending(SteamGridDb)` counts what this step would ask; 0 when stopped.
- **The picture-candidate rule** (3b): a candidate counts as failed only when its whole body arrived with a 200 and
  `Pictures.Check` rejected it or it was over the 16 MB cap; when every candidate tried (at most 3) failed, the slot
  is a certain none (`sgdb_cover_asked = 1` for a cover, `sgdb_hero = ''` for a hero). A transport error, a timeout or
  a 5xx is class 3; any other non-200 is class 2; a failed WIC factory is class 2.
- `Pictures.cs:33-34`: a failed `CoCreateInstance` throws `InvalidOperationException` instead of the decoder's
  `COMException`, so the step can tell it apart. Today's callers (`Library.cs:789`, `:801`, `:967`, `:1064`) catch
  any exception and are unchanged.
- **Cover writers** (R1), each setting `cover_is_icon` and `cover_from_sgdb` in the same `UPDATE` and deciding from the
  row under the same `_gate` hold, as design "Who writes `games.cover`" gives them:
  - `AddManualGame` (`Library.cs:648-657`): conditional on `cover IS NULL`; if 0 rows, a picture the player gave wins
    (the SteamGridDB file is deleted) and an icon gives way (the icon file is deleted); the pass is triggered after
    `:657` (ticket 06);
  - `EditManualGame` (`Library.cs:696-713`): "changed" is decided from the caller's snapshot, `coverImage == null`
    with an icon **or no cover** counting as unchanged (N14); unchanged leaves the cover columns alone except an icon
    whose executable changed (`WHERE cover IS $coverWas`); changed writes `cover_from_sgdb = 0` and deletes the old
    file after the lock;
  - `GetCover` (`Library.cs:939`): `WHERE id = $id AND (cover IS NULL OR cover_from_sgdb = 1)`, `cover_from_sgdb = 0`;
    a replaced stand-in's file deleted after the lock;
  - the `GetCovers` selection (`Library.cs:903`): `source = $source AND (cover IS NULL OR cover_from_sgdb = 1)`,
    parenthesised.
- **Heroes** (`GetHeroAsync`, `Library.cs:981-1026`; its doc comment `:972-980` updated): the order of design "Hero
  order":
  - a Steam game: its own saved file, Steam's cache, a saved SteamGridDB hero, Steam's CDN unless it failed this run,
    and SteamGridDB `/heroes/steam/{key}` **only after a CDN 404** (R6; SteamGridDB usable, `sgdb_hero IS NULL`); a
    timeout or any other CDN failure returns null for the run and asks SteamGridDB nothing;
  - a game added by hand: the manual `return null` at `:990-992` becomes a lookup of the source and the online row:
    a saved SteamGridDB hero (`''` → null); **with `link_rule IS NULL`, RAWG usable, RAWG not stopped in this start
    and `failed_runs = 0`, the game joins the priority set, a pass is started, and null is returned** (K6, 3b); a
    game skipped for this start does not rejoin the priority set (ticket 06); else SteamGridDB by the link, or by the
    game's own name while the link is undecided, written under the stamp;
  - `DownloadHero` (`Library.cs:1055-1097`) tells a 404 (`HttpRequestException { StatusCode: NotFound }`) from other
    failures; both stay in `_heroFailures` for the run; only the 404 opens the SteamGridDB step;
  - SteamGridDB heroes are written to `heroes/{id}-{guid}{ext}` through the same temp-and-move writer, named by
    `online.sgdb_hero`, with deletes tolerant of a file the page still holds open; one fetch per game through
    `_heroDownloads` keyed `game-{id}`.
- `Library.cs:726-744`: `RemoveManualGame` deletes the game's SteamGridDB hero file.
- **Log lines**: `Online: SteamGridDB gave … cover(s) from cdn2.steamgriddb.com; … game(s) have none.`;
  `Online: SteamGridDB stopped for this run: the key was refused (401 from www.steamgriddb.com /api/v2/…).`; and one
  line per pick naming the picked candidate's score and the highest score among its candidates, in the same style
  (gate 09 checks the ordering from it; the plan names the check but not the line).
- The never-throw contract (R7) holds for every new path.

## Acceptance criteria

- [ ] `SteamGridDbTests.cs`:
  - **AC 5/7/20 without RAWG:** a hand-added game with its icon gets a 600×900 static cover by name;
  - **AC 5 with a refused RAWG key (item 3):** the RAWG key stored but `Refused`, and a SteamGridDB key: a hand-added
    game gets a cover by its own name, and nothing goes to RAWG;
  - **by app id:** a Steam game by its own app id (C11);
  - **following the link:** a hand-added game by its entry's name without the year ("DOOM (2016)" → `doom`); with RAWG
    usable and the link undecided, nothing is asked (K6);
  - **K7:** a game named "AC/DC Live" sends `/search/autocomplete/ac%20dc%20live`: no `%2F` and no `/` in the term;
  - **AC 9/S6:** every filter in the query; flagged items, other mimes and other hosts dropped before the max score;
    ties keep order;
  - **AC 10:** a picture that arrives whole with a 200 and is rejected by `Pictures.Check`, or is over the cap → the
    next candidate, at most 3, then none;
  - **picture condition (3b):** a candidate that times out, answers 503, or answers 403 or 404 is not counted as
    failed: nothing is stored, `sgdb_cover_asked` stays 0, and the game is asked again at the next start;
  - **AC 16:** a reopened library asks nothing;
  - **stand-in:** Steam's own cover replaces a SteamGridDB stand-in and clears the flag; the stand-in file goes;
  - **order:** a Steam game waits for its covers to settle;
  - **AC 4:** without the key nothing goes to its hosts.
- [ ] `CoverOriginTests.cs`:
  - **R1:** a cover landing between a page snapshot and a rename (`EditManualGame` with the snapshot's icon)
    survives; a picture given at add wins over a SteamGridDB cover that landed first, whose file goes; an icon given at
    add gives way to it; a changed cover written by the player clears `cover_from_sgdb`;
  - **the stamp check:** a SteamGridDB download whose game's stamp changed while it was in flight (an `internal`
    seam; Link lands in ticket 11) is not written and its file is deleted, even with an unchanged icon cover. The
    plan's public-call case, "relink during a SteamGridDB fetch", is written in ticket 11;
  - **R3:** a removed game's cover file is not left behind;
  - **source rule:** a test reads `Library.cs` and `Library.Online.cs`, takes each whole SQL string (a statement may
    span lines, as `:705-706` does), and fails if any `UPDATE games SET` that names `cover` does not also name
    `cover_from_sgdb` (N14).
- [ ] `HeroTests.cs`:
  - **AC 8:** a hand-added game gets SteamGridDB's hero, 1920×620 preferred;
  - **R6:** a Steam game asks SteamGridDB after a CDN 404, and not after a CDN timeout (null, asked again next start);
  - **K6:** an undecided link returns null without a request; after the pass writes, `OnlineDataChanged` names the
    game and the next call fetches by the link;
  - **remembered:** "none" survives reopen;
  - **clean-up:** removing a hand-added game deletes its hero file; a file still open is left for later without an
    exception;
  - **shared fetch:** concurrent calls share one fetch (extends `:40-51`).
  - The plan's "C9: after Unlink, null with no request" is written in ticket 11.
- [ ] `PassTests.cs`: **R7** for a SteamGridDB download and for `GetHeroAsync`: `Dispose` while `FakeWeb` holds the
      request, then release: no exception, no log line after `Dispose`, no crash marker, nothing unobserved. **K1**
      now with the real SteamGridDB step. **N2** stays true with the cover step.
- [ ] The fetched-once cases for SteamGridDB:
  - **never final:** a game whose SteamGridDB answer cannot be read → skipped for the start, `failed_runs = 1`, no
    "none" stored, asked after the others at the next start;
  - **RAWG's failure does not block SteamGridDB art (3b):** a 400 to every RAWG request and a working SteamGridDB key,
    across two starts, 20 hand-added games: in each start every hand-added game without a cover gets one by its own
    name (`/search/autocomplete/` with its normalised name), and no game is settled in RAWG (`link_rule` stays null).
    Its page's hero, asked while RAWG is stopped, is fetched by name, not held back;
  - **certain none:** a 404 or an empty list is stored at once and never asked again;
  - **hero fallback (R6):** 404 vs timeout, as above.
- [ ] Every log line above is asserted by substring in a test; no key appears in any.
- [ ] `dotnet test` passes.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- After this ticket comes 10, and then gate 09, the author's live check of both keys.
- Nothing in the App asks for a hand-added game's hero before ticket 12 (`GamePage.xaml.cs:210`).
- Ticket 06's Comments, "For later tickets", say what the hero rule calls, and that the priority set is served only
  between RAWG's chunks: a page that starts waiting while covers are fetched waits for that step to end. Serve it
  between covers too if it costs little.
- Line numbers date from `89950c2`; find the code by name if they moved.
