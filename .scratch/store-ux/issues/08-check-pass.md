# 08 — The check pass and side-by-side screenshots

Status: done
Blocked by: 05, 06, 07
Spec: `.scratch/store-ux/spec.md` — all acceptance criteria, especially 21, 23, 24
Design: `.scratch/store-ux/design.md` — Acceptance Criteria, Verification Steps

## What to build

The whole change checked as one, and shown to the author beside the Store.

- **The benchmark:** five runs each of `--benchmark` and `--benchmark-steam`, on the default GPU (RX 9070 XT),
  against ticket 02's baseline. The medians and the pass rule's verdict go into Comments.
- **Screenshots at 1600 × 1000**, in light, dark and high contrast, from a temporary data folder:
  - the library;
  - a hovered tile;
  - an uninstalled tile;
  - a game page with hero;
  - a game page with the fallback;
  - a narrow window.

  Place them beside the Store captures on one page: an HTML file outside git. The captures are in
  `.omc/research/microsoft-store/` of the main checkout, the first path `git worktree list` prints. The narrow
  window has no Store capture and is judged alone.
- **Human step:** send the page to the author and wait for approval. The session's report names the file's
  absolute path.
- **By hand:** keyboard and Narrator over the shell, the tile and the page, with animation effects on (the
  check-build recipe) and off, at 100 % and 150 %.
- **Records:** `spec.md` and `design.md` get `Status: done` only after the author approves the screenshots
  (AC 23). Anything found goes into Comments, as a fix here or as a new ticket.

## Acceptance criteria

- [ ] The benchmark passes: `first-frame-ms` ≤ 1000, no UI-thread frame over 33 ms, and the GPU pass rule holds on
  the default GPU (RX 9070 XT). (AC 21)
  *(First frame and the GPU rule hold; the hover pass is 0.040 ms over its limit, at the edge of the author's
  allowance. Frames over 33 ms remain in the hover pass (0–2 per run) and the looking pass (0–3), none in the
  baseline: gen-2 garbage collections, ticket 10. See Comments.)*
- [x] `dotnet test` passes. (AC 22) *(272 passed.)*
- [x] The author has approved the side-by-side screenshots (a human step). (AC 23) *(Approved 2026-12-14.)*
- [x] `PRODUCT.md` and the strings match what was built. (AC 24) *(Two lines of `PRODUCT.md` fixed; 148 keys in EN
  and RU; the Russian UI read through UI Automation.)*
- [ ] Every acceptance criterion of tickets 05–07 is still true on the published build.
  *(Every ticked box re-checked holds. Not re-run here: a real mouse drag of the title bar, Ctrl+F from Settings by
  key, the mouse's back button, double-click on a tile, and pages opened one after another at 160 Hz. The open
  boxes of 05–07, Narrator and the frames over 33 ms, stay open. See Comments.)*

## Notes

