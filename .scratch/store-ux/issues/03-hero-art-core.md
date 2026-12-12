# 03 — Hero art in Core

Status: done
Blocked by: none
Spec: `.scratch/store-ux/spec.md` — acceptance criteria 14, 15, 22
Design: `.scratch/store-ux/design.md` — D1; step 1

## What to build

The library can hand the game page a picture of a Steam game's hero art, found lazily and never at the library's
risk.

- `Library.GetHeroAsync(Game) → Task<string?>`, the path of a picture file or null. The lookup, concurrency, writes
  and logging are spelled out in design D1-A and step 1:
  - manual games → null;
  - Steam games:
    1. `<data>/heroes/steam-{source_key}.jpg`;
    2. `{steam}/appcache/librarycache/{key}/library_hero.jpg`;
    3. the newest `{steam}/appcache/librarycache/{key}/*/library_hero.jpg`;
    4. the CDN at `https://{SteamCdn.Host}/store_item_assets/steam/apps/{key}/library_hero.jpg` through
       `_fetchCover`.
  - The Steam folder comes from `SteamFolder`, read under `_gate`. Without it, only the CDN is asked.
  - One fetch per key at a time: a dictionary of tasks under `_gate`.
  - Only real failures are remembered for the run; "no source yet" never is.
  - The picture is checked, written to a temp file outside `_gate`, then moved into place with
    `File.Move(…, overwrite: true)` under `_gate`. The move happens only while the library is open; otherwise the
    temp file is deleted.
  - One log line per failure, written only while the library is open. Nothing is thrown.
- No schema change, no change to the refresh, `Steam.cs` or `FoundGame`.

## Acceptance criteria

- [x] Tests through the library interface, in `CoverTests.cs` or a new file beside it, for each case in design
  step 1, Tests:
  - lookup order: the flat cache, then the newest hashed folder, then the CDN; a second call is served from
    `heroes/`; a game opened before any refresh is found the same way;
  - games: an uninstalled Steam game; no Steam folder; a manual game;
  - a rebuilt library with different ids;
  - failures: a CDN failure is not retried in the run, with one log line; concurrent calls share one fetch;
  - closing: a library disposed mid-fetch leaves nothing in `heroes/`.

  *(`HeroTests.cs`, beside `CoverTests.cs`: 11 tests, one per case, the failure case for an error, a timeout and a
  picture the check rejects. "No Steam folder" is a folder that is not there: see Comments.)*
- [x] `dotnet test` passes. *(211 tests, green.)*
- [x] The benchmark figures do not move: nothing calls the new method yet. *(Not run: nothing in App calls
  `GetHeroAsync`, and opening the library or refreshing it does no new work. The constructor only sets one more folder
  path.)*

## Notes

- Ground rules: Core changes come with behaviour tests through the library interface only.
- `source_key` for Steam is digits only (`Steam.cs:73-76`), so it is safe in a file name.
- Steam rows are never deleted (`Library.cs:722-735`), so `heroes/` needs no cleaning.

## Comments

### 2026-12-13 — implemented on branch `store-ux/03-hero-art`

The library can now give a Steam game's hero art on request. It looks first in its own saved copies, then in
Steam's cache, then on the CDN, and never throws. Nothing calls it yet, so nothing on screen changes. Core only:
`Library.cs`, plus 11 new tests in `HeroTests.cs` (211, green). `Steam.cs`, `FoundGame`, `AppCache`, the refresh and
the schema are unchanged.

**What exists now**

- **`Library.GetHeroAsync(Game) → Task<string?>`**: the path of a picture file, or null.
  - Under `_gate`, the game's `source_key` is read with one query that also requires `source = 'Steam'`, together
    with `SteamFolder` (the setting, else the detected folder). A manual game, a row that is gone or a closed library
    gives null.
  - Then, in order:
    1. `<data>/heroes/steam-{key}.jpg`;
    2. `{SteamFolder}/appcache/librarycache/{key}/library_hero.jpg`;
    3. the `library_hero.jpg` with the latest last-write time among the folders inside `librarycache/{key}`.
       Steam's own folder names are listed; no path is built from text read out of a file. A folder that cannot be
       listed counts as one without the picture.
    4. the CDN, `https://shared.steamstatic.com/store_item_assets/steam/apps/{key}/library_hero.jpg`
       (`SteamCdn.Host`), through `_fetchCover`. That is `SteamCdn.Fetch` in the app, with its 20 s timeout, 8 MB cap
       and no redirects.
  - Steps 2 and 3 run only when `SteamFolder` is not null. Steam's files are returned where they are: not copied,
    not decoded (`ponytail:`, see Left over).
  - The file is named by the Steam key, not by the id, so a rebuilt library still finds it.
- **One download per key**: `_heroDownloads`, a `Dictionary<string, Task<string?>>` read and written under `_gate`.
  - Under the lock, a caller finds the task under way and awaits it. Otherwise it starts one with `Task.Run`, so
    the download never starts under the lock or on the caller's thread, and adds it to the dictionary. The task
    removes itself under the same lock as it ends, so it is always added before it is removed.
  - Also under that lock, `heroes/` is looked at once more. A download that ended between the first look and the
    lock is then served, and not started again.
