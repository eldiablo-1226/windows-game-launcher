# 10 — Core: Steam store descriptions

Status: ready-for-agent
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

- [ ] `SteamStoreTests.cs`:
  - **AC 12/16:** asked once per language with only `appids` and `l`; kept, so a second call and a reopened library
    ask nothing;
  - **decoding:** entities, tags;
  - **unknown app:** `success:false` → `''`, stored, never asked again;
  - **N6:** 403 → `RateLimited`, never `KeyRefused`;
  - **C12:** failures logged, no `OnlineFailed`, remembered for the run only;
  - **shared request:** concurrent opens share one;
  - **scope:** a hand-added game never asks.
- [ ] `PassTests.cs`: **R7** for `GetSteamDescriptionAsync`: `Dispose` while `FakeWeb` holds the request, then
      release: no exception, no log line after `Dispose`, no crash marker, nothing unobserved. **N2** stays true: the
      store only logs.
- [ ] With no keys, the store is the only host besides Valve's CDN that is asked (C1).
- [ ] The log lines are asserted by substring.
- [ ] `dotnet test` passes.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- The page asks for the description in ticket 12, with `StoreLanguage` from a resource string.
- The store is undocumented and "may change at any time"; its rate limit (~200 requests per 5 minutes) is unverified
  and checked by the author in ticket 15.
- Line numbers date from `89950c2`; find the code by name if they moved.
