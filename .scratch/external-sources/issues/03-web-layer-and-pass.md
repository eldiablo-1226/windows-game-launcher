# 03 — Core: the web layer, key checks, notices, the pass skeleton

Status: ready-for-agent
Blocked by: 02
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 2 (core), 3, 4 (skeleton), 6 (core), 24; C10
Design: `.scratch/external-sources/design.md` — D4, D6; Core API (ticket 03) and the never-throw contract; Network
Clients; Keys (IGDB usable, saving and checking, the Twitch token); The Pass (start and triggers; `CountPending`);
Fetched-once failure classes (class 3, the breaker); Events and Notices; Disposal and Lock Order; Logging; Test Plan
(`FakeWeb`, the clock helper, `KeyTests`, `WebTests`, `PassTests`)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/03-web-layer-and-pass`, in numeric order.

## What to build

The network layer every source uses, the key checks, the notice event and a background pass that runs but has no
source steps yet.

- `Online.cs`:
  - **`WebSource`**, one per service with its fixed host set (IGDB: `id.twitch.tv`, `api.igdb.com`; SteamGridDB:
    `www.steamgriddb.com`, `cdn2.steamgriddb.com`; Steam store: `store.steampowered.com`):
    - a request is refused before it is sent unless it is `https`, on the default port, to a host in the set; any
      3xx is a failure; no cookies, no User-Agent; headers are only the service's credentials;
    - timeouts 20 s for API calls, 30 s for pictures; caps 16 MB for JSON and 16 MB for pictures;
    - one request per service in flight; starts at least 275 ms (IGDB), 250 ms (SteamGridDB), 1.5 s (Steam store)
      apart, paced on the library's `TimeProvider` (`Library.cs:301`);
    - the priority lane: an interactive request (a key check, a page's hero or description, the dialog's search,
      Link, Refresh data) goes before the pass's next request;
    - on a 429: wait for `Retry-After`, capped at 10 s, else 1 s, then 2 s; at the third 429 in a row the source
      stops with `RateLimited` (design "Network Clients": the plan's list also names 4 s, and its test, three 429s →
      `RateLimited`, governs);
    - the failure classes of design "Fetched-once failure classes" as results the source steps can act on;
    - the `HttpClient` made on first use (S10): `SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }`
      in production, the injected handler in tests. A run without keys creates none.
  - **The `Online` object** (D6): the three `WebSource`s, per-run stops and the once-per-run notice, key generations,
    the in-memory token, the pass's running/again flags, the priority set, the per-run skip set, single-flight maps
    for descriptions and searches, and the `CancellationTokenSource`. Lock order: `_gate` may be held while briefly
    taking `Online`'s lock, never the other way; no `await` under either.
- `Library.Open` (`Library.cs:416-432`) gains `HttpMessageHandler? web = null`; its doc (`:409-413`) no longer says
  the CDN is the only network use. The constructor (`:313-355`) creates `Online`.
- **The Twitch token**: requested with a form body (never a query string) before the first IGDB request of a run that
  needs one; cached encrypted in `igdb_token` with `igdb_token_expires`; reused while it has more than one day to
  live; on a 401 one new token and one retry, a second 401 is `KeyRefused`. Ticket 05's `Igdb.cs` uses it.
- **Keys**:
  - `SetKey` now also bumps the source's key generation in `Online` and clears that source's stop for the run, in the
    same `_gate` hold as the settings write (R10); a Twitch key also drops the in-memory token;
  - the **"IGDB usable"** predicate: both Twitch keys stored and `igdb_key_state` neither `Refused` nor `Unreadable`;
    "SteamGridDB usable" the same on its own key and state;
  - C10: a `Refused` or `Unreadable` source is sent nothing until its key is saved again;
  - **`CheckKeyAsync(source)`**: one request, never throws. SteamGridDB: GET `/api/v2/heroes/steam/220` plus the
    hero filter params, `Bearer` only: 200 → `Working`, 401 → `Refused`, timeout → `CouldNotCheck`. IGDB: one form
    POST to `id.twitch.tv`: 200 → `Working` with the token stored encrypted; 400/403 → `Refused`; 5xx →
    `CouldNotCheck`. The result is recorded only if the key generation is unchanged since the request began; a pass
    request that fails under an older generation sets nothing and fires no `OnlineFailed`;
  - a refused key at run time (401/403; a Twitch token 400/403) sets `Refused` under the same generation rule.
- **Log lines of the checks**: the SteamGridDB check's line counts the hosts and sizes in its own answer, never its
  body: `Setting: the SteamGridDB key was saved; check: Working (heroes of 220 on cdn2.steamgriddb.com: 1920x620 ×12,
  3840x1240 ×3).` (N18). Every check's line names the outcome, and for a failed check the status, host and path, in
  the style of design "Logging": gate 07 reads the wrong Twitch secret's status from it.
- **Events**: `OnlineFailed` (once per source per run, reset by a new key); `OnlineDataChanged` declared (raised from
  ticket 05). `Changed`'s doc (`Library.cs:519-523`) says what it no longer carries.
- **`StartOnlineSources()`**: queues the pass on the thread pool and returns at once (R8); triggers before it only set
  a flag; the pass loop repeats only while the again-flag was set during a pass (N1); a catch-all like `GetCovers`'s
  (`Library.cs:923-926`).
- **`CountPending(source)`**, `internal`: what the next pass would ask; 0 for a stopped source.
  `InternalsVisibleTo("GameLauncher")` (the App's assembly name) in `GameLauncher.Core.csproj`.
- **`Dispose`** (`Library.cs:1401-1409`): `_disposed` set inside `_gate` first, timers and connection as today, then
  `Online` (cancel, then the clients) (R7). Every continuation checks `_disposed` under `_gate` before writing or
  logging.
- The never-throw contract (R7) on every new public member.

## Acceptance criteria

- [ ] `tests/GameLauncher.Tests/FakeWeb.cs`: routes by host and path; records method, URI, headers and body; can fail
      every host of a source; can hold a request until released; typed builders (`Twitch.Token()`,
      `Igdb.ExternalGames(...)`, `Sgdb.Grids(...)`, `Store.AppDetails(...)`).
- [ ] The clock helper (S9): `FakeTimeProvider` (`HeroTests.cs:13`) and `RunWithClock(task)`, advancing 50 ms per
      yield, failing after 10 s of real time instead of hanging.
- [ ] `KeyTests.cs`:
  - **checks (AC 2):** SteamGridDB: one GET `/heroes/steam/220` with filters, Bearer only; 200 → Working, 401 →
    Refused, timeout → CouldNotCheck. IGDB: one form POST to `id.twitch.tv`; 200 → Working, the token stored
    encrypted; 400/403 → Refused; 5xx → CouldNotCheck;
  - **generations (R10):** a 401 for a request begun under the old key leaves the new key `Unchecked` and fires no
    `OnlineFailed`;
  - **C10:** a `Refused` or `Unreadable` source sends nothing at the next start.
- [ ] `WebTests.cs`:
  - **refused before sending:** http, another host, another port; a 3xx; an answer over 16 MB;
  - **headers:** no User-Agent or Cookie, only the service's credentials;
  - **429:** `Retry-After: 60` waits 10 s; three 429s → `RateLimited`, one event;
  - **priority lane:** an interactive request queued behind a running pass is sent before the pass's next request;
  - **lazy clients:** a run without keys creates no `HttpClient`.
- [ ] `PassTests.cs`:
  - **R8:** nothing is sent before `StartOnlineSources`; it returns within 50 ms while another thread holds `_gate`
    (made `internal` for this test) for 500 ms;
  - **N1:** a trigger during a pass runs it once more, then it stops; stopped sources and skipped games are not
    pending;
  - **R7 for `CheckKeyAsync`:** `Dispose` while `FakeWeb` holds the request, then release: no exception, no log line
    after `Dispose`, no crash marker, and `TaskScheduler.UnobservedTaskException` sees nothing after a forced GC. These
    tests run in a non-parallel collection;
  - **N2:** every host unreachable: one `OnlineFailed` per keyed source, the Steam store only logged (C12), the
    library and its queries work, nothing written. At this ticket the pass has no source steps, so the test covers
    what it sends now; tickets 05, 08 and 10 keep it true for their steps;
  - **source stops:** timeout, unreachable, 5xx → nothing stored, everything pending at the next start.
- [ ] No key, secret or token in any log line or in any file of the data folder after these tests (AC 3).
- [ ] `dotnet test` passes.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- `WebSource` is modelled on `SteamCdn` (`Steam.cs:281-304`); `fetchCover` (`Library.cs:409-413`) stays as it is.
- Line numbers date from `89950c2`; find the code by name if they moved.
