# 16 — RAWG in place of IGDB

Status: done
Blocked by: 04, 06
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 1, 2, 3, 4, 5 (RAWG), 6, 11 (data of games added by
hand), 12 (RAWG's text), 16, 19, 22, 24; C13, C15, C17 (Settings)
Design: `.scratch/external-sources/design.md` — D5, D9; Data Model (the amended migration 9, settings rows); Core API;
Network Clients; Keys; The Pass; Fetched-once failure classes; The whole link stamp; RAWG request shapes; Events and
Notices; Logging; App Changes (Settings); Service Facts (RAWG); Test Plan (`KeyTests`, `RawgTests`, `MatchingTests`,
`PassTests`, the fetched-once cases for 16); Changelog (2026-12-15)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/16-rawg-instead-of-igdb`, in the order of the design's table: this one is next, before 17.

## What to build

IGDB goes from the code in full, and RAWG takes its place for games added by hand. Steam games are asked of no one by
this ticket: their information comes from Steam's own files in ticket 17, so between the two they have none.

Read the Comments of tickets 03, 04, 05 and 06 first: this ticket rebuilds on what they left.

**Goes** (code, tests, strings, settings rows, comments): the IGDB queries and readers; Twitch's token (`IgdbToken`,
`TokenRequest`, `ReadToken`, `KeepToken`, the token in `Online`, the rows `igdb_token` and `igdb_token_expires`);
`AskIgdbAsync`; the step that links Steam games by app id with its halving, `Batch`, `Limit` and `Tally`; C7's pick;
`link_rule = 'appid'`; `online.steam_app_id`; the two-key card and its texts (`KeyState_MissingOne`, the Twitch
agreement). Nothing is kept for a return of IGDB, and no library needs its rows moved: none was ever migrated (S11).

**Stays**: the pass, its triggers, the again-flag; the link stamp; `Write` and `WriteLink`; the failure classes, the
skip set and the priority set; `Normalise`; `Pick`; the genre tables and queries; `GetInfo`, `GetGenres`.

- **`Igdb.cs` becomes `Rawg.cs`** (`git mv`, so that its history follows; `IgdbTests.cs` → `RawgTests.cs` likewise):
  - the three addresses of design "RAWG request shapes" and "Keys": `/genres`, `/games?…&search=…&page_size=40`,
    `/games/{id}`; GET, the key first in the query, key and name escaped, no header;
  - readers of the search (`id`, `name`, `released`, `ratings_count` of each of `results`; a result with no number
    `id` or no `name` is passed over) and of the details (what "What is kept of the details" lists). An answer with no
    `results`, or details with no `id` or `name`, cannot be read (class 2). Any other value that is missing, null or of
    another kind is simply not known;
  - `WithoutYear(name)`: the name without a year in brackets, `(19xx)` or `(20xx)`, at its end. `Pick` calls an entry
    by the game's name when its normalised name, with or without that year, equals the game's (C15). Ticket 08 searches
    SteamGridDB by `WithoutYear`;
  - `RawgEntry` (public) with `Title` and `Page`, as design "Core API" has it.
- **The plain-text helper** (design "RAWG request shapes"), in `Online.cs`, since the Steam store's text goes through it
  too (ticket 10). Written so that no input makes it slow: an answer may be 16 MB.
- **`Online.cs`**: `OnlineSource.Rawg` and `OnlineKey.Rawg`; a `WebSource` "RAWG" for `api.rawg.io`, 250 ms apart; a
  `WebAnswer` whose `Address` has no query; `WebSource` reads the body of a 401 as it does that of a 200 (same cap, same
  time limit) where the source needs it, which is RAWG alone.
- **A refused RAWG key** (design "Keys"): only a 401 whose JSON `error` is one of RAWG's two messages. Any other 401,
  and a 403, are `RateLimited`: RAWG stops for the run, its notice says so, and the key's state is as it was.
- **`Library.cs`**: migration 9 amended in place (`rawg_id`, `rawg_name`, no `steam_app_id`; the comments of "Data
  Model"); the docs that name IGDB (`Open`, others: search for them).
- **`Library.Online.cs`**:
  - `SetKey`, `HasKey`, `GetKeyState`, `CheckKeyAsync` for RAWG's one key; its check is one GET of `/genres`, and its
    log line names every genre in the answer, id and name ("Logging");
  - the RAWG step (order step 2): for each pending game added by hand a search, the pick, and the details of the game
    picked; then link and data in one write, under the stamp read before the search. A name that normalises to nothing
    sends nothing and is `'none'`;
  - **the breaker counts games**: a game whose search or details could not be read is one failure, and only a game with
    all its answers clears the count;
  - the stamp is `(generation, link_rule, rawg_id)`; `CountPending(Rawg)`; `GetInfo` fills `Entry` from `rawg_id`,
    `rawg_name` and the year of `released`.
- **App**: the IGDB card of Settings becomes the RAWG card of design "App Changes" (one `PasswordBox`, "Get a key",
  Save, Remove, state line, hint), the attribution line names RAWG, SteamGridDB and the Steam store with links, and the
  notice's source name is RAWG. `LibraryViewModel`'s handling of a source with two keys goes with the second key.
  Strings in en-US and ru-RU.
- **Check scripts**: whatever they say of Twitch or IGDB.

## Acceptance criteria

- [x] No code, test, string or comment under `src/` and `tests/` names IGDB, Twitch or a token any more (a search shows
      it), and no file is left of them.

  *(`git grep -i -E "igdb|twitch" -- src tests` finds nothing, and no file has either in its name. "Token" is left
  only in other meanings: `CancellationToken`, the App's design tokens, a word of Steam's VDF text, `PublicKeyToken`
  in the heads of the `.resw` files.)*
- [x] `RawgTests.cs` and `KeyTests.cs` hold the cases of design "Test Plan" for this ticket: the requests as sent,
      escaped; the text (theory); what is stored; refused, and not refused; pacing; AC 16; AC 4/5; R3; the stamp
      changed in the database while the details are in flight; K5/S3; no Steam game asked about; the key check with its
      genres in the log.

  *(102 and 35 cases. For "Doom" exactly `/api/games?key=…&search=Doom&page_size=40` and `/api/games/2454?key=…` are
  sent, GET, with no header and no body; a key and a name with `&`, `#`, `+`, `/` and Cyrillic arrive whole. 20 texts,
  and 11 of 4 million characters made to be slow. The stamp is changed in the database in three ways while the details
  are held: linked by the player, a new generation with no row before, a new generation of a row. The check's line has
  all 19 genres.)*
