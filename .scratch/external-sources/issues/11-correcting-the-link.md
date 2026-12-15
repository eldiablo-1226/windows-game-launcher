# 11 — Core: correcting the link

Status: done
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

- [x] `LinkTests.cs`:
  - **search:** results with release years; nothing asked while RAWG is not usable;

    *(`A_search_finds_RAWGs_games_in_its_order_…`, also two at once with one request;
    `Without_a_key_that_may_be_used_…`, the key missing, refused and unreadable;
    `A_search_for_a_name_with_nothing_to_search_by_…`.)*
  - **AC 21/22, relink:** RAWG data, genres and SteamGridDB art replaced; player art and the name kept; the same entry
    again keeps the art;

    *(`A_game_the_player_links_has_the_data_and_the_art_of_the_game_they_chose_…`: the list of requests whole, and no
    file of the old art left. `Art_that_was_found_by_the_games_own_name_goes_too_…`,
    `The_players_own_cover_stays_through_every_command_…`, `The_entry_a_game_is_linked_to_already_keeps_its_art_…`.)*
  - **C21, all or nothing:** details that time out, answer 404 or cannot be read: `LinkAsync` is false, and link, data,
    art and files are as they were; a link the pass wrote while the details were on their way gives way to the player's;

    *(`When_RAWG_does_not_say_what_it_has_on_the_game_chosen_nothing_changes`: six ways to fail, every table about games
    and every file compared before and after. `A_link_that_cannot_be_written_whole_…`: nor does a write that fails
    halfway leave anything. `A_link_the_pass_wrote_while_the_chosen_games_data_was_on_its_way_gives_way_…`.)*
  - **C21, a stopped source:** after a timeout of the pass, the search, Link and Refresh data are sent all the same, and
    a page's hero is not; with a refused key nothing is sent; three commands that fail stop nothing;

    *(`After_a_timeout_of_the_pass_the_players_commands_are_sent_all_the_same_…`: all three sources stopped, a page's
    store text too. `Without_a_key_that_may_be_used_…`. `Commands_that_fail_count_nowhere_…`: twelve commands in a row,
    five ways to fail. `A_command_whose_key_is_refused_or_that_is_asked_for_fewer_requests_stops_its_source`.)*
  - **Unlink:** link data cleared, the game's icon back, cover and hero settled to none (C9), no later pass undoes it;

    *(`An_unlinked_game_has_its_icon_again_…`: a pass, a new start and its pass send nothing; Link works after it.
    `An_unlinked_game_whose_executable_has_no_icon_has_no_cover`.)*
  - **C14:** Link and Unlink on a Steam game: false, nothing sent, nothing changed;

    *(`A_Steam_game_has_no_link_and_neither_Link_nor_Unlink_sends_or_changes_anything`.)*
  - **AC 17/C8:** Refresh data sends only that game's requests: RAWG and SteamGridDB for a game added by hand,
    SteamGridDB and the store for a Steam game, whose genres, developer and date stay; a player link is kept (C5); an
    automatic one matched again;

    *(`Refresh_data_matches_a_game_with_an_automatic_link_again_…` and
    `Refresh_data_on_a_Steam_game_asks_the_store_in_the_pages_language_…` compare the list of requests whole, with other
    games in the library; `Refresh_data_keeps_a_link_the_player_chose_…`;
    `Refresh_data_leaves_a_Steam_games_cover_to_the_pass_until_Steams_own_are_settled`.)*
  - **Refresh data leaves no less than there was:** with every source failing, and with every source answering "none",
    the cover, the hero, the store text and a player's link with its data stay, and only the failures return false; an
    automatic link that comes to another entry, or to none, takes its art with it;

    *(`Refresh_data_that_gets_no_answer_takes_nothing_away_and_says_so`, five ways to fail;
    `Refresh_data_that_is_told_there_is_none_…`, a 404 and an empty list both;
    `An_automatic_link_that_comes_to_another_entry_or_to_none_…`.)*
  - **C20:** Refresh data on a game the player unlinked sends nothing and changes nothing;

    *(`Refresh_data_on_a_game_the_player_unlinked_…`. It returns true: no source was to be asked.)*
  - **whole stamp (item 1):** Refresh data on a player's link writes the new summary, genres and date (the one-game
    step reads the bumped stamp); a stale automatic write that lands after a relink is dropped;

    *(`Refresh_data_keeps_a_link_the_player_chose_and_writes_what_RAWG_has_on_that_game_now`;
    `An_answer_of_the_pass_that_is_written_after_the_player_linked_the_game_is_dropped`;
    `An_unlink_while_Refresh_data_waits_for_an_answer_stands_…`.)*
  - **S7:** `ClearLinkData` leaves bookkeeping, clears link data and art data;

    *(`Every_column_that_came_with_a_link_is_cleared_…`: every column of `online` starts with a value no command writes,
    and the lists are those `SchemaTests` holds the table to, so a column added later cannot be forgotten here.)*
  - **K5:** Link, Unlink and Refresh data raise `OnlineDataChanged([id])`.

    *(`Each_command_names_its_game_and_no_other_once_it_is_written_and_the_lock_let_go`.)*