- GPU runs: on the default GPU, the AMD Radeon RX 9070 XT, alone. The author declined to set "Power saving"
  (2026-12-13), so there are no integrated-GPU runs and no `.omc\igpu-build\` copy; run the ordinary publish folder.
  The `gpu-share-*` keys stay in the output as information. A run counts only with the display on: first check that
  one `--benchmark` run's frame intervals are about 6.25 ms (160 Hz), not 31 ms. See ticket 02's Comments.
- Ground rules: every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark
  switches. `%LOCALAPPDATA%\GameLauncher` is never touched.
- The Store captures are Microsoft's UI: they stay out of git.

## Comments
### 2026-12-14 — the check pass, on branch `store-ux/08-check-pass`

`main` at `ef62802` was checked as one change. Two boxes are ticked: `dotnet test` (AC 22), and `PRODUCT.md` with
the strings (AC 24). AC 23 is the author's. AC 21 stays open: the GPU pass rule and the first frame hold, but the
hover and looking passes still have a few frames over 33 ms. They are garbage collections (ticket 10). The box for
tickets 05–07 stays open: their Narrator and frame boxes are still open, and five items were not re-run (listed
below). Two new tickets are `needs-triage`: 09, a crash as the window closes, and 10, the GC frames.
Status `ready-for-human`.

**Commits**

- `dc91529` docs: `PRODUCT.md` says that the rail never widens and folds in a narrow window, and that a hovered
  cover's Play starts the game.
- The docs commit with these Comments, tickets 09 and 10, and the `design.md` Changelog.

**Builds and data**

- Published: `ef62802`, `dotnet publish` Release x64, version `1.0.0+ef62802…`. Every UI Automation check ran on
  it.
- Check build: `ef62802` with ticket 07's and ticket 08's hooks, driven by environment variables and never
  committed. The screenshots, Play's contrast and the tile and page captures ran on it.
- Baseline: `.omc\baseline-build\` (`4077f9c`, ticket 02).
- Every run used the benchmark switches or `--data-folder` on a temporary copy of ticket 07's test library, with
  seven closed sessions and two favorites added. Steam's `librarycache` was read for hero art, never written. No
  game was started but `Character Map (test)`. `%LOCALAPPDATA%\GameLauncher` was not touched. Captures are
  PrintWindow of the launcher's window. No Windows setting was changed.

**AC 21, the benchmark** (open)

At 160 Hz: the frame median is 6.2 ms in every run. Five alternating rounds; median (min–max). The limit is the
baseline median + its spread + 20 % of the median.

| | baseline `4077f9c` | `ef62802` | limit | verdict |
|---|---|---|---|---|
| `--benchmark` first frame, ms | 361 (358–374) | 403 (398–562) | ≤ 1000 | holds |
| GPU ms per frame, scroll | 0.160 (spread 0.006) | 0.190 (0.183–0.194) | 0.198 | holds |
| GPU, looking | 0.190 (0.007) | 0.217 (0.208–0.220) | 0.235 | holds |
| GPU, hover | 0.160 (0.008) | 0.240 (0.239–0.243) | 0.200 | 0.040 over: the allowance's lower edge |
| frames over 33 ms, scroll | 0 in each run | 0 in each run | none | holds |
| frames over 33 ms, looking | 0 in each run | 0, 3, 1, 1, 1 (longest 33.0–46.2) | none | fails |
| frames over 33 ms, hover | 0 in each run | 0, 0, 2, 1, 1 (longest 29.1–37.3) | none | fails |
| longest scroll frame, ms | 13.1 | 19.4 | | |
| hover frame p95, ms | 6.7 | 12.8 | | |
| memory at the end, MB | 333 | 424 | | |
| `--benchmark-steam` first frame, ms | 345 (327–356) | 359 (341–401) | ≤ 1000 | holds |
| grid ready, ms | 502 | 503 | | |
| GPU, Steam | 0.143 (0.013) | 0.165 (0.163–0.168) | 0.185 | holds |
| frames over 33 ms, Steam | 0 in each run | 0 in each run | none | holds |

`gpu-share-AMD-Radeon-RX-9070-XT` is 100 in every pass.

- The scroll pass meets the design's wording ("no UI-thread scroll frame over 33 ms") and the spec's ("no frame
  > 33 ms while scrolling").
- The ticket's box asks for no UI-thread frame over 33 ms at all, and the hover and looking passes fail that.

**The hover pass's late frames**

- Ticket 07 counted 21–22 frames over 33 ms per hover pass; ticket 06 counted none. Here there are 0–2 per run.
  Ticket 07's runs were slower throughout: its baseline also had 14 looking-pass frames over 33 ms and a 572 ms
  first frame, against none and 361 ms here.
- A second series ran three rounds each of the baseline, `ca7e4c3`, `f42f9ec` and `ef62802`. One run of nine after
  ticket 06 had a hover frame over 33 ms (`f42f9ec`). The hover p95 is bimodal, 7.2–8.3 or 12.5–12.9 ms, in all
  three commits, so ticket 07 added nothing here.
- The cause: frame logs and the runtime's GC events (in check builds) put every hover frame over 28 ms at a gen-2
  garbage collection, with Play and without it. The baseline has 5–15 gen-2 collections per hover pass; `ef62802`
  has 20–24, longer ones, and the process grows to about 420 MB. More covers are decoded, because more tiles fit on
  screen, and the glow decodes each hovered cover again for its colour. The figures are in ticket 10.
- Play's own share: slow frames (over 10 ms) that do not fall at a collection. There are 26–52 per pass with Play
  (median 47) and 11–43 without it (median 26). Ticket 06 saw 19–29 against 8–16. The allowance asks for "no late
  frames from Play". That is still the author's call, as ticket 06 left it.
- No small, safe fix: decoding fewer covers, taking the colour from the picture already shown, or a GC latency mode
  each trades memory or picture quality. Written up as ticket 10.

**Crash as the window closes (ticket 09)**

- One `--benchmark` run of `ef62802`, in round 4, wrote `ok` and then ended with 0xC000027B, a stowed exception.
- A build logging first-chance exceptions caught it in 2 of 16 runs. It happens inside `Window.Close()`, after
  `Closed` has run, with no managed exception and no `ProcessExit`.
- It is not the glow: a build without the glow crashed too.
- The baseline ran 0 of 8 runs with it. Nothing in the app records it.
- Written up as ticket 09, with the counts per build.

**Screenshots and the side-by-side page (AC 23, for the author)**

- The page: `C:\Users\el-diablo\AppData\Local\Temp\claude\s\516710597540\scratchpad\t08\side-by-side.html`,
  outside git. Its images are in `side-by-side-files\` beside it (31 MB), and it opens by double-click.
- Eighteen screens: the library, a hovered tile, an uninstalled tile, a game page with hero art, a game page with the
  fallback, and a narrow window.
  - Each is in dark, light and high contrast.
  - Size: 1600 × 1000 epx at 150 %. The narrow window is 600 × 1000 epx.
  - High contrast is simulated in the app's own process, as in tickets 06 and 07.
- Each row sits beside the matching Store capture, with a one-line caption saying what to compare:
  - the grid views beside `04-gaming.png` and `05-hover-poster.png`;
  - the pages beside `02-pdp-game.png`;
  - the narrow window, which has no Store capture, alone.
- In the light screens the caption buttons' glyphs are faint, because the check build forces the app's theme while
  Windows stays dark. The page says so.

**Tickets 05–07 re-checked**

Ticket 05, the shell (published build, UI Automation):

- The title bar's hit test at 1600 × 1000, from the window under each point:
  - caption to the left and right of the search;
  - client over the search, x 801–1599 of 2400 px, centred;
  - client over Back on a page.
  - No real mouse drag this time.
- Back is hidden off a page in a wide window. Each rail item's fill is 96 × 87 px (64 × 58 epx), as in ticket 05.
  Library is selected.
- The rail: Library, Favorites, Recent, Steam, Added manually, Hidden, Settings.
- Ctrl+F puts focus in the search Edit from the grid and from the game page, wide and narrow. In a narrow window the
  search unfolds first.
  - From Settings it was not re-run by key: another app, not touched, held the foreground for the rest of that run.
- Tab goes search → Library → Hidden → Add game. Shift+Tab goes back the same way.
- Space on a tile opens the page: Back is enabled and focus is on Play.
- Back, invoked or by Alt+Left, puts focus back on the tile.
- Narrow window:
  - Back is disabled; the menu button is named "Navigation"; the search is an icon button.
  - The pane opens with Settings at 95 × 87 px. Settings keeps its look and name through narrow, the pane open,
    and wide again.
- Searching while Settings shows, with Hidden as the last view, selects Hidden. The empty library's link opens
  Settings. No crash log was written.
- Typing "Half" gives Games: 1. Clearing it gives 19.

Ticket 06, the tile (check build and published build):

- The shimmer, with covers set 4 s late: a band crosses a placeholder about every 1.6 s (seen at 2.2–2.4 and
  3.8–4.0 s, not at 2.6–3.6 s); covers show by 9 s. With animations off the band lies still, identical in ten captures.
- The glow is in the cover's colour on the coloured and saturated covers and neutral on the grey one.
- Animations off, three tiles hovered: no scale or lift, and edge, glow and hover strip show at once. This held in
  eight runs.
- The focus ring shows. A missing cover file shows the name on the placeholder, with the hover strip.
- Names: the tile is "Half-Life: Alyx, 19 h 56 min, favorite"; its Play is "Play Half-Life: Alyx" and cannot take
  keyboard focus. The tooltip comes from `x:Uid`, unchanged since `ca7e4c3`.
- Play:
  - Play on Broken Game shows the failure bar, and focus goes to its tile.
  - Play on Character Map (test) started Character Map, closed at once, and the launcher minimized.
  - Enter on that tile showed the bar too, but it was still up from Play, so this does not tell the two apart.
- With not-installed games shown (299 games), the uninstalled Half-Life 2 tile reads "…, not installed" and has
  no button.
- The cover flight to the page and back lands on the cover (captures every 50 ms).
- Double-click was not re-run.

Ticket 07, the game page (check build captures, published build for UI Automation):

- Hero art: from Steam's cache, faded into the page. Scrolled, it moves up more slowly than the page (seen on a
  capture; the rate was not measured here). Before the first refresh, The Witcher 3's comes from the launcher's
  `heroes\` folder and Half-Life 2's from Steam's cache.
- With no art to find, the fallback shows at once (Portal's at 53 ms) and stays when the answer, no art, comes at
  about 520 ms; No Art Anywhere, with no cover either, keeps a plain header.
- Art held back 2.5 s: the fallback shows at 18 ms and the art fades in over it in about 200–250 ms (captures every
  40 ms). With animations off it shows in one step.
- Manual games:
  - Poster Cover shows its blurred cover.
  - Character Map's icon and Grey Cover's colourless cover keep a plain header.
  - Play on the colourless cover is in the accent colour.
- Play's contrast, re-measured:
  - The cover colours are 5.18:1 or better in every state, and Dark Cover is 13.97–19.25:1.
  - The accent Play on a colourless cover is 2.87 pressed in dark, and 2.50 pressed and 4.10 pointer-over in light.
    Ticket 07 left this to the author.
- The round buttons are 48 × 48 epx with corner 24. Each one's name equals its tooltip: Add to favorites / Remove
  from favorites, Hide, Remove from library. Remove is not in the tree for a Steam game.
- The uninstalled page has Play disabled and "Not installed" shown.
- Play on the manual Broken Game shows the bar, and focus stays on Play.
- A new Name saved changed the heading, the tile and the database.
- High contrast: solid colours, no art, the system's Play.
- Pages one after another: run three times, but the display had gone to sleep (frame median 31 ms), so the runs do
  not count. This waits for the display at 160 Hz.

**AC 24, `PRODUCT.md` and the strings** (ticked)

- `PRODUCT.md` said "an always-compact navigation rail". It now says that the rail never widens into a pane and
  folds behind a menu button in a narrow window, with the search folding into an icon button.
- It said that double-click and Enter start a game. It now adds the Play that a hovered cover shows.
- The hero-art line and the colour exception were already right.
- `Strings\en-US` and `Strings\ru-RU` have the same 148 keys.
- Russian, read through UI Automation, shows every app string in Russian. The rail reads Библиотека, Избранное,
  Недавние, Steam, Добавленные вручную, Скрытые, Параметры.
- English is left only in Windows' and WinUI's own parts: the caption buttons, the scroll bar, the "Ctrl+F" key
  tip, and the command bar's "More options" in a narrow window. None of these is an app string.

**Tests**

`dotnet test GameLauncher.slnx -p:Platform=x64`: 272 passed, 0 failed.

**Left for the author**

- [x] Approve the side-by-side page (AC 23). Then `spec.md` and `design.md` get `Status: done`.
- [ ] Narrator over the shell (05), the tile's name, time played and Play (06), and the page's round buttons (07).
- [ ] The keyboard at 100 % scale and with animation effects off in Windows. These checks ran at 150 % only, and
  animations were turned off in the app alone, because no Windows setting may change.
- [ ] Ctrl+F from Settings by key, the mouse's back button, double-click on a tile, and a real drag of the title bar.
- [ ] The accent Play's contrast on a colourless cover (from ticket 07).
- [x] Whether the hover pass meets the allowance; ticket 10.
- [x] Triage tickets 09 and 10.
- [ ] Pages one after another at 160 Hz, when the display is on.

### 2026-12-14 — the author approved the side-by-side page

The author approved the side-by-side page (AC 23), sent as one self-contained file with the same 18 screens. `spec.md`
and `design.md` are now `Status: done`. This ticket stays `ready-for-human` for AC 21 and the author's checks above;
tickets 09 and 10 wait for triage.

### 2026-12-14 — closed at the author's request

The author asked to close every store-ux ticket. The boxes still unticked here were not checked, and this ticket is
closed without them: Narrator, the keyboard at 100 % scale with Windows' animation effects off, and the frame boxes
that the light verification rule (ticket 10's Comments) replaced.
