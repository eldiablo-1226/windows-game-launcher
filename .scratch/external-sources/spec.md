# External sources — SteamGridDB, RAWG and Steam

Status: in progress

Requirements from a deep interview with the author (12 rounds plus the topology round, 2026-12-14; final ambiguity
20 %). A consensus plan (Planner, Architect and Critic, iterations 1–3 and 3b) was approved by the author on
2026-12-14, who accepted every clarification C1–C12 as recommended; they are listed under "Decided" below. The design
is in `design.md`, the tickets in `issues/`. The interview record and the plan stay out of git, in the main
checkout's `.omc/specs/deep-interview-external-sources.md` and `.omc/plans/ralplan-external-sources.md` (the main
checkout is the first line of `git worktree list`).

On 2026-12-15 the author replaced IGDB with RAWG. IGDB's keys come with a Twitch application, which Twitch registers
only for an account with two-factor sign-in, and the author could not turn that on; and they own games Steam does not
sell, so Steam alone is not enough. This file says what holds now; what changed is under "Decided", C13–C19, and
tickets 16, 17 and 18 build it.

## Topology
| Component | Status | Description | Coverage / Deferral Note |
|-----------|--------|-------------|--------------------------|
| SteamGridDB artwork | active | A cover and hero art from SteamGridDB, filled in by themselves wherever a game has none | AC 7–10 |
| Game information | active | Description, genres, developer and release date on the game page, and a genre filter for the library: Steam's own for Steam games, RAWG's for games added by hand | AC 11–17 |
| Game matching | active | One link per game added by hand to a RAWG entry; SteamGridDB follows the link; the player can correct or remove it | AC 18–22 |
| Access and settings | active | The player's own keys, entered in Settings, encrypted, checked; no key, no requests | AC 1–6 |

All four were confirmed by the author in Round 0 (2026-12-14); none is deferred. Round 6 confirmed that all of it
ships as one spec, the genre filter included.

## Goal
Fill the gaps in a large library from outside services, using only keys the player brings. SteamGridDB supplies a
cover and hero art to every game that has none, above all games added by hand, which today show their executable's
icon. The game page gets a description, genres, developer and release date, and the library a genre filter beside Sort.
For a Steam game these come from Steam and need no key: genres, developer and release date from Steam's own files on
this PC, the description from the Steam store in the interface's language. For a game added by hand they come from
RAWG: each is linked once to one RAWG entry, automatically, and the player can correct that link on the game page. Data
is fetched once and kept; nothing the player chose is ever overwritten; with no keys the launcher sends nothing beyond
what it asks of Valve's servers (C1).

## Constraints
- **Keys are the player's own.** A SteamGridDB API key and a RAWG API key, typed into Settings. No keys in the
  repository or the build; no proxy server. Each source works on its own key: SteamGridDB alone gives art, RAWG alone
  gives information and genres.
- **Keys are secret.** Stored encrypted for the current Windows user (DPAPI) in the data folder; never written to the
  log, to the library database in plain text, or to any request other than the one the service requires. RAWG takes its
  key only in the address of a request and repeats it in the links of its answers, so the log never has the query of an
  address, nor an answer as it came: only single values read from one, such as a game's name.
- **No key, no request.** Without a source's key the launcher sends that source nothing; without a network it works
  as today.
- **Network discipline as `SteamCdn` (`src/GameLauncher.Core/Steam.cs:287`).** One client per service, locked to its
  own hosts, HTTPS only, no redirects, no cookies, no header that names the launcher, the machine or the player beyond
  the credentials the service requires; a timeout and a size cap on every answer. Every picture is checked by
  `Pictures.Check` before it is kept.
- **The Steam store needs no key and no switch.** It is treated as Valve's CDN is today: the request carries the app
  id and the language and nothing else. `PRODUCT.md`'s sentence on network access is widened to say so.
