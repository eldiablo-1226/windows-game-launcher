# 17 — Core: a Steam game's information from Steam's own files

Status: ready-for-agent
Blocked by: 16
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 4, 11 (data of Steam games), 14 (Steam games' genres),
18, 24; C14, C16, C18
Design: `.scratch/external-sources/design.md` — D8; Steam's own files; Data Model; Core API (`GameFacts`, `Findings`);
Events and Notices; Logging; Service Facts (Steam's own files); Agent Runs of the App (the made-up Steam); Test Plan
(`SteamFactsTests`)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/17-steam-games-own-information`, in the order of the design's table: after 16, before 08.

## What to build

A refresh of the library gives every Steam game its genres, developer and release date from Steam's `appinfo.vdf`, with
no key, no request and no link.

- **`Library.cs`**: `GameFacts` and `Findings.Facts` as design "Core API" has them, documented as `Played` is: by the
  store's key, for every game the store's files speak of, installed or not; null when they could not be read.
- **`Steam.cs`**, `AppCache` and `Find`:
  - one walk of an app's entry for everything wanted of it: today's type and cover, and the genres, the developer and
    the two dates of design "Steam's own files"; text and 32-bit numbers alike. Other kinds of value are passed over,
    as far as their length is known;
  - every app of the file, not only the installed ones;
  - an entry with a surprise inside costs that app alone, since its size leads to the next one; for an installed app the
    log says so, as it does today for the file. A wrong header, a table of strings that cannot be read or an impossible
    size still ends the reading: nothing is known then, and `Facts` is null;
  - the date is the day in Pacific time (`"Pacific Standard Time"`, which Windows always has); a number that is no date
    is none;
  - the ten genres of the map, by Steam's id, with RAWG's id and English name; any other is left out.
- **The library** writes them in `Ask`, after `Changed` is raised and before the refresh reports its result, whether or
  not a game was new or changed:
  - what is stored is read once, and compared; only games whose developer, date or genres differ are written, ≤ 100 per
    transaction, the lock let go between them; rows only for games that exist (R3); `link_rule`, `rawg_id`, `summary`,
    the art columns and the bookkeeping stay as they are;
  - a game the file does not have keeps what it had; one whose entry no longer has a value loses it;
  - `OnlineDataChanged` with the ids of each transaction, outside the lock; never `Changed`; no pass is started;
  - whatever goes wrong here is logged and costs the facts alone: the refresh still reports the games it saved;
  - the log line of design "Logging", only when something was written.
- **The check scripts**: the made-up Steam of `seed.ps1` gets an `appcache\appinfo.vdf` with its five public games'
  genres, developers and dates as the Steam store shows them: Portal 2 (Action, Adventure; Valve; no date, as in Steam's
  own file), Half-Life 2, Dota 2, Counter-Strike 2 and Team Fortress 2. `seed.cs` is the easier place to write it.

## Acceptance criteria

- [ ] `SteamFactsTests.cs` holds the cases of design "Test Plan": no key and no request; the map (theory); the
      developer; the date, in Pacific time; every app; kept; writes; R7.
- [ ] Today's behaviour stands: tools are left out, covers are found, play time is imported, and every earlier test of
      `SteamTests.cs` passes unchanged but for how it makes its `appinfo.vdf`.
- [ ] **Not more fragile than before:** an app nobody has installed whose entry holds a value of an unknown kind costs
      neither the tools filter nor the covers nor the facts of any other app.
- [ ] `GetInfo` of a Steam game has its developer, date and genres, `LinkState.NotAsked` and no `Entry`; the genre
      filter of `GetGames` finds Steam games and games added by hand under one genre. (AC 14, 18)
- [ ] With ticket 16's RAWG step and a working key, no Steam game is asked about, and its facts stay.
- [ ] The log line is asserted by substring; it counts games and names none.
- [ ] `dotnet test` passes.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`.
- One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
- Then one folder made by `seed.ps1` and two starts of it through `start.ps1` (design "Agent Runs of the App"; no keys
  at all; never Settings' Steam-folder Reset; never Play, Enter or double-click a Steam tile;
  `%LOCALAPPDATA%\GameLauncher` is never touched): after the first, the log says that the files gave the facts of 5
  games; the second says nothing of them.
- The author's own Steam files are never read: every `appinfo.vdf` in a test or a check is made up.
- No benchmark: ticket 14 measures the refresh of 5,000 games with facts.

## Notes

- Nothing shows genres before tickets 12 and 14; the log and the tests are what there is to see.
- `SteamTests.WriteAppCache` has the file's layout: header, entries with their 60 bytes of bookkeeping, the table of
  strings. It writes no 32-bit numbers under `common` yet, and no blocks under `extended`.