- [x] The cases of tickets 16 and 08 that need these calls:
  - `RawgTests` **R2:** Refresh data on an automatic link during its chunk: the stale answer is not written;

    *(`What_a_command_wrote_of_a_game_while_its_chunk_was_asked_about_stays_…`, the case of Refresh data.)*
  - `RawgTests` **whole stamp, missing row (item 1):** a pass chunk is in flight for a game with no `online` row
    (stamp `(0, null, null)`); the player links it meanwhile; the automatic answer is dropped, and the player's link
    and its data stay;

    *(The same test, the case of Link. It makes sure first that there is no row.)*
  - `CoverOriginTests` **R2:** relink during a SteamGridDB fetch with an unchanged (icon) cover: the old download is
    not written and its file is deleted; the new link's cover is fetched;

    *(`A_picture_on_its_way_when_the_player_links_its_game_is_dropped_…`: `covers` holds the new cover alone at the end.
    As since ticket 08, the old picture does not become a file at all: the stamp is looked at first.)*
  - `HeroTests` **C9:** after Unlink, null with no request;

    *(`A_game_the_player_unlinked_has_no_hero_art_any_more_…`, in the next run neither.)*
  - fetched-once **never final:** a Refresh data (new generation) puts `failed_runs` back to 0.

    *(`RawgTests.Refresh_data_counts_a_games_failed_starts_from_none_again_…`.)*
- [x] `RawgTests`, **an id given again:** a game is removed while RAWG is asked about it, and the next one added gets
      its id: neither the late answer nor a late failure is written to it, and it is asked about by its own name.

      *(`The_next_game_to_get_the_id_of_one_removed_while_RAWG_was_asked_about_it_gets_neither_…`, a case for each.)*
- [x] `OnlineFlowTests.cs` (real SQLite in a temp folder; 30 Steam and 10 hand-added games; a fake world):
  1. **no keys (AC 4, C1, N4):** a refresh, then for one Steam and one hand-added game `GetInfo`, `GetHeroAsync` and
     `GetSteamDescriptionAsync`, with a handler that fails any RAWG or SteamGridDB host: only Valve's hosts are asked,
     and the Steam game has its genres;
  2. keys set → `StartOnlineSources` → genres filter the grid;
  3. a hand-added game gets a SteamGridDB cover and hero after its link;
  4. relink, unlink, Refresh data;
  5. `Dispose`, reopen, refresh, every page lookup → zero requests (AC 16);
  6. after 401s, timeouts and a `RecordCrash` (`Library.cs:439-450`), every file under the data folder is scanned for
     both keys in UTF-8 and UTF-16LE: none is found (AC 3).

    *(`A_library_gets_all_there_is_from_the_first_start_with_keys_on_…` is 1 to 5 in one library;
    `No_file_holds_a_key_after_refused_keys_timeouts_and_a_crash` is 6, and the first is scanned too. In 5, nothing goes
    to RAWG, SteamGridDB or the store. Valve's CDN is asked again for the three covers Steam does not have, as at every
    refresh: the design wants Steam's own in place of SteamGridDB's once there is one ("Risks and Mitigations").)*
- [x] `PassTests.cs`: **R7** for `SearchRawgAsync`, `LinkAsync` and `RefreshDataAsync`: `Dispose` while `FakeWeb`
      holds the request, then release: no exception, no log line after `Dispose`, no crash marker, nothing unobserved.
      `Unlink` after `Dispose` returns `false` quietly.

      *(`Closing_the_library_while_a_command_of_the_players_waits_…`: each command held at a request to each source it
      asks, once ended by the close and once answered after it, 12 cases; no event and no file either.
      `Closing_the_library_as_RAWGs_answer_to_a_command_has_come_…`; `A_closed_library_takes_no_command_…`.)*
- [x] `dotnet test` passes. 822, 86 of them new.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- The page's commands (ticket 12) and the link dialog (ticket 13) call these.
- Line numbers date from `89950c2`; find the code by name if they moved.

## Comments

2026-12-15.

### What was done

- **`Library.Online.cs`**, "Correcting the link": the four calls. `Relink` writes a link for a command, all of it or
  nothing; `ClearLinkData` takes the old one away; `RenewLinkAsync` and `RenewArtAsync` are what Refresh data asks of
  RAWG and of SteamGridDB, and Link uses the second; `BeginCommand` moves the generation on and forgets the run's
  failures.
