# 14 — App: the Genre button and the benchmark's online world

Status: in-progress (the benchmark's budgets are not met yet; see Comments)
Blocked by: 08, 12, 13, 17
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 13 (the menu), 14, 15, 23
Design: `.scratch/external-sources/design.md` — D3, D5; App Changes (the Genre button; Genre names); Events and
Notices (S3/N13); Core API (`ForgetOnlineData`, `CountPending`); The benchmark; Agent Runs of the App; Light
verification

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/14-genre-button-and-benchmark`, in the order of the design's table.

## What to build

A Genre button beside Sort filters the grid, and the benchmark measures 5,000 games with keys set against a made-up
online world. This is the only ticket that runs the benchmark.

- **Before the first edit**: one `--benchmark-steam` run from the existing publish folder (ticket 13's build of
  `main`), to store its baseline line in `%TEMP%\GameLauncher.Benchmark\results.txt` (design "The benchmark": today
  the file has no `--benchmark-steam` line). That baseline holds the online code without keys, and a made-up Steam
  without an `appinfo.vdf`, so the run after the change measures what the keys and Steam's own facts add (N24).
- `MainWindow.xaml:162-173`: `GenreButton` after `SortButton`, its `MenuFlyout` built on `Opening`: "All genres", then
  one `RadioMenuFlyoutItem` per present genre sorted by display name in the current culture (`GroupName="Genre"`),
  names from `Genre_{id}` (ticket 12's lookup); its label "Genre" or the chosen name; collapsed while
  `ViewModel.HasGenres` is false.
- `MainWindow.xaml.cs:382-383`: `Genre_Click` beside `Sort_Click`; `:550-555`: `Menu_Opened` names the Genre flyout.
- `LibraryViewModel.cs`:
  - `Genre` (`long?`) beside `Sort` (`:110-112`) → `ShowAnew` (`:366-373`); `genre` passed at `:369`, `:394`, `:396`,
    `:432`;
  - `HasGenres` refreshed off the interface thread on `OnlineDataChanged`;
  - **a library look on `OnlineDataChanged` only while a genre is set** (S3/N13), coalesced like `Changed`
    (`:34-37`);
  - `Empty_NoGenre` in `ShowEmptyState` (`:386-420`); a genre that disappears clears the filter.
- Core: `internal void ForgetOnlineData()` (empties `online`, `game_genres`, `genres` and `steam_descriptions`; covers
  untouched), for the benchmark only; the App sees it through ticket 03's `InternalsVisibleTo("GameLauncher")`.
- `Benchmark.cs`:
  - `OpenLibrary` (`:88-90`) passes `web: new OnlineWorld()`, a handler of about 100 lines answering RAWG (the search,
    with one game of the name asked for, and its details, with generated genres, developer, date and a description),
    SteamGridDB (the autocomplete, grids and heroes, with URLs on `cdn2`) and `cdn2` (one 600×900 JPEG made once with
    `WritePicture`, `:150`);
  - `Prepare` (`:92-132`) writes the made-up Steam of `--benchmark-steam` an `appcache\appinfo.vdf` with two or three
    genres, a developer and a date for each of its 5,000 apps (the layout: `seed.cs`, `SteamTests.WriteAppCache`). A
    folder prepared before has none and is marked ready: it must be made again;
  - `Open` (`:56-85`): `SetKey` for both keys after opening; for `--benchmark`, `ForgetOnlineData()` first (N7),
    because its library is kept between runs; `--benchmark-steam` deletes `library.db*` anyway (`:72-75`);
  - `SteamGames` (`:225-229`): grid ready; the existing scroll pass, which now runs while the refresh writes Steam's
    facts and the pass asks SteamGridDB for covers, recording `sgdb-pending-at-scroll-start`; then wait, polling every
    250 ms, until the refresh has ended (its facts are written before it reports) and `GetGenres()` is non-empty,
    failing after 60 s (K1), and failing at once if a source raised `OnlineFailed` (N16); `genre-ms` (setting `Genre`
    until the next frame); a `genre-` scroll pass while SteamGridDB covers stream in;
  - `--benchmark` keeps its passes; they now run while the pass asks RAWG about its hand-added games in the background
    (AC 23's "keys set").
- Strings (en-US, ru-RU): `GenreButton.Label`, `GenreAll`, `Empty_NoGenre`.

## Acceptance criteria

- [ ] The Genre button sits beside Sort; its menu lists the genres present, in the interface's language, sorted by
      display name; choosing one filters the grid together with view, sort and search; "All genres" clears it; a
      genre that disappears clears the filter. (AC 13, AC 14)
- [ ] The button is collapsed while no game has a genre.
- [x] `--benchmark-steam` baseline stored before the first edit; its line is quoted in Comments.
- [ ] `--benchmark`, one run against the `72105b8` lines (`2026-12-14 17:33:51` and `17:37:47`): `first-frame-ms`
      ≤ 1000, `frames-over-33ms` ≤ 0, `frame-p95-ms` ≤ 9.0, `looking-frames-over-33ms` ≤ 1, `looking-frame-p95-ms`
      ≤ 20.6, `hover-frames-over-33ms` ≤ 0, `hover-frame-p95-ms` ≤ 14.8. (AC 23)
- [ ] `--benchmark-steam`, one run against its stored line: `first-frame-ms` ≤ 1000; `frames-over-33ms` ≤ baseline;
      `frame-p95-ms` ≤ baseline + 2 ms; `genre-ms` ≤ 100; the `genre-` pass: frames over 33 ms ≤ the baseline's
      `frames-over-33ms`, p95 ≤ the baseline's `frame-p95-ms` + 2 ms; `sgdb-pending-at-scroll-start` recorded; no source
      raised `OnlineFailed`. (AC 15, AC 23)
- [ ] A run that missed a budget was rerun once, and both lines are in Comments. If the first `--benchmark` run
      migrated its kept library to schema 9 (the log line of `Library.cs:1447-1448`) and missed `first-frame-ms`, the
      rerun is the one used.
- [x] Every new string exists in en-US and ru-RU. (`GenreButton.Label`, `GenreButton_Chosen`, `GenreAll`,
      `Empty_NoGenre` in both `Resources.resw`.)
- [x] `dotnet test` passes. (850 passed, 0 failed, 2026-12-18 at `025fb63`; the later commit changes the App only.)

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`.
- Before the first edit, one `--benchmark-steam` run from the existing publish folder, to store its baseline.
- One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
- One run of `--benchmark` and one of `--benchmark-steam` against the budgets above; a run that misses a budget is
  rerun once; nothing else (no alternating rounds, no series).
- The benchmark switches are the only app starts in this ticket; they use their own data folder under
  `%TEMP%\GameLauncher.Benchmark\` with a made-up Steam and the made-up online world, and send nothing to the network.

## Notes

- As in store-ux (its design's Changelog, 2026-12-13), a run counts only with the display on: frame intervals of
  about 6.25 ms at 160 Hz, not about 31 ms.
- Line numbers date from `89950c2`; find the code by name if they moved.

## Comments

Written 2026-12-18 by the second agent, while the benchmark's misses are still being looked into. Not final.

### What was done
- `6e0d373`: `Library.ForgetOnlineData` and its test (`GenreTests`).
- `abb5f15`: the Genre button, `LibraryViewModel.Genre`/`Genres`/`HasGenres`, `Empty_NoGenre`, the strings.
- `025fb63`: the benchmark with both keys set, the made-up online world (`OnlineWorld`), Steam's `appinfo.vdf`
  for `--benchmark-steam`, and the `genre-` pass.
- `7c0db46` (review): a look at the library asked `GetGenres` under the library's lock on the interface thread at
  every look while a genre was set. Only a view that finds nothing can have lost its genre, so it asks only then.

### Review of the first agent's code
Read against the ticket and the briefs. Nothing wrong found but the look above. Checked: the button's start
(`ShowGenres` in the constructor, so a library with genres has the button from the first frame); the list read off the
interface thread (`ReadGenres`) and kept for the menu; a genre that goes clears the filter (in the look, in
`ShowGenres`, and `ReadGenres` after `RemoveGame`, which raises `Changed` alone); one queued look per burst
(`QueueLook` serves `Changed` and `OnlineDataChanged`, the latter only while a genre is set); the empty-state
branches; the name for a screen reader (`GenreButton_Chosen`) and the announcement; the order by the interface's
language (`Root/Language`), not `CurrentCulture`; nothing of the benchmark reaches the network (`OnlineWorld`
fails the run at any address it does not know); a folder prepared without `appinfo.vdf` is made again.

### The look in the app
The first agent's pictures in the main session's scratchpad, `shots-14`: the menu and filters in English, Russian
(`21-ru-menu`, sorted by Russian names), the long name in 880 and 500 wide windows (`25`, `26`: in 500 the bar
moves Genre and Show not installed into its overflow, Sort stays), light (`30`-`34`, a check build), the empty
state with a genre (`34`), a genre that went (`09`, `41`), no genres (`40`).

### The benchmark
Baseline, `--benchmark-steam` from the publish of `c0b0e40`, before any edit:
- `2026-12-15 23:59:31`: prepared in this run (first-frame-ms=2111, frame-p95-ms=6.3, frames-over-33ms=0); not used.
- `2026-12-15 23:59:43`, the baseline: first-frame-ms=374, grid-ready-ms=523, frame-p95-ms=6.4,
  frame-longest-ms=19.8, frames-over-33ms=0, covers-requested=0, memory-mb=254.

After the change (`025fb63`), by the first agent:
- `2026-12-16 00:50:59`, prepared in this run, so no measurement: first-frame-ms=2504, frame-p95-ms=6.5,
  frames-over-33ms=0, genre-ms=119, genre-frame-p95-ms=12.5, genre-frame-longest-ms=47.2, genre-frames-over-33ms=2,
  genre-covers-arrived=10.
- `2026-12-16 00:56:11`, the one that counts: first-frame-ms=392 (budget 1000, met), frame-p95-ms=12.5 (budget 8.4,
  **missed**), frames-over-33ms=0 (met), genre-ms=124 (budget 100, **missed**), genre-frame-p95-ms=12.5 (budget 8.4,
  **missed**), genre-frames-over-33ms=0 (met), genre-covers-arrived=10, sgdb-pending-at-scroll-start=0.

`--benchmark` has not been run yet.

What is known of the misses (from the first agent's diagnosing copies, which counted the interface thread's own CPU
time per frame; their windows were kept behind all others, so their frame times are not comparable to a real run,
but the two copies were run alike):
- In both slow passes nearly every late frame is one in which the grid makes a new row of tiles, with nothing of
  ours on the interface thread. A row cost 6.6-7.2 ms of the interface thread's time in the new code and 4.5-4.8 ms in
  the code of `c0b0e40`, steadily, every second of both passes. A row over 6.25 ms misses the 160 Hz frame, and 17
  rows a second are about 10 % of the frames: p95 12.5.
- Looks at the library (SteamGridDB's covers, two a second) and garbage collections account for about 15 late
  frames of a pass, not for the rest. `ShowGenres` costs 0.1 ms.
- `genre-ms` is set (9.7 ms: the read of 3,333 games 7.6, the new list 1.7) and then two frames of making the new
  tiles (about 52 and 57 ms): the same work that costs more per tile.
- A dry run of the library without a window (the same made-up Steam and online world) shows the process's other
  threads busy for about a tenth of one processor while the passes would run: no busy thread of ours that would
  explain a steady slowdown of the interface thread.
- The cause of the dearer rows is not found yet. A diagnosing copy that also records the other threads' time, the
  machine's load and the processor of each frame is built (`c14c`) and waits for a real run.

### For ticket 15
To follow.