- **Fetched once.** A game's external data is asked for when the game is new to the library, when its link changes,
  or when the player presses Refresh data on its page; never again by itself. No periodic refresh, no "refresh
  everything" button. What Steam's own files say of a game is read at every refresh of the library, as the games
  themselves are, and costs no request.
- **The player's choices are untouchable.** A name the player typed and a cover the player chose are never replaced.
  External data fills only what is empty: no cover, or a cover that is the executable's icon (`CoverIsIcon`), and no
  hero art.
- **Fast at five thousand.** All fetching runs in the background after the first frame. Window on screen within 1 s,
  never later than 2 s, with 5,000 games; scrolling never stutters. Requests are kept within the services' limits:
  RAWG's free plan allows 20,000 a month, and a game added by hand takes two, once.
- **A failure stays in its source.** A wrong key, a rate limit, a timeout or a service that is down shows one notice
  for that source and costs only its data; the log says why.
- **Storage stays transactional.** New fields and tables go through the library's versioned schema; a crash or power
  loss leaves the library as it was before or after a change, never between.
- **Interface text in English and Russian**, as everywhere. The genres are a fixed list, RAWG's 19, onto which Steam's
  are mapped (C16), and are translated in the resource files; RAWG's descriptions exist in English only.
- **The sources are named.** RAWG's terms ask for an active link on every page its data is used on: the page of a game
  linked to RAWG links to the game's page there (C17), and Settings names every source with a link.
- **Agent runs of the app** follow `design.md`, "Agent runs of the app": a seeded, made-up Steam; fake keys only;
  `%LOCALAPPDATA%\GameLauncher` is left alone.

## Non-Goals
- Logos, icons, animated art, screenshots, videos, ratings, achievements, play-time estimates.
- A gallery for choosing art by hand; art from SteamGridDB comes in by itself or not at all.
- A proxy server, keys bundled in the build, accounts of the launcher's own.
- Periodic refresh and a "refresh all" command.
- Machine translation of descriptions.
- Other sources (PCGamingWiki, HowLongToBeat, other stores' catalogues, a search of the Steam store for games added by
  hand); pictures from RAWG.
- Replacing a Steam game's own cover or hero art that Steam already supplies.

## Acceptance Criteria

The decided clarifications that bear on a criterion are named after it; see "Decided".

