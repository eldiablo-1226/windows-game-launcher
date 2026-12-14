# 03 — Core: the web layer, key checks, notices, the pass skeleton

Status: done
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

- [x] `tests/GameLauncher.Tests/FakeWeb.cs`: routes by host and path; records method, URI, headers and body; can fail
      every host of a source; can hold a request until released; typed builders (`Twitch.Token()`,
      `Igdb.ExternalGames(...)`, `Sgdb.Grids(...)`, `Store.AppDetails(...)`).

  *(An `HttpMessageHandler`: routes by host and path prefix, the last added first, `Once` routes used up; `Sent`
  records method, URI, headers by name, content type, body and the fake clock's time; `FailAll(source, how)` and
  `Forbid(source)` take every host of a source; `Hold(host, path, seesCancel)` returns a `Held` with `Arrived` and
  `Release(answer)`; unrouted requests get a 404. Builders `Twitch.Token`, `Igdb.ExternalGames`, `Sgdb.Grids`/
  `Sgdb.Heroes`, `Store.AppDetails`; answers `Unreachable`, `TimesOut`, `Status(code)`, `Json(value)`.)*
- [x] The clock helper (S9): `FakeTimeProvider` (`HeroTests.cs:13`) and `RunWithClock(task)`, advancing 50 ms per
      yield, failing after 10 s of real time instead of hanging.

  *(`Clock.RunWithClock(this FakeTimeProvider, Task)` and its `Task<T>` overload in `FakeWeb.cs`. Every test that
  sends two requests to one service, or waits out a 429, goes through it; the timeout tests move the clock to 1 ms
  short of the limit, see nothing finished, then move it the last 1 ms.)*
- [x] `KeyTests.cs`:
  - **checks (AC 2):** SteamGridDB: one GET `/heroes/steam/220` with filters, Bearer only; 200 → Working, 401 →
    Refused, timeout → CouldNotCheck. IGDB: one form POST to `id.twitch.tv`; 200 → Working, the token stored
    encrypted; 400/403 → Refused; 5xx → CouldNotCheck;
  - **generations (R10):** a 401 for a request begun under the old key leaves the new key `Unchecked` and fires no
    `OnlineFailed`;
  - **C10:** a `Refused` or `Unreadable` source sends nothing at the next start.

  *(23 new tests, 17 → 40. SteamGridDB: the exact URI with the filters, `Authorization: Bearer …` the only header,
  `Working` and the log line with hosts and sizes; 401/403 → `Refused`, 500/404 → `CouldNotCheck`; nothing for 20 s →
  `CouldNotCheck`, not a millisecond before. Twitch: one POST, `application/x-www-form-urlencoded`, `client_id`,
  `client_secret` and `grant_type` in the body and none in the URI; the token row decrypts to the token, its expiry is
  the clock's now plus `expires_in`; 400/403 → `Refused`, 500/503 → `CouldNotCheck`, the status, host and path in the
  line. Missing keys send nothing. R10: a check answered after a new save is not kept; a 401 and a Twitch 403 sent
  under the old key leave the new key `Unchecked` with no event, and the new key's own 401 refuses it once. C10:
  `Refused` and `Unreadable` (a damaged blob), each source: `StartOnlineSources`, `CheckKeyAsync` and a source request
  send nothing. Token: reused within a run and after a reopen, renewed with less than a day left; a 401 gets one new
  token and one retry; a second 401 → `Refused`, one `OnlineFailed`.)*
