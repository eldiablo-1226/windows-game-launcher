# 06 — Documents and the check pass

Status: ready-for-agent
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

- [ ] `PRODUCT.md` and the v1 spec's note are updated.
- [ ] Benchmark: first frame within 1 second, no frame over 33 ms, figures within the run-to-run spread of the build before the page.
- [ ] By hand: every user story of the spec holds in each of the conditions above; anything that does not is fixed or recorded as a new ticket.
- [ ] `dotnet test` passes.

## Notes

- Seeing motion on this machine (Animation effects off) takes more than ignoring the setting in `Motion.cs`: the
  platform's own animations read it too. The check-build recipe ticket 02 used is in `game-page-02-handover.md` in the
  shared side-session notes folder; never commit it.
- Compare benchmark builds by alternating runs of the two executables in the same sitting: the absolute figures move with the machine's state (the polish pass of 2026-12-12 saw 341–353 ms in the morning and 462–487 ms in the afternoon for the same build).
- Ground rules as in ticket 01.

## Comments