Access and settings
- [x] 1. Settings has an Online sources section: a SteamGridDB key field, a RAWG key field, and a link beside each to
      where it is obtained. Every control has a name a screen reader announces. *(C13)*
      Evidence: Seen in the published build of `70abcc3`: the section, both fields, "Get a key" beside each, the
      attribution's three links (`shots-15\07-settings-fake-keys.png`). UI Automation, which Narrator reads, names every
      control in English and Russian (ticket 15's Comments; tickets 04, 16). Narrator itself: the author's step 9.
- [x] 2. A key is checked when saved, with one request to its service, and its state shows beside it: working,
      refused, or could not be checked. *(C10)*
      Evidence: Live with `x`: "Checking…" then "Refused: save a new key" beside each, one request each in the log (401
      from `www.steamgriddb.com /api/v2/search/autocomplete/key%20check%20…` and from `api.rawg.io /api/genres`).
      `KeyTests`: `A_SteamGridDB_key_is_checked_with_one_search_for_a_made_up_name_and_the_key_alone`,
      `A_RAWG_key_is_checked_with_one_request_for_its_genres_…`,
      `A_SteamGridDB_key_with_no_answer_within_20_s_could_not_be_checked`. "Working" with real keys: the author's step
      2.
- [x] 3. Keys are stored DPAPI-encrypted for the current user; a test reads the stored bytes and does not find the key
      in them; no log line contains a key.
      Evidence: `KeyTests.Saved_keys_are_in_no_file_of_the_data_folder_in_UTF8_or_UTF16_…`,
      `KeyTests.Neither_key_is_in_any_file_of_the_data_folder_the_logs_included_…`,
      `OnlineFlowTests.No_file_holds_a_key_after_refused_keys_timeouts_and_a_crash`; the DPAPI round trip
      `KeyTests.A_saved_key_reads_back_as_it_was_typed_…`. The check's log lines name no key.
- [x] 4. With no key for a source, a test whose HTTP handler fails on any call to that source's hosts passes a full
      refresh and the opening of game pages; with no keys at all the launcher makes no request beyond today's.
      *(C1, C10)*
      Evidence: `OnlineFlowTests.A_library_gets_all_there_is_…` (step 1, no keys),
      `WebTests.A_run_without_keys_makes_no_client_and_sends_nothing`,
      `SteamStoreTests.Without_keys_the_store_and_Steams_picture_CDN_are_all_that_is_ever_asked`,
      `SteamGridDbTests.Without_its_key_SteamGridDB_is_sent_nothing`,
      `KeyTests.A_refused_or_unreadable_source_is_sent_nothing_at_the_next_start`. In the app: no keys, no SteamGridDB
      or RAWG line, and one connection, to Valve's store, once Portal 2's page opened; with both keys refused the next
      start had no online line, no connection and no notice (C10).
- [x] 5. SteamGridDB works with only its key (it finds Steam games by app id and other games by name); RAWG works with
      only its key.
      Evidence: `RawgTests.RAWG_works_on_its_own_key_and_nothing_is_sent_to_SteamGridDB`,
      `SteamGridDbTests.A_game_added_by_hand_gets_a_cover_by_its_name_in_place_of_its_icon_without_RAWG`,
      `SteamGridDbTests.With_a_RAWG_key_that_was_refused_a_game_gets_its_cover_by_its_own_name_…`. Live with both real
      keys: gate 09; again in the author's steps 2-3.
- [ ] 6. A refused key, a rate limit, a timeout or an unreachable service each show one notice for that source per
      session; the library, covers already kept, play and every other source keep working; the log names the cause.
      *(C12)*
      Open until the author's step 11 (offline with keys). The tests pass:
      `PassTests.With_every_host_unreachable_each_keyed_source_tells_once_…`,
      `WebTests.Without_Retry_After_a_429_is_waited_out_1_s_then_2_s_and_the_third_stops_the_source_as…`,
      `RawgTests.Any_other_401_and_a_403_stop_RAWG_…`,
      `SteamGridDbTests.A_key_SteamGridDB_refuses_stops_it_for_the_run_…`. The page's bar for refused keys was seen in
      the published build (`shots-15\08-doom-refresh-refused.png`), but a live notice of a source that stopped was never
      seen in the published build: with fake keys nothing is sent.

SteamGridDB artwork
- [x] 7. A game with no cover, or whose cover is its executable's icon, gets a 600×900 cover from SteamGridDB; a cover
      the player chose is never replaced.
      Evidence: `SteamGridDbTests.A_game_added_by_hand_gets_a_cover_by_its_name_in_place_of_its_icon_without_RAWG`,
      `CoverOriginTests.A_cover_the_player_changes_is_theirs_whatever_arrived_…`,
      `LinkTests.The_players_own_cover_stays_through_every_command_and_SteamGridDB_is_asked_for_none`. Real covers: gate
      09; the author's step 3.
- [x] 8. A game with no hero art gets SteamGridDB's hero; for a Steam game, Steam's own hero (cache, then CDN) comes
      first and SteamGridDB only when Steam has none. Games added by hand show hero art on their page.
      Evidence: `HeroTests.A_game_added_by_hand_gets_the_best_hero_art_of_the_usual_size_from_SteamGridDB_once`,
      `HeroTests.A_Steam_game_gets_SteamGridDBs_hero_art_by_its_app_id_once_Steams_CDN_says_it_has_none`,
      `HeroTests.Hero_art_is_looked_for_in_Steams_cache_…`; a hand-added game's hero on its page with made-up art:
      ticket 12, "Looked at in the app" 1 and 4. Real art: the author's step 5.
- [x] 9. Only static pictures; anything SteamGridDB marks NSFW, humour or epilepsy risk is excluded; of the rest the
      highest-scored is taken.
      Evidence: `SteamGridDbTests.Pictures_that_are_flagged_of_another_format_or_elsewhere_are_passed_over_befor…`.
- [x] 10. Every downloaded picture passes `Pictures.Check` before it is kept, and is kept as the launcher's own copy
      so that later starts make no request for it.
      Evidence: `SteamGridDbTests.A_picture_that_cannot_be_shown_or_is_over_the_cap_gives_way_to_the_next_of_thr…`,
      `SteamGridDbTests.A_library_whose_covers_are_all_settled_asks_nothing_at_the_next_start_…`.

Game information
- [x] 11. The game page shows description, genres, developer and release date when known; a field that is not known
      is not shown (no "unknown" placeholders). The page of a game linked to RAWG links to the game's page there.
      *(C14, C17, C18)*
      Evidence: `GenreTests.A_games_info_holds_only_what_is_known_and_its_link_as_its_rule_says`. In the app: Portal 2
      has its description, genres and developer and no date line (C18); DOOM, unlinked and without keys, has no section
      (`shots-15\03-portal2-nokeys.png`, `04-doom-nokeys.png`); no placeholder anywhere. The RAWG link on a linked
      game's page: ticket 12, "Looked at in the app" 1; with real data, the author's step 5.
- [x] 12. A Steam game's description comes from the Steam store in the interface's language (English or Russian),
      asked when its page is first opened in that language and kept; a game not from Steam shows RAWG's English
      description, marked as English for screen readers. *(C2)*
      Evidence: `SteamStoreTests.A_description_is_asked_for_once_in_each_language_…`,
      `ResourceTests.The_Steam_store_is_asked_in_the_language_of_the_texts`. In the app: Portal 2's English store text,
      and its Russian one after the language was set to Russian and the launcher started again
      (`shots-15\11-portal2-ru.png`; log `Steam store description of "Portal 2" (russian): kept.`). RAWG's text marked
      en-US: ticket 12, 9.
- [x] 13. Genre names show in the interface's language. *(C16)*
      Evidence: `ResourceTests.Every_text_is_there_in_both_languages`; in the app the Genre menu and Portal 2's genres
      in Russian («Приключения, Экшен», `shots-15\10-genre-menu-ru.png`).
- [x] 14. A Genre button sits beside Sort; its menu lists the genres present in the library, Steam games' and other
      games' in one list; choosing one filters the grid, combined with the current view, sort order and search; one item
      clears the filter. *(C16)* (Since 2026-12-19 the genres are in the menu of the Filter command, which took the place
      of this button: `.scratch/launcher-v1/spec.md`, "Superseded by the critique of the interface, repeated".)
      Evidence: `GenreTests.Only_genres_some_game_has_are_listed_and_a_genre_filters_within_the_view_…`.
      In the app: Genre beside Sort; its menu has "All genres" and the three genres present, sorted by their names in
      English and in Russian; Adventure leaves Portal 2, Strategy Dota 2, "All genres" all nine
      (`shots-15\02-genre-menu-nokeys.png`, `05-genre-adventure.png`, `10-genre-menu-ru.png`). A genre that goes clears
      the filter: ticket 14's `shots-14` `09`, `41`. Games added by hand under one genre with Steam's: ticket 14's shots
      and `SteamFactsTests.With_a_working_RAWG_key_…_one_genre_finds_both_kinds_of_game`; live, the author's step 4.
- [x] 15. Filtering a 5,000-game library by genre shows its result without a visible pause and without stutter in the
      scroll that follows.
      Evidence: Ticket 14, `%TEMP%\GameLauncher.Benchmark\results.txt`, `--benchmark-steam` at 2026-12-18 21:52:45:
      genre-ms=84, genre-frame-p95-ms=6.4, genre-frames-over-33ms=0, genre-frame-longest-ms=20.3. The run before it,
      21:37:18, had one frame of 35.2 ms in the genre pass while someone used the machine;
      `GenreTests.A_genre_filter_looks_each_game_up_by_the_primary_key_…`.
- [x] 16. A game already linked, and every game whose data was already fetched, causes no request at a later start.
      Evidence: `OnlineFlowTests.A_library_gets_all_there_is_from_the_first_start_with_keys_on_and_a_later_start…`,
      `RawgTests.A_library_whose_games_were_all_asked_about_sends_nothing_at_the_next_start`,
      `SteamGridDbTests.A_library_whose_covers_are_all_settled_asks_nothing_at_the_next_start_…`. In the app, Portal 2's
      kept store text was shown again at later starts without a request.
- [x] 17. Refresh data on a game's page asks again for that game alone. *(C5, C8)*
      Evidence: `LinkTests.Refresh_data_matches_a_game_with_an_automatic_link_again_and_asks_about_no_other_game`,
      `LinkTests.Refresh_data_keeps_a_link_the_player_chose_…`,
      `LinkTests.Refresh_data_on_a_game_the_player_unlinked_sends_nothing_…`. In the app with refused keys: Refresh data
      on DOOM sent nothing and said so on the page for both keys (`shots-15\08-doom-refresh-refused.png`). Live: the
      author's steps 6 and 11.

Game matching
- [x] 18. A Steam game's genres, developer and release date come from Steam's own files on this PC: no key, no request,
      no link, and no search by name. *(C14)*
      Evidence: `SteamFactsTests.With_no_key_and_every_host_failing_a_refresh_gives_Steam_games_their_genres_dev…` and
      the file's 49 cases. In the app: the log `Steam's files gave the genres, developer or release date of 5 game(s)`,
      and Portal 2's genres and developer with no key, no link and no link command.
- [x] 19. A game added by hand is linked to the RAWG entry whose name equals its own ignoring case, punctuation, ™/®
      and a year in brackets at the end of RAWG's name; of several, the one with most ratings; with none equal, the
      first search result, if all the words of one of the two names are in the other. Otherwise it stays unlinked,
      until its name changes: then it is asked about again by the new one (since 2026-12-19). *(C15, C19)*
      Evidence: `MatchingTests.Of_the_games_found_with_its_name_the_one_with_most_ratings_is_linked_…`,
      `MatchingTests.With_no_game_found_with_its_name_the_first_found_is_linked_when_its_name_is_alike`,
      `MatchingTests.A_first_result_with_another_name_is_not_taken_…` and the normalisation theories. Live: gate 09.
- [x] 20. SteamGridDB finds a Steam game by its own app id, and a game added by hand by the name of the RAWG entry it is
      linked to; without a RAWG key, by the game's own name. Of what it finds by a name, it takes what AC 19 would.
      *(C6, C11, C19)*
      Evidence: `SteamGridDbTests.The_cover_of_a_linked_game_follows_its_RAWG_entry_by_the_entrys_name_without_i…`,
      `SteamGridDbTests.A_first_game_found_with_another_name_is_not_taken_and_there_is_no_cover_for_good`,
      `SteamGridDbTests.A_game_added_by_hand_gets_a_cover_by_its_name_…_without_RAWG`; a Steam game by its app id:
      `HeroTests.A_Steam_game_gets_SteamGridDBs_hero_art_by_its_app_id_…`.
- [x] 21. Not this game, on the page of a game added by hand, opens a search of RAWG by name, listing results with their
      release year; choosing one relinks the game and replaces the data that came from the old link (art from
      SteamGridDB included, never art the player chose); Unlink removes the external data and the link. *(C4, C9)*
      Evidence: `LinkTests.A_search_finds_RAWGs_games_in_its_order_each_with_the_year_it_came_out_…`,
      `LinkTests.A_game_the_player_links_has_the_data_and_the_art_of_the_game_they_chose_and_its_own_n…`,
      `LinkTests.An_unlinked_game_has_its_icon_again_and_nothing_of_its_link_…`. The dialog with made-up answers: ticket
      13; in the published build with the refused key, its bar (`shots-15\09-dialog-refused.png`). Live: the author's
      step 6.
- [x] 22. Linking never changes the game's name in the library.
      Evidence: `MatchingTests.Linking_never_changes_the_games_name`,
      `LinkTests.A_game_the_player_links_…_and_its_own_name`.

Whole feature
- [x] 23. With 5,000 games and keys set, the window is on screen within 1 s (never later than 2 s) and the scroll
      benchmark shows no stutter: one benchmark run, as `light-verification` asks.
      Evidence: Ticket 14, `--benchmark` at 2026-12-18 21:53:19 (keys set, 5,000 games, the library migrated to 9 in
      that run): first-frame-ms=417, frame-p95-ms=6.7, frames-over-33ms=0, looking-frame-p95-ms=18.5,
      hover-frame-p95-ms=7.9; and `--benchmark-steam` at 21:52:45: first-frame-ms=421, frame-p95-ms=6.4,
      frames-over-33ms=0. Every budget met.
- [x] 24. Every behaviour above is testable without the interface: Core tests with fake HTTP handlers.
      Evidence: 850 Core tests with fake HTTP handlers (`FakeWeb`), all passing on `70abcc3` (2026-12-18, ticket 15).

## Decided

Questions the interview left open, answered by the author at approval (2026-12-14): every recommended default was
accepted as written.

| # | Question | Decision | AC |
|---|---|---|---|
| C1 | Does "nothing beyond today's requests" allow the keyless Steam store? | **Yes.** The store needs no key and no switch and is treated as Valve's CDN is. Valve's hosts count as today's: the CDN, plus `store.steampowered.com` once per Steam game page and language. The AC 4 test fails on any request to RAWG or SteamGridDB hosts | 4 |
| C2 | What does a Steam game show when the store has no description? | **Nothing** (2026-12-15; before, IGDB's English summary): a Steam game has no link to RAWG (C14). Such a game has usually left the store | 12 |
| C3 | Do Unlink and relink keep the Steam store description? | Moot since 2026-12-15: Steam games have no link (C14) | 21 |
| C4 | What does a game without a link offer (unlinked, no match, or not asked yet)? | The same search as "Not this game", labelled "Find this game". Games added by hand only (C14) | 21 |
| C5 | Does Refresh data keep a link the player set? | **Yes**, and fetches its data again. An automatic link is matched again | 17 |
| C6 | How is the SteamGridDB name search picked? | As AC 19: exact normalised name, else the first result if its name is alike (C19) | 20 |
| C7 | Several IGDB entries for one Steam app id? | Moot since 2026-12-15: Steam games have no link (C14) | 18 |
| C8 | What does Refresh data ask again? | **Every source of that game.** SteamGridDB art that came from SteamGridDB (and an empty or icon slot), never player or Steam art; for a game added by hand, RAWG as C5; for a Steam game, the Steam store text in the current language, which is replaced only when a new answer arrives | 17 |
| C9 | After Unlink, does SteamGridDB fall back to the game's own name? | **No.** For a game added by hand, Unlink settles the SteamGridDB cover and hero to none: the player said the name led to the wrong game, and the same name would find it again. "Find this game" links again | 21 |
| C10 | Does a stored "refused" or "unreadable" key state mean no requests until the key is saved again? | **Yes.** An unreadable key is no usable key at all. A refused key stays silent until the player saves a key, which checks it again; Settings says "Refused: save a new key" | 2, 4 |
| C11 | Do Steam games always use their own app id for SteamGridDB? | **Yes**, and since 2026-12-15 they have no link that could say otherwise (C14). Refresh data still asks for their art again (C8) | 20 |
| C12 | Does a Steam store failure show a notice? | **No, it is only logged**, as Steam CDN failures are today. AC 6's notices are for SteamGridDB and RAWG | 6 |

Decided by the author on 2026-12-15, when IGDB could not be had:

| # | Question | Decision | AC |
|---|---|---|---|
| C13 | What takes IGDB's place? | **RAWG, in full**, with the player's own key. A RAWG account takes an email address and a password; the key is free for personal use | 1, 5, 11, 19–21 |
| C14 | Where does a Steam game's information come from? | **From Steam, with no key**: genres, developer and release date from Steam's own files on this PC, the description from the Steam store. Steam games have no link and are never searched by name | 11, 12, 18 |

What follows from the two, settled by the main session for the author to change:

| # | Question | Decision | AC |
|---|---|---|---|
| C15 | RAWG tells games of one name apart by a year, "DOOM (2016)". Is that the name "DOOM"? | **Yes.** A year in brackets at the end of RAWG's name is left out when names are compared, so that of all the DOOMs the one with most ratings is taken, and "DOOM" is what SteamGridDB is searched for | 19, 20 |
| C16 | Steam and RAWG name genres differently. One list or two? | **One: RAWG's 19.** Steam's ten genres each have their equal there. "Free To Play" and "Early Access", which Steam files under genres, are none, and are left out | 13, 14 |
| C17 | Where does RAWG get the link its terms ask for? | On the page of every game linked to it, to that game's page on RAWG; and in Settings | 11 |
| C18 | What if Steam's own files have no release date? | **None is shown.** About one game in fourteen, Portal 2 among them, has none there. The store's page says it in words of the interface's language; taking it from there is a follow-up in `design.md` | 11 |

Decided by the author on 2026-12-15, after gate 09, where "Broken Game (test)" was given the description and the cover
of Broken Age, and "Character Map (test)" the description of Character test mania:

| # | Question | Decision | AC |
|---|---|---|---|
| C19 | What is taken when no game found has the very name? | **Only a game whose name is alike**: the first result, if all the words of one name are in the other, as "Witcher 3" in "The Witcher 3: Wild Hunt". Otherwise the game has no link and no art from its name, and its page offers "Find this game". The same holds for SteamGridDB. Settled by the main session: "2" and "II" are one word, and a name written without its spaces ("eldenring") is the same name | 19, 20 |

Settled by the main session on 2026-12-15, before ticket 11, for the author to change:

| # | Question | Decision | AC |
|---|---|---|---|
| C20 | What does Refresh data do for a game the player unlinked? | **Its page does not offer it.** Unlink said that the name leads to the wrong game (C9), and the same name would find it again. Such a page offers "Find this game" | 17, 21 |
| C21 | What if a service does not answer when the player links a game or refreshes its data? | **The game keeps what it has, and its page says that it did not work.** Such a command is sent even to a service that stopped answering earlier in the run | 6, 17, 21 |

## Notes

**Going back to an earlier launcher.** Online sources raise the library to schema version 9, which an earlier
launcher refuses to open. To go back to a launcher from before online sources:
1. Close the launcher.
2. Run the new launcher once as `GameLauncher.exe --undo-schema-9` (add `--data-folder <path>` for another folder).
   It keeps `library.v9.db`, takes out what online sources stored, and says when the library is back at version 8.
   Games, sessions, hours, favourites, settings and keys stay.
3. Start the earlier launcher.

Only if the new launcher cannot start: move `library.db`, `library.db-wal` and `library.db-shm` together into a new
folder (the last two exist after a crash and belong to the library being replaced; left beside the copy, SQLite would
apply them to it), then copy `library.v8.db` to `library.db`. This loses everything since the upgrade: sessions and
hours played, favourites and hidden flags, games added or edited, settings and keys. The moved files keep that state
if it is wanted later.
