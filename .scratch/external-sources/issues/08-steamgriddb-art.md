# 08 — Core: SteamGridDB covers and heroes

Status: done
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

- [x] `SteamGridDbTests.cs`:
  - **AC 5/7/20 without RAWG:** a hand-added game with its icon gets a 600×900 static cover by name;

    *(`A_game_added_by_hand_gets_a_cover_by_its_name_in_place_of_its_icon_…`: its three requests whole, the key in the
    API's header alone, the icon's file gone.)*
  - **AC 5 with a refused RAWG key (item 3):** the RAWG key stored but `Refused`, and a SteamGridDB key: a hand-added
    game gets a cover by its own name, and nothing goes to RAWG;

    *(`With_a_RAWG_key_that_was_refused_…`.)*
  - **by app id:** a Steam game by its own app id (C11);

    *(`A_Steam_game_gets_its_cover_by_its_own_app_id_without_a_search`, also for one that has Steam's own facts, which
    stay.)*
  - **following the link:** a hand-added game by its entry's name without the year ("DOOM (2016)" → `doom`); with RAWG
    usable and the link undecided, nothing is asked (K6);

    *(`The_cover_of_a_linked_game_follows_…`, for a game whose own name is another;
    `While_a_games_link_may_still_come_…`; `A_game_found_by_its_own_name_is_looked_for_anew_once_it_is_linked`.)*
  - **K7:** a game named "AC/DC Live" sends `/search/autocomplete/ac%20dc%20live`: no `%2F` and no `/` in the term;

    *(`A_name_with_signs_of_an_address_…`, which has a name with `?`, `#`, `&`, `%` and `é` too.)*
  - **AC 9/S6:** every filter in the query; flagged items, other mimes and other hosts dropped before the max score;
    ties keep order;

    *(The query whole in the first test; `Pictures_that_are_flagged_of_another_format_or_elsewhere_…`, where each of the
    seven to be passed over has a higher score, and two share the best of the rest.)*
  - **AC 10:** a picture that arrives whole with a 200 and is rejected by `Pictures.Check`, or is over the cap → the
    next candidate, at most 3, then none;

    *(`A_picture_that_cannot_be_shown_or_is_over_the_cap_…`: one game takes its third, another has none after three of
    four.)*
  - **picture condition (3b):** a candidate that times out, answers 503, or answers 403 or 404 is not counted as
    failed: nothing is stored, `sgdb_cover_asked` stays 0, and the game is asked again at the next start;

    *(`A_picture_that_did_not_come_or_that_nothing_could_judge_…`: these four, a 302 and a failed WIC factory.)*
  - **AC 16:** a reopened library asks nothing;

    *(`A_library_whose_covers_are_all_settled_…`; `NothingMoreIsAsked` closes the tests of every kind of "none" too.)*
  - **stand-in:** Steam's own cover replaces a SteamGridDB stand-in and clears the flag; the stand-in file goes;

    *(`Steams_own_cover_takes_the_place_of_SteamGridDBs_…`, its `.tint` too.)*
  - **order:** a Steam game waits for its covers to settle;

    *(`A_Steam_game_waits_until_Steams_own_covers_are_settled_in_this_run`;
    `A_Steam_game_is_not_asked_about_while_a_later_refresh_…`.)*
  - **AC 4:** without the key nothing goes to its hosts.

    *(`Without_its_key_SteamGridDB_is_sent_nothing`, with a game of each kind and a working RAWG key.)*
