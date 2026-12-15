# 14 — App: the Genre button and the benchmark's online world

Status: ready-for-agent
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
- [ ] `--benchmark-steam` baseline stored before the first edit; its line is quoted in Comments.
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
- [ ] Every new string exists in en-US and ru-RU.
- [ ] `dotnet test` passes.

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