- **Writes**: the bytes are checked with `Pictures.Check`, as a downloaded cover is, and written to
  `heroes/steam-{key}.jpg.tmp`, both outside `_gate` and on the pool. Then, under `_gate`:
  - a closed library deletes the temp file and gives null;
  - an open one `File.Move(…, overwrite: true)`s it into place.
- **Failures**: an exception from the fetch (an error, the timeout's `TaskCanceledException`) or from the check
  adds the key to `_heroFailures` for the life of the `Library` object and writes one log line, under `_gate` and
  only while the library is open:
  `"<name>" has no hero art; it is not asked for again until the launcher is next started (<address>): <reason>`.
  - Later calls for that key return null without asking or logging. Steps 1–3 come before this check, so a picture
    that later reaches Steam's cache is still found. Only a failed download is remembered; "nothing there" never is.
  - Anything else that goes wrong (the query, the registry) is caught too, logged once per call, and gives null.
- `Library.Open`'s `fetchCover` doc now says the fetch is for "a cover or hero art".

**How it was checked**

| Done | Seen |
|---|---|
| `dotnet build GameLauncher.slnx -p:Platform=x64` | 0 warnings, 0 errors |
| `dotnet test GameLauncher.slnx -p:Platform=x64` | 211 passed (200 before), 0 failed |
| The 11 hero tests 6 more times | all passed every time, about 0.65 s per run |
| Each rule broken on purpose, one at a time, in a scratch copy of `Library.cs` (restored afterwards, not committed) | no failure memory: the 3 failure cases fail. Named by id: 6 fail, the rebuilt library among them. No shared download: the concurrency test fails. No closed-library check before the move: the closing test fails. First hashed folder instead of the newest: the order test fails. Steam's cache before the own copy: the order test fails |

The tests (`HeroTests.cs`), through the library's public interface only. They use a made-up Steam folder, as
`SteamTests` does, and an injected fetch that never answers covers and answers hero art as each test says:

- **Lookup order**: the plain file in Steam's cache, then the newest of three hashed folders. The newest is neither
  first nor last by name, and nothing is copied. With the cache gone, the CDN: the bytes land in
  `heroes/steam-990000010.jpg` with no `.tmp` left beside it. Asked again, even with Steam's file back, the saved
  copy is served and the network is asked once.
- **Before any refresh**: in a reopened library with no refresh, one game is found in a hashed folder, the other on
  the CDN.
- **An uninstalled game**: two uninstalled games. The one whose art Steam still keeps is served in place; the other
  comes from the CDN.
- **No Steam folder**: the override is pointed at a drive that is not connected, so only the CDN is asked, though
  the old Steam's cache has the file. A test library cannot have no folder at all: with none given, it asks the
  registry, which names the real Steam on a developer's machine. The code skips steps 2–3 for null, and a folder
  that is not there ends the same way.
- **A manual game**: null, no request, no `heroes/` folder.
- **A rebuilt library**: `library.db*` deleted and the two games found again in the other order, so each has the
  other's old id. Each still gets its own picture, with no new request.
- **Failures** (an `HttpRequestException`, a `TaskCanceledException` like the CDN client's timeout, an HTML page):
  null twice, one request, exactly one log line, nothing in `heroes/`. A picture that then appears in Steam's cache
  is served. A reopened library asks the CDN again and saves what it gets.
- **Concurrency**: 8 calls on pool threads while the CDN holds its answer. None completes before it answers; all
  give the same path, and there is one request.
- **Closing**: the library is disposed while the CDN holds its answer. Then it answers a valid picture. The call
  gives null, `heroes/` holds no file, a call on the closed library gives null, and the log has no hero line.

Not run: the app and the benchmark. Nothing calls the method (third box above).

**Left over**

- For ticket 07: the part before the download runs on the caller's thread. That is the lock (behind a refresh's
  `Save`, like every other library call), one query, a registry read when no folder was given, two `File.Exists`
  checks and one listing of `librarycache/{key}`. Only the download, the check and the write are on the pool. This
  is small disk work, but if the page calls it from the UI thread and that shows, wrap the call in `Task.Run` there.
- The design's known limit stands. Some games' heroes exist only in Steam's hashed CDN layout and in no local cache.
  For those the plain CDN address fails, which is logged once per run, and the page shows its fallback.
- `ponytail:` Steam's cached files are served without a decode check, to avoid a whole decode at each page open. A
  file Steam is still writing reaches the page as it is. Check it in `InSteamsCache` if Steam is ever seen to leave
  broken ones.
- A temp file that cannot be written, or a move that is refused, also counts as a failed download for the run. Asking
  again at every page open would not help a full or refusing disk. In that case a `.tmp` may stay in `heroes/`. It is
  never served, and the next download overwrites it.
- `SteamCdn`'s doc comment in `Steam.cs` still says the network is used for covers only. The ticket keeps `Steam.cs`
  unchanged; its 20 s timeout and 8 MB cap already fit hero art, which is 0.5–1 MB.