- [x] `CoverOriginTests.cs`:
  - **R1:** a cover landing between a page snapshot and a rename (`EditManualGame` with the snapshot's icon)
    survives; a picture given at add wins over a SteamGridDB cover that landed first, whose file goes; an icon given at
    add gives way to it; a changed cover written by the player clears `cover_from_sgdb`;

    *(`A_cover_that_arrives_while_a_page_shows_the_icon_or_no_cover_…`, `A_picture_given_when_adding_wins_…`,
    `An_icon_given_when_adding_gives_way_…`, `A_cover_the_player_changes_is_theirs_…`. Each lists the files in `covers`
    at its end. And the other way round: `A_cover_the_player_chooses_while_a_picture_is_on_its_way_…`.)*
  - **the stamp check:** a SteamGridDB download whose game's stamp changed while it was in flight (an `internal`
    seam; Link lands in ticket 11) is not written and its file is deleted, even with an unchanged icon cover. The
    plan's public-call case, "relink during a SteamGridDB fetch", is written in ticket 11;

    *(`A_picture_on_its_way_when_its_games_link_changes_…`, each of the stamp's three values alone;
    `A_search_begun_before_…`, for a game that had no row. The row is changed in the database while the request is held,
    as in ticket 05. The file is not written at all then: the stamp is looked at first.)*
  - **R3:** a removed game's cover file is not left behind;

    *(`A_picture_for_a_game_that_was_removed_…`, also when the next game added got the removed one's id.)*
  - **source rule:** a test reads `Library.cs` and `Library.Online.cs`, takes each whole SQL string (a statement may
    span lines, as `:705-706` does), and fails if any `UPDATE games SET` that names `cover` does not also name
    `cover_from_sgdb` (N14).

    *(`Every_statement_that_sets_a_games_cover_…`. It finds two such statements, so a pattern that finds none fails
    it.)*
- [x] `HeroTests.cs`:
  - **AC 8:** a hand-added game gets SteamGridDB's hero, 1920×620 preferred;

    *(`A_game_added_by_hand_gets_the_best_hero_art_of_the_usual_size_…`: one of 3840×1240 has the highest score.)*
  - **R6:** a Steam game asks SteamGridDB after a CDN 404, and not after a CDN timeout (null, asked again next start);

    *(`A_Steam_game_gets_SteamGridDBs_hero_art_by_its_app_id_…`;
    `A_Steam_game_whose_hero_art_did_not_come_for_another_reason_…`, a 503, a 403 and something that is no picture
    too.)*
  - **K6:** an undecided link returns null without a request; after the pass writes, `OnlineDataChanged` names the
    game and the next call fetches by the link;

    *(`While_a_games_link_may_come_its_hero_art_waits_…`: the last of 25 games is looked for first, and alone;
    `A_page_that_waits_for_a_link_while_no_pass_runs_has_one_started`.)*
  - **remembered:** "none" survives reopen;

    *(`That_SteamGridDB_has_no_hero_art_for_a_game_is_kept_…`, and one for a Steam game.)*
  - **clean-up:** removing a hand-added game deletes its hero file; a file still open is left for later without an
    exception;

    *(`Removing_a_game_deletes_its_hero_art_or_leaves_a_file_that_is_still_open`. Nothing deletes such a file later: no
    row names it any more, and pruning is one of the design's follow-ups.)*
  - **shared fetch:** concurrent calls share one fetch (extends `:40-51`).

    *(`Calls_at_the_same_time_share_one_search_of_SteamGridDB_too`, eight of them.)*
  - The plan's "C9: after Unlink, null with no request" is written in ticket 11.
- [x] `PassTests.cs`: **R7** for a SteamGridDB download and for `GetHeroAsync`: `Dispose` while `FakeWeb` holds the
      request, then release: no exception, no log line after `Dispose`, no crash marker, nothing unobserved. **K1**
      now with the real SteamGridDB step. **N2** stays true with the cover step.

  *(`Closing_the_library_while_the_pass_waits_for_SteamGridDB_…` and `…while_a_page_waits_for_its_hero_art_…`: the
  search, the list and the picture each, with a server that sees the close and with one that answers late. K1: 60 games,
  RAWG's pending count is 0 at each request to SteamGridDB. N2: each keyed source is sent one request by the pass, and
  tells once.)*
- [x] The fetched-once cases for SteamGridDB:
  - **never final:** a game whose SteamGridDB answer cannot be read → skipped for the start, `failed_runs = 1`, no
    "none" stored, asked after the others at the next start;

    *(`An_answer_that_cannot_be_used_is_never_taken_for_none_…`, 15 answers;
    `A_game_SteamGridDB_failed_at_is_asked_about_after_the_others_…`; `Three_games_in_a_row_…` for the breaker.)*
  - **RAWG's failure does not block SteamGridDB art (3b):** a 400 to every RAWG request and a working SteamGridDB key,
    across two starts, 20 hand-added games: in each start every hand-added game without a cover gets one by its own
    name (`/search/autocomplete/` with its normalised name), and no game is settled in RAWG (`link_rule` stays null).
    Its page's hero, asked while RAWG is stopped, is fetched by name, not held back;

    *(`With_RAWG_failing_at_every_request_…`, ten games added before each of the two starts; the hero in
    `HeroTests.A_page_whose_games_link_does_not_come_…`.)*
  - **certain none:** a 404 or an empty list is stored at once and never asked again;

    *(`What_SteamGridDB_certainly_does_not_have_…`: a search and a list, each empty and each a 404, and a list of
    nothing but flagged pictures and other formats.)*
  - **hero fallback (R6):** 404 vs timeout, as above.
- [x] Every log line above is asserted by substring in a test; no key appears in any.

  *(`SteamGridDbTests` and `HeroTests` look for the keys in the whole log at the end of every one of their tests.)*
- [x] `dotnet test` passes.

  *(`dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`: 670 passed, 0 failed, 0
  skipped (559 on `main` before).)*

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

## Comments

### What was done

- **`SteamGridDb.cs`** (new): the requests, the reading of the answers, the pick of the game and the order of its
  pictures.
- **`Library.Online.cs`**: the cover step (`FillCoversAsync`); `FindArtAsync`, which finds a cover or hero art of a game
  for the step and for a page alike; `KeepCover`, which writes a cover; `FindHeroAsync`, for a page.
- **`Library.cs`**: `PutCover`, through which every writer of `games.cover` goes but the one that takes schema 9 away;
  `GetHeroAsync` in the order of "Hero order"; `RemoveManualGame` deletes the hero art too.
- **`Online.cs`**: the reading of JSON that RAWG's answers had, shared now; `Forget`, for a game that is removed.
  **`Pictures.cs`**: an imaging component that does not start throws `InvalidOperationException`.
- **Tests**: `SteamGridDbTests.cs` and `CoverOriginTests.cs` are new; `HeroTests.cs` and `PassTests.cs` have the cases
  of this ticket; `FakeWeb.AnswerSteamGridDb` answers from made-up records, as `AnswerRawg` does.
- Commits on `external-sources/08-steamgriddb-art`: `e7a2886` the reading of JSON and the imaging component; `1a73e11`
  the writers of covers; `11d8968` the cover step; `80cba36` the heroes; `2da7f20` more tests; then this docs commit.

### A rule broken, and put right

"The author's own Steam is never read" did not hold in two test runs on 2026-12-15. The first version of `GetHeroAsync`
asked where Steam is for every game, and `PassTests` opened its library without a Steam folder. So its six hero cases
looked the path of the author's Steam up in the registry, twelve times in all. The path was not used, shown or logged,
and nothing in that folder was opened. Now only a Steam game's page asks for the folder, and `PassTests` and
`CoverOriginTests` open their libraries with a made-up one.

### Decisions

Those the design left open are in it now (Changelog, "2026-12-15, ticket 08").
- **A list that loses all its pictures is a "none" only when they were flagged or of another format.** Pictures that are
  all on another host, or that cannot be read, say nothing about the game: class 2. Otherwise a CDN that moves would
  settle a whole library as having no covers.
- **`failed_runs` counts for both sources.** One start adds one, whichever failed. A cover found puts it back to 0, but
  not for a game RAWG has still to be asked about: there the count is RAWG's, and it keeps the game's place after the
  others.
- **A link clears `sgdb_id`.** It was found by the game's own name. Art that was found by that name, or settled as none,
  stays: it was fetched once, and Refresh data (ticket 11) asks again.
- **A page whose game will get no link in this run is told so** by `OnlineDataChanged`. The design only had the case
  where a link comes; without this the page would wait until it was opened again. Waiting pages are served between
  covers too.
- **Hero art that failed is its page's alone.** It is remembered for the run, and changes neither `failed_runs` nor the
  skip set nor the breaker. A refused key or a stopped source is no failure of the game, so a new key brings the hero
  art in the same run.
- **SteamGridDB's writes check `source_key` beside the stamp.** SQLite gives the id of the last game, once it is
  removed, to the next one added, and both have the stamp `(0, null, null)`.
- **A redirected picture does not stop the source**, as the picture-candidate rule has it ("any other non-200 is class
  2"); a redirected API answer does, as before.
- **A picture the disk does not take is class 2**: the other games go on.
- **A game without a cover takes the icon of its new executable**, as one with an icon does. Both are the launcher's
  choice and not the player's.

### That the tests can fail

Each rule was broken once in a copy outside the repository, and the tests of SteamGridDB, the covers' origin, the
heroes, the pass and the matching run against it: 72 rules, 71 noticed. Those that matter most:

| Broken | What failed |
|---|---|
| a cover is written whatever the game has by then | `A_cover_the_player_chooses_while_a_picture_is_on_its_way_…` |
| a file that was replaced or not kept stays: in the pass; when adding; when editing; with Steam's own cover | 6 cases; 3; 3; 1 |
| a 403 or 404 on a picture counts as one that cannot be shown; so does one nothing could judge | `A_picture_that_did_not_come_…`, and for the first `Hero_art_that_SteamGridDB_did_not_send_…` too |
| an answer that cannot be read counts as none; so do pictures that are all on another host | 17 cases; `An_answer_that_cannot_be_used_…` |
| the stamp is not read again before a cover, or before hero art, is written | 5 cases; `Hero_art_on_its_way_when_its_games_link_changes_…` |
| the id alone says which game it is | `A_picture_for_a_game_that_was_removed_…` |
| a game RAWG failed at still waits for its link; so does one RAWG cannot be asked about at all | `A_game_RAWG_failed_at_…`; 79 cases |
| pending goes by whether the `online` row is there | 43 cases |
| any failure of Steam's CDN opens SteamGridDB | `A_Steam_game_whose_hero_art_did_not_come_for_another_reason_…` |
| a picture's request carries the key | `A_game_added_by_hand_gets_a_cover_by_its_name_…` |

The one not noticed: the pass writes a cover without asking whether the library is closed. It comes to the same, since
the closed database refuses, and the pass ends without a word.

Six tests came from this: a game linked after it was looked for by its own name; a Steam game whose own cover is on its
way again; a start at which both sources fail; a page that waits while no pass runs; an id given again after hero art
failed; and a library closed while it looks at a picture that came. The last also notices what ticket 16's tests could
not: a line of the pass written to the log after a close.

### For later tickets

- **10**:
  - `PassTests.NothingUnobserved(test)` around the case and `NothingAfterTheClose(logAtClose)` at its end are R7 as the
    closing tests there have it.
  - A test that opens a library and asks for hero art, or refreshes with the real integration, gives `steamFolder:`.
    Without one, `SteamFolder` goes to the registry.
  - `Fetched(name, fetch)` is how one request serves everyone who asks meanwhile, and how a failure is remembered for
    the run; it is heroes' own, with `_heroDownloads` and `_heroFailures`.
- **11**:
  - The cover write of `ClearLinkData` is `PutCover(id, icon, isIcon: icon is not null, fromSgdb: false, when: "cover IS
    $seen", sgdbFile)`. It returns the file to delete after the lock, the icon's own when it was not written.
  - `SetArt(id, "sgdb_hero", "")` settles a hero as none; `sgdb_cover_asked = 1` does so for a cover. NULL and 0 ask
    again, 0 also for a cover that came from SteamGridDB, which stays until another takes its place. The file of a hero
    is deleted with `DeletePicture(Path.Combine(_heroes, name))`, after the lock.
  - One game's cover outside the pass: `FindArtAsync(game, hero: false, interactive: true)`, then `KeepCover(game, art)`
    when that `Came` to `Found` or `None`, with `game` from `ArtOf(id)`, read after the stamp was bumped.
  - `_heroFailures` remembers `game-{id}` for the run: Link and Refresh data have to take it out, or the page gets
    nothing until the next start. For a Steam game it remembers the Steam key too: `true` after a 404 of Steam's CDN,
    `false` after any other failure.
  - Bumping `generation` is enough to drop what is in flight; `FindHeroAsync` then looks again by the new link by
    itself.
  - A link written before its entry's name is known has `rawg_name` NULL, and art then goes by the game's own name:
    write the two together, or fetch the art after the details.
  - **RAWG's writes do not check `source_key`.** `Write` compares the stamp alone, so an answer about a game that was
    removed meanwhile can reach the next game added, if that got its id: it would be linked to the wrong entry. That gap
    is ticket 16's and older, and is left as it is; `IsStill` is what closes it here.
- **12**:
  - `GetHeroAsync` returns null for three reasons: there is none, it failed, or the link may still come.
    `OnlineDataChanged` names the game after the last, and once its hero art was fetched. Asking again each time it does
    comes to an end by itself: what is saved, settled or failed raises nothing.
  - Two answers may be on their way to one page: the latest question counts.
- **14**:
  - `CountPending(OnlineSource.SteamGridDb)` is 0 while Steam's covers are not settled in this run, and leaves out games
    that wait for a link: it can rise before it falls.
  - `PendingCovers` reads every pending game again before each cover, under `_gate`: 1 ms for 1,000 games and 5 ms for
    5,000 (of 200 readings the longest took 11), in a Release build on this machine. If that shows in the `genre-` pass,
    stop at the first row that may be asked about.
  - `FakeWeb.Sgdb` has the shapes a made-up SteamGridDB answers with. A picture has to be one Windows can decode, or
    three of them settle the game as having none.
- **09**, in `logs\`:
  - Each cover: `Online: "DOOM" has a cover from SteamGridDB (/api/v2/grids/game/…): score …, the highest of its …
    candidate(s) of 600x900 is ….` The two scores are the same, unless a line before it says that a picture `cannot be
    shown`.
  - Once the pass ends: `Online: SteamGridDB gave … cover(s) from cdn2.steamgriddb.com; … game(s) have none.` All four
    games added by hand are asked about, `Character Map (test)` too, since it has an icon.
  - Another host would show as `not on its own hosts: https://…`, in a line about refused pictures or about an answer
    that could not be read; a redirect as `(302 from cdn2.steamgriddb.com …)`.
  - Runs of 32 hexadecimal digits with `.png` or `.jpg` after them are file names, ours or SteamGridDB's, and no keys.

### Not verified

- No real answer of SteamGridDB was seen. Their shapes are from design "Service Facts", and that its pictures are on
  `cdn2.steamgriddb.com` alone is from there too: gate 09.
- The app was not run. A file that a page holds open is a file the test holds open.