- [x] `WebTests.cs`:
  - **refused before sending:** http, another host, another port; a 3xx; an answer over 16 MB;
  - **headers:** no User-Agent or Cookie, only the service's credentials;
  - **429:** `Retry-After: 60` waits 10 s; three 429s → `RateLimited`, one event;
  - **priority lane:** an interactive request queued behind a running pass is sent before the pass's next request;
  - **lazy clients:** a run without keys creates no `HttpClient`.

  *(24 tests. http, a near host, a look-alike host, port 8443, user info, another service's host → `NotSent`, nothing
  sent, no client. 301/302/307/308 → `Redirected`, one request. 16 MB + 1 → `TooLarge` with and without a
  `Content-Length`, exactly 16 MB taken. 20 s for an API, 30 s for a picture. Seven requests over all five hosts, each
  answer setting a cookie: no `User-Agent`, no `Cookie`, only `Authorization` (SteamGridDB API) or `Authorization` and
  `Client-ID` (IGDB); `NetworkHandler()` has `AllowAutoRedirect` and `UseCookies` off. `Retry-After: 60` → the retry
  10 s later; three 429s without it → 1 s, 2 s, `RateLimited`, one event, the log line, then nothing more sent.
  Priority, one at a time and the spacing per service. No keys: no client for any service; a SteamGridDB check makes
  only SteamGridDB's.)*
- [x] `PassTests.cs`:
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

  *(14 tests, in the `Alone` collection (`DisableParallelization = true`). R8: a trigger before the start begins no
  pass and sends nothing; `StartOnlineSources` returns in under 50 ms while a thread holds `_gate` 500 ms. N1: two
  triggers during a pass give one more, then none; a trigger later begins a third. Pending: 0 without keys, all with
  them, one fewer for a skipped game, 0 for a stopped source and always for the store. R7: `Dispose` while
  `CheckKeyAsync` is held, for each source, with a handler that sees the cancel and one that does not: `Missing`
  returned, the log unchanged after `Dispose`, no `crashed`, nothing written, no unobserved exception after two
  collections. N2: the pass sends nothing; requests as the steps send them give one `OnlineFailed` per keyed source,
  the store only its log line; games, a search and a favourite work; nothing written. Stops: timeout, unreachable,
  503 and 302 → one event per source, nothing more sent, no online row, the settings rows unchanged; after a reopen
  every game pending again. Also: an interactive timeout does not stop a source; a store 403 stops it as
  `RateLimited` with no event.)*
- [x] No key, secret or token in any log line or in any file of the data folder after these tests (AC 3).
  *(`No_key_secret_or_token_is_in_any_file_…`: checks of both sources, a token, a 401 with a new token, a refused key
  and a timeout, then every file under the data folder, the logs included, scanned for the three keys and the token in
  UTF-8 and UTF-16LE. The log lines are built from status, host and path only.)*
- [x] `dotnet test` passes. *(`dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`: 359
  passed, 0 failed; 298 before the ticket.)*

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not
  run.

## Notes

- `WebSource` is modelled on `SteamCdn` (`Steam.cs:281-304`); `fetchCover` (`Library.cs:409-413`) stays as it is.
- Line numbers date from `89950c2`; find the code by name if they moved.

## Comments

### 2026-12-14 — the web layer, key checks, notices and the pass skeleton, on branch `external-sources/03-web-layer-and-pass`

Every source now has a guarded way to the network, both keys can be checked, a stopped source tells the player once,
and a pass runs in the background with no source steps yet. Tests: 298 → 359, all passing (23 more in `KeyTests.cs`,
24 in `WebTests.cs`, 14 in `PassTests.cs`).

- `Online.cs`: `WebResult`, `WebAnswer` (its `ToString` is the log's "401 from host /path"), `WebSource` and
  `Online`, all `internal`. `WebSource` is `SteamCdn`'s rules made general: `Allows` (https, default port, no user
  info, its own hosts) checked before anything waits; a lazy `HttpClient` with an infinite `Timeout`, each request's
  timeout on the library's `TimeProvider` (20 s, 30 s for pictures) linked with the close; answers read as headers
  come and capped at 16 MB while read; one slot per service, the player's waiters ahead of the pass's, starts spaced
  275/250/1500 ms; 429s waited out (Retry-After capped at 10 s, else 1 s, then 2 s), the third returned as
  `RateLimited`. `Online` holds the three, key generations, the stops, the token, the skip sets and the pass flags.
- `Library.Online.cs`: `CheckKeyAsync`, `StartOnlineSources`, `OnlineFailed`, `OnlineDataChanged`; and for the source
  steps `AskAsync`, `AskIgdbAsync` (the token and the 401 retry), `Stop`, `AskOnlineAgain`, `CountPending`, `IsUsable`,
  `SteamGridDbRequest` and `HeroQuery`, all `internal`. `SetKey` calls `Online.KeySaved` in its `_gate` hold.
- `Library.cs`: `_gate` `internal`; `Open(..., HttpMessageHandler? web = null)`, its `fetchCover` doc no longer says
  it is the only network use; `Changed`'s doc points to `OnlineDataChanged`; `Dispose` sets `_disposed` in `_gate`
  and then disposes `Online` (cancel, then the clients) outside it.
- `GameLauncher.Core.csproj`: `InternalsVisibleTo Include="GameLauncher"`.

Judgement calls:

- **Which failures stop a source.** `Stop` is called by `AskAsync`/`AskIgdbAsync` for class 3 only, under the
  generation the request's keys were read with; `Online.Stop` ignores a stale generation and a second stop, so
  `OnlineFailed` fires once per source per run and a new key resets it. A refused key (401/403, Twitch 400/403) and
  `RateLimited` stop from either lane; a timeout, an unreachable host, a 5xx or a 3xx stops only from the pass's lane,
  since an interactive failure is the caller's (class 2) and must not stop the pass's source behind the player's
  back. 5xx and 3xx stop as `OnlineFailure.Error`, whose doc now says "the service's answers could not be used". A
  picture's status never refuses the key (a CDN 403 is not about the key). A Steam store 403 is `RateLimited` (N6); the
  store never raises `OnlineFailed` and has no key state (C12).
- **The checks** send one request each and keep what they found only if no key of the source was saved meanwhile;
  they raise no `OnlineFailed` and are not blocked by a run's stop, but obey C10 (a missing, `Refused` or `Unreadable`
  key is not sent). `CheckKeyAsync` returns `GetKeyState` afterwards, so `Missing` once the library is closed. The
  check's line is the design's, `Setting: the SteamGridDB key was saved; check: Working (heroes of 220 on
  cdn2.steamgriddb.com: 1920x620 ×2, 3840x1240 ×1).`; a failed check gives `WebAnswer`'s text, e.g. `Setting: the
  Twitch keys were saved; check: Refused (403 from id.twitch.tv /oauth2/token).` (gate 07). A Twitch check that works
  keeps its token, so the pass does not ask for another.
- **`Stop`'s line** is `Online: <source> stopped for this run: <why> (<answer>).`, as design "Logging" words
  SteamGridDB's refused key. Its IGDB breaker line says "for this start"; ticket 05 passes its own `why` ("3 answers in
  a row could not be read") and gets "for this run" unless it changes the line.
- **Not built, as no reader exists yet:** the priority set and the single-flight maps for descriptions and searches
  (D6). Tickets 06/08 (priority), 10 (descriptions) and 06 (searches) add them to `Online` with their first use.
- **Triggers are not wired:** `Ask` after a change, `GetCovers`'s end and a check that finds `Working` are ticket 05's
  list; `AskOnlineAgain()` is what they call. The pass (`RunPasses`) is synchronous and has no steps; ticket 05 makes it
  async and gives it IGDB's.
- **`CountPending` base queries:** IGDB counts games with no `link_rule`, SteamGridDB games not yet asked whose cover is
  missing, an icon or SteamGridDB's own; both minus the run's skip set; 0 for a stopped or unusable source and for the
  store. Tickets 05 and 08 refine them for their steps.
- **Token tests** from ticket 05's `IgdbTests` list (reuse, a day's margin, one renewal on a 401, a second 401
  refusing) are in `KeyTests.cs`, because the token is built here. Ticket 05 need not repeat them.
- **ponytail:** `Online`'s `CancellationTokenSource` is never disposed (it owns no timer; dispose it if one is ever
  given a delay).
- `OnlineDataChanged` is declared with `#pragma warning disable CS0067`; take the pragma out where ticket 05 raises it.

For later tickets:

- 04: `CheckKeyAsync(source)` after `SetKey`; `OnlineFailed(source, failure)` can come on any thread;
  `StartOnlineSources()` after the first frame returns at once; `CountPending` is visible to the App.
- 05: `AskIgdbAsync(endpoint, query, interactive)` sends Apicalypse with the token; judge `WebResult.Status` answers
  (class 2) yourself and call `Stop(source, OnlineFailure.Error, generation, why)` for the breaker. The generation is
  not returned by `AskIgdbAsync`: read it with `Online.Generation` before sending, or add it to the result.
- 08: `AskAsync(OnlineSource.SteamGridDb, keys => SteamGridDbRequest(keys[0], path), interactive, picture)`;
  `HeroQuery` is the filter the check uses; pictures pass `picture: true`.
- 10: `Online.SteamStore` is the store's `WebSource` (1.5 s apart, `store.steampowered.com` only); `AskAsync(
  OnlineSource.SteamStore, _ => request, …)` needs no key. `SteamCdn` stays as it is.
