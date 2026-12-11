# 09 — Covers for Steam games

Status: done
Blocked by: 04, 08
Spec: `.scratch/launcher-v1/spec.md` — user story 4

## What to build

Steam games show their real covers.

Start by settling two open facts and record them under Comments: how Steam's local library cache stores
covers, and the address scheme of Steam's public image CDN.

- Core: a Steam game's cover is taken from Steam's local library cache and copied into the data folder. When
  the cached file is missing, the cover is downloaded from the public CDN. Covers are fetched in the background
  after discovery, and the library notifies the interface as each one arrives.
- A cover that cannot be obtained is logged, leaves the placeholder in place and is tried again on the next
  refresh. A cover failure never fails the Steam integration or delays discovery.
- This is the only network access in v1.

## Acceptance criteria

- [x] The two findings are written under Comments.
- [x] Test: a discovered game whose cover is in the local cache gets a cover file inside the data folder.
- [x] Test: with the cache file missing, the cover is fetched from the network source.
- [x] Test: with the cache file missing and the network failing, discovery still succeeds, the game has no cover, and the next refresh tries again.
- [x] By hand: a real Steam library shows covers, and tiles fill in without blocking the grid. *(On the real Steam installation the covers were counted by a script, not looked at: the tiles are the player's games. The filling-in was watched and measured on a made-up library — see Comments.)*

## Notes

- The network source is the third substitutable edge, used only by this ticket's tests; keep it as narrow as fetching bytes from an address.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-11 — implemented on branch `feat/09-steam-covers`

**Finding 1: how Steam's local library cache stores covers**

Checked read-only against the Steam installation on the development machine on 2026-12-11. Only shapes and counts
were looked at and recorded: no name or id of the player's games is written anywhere.

- The cache is the folder `<Steam>\appcache\librarycache`. It holds one folder per app, named by the app id (918 on
  this machine), and one file of its own, `assetcache.vdf`.
- An app's vertical cover is `librarycache\<app id>\<path>`, where the path is the one Steam's app cache
  (`appcache\appinfo.vdf`, the file ticket 04 already reads an app's type from) gives under
  `appinfo/common/library_assets_full/library_capsule/image/<language>`. The path has one of two shapes, and both
  are in use side by side:
  - a plain name, `library_600x900.jpg` (243 of the 407 apps that have a capsule in the app cache);
  - a name inside a folder named by 40 hex digits: `<hash>/library_capsule.jpg` (121 apps) or
    `<hash>/library_600x900.jpg` (43 apps).
- The hash cannot be guessed. Every picture of an app has its own (one app's header, hero, logo and capsule use up
  to four different ones), and it is not the SHA-1 of the cached file (compared for 119 files, none matched). The
  only way to the file is the path in the app cache.
- All 407 apps with a capsule have an `english` picture; 77 of them list other languages too. The app cache also
  lists a second picture twice the size (`image2x`: `library_600x900_2x.jpg`, `<hash>/library_capsule_2x.jpg`), but
  Steam keeps none of those on disk.
- The cached cover is a JPEG of 300 by 450 pixels: all 341 that are on this disk. The "600x900" in the name is the
  size developers upload (Steamworks documentation, "Library Assets": the Library Capsule); the file of that name is
  half that, in the cache and on the CDN alike, and the `_2x` file is the 600 by 900 one.
- Not every app the app cache knows has its cover on disk: 341 of 407. The ones Steam's own library has shown seem
  to be there (an inference from the numbers, not something that was checked). Of the 14 apps installed here, 13
  have a capsule in the app cache and all 13 files are on disk; the 14th has no capsule at all and is one of the two
  tools the launcher does not list. So all 12 games the launcher lists on this machine have their cover in the cache.
- The rest of an app's folder: `header.jpg`, `library_header.jpg`, `library_hero.jpg`, `library_hero_blur.jpg`,
  `logo.png`, each plain or inside a hash folder; the same with a language at the end (`header_russian.jpg`); and
  `<40 hex digits>.jpg` directly in the folder, which is the app's small icon (474 of 491 such files carry the icon
  hash of their app).
- **The older layout.** Until Steam's client moved to a folder per app (2024–2025), the pictures lay directly in
  `librarycache` as `<app id>_library_600x900.jpg`, `<app id>_header.jpg`, `<app id>_icon.jpg` and so on. That is
  known from public descriptions only (community guides; Valve documents neither layout): this machine has not one
  such file. The launcher does not read it: a Steam client that still runs has updated itself, and a cover that is
  not found on disk is simply asked of the CDN.

**Finding 2: the address scheme of Steam's public image CDN**

Checked on 2026-12-11 with the ids of well-known games only, picked without looking at the player's library:
Valve's own Portal 2 (620), Counter-Strike 2 (730), Dota 2 (570) and Deadlock (1422450), the Steamworks
redistributables entry the launcher already knows (228980), and in one request to Valve's store interface a few
more Valve entries and one other widely known game.

- **The scheme:** `https://shared.steamstatic.com/store_item_assets/steam/apps/<app id>/<path>`, with the same path
  as in the local cache: `library_600x900.jpg`, or `<hash>/library_capsule.jpg`.
- What it rests on:
  - Valve's public store interface (`api.steampowered.com/IStoreBrowseService/GetItems/v1`, no key needed) answers,
    per app, `asset_url_format: "steam/apps/<app id>/${FILENAME}?t=<time>"` and `library_capsule:
    "library_600x900.jpg"` (Portal 2, Counter-Strike 2) or `"<hash>/library_capsule.jpg"` (Dota 2, Deadlock): the
    very path the local app cache holds. The `?t=` only defeats caches; the CDN answers the same without it.
  - Valve's own store page (`store.steampowered.com/app/620`) loads its pictures from
    `https://shared.akamai.steamstatic.com/store_item_assets/`.
  - Steamworks documentation ("Library Assets") names the picture: the Library Capsule.
  - Trial requests: Portal 2's plain path and Dota 2's hashed path both answer 200 `image/jpeg`.
- Hosts. `shared.steamstatic.com`, `shared.fastly.steamstatic.com` and `shared.akamai.steamstatic.com` send the same
  bytes (52,764 for Portal 2's cover), and so do the older `cdn.akamai.steamstatic.com`,
  `cdn.cloudflare.steamstatic.com` and `steamcdn-a.akamaihd.net` under `/steam/apps/<app id>/…`.
  `shared.cloudflare.steamstatic.com` answers 301 to `shared.steamstatic.com`. The launcher asks
  `shared.steamstatic.com`: the name with no CDN company in it, and the one Valve's own redirection points to.
- An answer is 200, `Content-Type: image/jpeg`, with a `Content-Length` (30 to 53 KB for the covers tried; 145 KB
  for a `_2x`) and `Cache-Control: public, max-age=…`. A request with no `User-Agent` and no `Accept` header is
  answered the same. The CDN also answers over plain HTTP; the launcher never asks that way.
- **When there is no vertical cover the CDN answers 404**, with a 146-byte `text/html` body (`<html><head><title>404
  Not Found</title>…`). Seen for a file name that does not exist under Portal 2, and for `library_600x900.jpg` under
  228980, an entry that has no cover. There is no redirection and no stand-in picture.
- The plain name outlives the hashes: `…/apps/570/library_600x900.jpg` and `…/apps/1422450/library_600x900.jpg`
  still answer 200, although the current cover of both has a hashed path (for Dota 2 the two files differ: 46,024
  and 50,694 bytes, so the plain one is an older picture). A hashed file's name without its folder is 404. The plain
  name is therefore a usable guess when the app cache gives no path, at the price of a cover that may be out of date.
- Not every capsule is a `.jpg` with one of the usual names: Valve's Steam Deck entry has `portrait.png`.

**What exists now**

- A Steam game gets its cover in the background, after the refresh that found it has returned:
  - from Steam's own file when it is there and Windows can decode it;
  - otherwise from the CDN, decoded the same way before anything is kept;
  - the picture is then written, byte for byte, to `<data folder>\covers\<game id>.jpg` (the extension of where it
    came from), the game's `cover` is set, and `Changed` is raised: once for each cover.
  Steam's cache is only read. The copy is the launcher's own: it is there when Steam has dropped its file, and
  before any refresh.
- Four covers at a time, the ones that are on this machine first. A game whose cover is on its way is not asked
  about again by a refresh that comes meanwhile, and a game that has a cover is never asked about again.
- A cover that cannot be had costs one line in the log — `"<name>" has no cover yet; the next refresh asks again
  (<address>): <reason>` — and nothing else: the game keeps the name placeholder, the refresh has long since
  answered "Steam: ok", and the next refresh (the next start, or the Refresh button) tries again.
- Core, inside: `FoundGame` grew `Cover`, a `CoverSource(File, Address)`: where the store has the cover, as a file
  on this machine that need not be there and as the same picture on the network. The Steam integration fills it
  for every game it lists, from the path the app cache gives. A path is followed only when it has one of the two
  known shapes (`name.jpg|png`, or that inside a folder of 40 hex digits); otherwise, and when the app cache gives
  none, the cover goes by the plain name `library_600x900.jpg`.
- Core's public surface: `Library.Open` grew a fifth optional parameter, `fetchCover`
  (`Func<Uri, Task<byte[]>>`): the third substitutable edge, "the bytes at an address" and no wider. Nothing else
  changed; `Game.Cover` is as ticket 08 left it, and there is no schema change.
- `SteamCdn` (in `Steam.cs`) is what the launcher passes there, and the launcher's only use of the network:
  - HTTPS, the host `shared.steamstatic.com`, the default port: any other address is refused before a request is
    made;
  - a redirection is a failure and is not followed; no cookies are kept or sent;
  - 20 seconds for the whole answer, 8 MB at most;
  - the request is the line `GET <path> HTTP/1.1` and a `Host` header, and nothing more: .NET's client adds no
    `User-Agent`, and the CDN answers without one.
- An app manifest whose `appid` is not a number of up to ten digits is skipped and logged like any corrupt
  manifest: the id now goes into a file's path and a network address as well as into the `steam://` link.
- App. A Steam cover is a picture cover, so the tile needed nothing to show it. Two changes:
  - `LibraryViewModel` queues one look at the library for a burst of `Changed`, not one for each cover;
  - a tile whose picture fails to load (the file is gone, or is no picture any more) shows the name placeholder
    instead of an empty card. This closes the note ticket 08 left under "Not done".
- No new string, no new dependency.
- `dotnet build`, `dotnet test` (73 tests: the 58 from before and 15 for Steam covers) and `dotnet publish -c
  Release`, all with `-p:Platform=x64`, pass with no warnings.

**Tests behind the acceptance criteria** (`tests/GameLauncher.Tests/SteamTests.cs`, through the Core interface, real
SQLite in a temporary folder. Steam is the folder tree the tests write, with made-up app ids: manifests, a binary app
cache that now carries cover paths, and a library cache. The pictures are PNG files the tests make. The network is a
function handed to `Library.Open` that writes down every address it is asked for and answers what the test tells it
to; unless a test says otherwise it never answers at all.)

- in the local cache — `A_discovered_game_whose_cover_is_in_the_local_cache_gets_a_cover_file_inside_the_data_folder`
  (one game with a plain path and one with a hashed path; the files are inside the data folder and hold Steam's
  bytes; the network is not asked; `Changed` comes three times, for the games and for each cover; the covers are
  still there after a reopen with Steam's cache deleted)
- from the network — `With_the_cache_file_missing_the_cover_is_fetched_from_the_network_source` (the refresh returns
  with both games and no cover while the network has not answered yet; the addresses asked are exactly the CDN's,
  a hashed path for the game the app cache knows and the plain name for the one it does not; a second refresh asks
  nothing)
- the network failing —
  `With_the_cache_file_missing_and_the_network_failing_discovery_still_succeeds_the_game_has_no_cover_and_the_next_refresh_tries_again`
  (two cases: the request fails, and what arrives is a 404 page instead of a picture; the refresh says "Steam: ok",
  the game is listed with no cover, nothing is written to the covers folder, the log says so, no cover is
  announced; the next refresh asks again and the game gets its cover)
- beyond the criteria:
  - `A_cached_cover_that_cannot_be_shown_is_fetched_from_the_network_instead`
  - `A_cover_path_of_no_known_shape_in_the_app_cache_is_not_followed` (seven cases: up and out of the cache folder
    with either slash, out and back in through a hash folder, another computer's name, a query after the name,
    another extension, an empty path; a picture lying where the path leads is not picked up, and the address asked
    is the plain one)
  - `Covers_are_fetched_a_few_at_a_time` (16 games: more than one request at once, never more than four, each
    address once)
  - `A_cover_in_the_cache_does_not_wait_behind_covers_from_the_network`
  - one more case of `One_corrupt_app_manifest_skips_only_that_game`: an `appid` that is a path.
- Each rule was seen failing once. Sixteen deliberate breaks of `Library.cs` and `Steam.cs` each made the tests that
  should notice fail: the local cache not looked at; the network never asked; the refresh waiting for the covers; a
  failed cover never asked for again; a game with a cover asked about again; all downloads at once; one at a time;
  the app cache's path followed as it is; the network's bytes not checked; an arriving cover not announced; an
  unusable cached file ending the attempt; an `appid` that is no number let through; another of the app's pictures
  taken (the hero); Steam's file used where it lies instead of copied; the double-size picture taken; the cached
  covers not put first.

**Checked by hand** (display at 150 %, Windows in English and dark; state read through UI Automation)

- The network edge alone, on the launcher's own client. `SteamCdn.Fetch` refuses, before any request: plain HTTP,
  another `steamstatic.com` host, `shared.steamstatic.com.example`, another port, an address with the host hidden
  behind `@`, a `file:` address. Against a local socket that plays the server, the client itself: the whole request
  is the request line and `Host`; a cookie the server sets is not sent back; a 302 fails and is not followed; a 404
  fails; 9 MB fails at the 8 MB limit, with and without a `Content-Length`; a server that says nothing fails after
  20.0 s.
- The real CDN, once, with Portal 2 on a made-up Steam folder that holds nothing else: the refresh returned after
  27 ms with the game and no cover; the cover was there after 575 ms, `covers\1.jpg`, 52,764 bytes, 300 by 450, the
  same bytes a plain download of the address gives.
- The real Steam installation, read only, with the network replaced by a counter: 12 games, 12 covers, all of them
  files inside the data folder, all there 85 ms after the refresh began; the network was asked 0 times. This is
  what allowed the next point: on this machine the real build needs no network for its covers.
- The real published build on the agent's test library, with no click on any tile and no screenshot kept (the tiles
  are the player's games): the window was up after 0.7 s; a second later 14 of the 18 tiles showed a picture — the
  12 Steam games and the two manual games that have a cover — and the other four, manual games without one,
  showed their name. Counted two ways that agree: the text elements of each tile, and how much of each card is one
  colour (92–98 % for the four, 8–74 % for the fourteen). The library has a cover for 12 of 12 Steam games; the
  covers folder went from 2 files to 14; no "has no cover yet" line; Refresh changed nothing and became enabled
  again; no message bar; no crash marker.
- Everything that needs covers to be missing, slow or broken, on a *check build*: the same sources, copied outside
  the repository and published with the data folder, the Steam folder and the "network" taken from environment
  variables, and launching switched off. Its Steam is a made-up folder of 120 games with generated covers: 48 in
  the local cache, 54 only on the network, 6 nowhere, 6 with an unusable file in the cache and a good one on the
  network, 6 for which the network sends something that is no picture. Its network is a folder that answers after
  0.4 s, or with a 404.
  - First start: the window is up after 0.5–0.7 s with every tile showing its name. The covers from the cache are
    all on screen within the next second, the ones from the network follow four at a time, and each tile changes
    in place. In the end 108 games have covers, 72 addresses were asked, and the log has twelve "has no cover yet"
    lines, six with the 404 and six with Windows' reason for refusing the bytes.
  - This run is where "cached covers first" comes from: in library order the cached covers of the second row
    waited behind downloads.
  - With the six missing pictures put on the "network" and Refresh pressed: 12 addresses asked (the twelve games
    without a cover, no other), the six tiles fill in, the other six keep their names, Refresh becomes enabled
    again. A third Refresh asks only for those six.
  - Scrolling while the covers arrive, measured inside the check build on a fresh data folder: the grid driven up
    and down at 4,000 px/s for 8 s, a new position every frame, starting 0.3 s after the window. 82 covers arrived
    during it, in 67 looks at the library. Interface-thread frames: median 6.3 ms, 95th percentile 6.4 ms, longest
    19.8 ms, none over 33 ms. The same scroll with every cover already there: longest 6.7 ms.
  - A cover file deleted from the data folder, and one overwritten with text: both tiles show the name of their
    game, also after scrolling to the end of the grid and back, and no other tile shows a name over its cover.
  - No crash marker after any of these runs.

**Left for a human to check**

- Start the published `GameLauncher.exe` normally and look at your own library: every Steam tile should have its
  cover within a second of the first start (they are copied from Steam's cache; nothing is downloaded while Steam
  has them all, as it did on 2026-12-11). Whether they look right — the crop, the sharpness of a 300 by 450
  picture on a 150 by 225 tile at your display scale — was not looked at by anyone.
- The download with a game of your own. It was not tried, on purpose, and it happens only for an installed game
  whose cover Steam's cache does not have. That request tells Valve's CDN which app's cover is wanted, from your
  address, as Steam's own client and the store page do; it carries nothing else. If a Steam tile keeps showing its
  name, `logs\<date>.log` in the data folder has the reason in a "has no cover yet" line.
- The same without a connection, on a real network: here it was a test and the check build's stand-in. A hotel
  login page instead of a picture is the "not a picture" case.
- Scroll by hand while covers arrive. On this machine there is little to see: twelve covers are there in under
  0.1 s.
- The light theme and Russian: nothing here adds a string or a colour; the placeholder a failed picture falls back
  to is ticket 08's.

**Decided here — veto freely**

- The host is `shared.steamstatic.com`, and only that one.
- The English cover at the size Steam's own library shows it, 300 by 450 (marked `ponytail:` in `Steam.cs`). Not
  the cover in the player's language, and not the double-size `image2x`, which Steam does not keep on disk and
  which would have to be downloaded for every game.
- With no usable path from the app cache, the plain name `library_600x900.jpg` is tried in both places. For an app
  that has no vertical cover at all that is one 404 and one log line on every refresh, for good. Remembering "has
  none" would need a column.
- A cached file that cannot be decoded is passed over without a log line of its own: the network is asked, and only
  that failing is logged.
- The picture is kept exactly as it came, after Windows has decoded all of it once; nothing is re-encoded.
- Four at a time. 20 seconds, 8 MB, no redirection. No `User-Agent`: the CDN answers without one today; should it
  stop, covers fail the gentle way and a neutral header is one line.
- A failed cover is tried again by the next refresh and by nothing else: no timer, no back-off, no notice on
  screen. With many games and no connection that is one log line per game per refresh (the log is bounded in
  files, not in size).
- The cover file is written under the library's lock, together with the database: a cover is some tens of
  kilobytes, and nothing is written once the library is closed. (Ticket 08 writes a chosen picture outside the
  lock because that one can be 64 MB.)
- A download in flight is not cancelled when the library closes; its answer is dropped.
- `Changed` is raised once per cover, and it is the App that makes one look out of a burst.
- The edge is a function parameter of `Library.Open`, not an interface.
- The older, flat layout of Steam's cache is not read (see Finding 1).
- An `appid` has to be a number.

**Not done, for later tickets**

- A cover file that has gone from the data folder is not fetched again: the game still has its cover as far as
  the database knows, and the tile shows the name. A place for ticket 12, or for a "repair" of its own.
- A cover Steam has replaced since (a new picture under a new hash) is not picked up: a game that has a cover
  keeps it. Nothing deletes cover files either, as ticket 08 already says.
- Covers are looked for among the games a refresh found installed. A game that was uninstalled before it got one
  stays without (ticket 05 keeps such games).
- Larger libraries. Each look at the library reads all of it, and a burst of covers causes several: measured with
  120 games. The first start with thousands of Steam games, none of which has a cover yet, belongs in ticket 14's
  benchmark.
- The reason Windows gives for bytes that are no picture, "The component cannot be found. (0x88982F50)", goes into
  the log as it is.
- The agent's test library now holds the covers of the Steam games in its own `covers` folder.