- **What the commands share with the pass and the pages.** `AskAsync` has `command`: such a request goes to a stopped
  source too. `FindEntryAsync` is the search and the details that were in `MatchAsync`, which keeps what only the pass
  does, the counting. `KeepHeroArt` was a part of `FindHeroAsync`. `FindDescriptionAsync` can ask `again`.
- **RAWG's writes check `source_key`**: `Write` asks `IsStill`, as SteamGridDB's do, and the RAWG step reads the same
  rows (`ArtGame`). `PendingGame` and `StampOf` are gone. A game is skipped for the run, and its failure counted, under
  the same check, so the next game with its id starts afresh.
- **`Library.cs`**: `Fetched` serves the dialog's searches too. `RemoveManualGame` forgets a game's failures by the
  commands' method (`ForgetFailures`). The notes of `SaveCover`, which Unlink and Link call now, are not written once
  the library is closed.
- **Tests**: `LinkTests.cs` and `OnlineFlowTests.cs` are new; `RawgTests.cs`, `CoverOriginTests.cs`, `HeroTests.cs` and
  `PassTests.cs` have the cases of this ticket; `SchemaTests.cs` shares its lists of `online`'s columns.
- Commits on `external-sources/11-correcting-the-link`: `82e666b` the `source_key` of RAWG's writes; `51a5444` the four
  calls; `2bba617`, `477555b`, `a03eeab` and `6ab1a82` more tests; then this docs commit.

### A rule broken

"Verification is exactly `dotnet test …`": the test project was also built once by itself, with `dotnet build` and the
same arguments. It wrote into `bin` and `obj` only.

### Decisions

Those the design left open or had otherwise are in it now (Changelog, "2026-12-15, ticket 11").
- **What a command writes while another about the same game still waits stands**, and the one that waits comes to
  nothing: Link returns false, and what Refresh data still gets is dropped. So of two Links at once the first to be
  written wins, where the design had the later one go over the earlier: both need the generation from before they asked,
  and the first to write moves it on. It shows only where two commands overlap, which a page that takes one at a time
  does not let happen.
- **A link stands without a cover.** `LinkAsync` is true then, the log says why there is none, and the next pass asks.
- **What makes Refresh data false**: a source that did not answer, or whose saved key cannot be used. A source without a
  key is not one it is for. What the others said is written all the same.
- **After no answer about the cover, the hero art is not asked for**; after an answer that cannot be used, it is.
- **Refresh data's request to the store is its own**, beside one a page may have on its way. Sharing the page's could
  give back the kept text. A failure of it is not remembered, or the page would no longer get what is kept.
- **A refused key that a command finds at a source that had stopped is kept as refused.** Otherwise each further command
  would send it again (C10). The player gets no second notice.
- **The dialog's searches share their requests through `Fetched`**, not through a map in `Online` as D6 had it: it does
  just that, and a second one would be a copy.
- **Refresh data raises `OnlineDataChanged` once more at its end**, whatever came of it: the failures the run remembered
  are gone, so its page may ask again.

### That the tests can fail

Each rule was broken once in a copy outside the repository, and the tests of links, RAWG, SteamGridDB, covers, heroes,
the store, the pass and the whole flow run against it: 52 rules, 48 noticed. The other four had no test, and have one
now, which notices. Those that matter most:

| Broken | What failed |
|---|---|
| a link is written with nothing behind it; the generation moves on before RAWG has answered | `When_RAWG_does_not_say_what_it_has_…`, all 6 cases, among 17 and 10 |
| the write is no transaction; the old files go though it failed | `A_link_that_cannot_be_written_whole_…`, both cases |
| Link asks for the whole stamp | `A_link_the_pass_wrote_while_…_gives_way_to_the_players` |
| Link does not look at the generation; nor at `source_key` | `A_game_unlinked_or_removed_while_…`, a case for each |
| RAWG's writes look at the stamp alone, as before this ticket | `The_next_game_to_get_the_id_of_one_removed_…`, both cases |
| what Refresh data gets is written under the stamp from before it moved the generation on | 29 cases |
| the generation moves on only after the answers | `What_a_command_wrote_of_a_game_while_its_chunk_…`, `Refresh_data_counts_a_games_failed_starts_…` |
| SteamGridDB is asked though another command came meanwhile | `An_unlink_while_Refresh_data_waits_…` |
| an answer of "none" is written over hero art, or over the store's text | `Refresh_data_that_is_told_there_is_none_…` |
| Refresh data clears what there is before it asks | 16 cases, all of `Refresh_data_that_gets_no_answer_…` among them |
| a changed link keeps the old art; the same link loses it | 18 cases; `The_entry_a_game_is_linked_to_already_…` and 2 more |
| "none before" counts as the same entry | `Art_that_was_found_by_the_games_own_name_…`, and an unlinked game that is linked again |
| the player's own cover goes with a link | `The_players_own_cover_stays_…` |
| a stopped source is sent no command; it is sent what a page asks for, too | `After_a_timeout_of_the_pass_…`, with 3 and 2 cases of others |
| a command's failure stops its source, or counts, as the pass's does | `Commands_that_fail_count_nowhere_…` |
| a refused key found at a stopped source is not kept | `A_key_a_command_finds_refused_…` |
| C5, C9, C14, C20 and S12, each alone | the test of each |
| an event under the lock; an event, or a line in the log, after the close | `Each_command_names_its_game_…`; `PassTests`, 4 and 3 cases |
| a later start asks again for a text or hero art that is kept; a key gets into the log | `OnlineFlowTests`, among 16, 17 and 17 |

