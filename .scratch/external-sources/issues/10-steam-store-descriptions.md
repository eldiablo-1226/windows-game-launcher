# 10 — Core: Steam store descriptions

Status: done
Blocked by: 03, 16
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 4 (C1), 6 (the store, C12), 12 (core), 16
(descriptions), 24; C1, C3, C12
Design: `.scratch/external-sources/design.md` — D1-C; Steam store; Network Clients (pacing, the priority lane);
Fetched-once failure classes (N6); Events and Notices; Logging; Test Plan (`SteamStoreTests`, `PassTests`)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/10-steam-store-descriptions`, in the order of the design's table: after 08, before gate 09.

## What to build

A Steam game's description in the interface's language, asked from the Steam store when its page first opens in
that language, then kept. No key, no switch (C1).

- `Steam.cs:281-304`: `SteamStore` beside `SteamCdn`, a `WebSource` for `store.steampowered.com`:
  - `GET /api/appdetails?appids={key}&l=english|russian`, nothing else in the request; no cookies, no User-Agent;
  - `short_description` through the plain-text helper ticket 16 made ("RAWG request shapes");
  - an unknown id (`success:false`) or an empty text is a certain none: `''`;
  - a 403 or a 429 is `RateLimited`, never `KeyRefused` (N6);
  - starts at least 1.5 s apart.
- `SteamCdn`'s doc (`Steam.cs:281-286`) no longer says it is the only network use.
- `Library.Online.cs`: `GetSteamDescriptionAsync(Game, StoreLanguage)`, never throws:
  - the text or `''` from `steam_descriptions` when a row exists (no request);
  - otherwise one request in the priority lane, single-flight per key and language (in `Online`); the answer written
    into `steam_descriptions` via `INSERT … SELECT … WHERE EXISTS`; then `OnlineDataChanged([id])`;
  - failures are remembered for the run and **logged only**, never an `OnlineFailed` (C12); the game is asked again at
    the next start;
  - a game added by hand never asks the store;
  - the row belongs to the Steam game's own app id: link changes never touch it (C3).
- Log line: `Online: Steam store description of "Portal 2" (russian): kept.`, and a line for a failure naming the
  status and host.

## Acceptance criteria

- [x] `SteamStoreTests.cs`:
  - **AC 12/16:** asked once per language with only `appids` and `l`; kept, so a second call and a reopened library
    ask nothing;

    *(`A_description_is_asked_for_once_in_each_language_…`: the two addresses whole, GET, no header, no body; two rows;
    then nothing more is sent, also by a library opened again.)*
  - **decoding:** entities, tags;

    *(`A_description_is_kept_as_plain_text`, with `<br>`, an attribute that has a `>` in it and the source's own white
    space too.)*
  - **unknown app:** `success:false` → `''`, stored, never asked again;

    *(`That_the_store_has_no_description_is_kept_too_…`; the same for an empty text, one of spaces and one of tags.)*
  - **N6:** 403 → `RateLimited`, never `KeyRefused`;

    *(`A_store_that_answers_403_or_goes_on_answering_429_…`: one line, "it asked for fewer requests"; nothing more is sent
    in the run, no key state is stored, what was kept before is still given, and the next start asks again.)*
  - **C12:** failures logged, no `OnlineFailed`, remembered for the run only;

    *(`A_request_that_fails_costs_that_description_alone_…`, 8 failures; `An_answer_that_cannot_be_read_…`, 17 answers;
    `A_description_that_cannot_be_written_…`. Each has one line and no row, and other games and the other language are
    asked about all the same.)*
  - **shared request:** concurrent opens share one;

    *(`Calls_at_the_same_time_share_one_request_for_each_language_…`: 16 calls in one language and 8 in the other are two
    requests, 1.5 s apart.)*
  - **scope:** a hand-added game never asks.

    *(`A_game_added_by_hand_is_never_asked_about`. And `A_game_that_left_the_library_while_it_was_asked_about_…`: no row
    for it, nor for the next game with its id.)*
- [x] `PassTests.cs`: **R7** for `GetSteamDescriptionAsync`: `Dispose` while `FakeWeb` holds the request, then
      release: no exception, no log line after `Dispose`, no crash marker, nothing unobserved. **N2** stays true: the
      store only logs.

  *(`Closing_the_library_while_pages_wait_for_descriptions_…`, with a server that sees the close and with one that answers
  late, and a second page still waiting for its turn; `Closing_the_library_as_a_description_has_come_…`, the moment
  between the answer and its write. N2 asks the store through the new call: one request, the game's line, no notice.)*
- [x] With no keys, the store is the only host besides Valve's CDN that is asked (C1).

  *(`Without_keys_the_store_and_Steams_picture_CDN_are_all_that_is_ever_asked`: a refresh, then everything a page asks
  for, of two Steam games and one added by hand. The CDN has none of the pictures, so SteamGridDB would be next.)*
- [x] The log lines are asserted by substring.

  *(Kept, none, could not be had with the status and host, the store's stop.)*
- [x] `dotnet test` passes.

  *(`dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`: 718 passed, 0 failed, 0
  skipped (670 on `main` before).)*

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- The page asks for the description in ticket 12, with `StoreLanguage` from a resource string.
- The store is undocumented and "may change at any time"; its rate limit (~200 requests per 5 minutes) is unverified
  and checked by the author in ticket 15.
- Line numbers date from `89950c2`; find the code by name if they moved.

## Comments

### What was done

- **`Steam.cs`**: `SteamStore`, the request and the reading of its answer. `SteamCdn`'s doc no longer calls it the only
  use of the network.
- **`Library.Online.cs`**: `GetSteamDescriptionAsync`, and `FindDescriptionAsync` behind it. The store's `WebSource`, its
  pace, its hosts and its 403 were there since ticket 03.
- **`Library.cs`**: `Fetched` serves hero art and descriptions now. Its two fields are `_downloads` and
  `_failedDownloads`; they were `_heroDownloads` and `_heroFailures`.
- **Tests**: `SteamStoreTests.cs` is new. `PassTests.cs` has R7 and N2; it and `WebTests.cs` take the request from
  `SteamStore` where they had its address written out.
- Commits on `external-sources/10-steam-store-descriptions`: `10a736a` the two names; `36a2e41` the descriptions;
  `1dac66d` two tests sharpened; then this docs commit.

### Decisions

Those the design left open or had otherwise are in it now (Changelog, "2026-12-15, ticket 10").
- **Descriptions share their requests through `Fetched`, not through a map in `Online`**, as this ticket and D6 had it:
  hero art needs exactly the same, and a second one would only be a copy.
- **What is kept is looked up inside the shared fetch**, not before it. Between a look and a request of its own, a page
  could otherwise miss the answer another page just got, and ask again.
- **A `success:true` without a text that is one cannot be read.** Only `success:false`, and a text that is there and has
  nothing in it, are a "none": that is for good, and a store that changes its answer's shape must not settle a library
  as having no descriptions.
- **The row goes to the game that was asked about**: the write looks at `source_key` beside the id, as SteamGridDB's do.
  Nothing removes a Steam game today, so this costs nothing and cannot show yet.
- **`OnlineDataChanged` comes after a `''` too**, as the ticket says of every answer written. A hero SteamGridDB does not
  have raises none; the difference costs a page one more look at the library.
- **A stopped store says nothing of a game**: its page gets null without a line, and the stop has the one line.
- **A text that came but could not be written is a failure**: the page gets null, and the store is asked again at the
  next start.

### That the tests can fail

Each rule was broken once in a copy of the project outside the repository, and `SteamStoreTests`, `PassTests` and
`WebTests` run against it: 30 rules, 29 noticed. Two of them (requests shared; a failure remembered) first made the N2
test wait for ever on a clock nobody moved, and one (no line as the library closes) showed in two cases of R7 where it
should in three; both tests were sharpened for it. Those that matter most:

| Broken | What failed |
|---|---|
| the kept row is not looked at | `A_description_is_asked_for_once_in_each_language_…`, `That_the_store_has_no_description_…` |
| a 403 of the store is no rate limit, or is a refused key | `A_store_that_answers_403_…`, `PassTests.A_Steam_store_403_…` |
| an answer that cannot be read is kept as "none" | `An_answer_that_cannot_be_read_…`, all 17 cases |
| any failure is kept as "none" | `A_request_that_fails_…`, all 8 cases; the 403 and the 429; N2 |
| `success:false`, or an empty text, cannot be read | `That_the_store_has_no_description_…` |
| every page sends a request of its own | `Calls_at_the_same_time_…` |
| a failure is not remembered; one language's failure is the other's too | `A_request_that_fails_…`, `An_answer_that_cannot_be_read_…` |
| asked in the pass's lane, where one failure stops the store | `A_request_that_fails_…`, N2 |
| a game added by hand is asked about | `A_game_added_by_hand_…`, `Without_keys_…` |
| a row for a game that went, or for the next one with its id | `A_game_that_left_the_library_…` |
| what is kept is not given once the store stopped; a stopped store costs each game a line | `A_store_that_answers_403_…` |
| no event; the event raised under the lock | `A_description_is_asked_for_once_in_each_language_…` |
| the player is told of the store | `A_store_that_answers_403_…`, `PassTests.A_Steam_store_403_…` |
| a third parameter; a User-Agent | `A_description_is_asked_for_once_in_each_language_…` |
| asked every half second | `Calls_at_the_same_time_…`, `WebTests.Requests_to_a_service_go_one_at_a_time_…` |
| a failure after the close is logged | both R7 tests |

The one not noticed: no look at `_disposed` before the write. The closed connection throws then, and the look after it
keeps the library silent, so it comes to the same. The look stays, as R7 has it everywhere.

### For later tickets

- **11**, Refresh data of a Steam game:
  - **Its signature lacks the language.** `RefreshDataAsync(Game game)` is to ask for "the current language", which Core
    does not know: `InterfaceLanguage` is `System` until the player chooses one. Either the page hands a `StoreLanguage`
    over, or every language the game has a row in is asked for again. Left to settle there.
  - Two things keep the store from being asked again: the kept row, which `FindDescriptionAsync` returns first, and
    `_failedDownloads`, which has `russian-{id}` or `english-{id}` after a failure in this run.
  - The old text is to stay until a new one is there, so the plain `INSERT` becomes an upsert then.
  - A store that stopped is asked nothing more in the run, by Refresh data neither.
  - Link changes have nothing to do with these rows (C3): a game added by hand has none.
  - What ticket 08's comments call `_heroFailures` is `_failedDownloads`.
- **12**:
  - A text, `''` (the store has none) or null (not to be had in this run, or a game added by hand): the page shows
    nothing for the last two. It can ask for every game alike.
  - `OnlineDataChanged` names the game once its answer is kept, from a background thread and before the call returns.
    Asking again then reads the row and raises nothing, so it comes to an end by itself.
  - The answer may take long: the store is asked one thing at a time, at least 1.5 s apart, each has up to 20 s to
    answer, and a 429 is waited out for up to 10 s. By then the page may show another game.
  - The text can have line breaks, where the store has `<br>`.
- **14**: the benchmark opens no page, so nothing asks the store there; `OnlineWorld` needs no answer for it. What failed
  in the run is remembered outside the database, which `ForgetOnlineData` does not reach.
- **09**: nothing in the App asks for a description before ticket 12. The gate's log has no line of the store, and its
  pages show no description.
- **15**: after a 403 or a third 429, `Online: the Steam store stopped for this run: it asked for fewer requests (…)` has
  the status. With the network off, each Steam page that has no text yet leaves one line and no notice.

### Not verified

- No answer of the real store was seen. Its shape is from design "Service Facts".
- Whether the store also says `success:false` of a game it does not sell where the player lives is not in "Service
  Facts", and was not looked up. Such a game would be settled as having no description until Refresh data asks again.
- The app was not run; nothing in it asks for a description yet.
