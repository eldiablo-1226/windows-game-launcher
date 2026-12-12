# 06 — Documents and the check pass

Status: done
Blocked by: 02, 03, 04, 05
Spec: `.scratch/game-page/spec.md` — all user stories; Implementation Decisions, Performance
Design: `.scratch/game-page/design.md` — Accessibility, Motion and performance

## What to build

The product's documents say what the launcher now does, and the whole page is checked as one.

- `PRODUCT.md`: a single click opens the game page; double-click and Enter start the game; there is a game page.
- `.scratch/launcher-v1/spec.md`: a note under Further Notes that the game page spec supersedes the interface
  section's "no separate game page" and its Out of Scope line; the v1 text itself stays as the record.
- The check pass, on the published build: the benchmark switch before and after the page, and by hand every user
  story in dark, light and high contrast, with animation effects on and off, at 100 % and 150 %.
- The spec's and design's Status lines set to done; the figures and anything found go into this ticket's Comments.
- Left over from ticket 01, to settle here:
  - Listen to Narrator on the page's header (ticket 01 read heading level and order through UI Automation only).
  - Back disappears when the grid returns, and the pane's menu button slides under the pointer: a quick second
    click on Back opens the pane. **Decided by the author on 2026-12-12:** keep the Back button always visible,
    disabled while the grid or the settings show, as Windows Settings does (design.md updated). Build it here.
- Left over from ticket 02, to settle here:
  - One frame with no cover at all as the opening flight begins.
- Left over from ticket 03, to watch for here: once, a single scripted click on a tile was followed by a launch from
  the page (not seen again in 42 tries; someone was using the machine then, so a key reaching the focused Play button
  is the likely cause). If it shows up again, find out why.
- Left over from ticket 04, to settle here:
  - Listen to Narrator on a refused detail (ticket 04 saw one announcement per refusal through UI Automation only).
  - Closing the window while typing in a Details field was not tried; the typed value is probably lost. Save the
    fields on the window's close, as Back already does (`GamePage.SaveFields`), if so.
  - When a game's saved working folder has since been deleted, saving any other detail is refused at the Working
    folder row until it is fixed. Core's rule; decide whether that is right or record it as a ticket.
  - Older than the game page: after Add game, the keyboard goes to the first tile rather than the new one when the
    new tile is far down the grid. Record it as a ticket if it holds.
- Left over from ticket 05, to settle here:
  - The glow lowers secondary text contrast in the dark theme from 9.48:1 to 5.21:1 at worst on the test covers
    (4.81:1 for the worst colour the rule keeps); ticket 05 read "never harder to read" as staying above 4.5:1.
    **Decided by the author on 2026-12-12:** keep the tokens as they are (0.25 / 0.2); above 4.5:1 is the bar.
  - Faint rings in the glow's outer part (an 8-bit gradient this dim has few steps).
  - The cover's shadow shows through the not-quite-opaque card of an icon cover and of the no-cover card.
  - Not looked at: a not-installed Steam game's page with the glow, 100 % scale, a narrow window; the fade-in only
    through the check build.
  - The flight has been seen only through the check build; look at it with Windows' Animation effects really on,
    both ways, in light theme and at 100 % too.

## Acceptance criteria

- [x] `PRODUCT.md` and the v1 spec's note are updated.
- [x] Benchmark: first frame within 1 second, no frame over 33 ms, figures within the run-to-run spread of the build before the page.
- [x] By hand: every user story of the spec holds in each of the conditions above; anything that does not is fixed or recorded as a new ticket.
- [x] `dotnet test` passes.

## Notes

- Seeing motion on this machine (Animation effects off) takes more than ignoring the setting in `Motion.cs`: the
  platform's own animations read it too. The check-build recipe ticket 02 used is in `game-page-02-handover.md` in the
  shared side-session notes folder; never commit it.
- Compare benchmark builds by alternating runs of the two executables in the same sitting: the absolute figures move with the machine's state (the polish pass of 2026-12-12 saw 341–353 ms in the morning and 462–487 ms in the afternoon for the same build).
- Ground rules as in ticket 01.