The four, with the test that each has now:
- Refresh data says true though SteamGridDB alone did not answer: `Refresh_data_writes_what_one_source_says_…`;
- the run goes on remembering that Steam's own hero art failed: `A_Steam_game_whose_hero_art_did_not_come_asks_Steam_…`;
- or that the store's text did: `A_page_asks_again_for_a_text_it_did_not_get_…`;
- the slot of a cover the player gave is open again after Refresh data: `The_players_own_cover_stays_…`.

### For later tickets

- **12**:
  - Call all four off the interface thread. `Unlink` is no task: it reads the icon of the executable and writes before
    it returns. The other three read the library before their first request, and Refresh data writes to it.
  - One command at a time for a game: of two that overlap, one comes to nothing (see "Decisions"). Refresh data may take
    a while: for a game added by hand seven requests one after another as a rule, each with a time limit of its own.
  - **False does not mean that nothing changed.** Refresh data writes what the sources that did answer said. `LinkAsync`
    and `Unlink` change nothing when they return false.
  - False without a word in the log: a game that is no longer in the library, and Link or Unlink on a Steam game. True
    without an event: Refresh data on a game the player unlinked, which its page does not offer (C20).
  - **The bar's text for a refused or unreadable key has to look at both keys.** The texts of the link dialog name
    RAWG's. Refresh data asks SteamGridDB too, and for a Steam game no other source with a key
    (`GetKeyState(OnlineSource.SteamGridDb)`).
  - `OnlineDataChanged([id])` comes from another thread, several times in one command: after the link, after the cover
    (with `Changed`), after the hero art, after the store's text, and at the end of Refresh data just before it returns.
  - Link does not ask for hero art: the event after the link makes the page ask, and `GetHeroAsync` goes by the new
    link. Refresh data asks for it only where it was asked for before.
  - Once SteamGridDB has stopped in a run, a page gets no hero art until the next start, also after a command that was
    answered: what a page asks for is not sent to a stopped source (C21).
- **13**:
  - `SearchRawgAsync` has three answers: null (not asked, or not answered: `GetKeyState(OnlineSource.Rawg)` tells
    which), a list, and **an empty list: RAWG finds nothing**. The ticket has no text for the last.
  - The list is as RAWG gives it, up to 40, names that are not alike included: `Alike` is the pass's rule. `Title` names
    the year once.
  - Nothing of a search is remembered, so Search works again at once after a failure. The same name asked for twice at
    the same time is one request.
  - The entry a game is linked to already may be chosen too: the link is then the player's, and the art stays.
- **14**:
  - Nothing here changes what the pass asks, so `OnlineWorld` needs no answer for it.
  - A genre can go by Link, Unlink and Refresh data as well. `OnlineDataChanged` says so, and `Changed` only when a
    cover changed.
- **15**, two steps of the author's part that do not go as written since C20 and C21:
  - Step 6 ends with Unlink and then Refresh data, but the page of an unlinked game does not offer that. Refresh data
    has to come before Unlink, or after the game is linked again.
  - Step 11, and the acceptance criterion with it, looks for one notice per keyed source after Refresh data with the
    network off. A command's failure raises no notice; its page's own bar says it. The notices come from the pass, which
    has something to ask once a game is added by hand while the network is off.
  - Log lines of these calls: `chosen by the player`, `unlinked by the player`, `could not be had anew`,
    `could not be linked to RAWG`.

### Not verified

- No live service was asked, and the app was not run: nothing in it calls these yet.
- The second turn of `Relink`'s loop has no test. It comes when a game's row changes between the reading of its icon and
  the write, and no test can get in between.
