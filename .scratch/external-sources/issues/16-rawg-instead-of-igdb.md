# 16 — RAWG in place of IGDB

Status: ready-for-agent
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

- [ ] No code, test, string or comment under `src/` and `tests/` names IGDB, Twitch or a token any more (a search shows
      it), and no file is left of them.
- [ ] `RawgTests.cs` and `KeyTests.cs` hold the cases of design "Test Plan" for this ticket: the requests as sent,
      escaped; the text (theory); what is stored; refused, and not refused; pacing; AC 16; AC 4/5; R3; the stamp
      changed in the database while the details are in flight; K5/S3; no Steam game asked about; the key check with its
      genres in the log.
- [ ] **The key is nowhere it should not be** (AC 3): after a check, a pass, a 401, a 400, an unreadable answer whose
      body repeats the key (as RAWG's `next` link does) and a timeout, neither key is in any file of the data folder in
      UTF-8 or UTF-16LE, escaped or not.
- [ ] `MatchingTests.cs`: the cases of design "Test Plan", the year among them (C15).
- [ ] `PassTests.cs`: K1 with 60 games added by hand; R7 for a search and for details held while the library closes;
      N2; the triggers of ticket 05, now with games added by hand.
- [ ] The fetched-once cases marked 16: over the cap; never final; systematic failure across 10 starts, once with every
      request refused with a 400 and once with the details alone: at most 3 games asked about per start, none settled.
- [ ] `GetInfo` of a linked game has its `Entry`; `Title` names a year once; `Page` is `https://rawg.io/games/{id}`.
- [ ] Settings: the RAWG card, every control named for a screen reader, in both languages; a fake key is refused.
      (AC 1, 2)
- [ ] Every log line of design "Logging" that is this ticket's is asserted by substring in a test.
- [ ] Every new string exists in en-US and ru-RU, and no string is left that nothing uses.
- [ ] `dotnet test` passes.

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