- [x] **The key is nowhere it should not be** (AC 3): after a check, a pass, a 401, a 400, an unreadable answer whose
      body repeats the key (as RAWG's `next` link does) and a timeout, neither key is in any file of the data folder in
      UTF-8 or UTF-16LE, escaped or not.

  *(`KeyTests.Neither_key_is_in_any_file_of_the_data_folder_…`: both checks, a game linked, an answer cut short after
  a `next` link with the key, a 400 that repeats it, then a timeout, no connection, a 401 that does not name the key
  and one that does. Each is first found in the log; then every file is searched for both keys as typed and as an
  address has them, for the middle of the RAWG key alone, and for `api.rawg.io/api/games?`.)*
- [x] `MatchingTests.cs`: the cases of design "Test Plan", the year among them (C15).

  *(36 cases. "DOOM" is "DOOM (2016)" and "DOOM (1993)"; "Resident Evil 4 (2005)" is that entry alone, not "(2023)"
  and not the one without a year; "DOOM (25th anniversary)" and "Cyberpunk 2077" keep all of their names.)*
- [x] `PassTests.cs`: K1 with 60 games added by hand; R7 for a search and for details held while the library closes;
      N2; the triggers of ticket 05, now with games added by hand.

  *(K1: 120 RAWG requests, all before the stand-in for SteamGridDB's step sends its one, with `CountPending(Rawg)` 0
  by then. R7: a search, the details and a key check are held while the library closes, each with a service that sees
  the cancellation and one that does not. Triggers: a refresh that found a game, Steam's covers settled, a key that
  checks as working (`PassTests.cs`), a game added (`MatchingTests.cs`).)*
- [x] The fetched-once cases marked 16: over the cap; never final; systematic failure across 10 starts, once with every
      request refused with a 400 and once with the details alone: at most 3 games asked about per start, none settled.

  *(In `RawgTests.cs`, each for the search and for the details. Across 10 starts with 30 games each start asks about
  exactly 3 games: 3 requests when every one is refused, 6 when the details alone are. After them no `link_rule` is
  stored, 30 games are pending, and each failed once, since one that failed is asked about after the others.)*
- [x] `GetInfo` of a linked game has its `Entry`; `Title` names a year once; `Page` is `https://rawg.io/games/{id}`.

  *(`RawgTests.A_linked_game_has_its_entry_…`, and `An_entrys_title_says_its_year_once` with "Portal 2 (2011)", "DOOM
  (2016)" and "Cyberpunk 2077 (2020)" among its six.)*
- [x] Settings: the RAWG card, every control named for a screen reader, in both languages; a fake key is refused.
      (AC 1, 2)

  *("The app check" below: the names read through UI Automation in both languages; `x` was refused by RAWG itself.)*
- [x] Every log line of design "Logging" that is this ticket's is asserted by substring in a test.

  *(The link lines ("exact name", "first result", "no result", "has nothing more") in `MatchingTests.cs` and
  `RawgTests.cs`; the unreadable answer, the breaker and both stops in `RawgTests.cs`; the check, its 19 genres and
  the two lines added to the design in `KeyTests.cs`.)*
- [x] Every new string exists in en-US and ru-RU, and no string is left that nothing uses.

  *(190 keys in each file, the same ones, each used by an `x:Uid` or from code (compared by a script).)*
- [x] `dotnet test` passes.

  *(`dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`: 509 passed, 0 failed, 0 skipped
  (402 on `main` before).)*

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`.
- One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
- Then, every start through `start.ps1` on a folder made by `seed.ps1` (design "Agent Runs of the App"; the fake key `x`
  only; never Settings' Steam-folder Reset; never Play, Enter or double-click a Steam tile; only `Character Map (test)`
  may be launched; `%LOCALAPPDATA%\GameLauncher` is never touched): Settings shows the section with both cards; saving
  `x` as the RAWG key says "Refused"; Remove takes it away; the log has the check's line with a 401 and no key. One
  screenshot of the section in English and one in Russian.
- No benchmark.

## Notes

- RAWG's answers were never seen with a valid key; they are built from its documents and from what its own pages load
  (design "Service Facts"). Gate 09 checks them. Where an answer differs from what is expected, the safe reading is
  "cannot be read": nothing is stored from it.
- Never send RAWG a real key or a key found anywhere; a fake one gets its 401. Its website's own key is not ours to use.

## Comments

### What was done

- **`Rawg.cs`** (was `Igdb.cs`): the three requests, the readers of their answers, `Normalise`, `WithoutYear`, `Pick`, and
  the public `RawgEntry`. Nothing in it sends anything.
- **`Online.cs`**: `OnlineSource.Rawg`, `OnlineKey.Rawg`; `Html.PlainText`; a `WebAnswer` forgets the query of its address
  when it is made; `WebSource.ReadsRefusals`, set for RAWG alone, reads a 401's body; the breaker's count is
  `GameFailed`/`GameAnswered`.
- **`Library.Online.cs`**: one key, so `AskAsync` hands the request's builder that key; the check of RAWG's key; the RAWG
  step (`LinkHandAddedGamesAsync`, `LinkWaitedForAsync`, `MatchAsync`, `Write`, `WriteLink`). The Steam games' step, the
  token, the halving, `Batch`, `Limit` and `Tally` are gone: the file is about 370 lines shorter.
- **`Library.cs`**: migration 9 amended in place, and the docs that named IGDB.
- **App**: the RAWG card, the attribution, the notice's name. `SaveKeyAsync(source, typed)` and `RemoveKeyAsync(source)`
  stand in place of `SaveKeysAsync`, `RemoveKeys`, `KeysOf` and `KeysRead`; removing is saving an empty key.
- **Check scripts**: nothing to change; they named neither IGDB nor Twitch.
- Commits on `external-sources/16-rawg-instead-of-igdb`: `a78061c` the two renames alone, so that history follows;
  `75cf29f` RAWG; `663cf2c` the fix below; then this docs commit.

### A fault found on the way

`Normalise`, from ticket 06, threw at a name with U+FFFE in it: .NET's normalisation refuses that one code point, which is
no character but passes for text in JSON and in the library. One such name, RAWG's or the player's, would have ended the
pass at the same game at every start, with every game after it never asked about. It is a space now, and a case of the
normalisation theory.

### Decisions

Those the design left open are in it now (Changelog, "2026-12-15, ticket 16").
- **Text**: a paragraph, a heading or a list item that starts in the middle of a line ends that line: "Features:" and the
  first item of its list would otherwise be one word. A tag that is never closed takes the rest of the text with it, as in
  a browser.
- **`rawg_name` keeps its year** ("DOOM (2016)"), without spaces around it. `WithoutYear` is for whoever needs the name.
- **Details about another id, or with a text that is no text** (half of a surrogate pair) cannot be read: class 2, as this
  ticket's Notes ask of anything unexpected.
- **A RAWG key is Working after any 200**, also one whose genres cannot be read; the log line says so. The key was taken,
  and that is what the check is for.
- **A 401 or 403 that does not name the key says so in the log**, after a check too.
- **Any other status of RAWG's is class 2**, not only 400, 404 and 422: a 402 or a 414 says no more about a game.
- **`Write` has no batches of 100**: a chunk is 20 games, so one transaction.
- **The placeholder "A key is saved" goes by the key's state**, not by a second question to the library.

### That the tests can fail

Each rule was broken once in a copy of the Core outside the repository, and the 236 tests of the online sources run
against it: 28 rules, 27 noticed. Those that matter most:

| Broken | What failed |
|---|---|
| a `WebAnswer` keeps its query and logs it | 48 cases, the search of the data folder for the keys among them |
| the body of an unreadable answer goes into its log line | 19, the same search among them |
| an answered search clears the breaker's count | `Three_games_in_a_row_whose_details_…`, `Requests_refused_with_a_400_across_10_starts_…` |
| any 401 refuses the key; the body of a 401 is not read; a 403 that names the key refuses it | 10; 9; 3 |
| the stamp is not read again before the write; the generation is no part of it | `Details_of_a_game_whose_link_stamp_changed_…` |
| a link, or a failure, is written without looking whether the game is still there | `A_game_removed_while_its_chunk_…` |
| the year stays in RAWG's name; it goes from the player's too | `A_game_found_has_the_name_searched_for_…` |
| Steam games are asked about | `A_Steam_game_is_never_asked_about_…` and two more |
| the plain-text helper looks again for the end of each tag | five cases, four of them by time |

The one not noticed: a line of the pass is written to the log after a close. `NoteIfOpen` guards the moment between an
answer's arrival and its line; it is ticket 05's and unchanged, and the tests of R7 hold the request, not that moment.

### The app check

One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64` (no warnings), then `seed.ps1` and `start.ps1` on
`$env:TEMP\gl-16`, twice, each closed through `WindowPattern.Close`. No tile was started, and Steam-folder Reset was not
touched.
1. **Without keys**: 9 tiles, no online line in the log, no TCP connection.
2. **Names, English**: "Get a RAWG API key", "RAWG API key", "Save the RAWG key", "Remove the RAWG key", beside
   SteamGridDB's four; the state line "No key saved"; the attribution's links RAWG, SteamGridDB, the Steam store.
3. **`x` saved as the RAWG key**: "Checking…", then "Refused: save a new key"; the field empty, its placeholder "A key is
   saved". One request, and in the log `Setting: the RAWG key was saved; check: Refused (401 from api.rawg.io
   /api/genres).`
4. **The next start, in Russian, with the refused key kept**: no online line, no connection (C10); the names "Получить
   ключ API RAWG", "Ключ API RAWG", "Сохранить ключ RAWG", "Удалить ключ RAWG"; "Отклонён: сохраните новый ключ".
5. **Remove**: "Ключ не сохранён", and `Setting: the RAWG key was removed.`
6. No file of the folder has a request's query in it.

For the tickets that drive the app next: `ValuePattern.SetValue` fills a `PasswordBox`, `SelectionItemPattern.Select` opens
Settings (`SettingsNavItem`) and picks a language, and `PrintWindow` with flag 2 takes the window's picture while another
window covers it.

### For later tickets

- **17**:
  - `GetInfo` reads `developer`, `released` and the genres whatever the game's store, so a Steam game's facts show as soon
    as they are stored; its `Link` stays `NotAsked` and its `Entry` null.
  - `online.released` is the day's midnight in UTC in Unix seconds: `new DateTimeOffset(day, TimeOnly.MinValue,
    TimeSpan.Zero).ToUnixTimeSeconds()`.
  - Genres are written in `WriteLink` (both `INSERT`s, after the `DELETE`): that part wants to be a method of its own once
    17 is its second user.
- **08**:
  - `Rawg.Normalise(name)` and `Rawg.WithoutYear(name)`; the entry's name is `online.rawg_name`.
  - `AskAsync(OnlineSource source, Func<string, HttpRequestMessage> build, bool interactive, bool picture = false)`: the
    builder is given the key. `EndsStep(source, answer)` says whether a step ends with an answer.
  - `Online.GameFailed(source)` and `GameAnswered(source)`, the latter once every request about a game was answered;
    `FailedAtMost`; `Online.Skip`/`Skipped`. `Unusable` and `Write` are worded for RAWG.
  - The step goes where the `SteamGridDbStep` seam is; `Online.Prioritise(id)`, then `AskOnlineAgain()`, for a page that
    waits.
  - A chunk is 20 games of two requests each, 250 ms apart: about 10 s before a waiting page's game has its turn, and more
    when RAWG is slow to answer.
- **10**: `Html.PlainText(html)`, null when nothing is left; the builder of a store request is given "". An answer's line
  has no query, so a line that should name the app or the language takes them from the game.
- **11**:
  - `Rawg.SearchRequest(key, name)` and `Rawg.ReadSearch(body)`, whose `RawgFound.Entry`s are what `SearchRawgAsync`
    returns; `Rawg.GameRequest(key, id)` and `Rawg.ReadGame(body, id)`; `WriteLink(game, details, "player")`, 0 when the
    game is gone; `StampOf(game)`.
  - `MatchAsync` and `Write` do one game under its stamp, as the pass does: not interactive, and counted by the breaker.
  - `Entry` needs `rawg_name` as well as `rawg_id`.
- **12, 13**: `GetInfo(game).Entry` with `Title` and `Page`; `HasKey(OnlineKey.Rawg)`; `GetKeyState(OnlineSource.Rawg)`.
- **14**: a made-up RAWG answers `/api/games?…` and `/api/games/{id}`: `FakeWeb.AnswerRawg` in the tests does both.
- **09**: the fake key's 401 is all that was seen live. In `logs\` the check's line should name the 19 genres of "Genre
  names", and the lines of DOOM and Portal should say `has a description, a developer, a release date, … genre(s)`: one
  missing there most likely means a field the reader looks for under the wrong name.

### Not verified

- RAWG's answers to a valid key, `page_size=40` among them: gate 09.
- What RAWG answers once a month's requests are used up. A 401 that does not name the key, a 403 and a 429 stop it for the
  run with the key's state as it was; any other status fails three games and stops it.
- The card in the light theme and in high contrast, and Narrator itself, as in ticket 04: this PC is in the dark theme,
  and agents change no system setting.