## Comments

### 2026-12-12 — done on branch `ai/competent-jackson-ce3e3a`

The documents say what the launcher does now, Back stays in the pane, every leftover of tickets 01–05 is settled, and
the whole page was checked on the published Release build in twelve conditions. Core changed in one rule (with a
test); 200 tests, green.

**What changed**

- **`PRODUCT.md`**: a single click on a cover opens the game's page; double-click and Enter start the game; a bullet
  says what the game page holds and points at this spec. The operating context says the page is one click away.
- **`.scratch/launcher-v1/spec.md`**: a note under Further Notes, "Superseded by the game page": the game page spec
  replaces the interface section's "There is no separate game page in v1" and the Out of Scope line "A separate game
  details page"; the v1 text stays as the record.
- **Back** (the author's decision): the pane's Back button is always shown and enabled only while a game's page is
  (`IsBackButtonVisible="Visible"`; `ShowGame` sets only `IsBackEnabled`). With the pane folded behind its button
  (Minimal), Back and the menu button sit side by side over the content's corner, so the library's and the settings'
  titles now move 72 epx clear instead of 32 (before the fix "Library" lay under the menu button); the page still
  moves 40 epx down. The spec's Interface line and its "veto freely" note say so.
- **A field being typed in when the window closes is saved** (ticket 04's leftover, which held: on the build before,
  "Closed While Typing" typed into Name and the window closed by its Close left the old name in the database). The
  window's `Closed` calls `GameView.SaveFields()`, as Back does, before the application's handler closes the library.
- **A working folder that has gone no longer blocks the other details** (ticket 04's leftover; decided here). On the
  build before, renaming a game whose saved working folder had been deleted was refused at the Working folder row,
  and the typed name stayed in the Name field looking saved, never to be saved until retyped. Core's
  `EditManualGame` now leaves a working folder given as it is saved unchecked; a new folder must still exist, and
  launching still reports `WorkingFolderMissing`. Test:
  `A_working_folder_gone_since_it_was_saved_does_not_stop_the_other_details_being_changed`.
- **Ticket 07** (`issues/07-add-game-focus.md`, `needs-triage`): after Add game, the keyboard goes to the first tile
  when the new game's tile is far down the grid. It held: a game named "Microsoft® Windows® Operating System" was
  added and UI Automation found the keyboard on "Aa Red Poster". Older than the page, so a ticket of its own.
- The spec's and the design's `Status:` lines are `done`.
- **The page is made the first time a game is opened** (found by the benchmark, below). With the page in the window
  from the start, if only collapsed, every start's first frame came about 10 ms later than the build before the page,
  outside the run-to-run spread. `MainWindow.Page()` now makes the page (with its Alt+Left accelerator) and adds it in
  place of the library on the first open; until then nothing refers to it. (`x:Load="False"` was tried first:
  `FindName` from a `Window`'s content does not realize a deferred element, so the first open crashed.)

**How it was checked**

On the published Release build (`dotnet publish -c Release -p:Platform=x64`), one PowerShell process starting the
app with `--data-folder` on a copy of the ready test library (5,000 manual games with generated covers, a made-up
empty Steam) plus seeded games: red, grey, dark, pale yellow and navy covers, an icon cover, no cover, Character Map as
a harmless running game, a game played 2 h 5 min three days ago, a game whose working folder is gone, a not-installed
Steam game. It drove the window by UI Automation and synthetic input (guarded: keys only with the launcher in front,
clicks only with it under the pointer), read the database and the log, and took screenshots and 20 ms screenshot
bursts. Animation effects are off on this machine; "on" is a check build that ignores the setting and patches the
platform's reading of it (ticket 02's recipe, never committed).

| Scale | Theme | Animations off | Animations on (check build) |
|---|---|---|---|
| 150 % | dark | 37/37 | 37/37 |
| 150 % | light | 37/37 | 37/37 |
| 150 % | high contrast | 37/37 | 37/37 |
| 100 % | dark | 37/37 | 37/37 |
| 100 % | light | 37/37 | 37/37 |
| 100 % | high contrast | 37/37 | 37/37 |

The twelve ran on the build with the page in the window from the start. After the page was made on first open, the
six 150 % conditions ran again on the final build (dark, light and high contrast, animations off and on): 37/37 each.
A first open by Space in a 900 px wide window (pane folded) made the page with Back enabled beside the menu button and
the page 40 epx down; a name typed there was saved when the window closed.

The 37 checks, by user story: 1 (click opens the page, keyboard on Play, Back enabled), 3 (Right, Space), 4 (Enter on
a tile and a double-click each launch once; the failure shows in the grid's bar and the page's bar), 5 (the pane's
Back, Alt+Left, the mouse's back button each return to the tile), 6 (a game opened from 50 % down the grid returns to
50 % with the keyboard on its tile), 8 ("Added manually · 2 h 5 min · Last played 2026-12-09"), 9–11 (yellow, navy,
icon, no cover: page shown, screenshots), 13 (page scrolled to 0, 50 and 100 % in a 700 px high window: parallax
screenshots), 14 (Play starts Character Map, the launcher minimizes; back, keyboard on Play), 15 (not-installed Steam
game: Play disabled, "Not installed", keyboard on Add to favorites, nothing launched), 16 (missing executable: the
page's bar names the reason, keyboard on Play), 17 (favorite on and off, database follows, keyboard on the toggled
button), 18 (Hide returns to the grid; Unhide in Hidden keeps the page), 19 (Esc cancels the question; Remove returns
to the grid, row gone), 20–22 (name by Enter, Esc puts back, arguments by Tab, folder, executable by picker, cover by
picker, Use the icon: database follows each), 23 (empty name and missing folder refused, each with one
LiveRegionChanged event naming the message), 24 (no Details on a Steam game's page), 25 (the menu: Play, Add to
favorites, Hide, Remove from library), 26 (Add game stays a dialog; Esc adds nothing), and Back in a narrow window.
Stories 2 and 7 were looked at in the bursts: with animations on the cover flies from its tile and lands in about
200 ms, and flies back to the tile at the same scroll offset in about 200–210 ms (dark and light, 100 % and 150 %);
with animations off the page is there whole in the next frame and nothing moves. Story 12: in high contrast the page
has no glow and no shadow and uses the system's colours (screenshots). UI Automation read the page in order: the
cover image named by the game, the name as heading level 1, the played line, Play, Add to favorites, Hide, Remove
from library, "Details" as heading level 2, then Name, Cover, Executable file, Launch arguments, Working folder.

**Ticket 03's stray launch**: watched in every run: no launch followed a single click in any pass, and each
run's log had exactly the four launches the run asked for.

**Benchmark** (`--benchmark` and `--benchmark-steam`, 5,000 games, 2400×1350 at 150 %), the build before the page
(`e4ea113`, published from a temporary worktree) and this branch alternated six rounds each, order swapped every
round, each comparison in one sitting. Median (range):

Sitting 1, with the page in the window from the start (collapsed):

| Figure | Before the page | This branch |
|---|---|---|
| `--benchmark` first frame, ms | 363 (360–368; one cold start at 800) | 370 (367–378) |
| `--benchmark-steam` first frame, ms | 330 (327–333) | 342 (338–347) |

Outside the spread, so the page is now made on first open (above). Sitting 2, the final build:

| Figure | Before the page | This branch |
|---|---|---|
| `--benchmark` first frame, ms | 360 (356–366) | 363 (360–372) |
| longest frame, ms | 12.85 (12.6–13.5) | 12.6 (12.5–12.9) |
| frames over 33 ms | 0 | 0 |
| longest frame while looking around, ms | 23.9 (22.4–25.1) | 24.15 (21.9–26.0) |
| memory, MB | 319 (316–321) | 324 (320–329) |
| `--benchmark-steam` first frame, ms | 330.5 (327–334) | 332 (329–336) |
| grid ready, ms | 481 (474–509) | 475.5 (470–485) |
| longest frame, ms | 18.75 (17.0–18.8) | 18.75 (18.7–18.8) |
| frames over 33 ms | 0 | 0 |
| memory, MB | 243 (241–244) | 243 (240–243) |

Within v1's acceptance (first frame well within 1 s, no frame over 33 ms) and within the build before's run-to-run
spread. Memory with covers is about 5 MB higher (the page's code; not an acceptance figure). In sitting 1 two of this
branch's runs had one frame over 33 ms while looking around (34.1 and 41.3 ms); the final build had none.

**Leftovers, settled**

- Ticket 01, Narrator on the page's header: UI Automation confirms the order and the heading levels (above); hearing
  it needs a person (below).
- Ticket 01, Back that came and went: built as the author decided (above). Back, then a quick second click on the
  same spot, leaves the grid with Back disabled and the pane closed (before, the second click opened the pane); the
  keyboard then sits on the pane's own scroller, as after any click on the pane's empty part. Fine.
- Ticket 02, one frame with no cover as the flight begins: seen, on the first open of a run only, before and after
  this ticket's changes alike. The bursts show the page's first frame with the cover's place empty, then the cover
  coming in faint and landing by about 200 ms; every later open shows the flying cover from the page's first frame
  (from the middle of the grid: in flight at 37 ms). Once per start, one frame, inside the platform's own connected
  animation (most likely its first run in the process); getting round it would mean warming the animation up at
  start, which the first frame pays for. Judged fine; the person's look below says whether it shows at real speed.
- Ticket 03, the stray launch: not seen again (above). Closed unless it comes back.
- Ticket 04, Narrator on a refused detail: one LiveRegionChanged event per refusal, naming the message, in every run;
  hearing it needs a person (below).
- Ticket 04, closing the window while typing: held; fixed (above).
- Ticket 04, a working folder deleted since it was saved: fixed in Core (above).
- Ticket 04, the keyboard after Add game: held; ticket 07.
- Ticket 05, glow contrast: kept as the author decided (0.25 / 0.2; above 4.5:1).
- Ticket 05, faint rings in the glow: visible only with the screenshot's contrast raised four times; an 8-bit
  gradient this dim has few steps and XAML's brushes do not dither. Fine.
- Ticket 05, the shadow through an icon's and the no-cover card: the same shadow a raised tile in the grid casts
  (the shared caster); a cover that is not quite opaque shows it the same way in the grid. Fine.
- Ticket 05, not looked at before: a not-installed Steam game's page with its glow (cyan, Play disabled, "Not
  installed" beside it), 100 % scale (every check), a narrow window (pages and the settings' title clear of Back and
  the menu button), the fade-in with animations off (none: the page is there whole). All fine.
- Ticket 05, the flight with Windows' Animation effects really on: only through the check build here; for the
  person (below).

**Windows settings changed for the pass, and put back**: the app theme (light for the light runs, back to dark:
`AppsUseLightTheme=0`), high contrast (on for the high-contrast runs, back off: flags `0x0`; Windows already named
the scheme "High Contrast Black" before the pass and still does), and display scale (100 % for the 100 % runs, back to
150 %, the recommended value). Setting the scale left an entry for this display under
`HKCU\Control Panel\Desktop\PerMonitorSettings` with `DpiValue=0`, which means "recommended", where there was none:
the same effective setting, left as it is. Animation effects were never changed.

**For a person, about a minute each**

1. Narrator on the page's header: open a game's page, start Narrator (Ctrl+Win+Enter), press Caps Lock+W. Expect the
   name read as a heading, then the played line, then Play.
2. Narrator on a refused detail: on a game added by hand, empty Name and press Enter. Expect "Enter a name." read
   once.
3. Motion with Windows' Animation effects really on (Settings > Accessibility > Visual effects): start the launcher
   and open a game (the first open after a start is where the bursts saw one frame without the cover), then open one
   from the middle of the grid and go back, by click and by Alt+Left, in dark and light. Expect the cover to fly from
   its tile to the header and back with no blink of an empty tile or header. Put the setting back after.
