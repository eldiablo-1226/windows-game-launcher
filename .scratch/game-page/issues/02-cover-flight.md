# 02 — The cover flies between the grid and the page

Status: done
Blocked by: 01
Spec: `.scratch/game-page/spec.md` — user stories 2, 7
Design: `.scratch/game-page/design.md` — Opening and leaving, Motion and performance, Risks

## What to build

The cover moves from its tile into the page's header on the way in, and back into its tile on the way out.

- The item template's cover card gets a name the grid can prepare (`CoverCard`). Opening: the tile is put at rest
  at once, the grid prepares the animation on the item, the page's cover starts it once loaded. Back: the page
  prepares its cover, the grid starts it on the item after scrolling it into view; the flight is dropped if the
  item still is not realized.
- `Motion` sets the connected animation service's duration and curve from `MotionPage` and `MotionEase`; forward
  uses the platform's default configuration, back the direct one.
- With "Animation effects" off in Windows, nothing is prepared or started.

## Acceptance criteria

- [x] By hand, with animation effects forced on in a check build: the cover flies in and out in 250 ms by the motion curve, from the first and the last visible tile and from a tile scrolled far down. *(Forcing them on took more than `Motion.cs`: see Comments. The way back uses the basic configuration, not the direct one, which keeps its own 150 ms.)*
- [x] By hand: no tile is left lifted, scaled or with its bright edge after coming back.
- [x] By hand: with animation effects off, the views swap at once and nothing flies.
- [x] By hand: the swap from the tile's picture (decoded at 225 epx) to the page's (300 epx) is not visible; if it is, the page's image is shown only once loaded. *(Not visible: the page's image is shown as before.)*

## Notes

- This machine has "Animation effects" off; a check build that ignores the setting is how the motion was seen in the polish pass (see the commit `dd4fe06`).
- Ground rules as in ticket 01.

## Comments

### 2026-12-12 — implemented on branch `ai/relaxed-clarke-e9714a`

The cover flies from its tile into the page's header and back into its tile, through `Motion`, in `MotionPage`
(250 ms) by `MotionEase`; with Animation effects off nothing is prepared or started. Checked with frame bursts on a
check build that forces animation on, and on the published Release build as it is. Core is unchanged; no new test
(196 tests, green).

**What exists now**

- **`CoverCard`**: the card of the item template (the neutral card with the picture, the name in its place, and its
  edge; not the favorite plate, the not-installed label or the bright edge of a raised tile) and the page's cover card
  (internal, so the window can hand it to `Motion`).
- **`Motion`**: `CoverFrom(grid, item)` and `CoverFrom(cover)` prepare the flight, `CoverTo(cover)` and
  `CoverTo(grid, item)` start it; every one of them does nothing with Animation effects off. Before preparing,
  the connected animation service takes `MotionPage` as its duration and `MotionEase` as its curve.
- **Opening** (`Games_ItemClick`): the tile is put at rest at once (`Motion.Settle`), the grid prepares the flight on
  the item, the page shows, the keyboard goes to Play, and the page's cover starts the flight in the same turn: it is
  in the tree already (collapsed until then), and its 300 epx picture decodes while the cover is in the air. The
  platform's default configuration (gravity: the cover rises a little on its way).
- **Back** (`GoBack`): the page prepares its cover; the grid comes back at its offset, the item is scrolled into view
  if it is not realized, its tile is put at rest, and the grid starts the flight on it. With no tile, or no game, the
  flight is cancelled, so no frozen snapshot is left on top of the window.
- **Deviation: the way back flies the basic configuration, not the direct one.** The direct configuration does not
  take the service's duration and curve: it runs 150 ms by its own decelerating curve (the configuration table of
  Microsoft Learn's "Connected animation" page), and the first criterion asks for 250 ms by the motion curve both
  ways. The basic configuration flies the same straight path with them. `Motion` says so in a comment.
- **Addition: a tile cut off by the grid's edge is brought whole into view before the cover lands on it**
  (`ScrollIntoView`, which moves the grid the least distance and leaves a tile already in full view where it is). The
  platform aims the flight at the part of the tile that shows: before this, the cover of the tile cut by the window's
  bottom edge was squeezed into a wide, short strip on its way down. Only when a flight lands: with animation effects
  off the grid comes back at exactly its offset, as after ticket 01. From a tile in full view the offset is exactly
  the same with the flight too.

**How it was checked**

Forcing animation on took more than the polish pass's check build. Ignoring `UISettings.AnimationsEnabled` in
`Motion.cs` alone left no visible flight: the platform's connected animation reads Windows' Animation effects
itself, through `Windows.UI.dll`'s `UISettings`, and ran in a single frame. The check build, never committed, also
patched the `SystemParametersInfoW` import of `Windows.UI.dll` and `Microsoft.ui.xaml.dll` in its own process, to
answer "on" when asked about client-area animation. Windows' setting was not touched. The patch is kept in the
shared side-session notes, for tickets 05 and 06.

A copy of the 5,000-game test library (its Steam folder pointed at the copy's made-up Steam), window 2000 × 1250 px
at 150 %, started by a PowerShell script with `--data-folder`. The same script sent the input (`SendInput`), read the
focus through UI Automation, and took frame bursts: whole-window screenshots about 20 ms apart (a few runs at 12 and
60 ms). A frame's time is counted from the input. Positions were read off the frames. Screenshots are kept outside
the repository.

| Done | Seen |
|---|---|
| Click on the last tile in full view (row 2, column 6) | the flight starts about 38 ms after the click; of the way to the header: 30 % at 51 ms, 55 % at 76 ms, 75 % at 114 ms, 86 % at 151 ms, 94 % at 195 ms, in place by about 290 ms. That is `MotionEase` (0,0,0,1) over 250 ms from the start |
| The mouse's back button from that page | the same curve back: 37 % at 52 ms, 54 % at 71 ms, 68 % at 96 ms, 82 % at 133 ms, 95 % at 195 ms, landed by 252 ms |
| Click on the first tile; the mouse's back button | in and out, a short way: tile and header are both at the top left |
| Click on the tile cut off by the window's bottom (row 3, column 6); Alt+Left | in from it whole; back as described under Addition (squeezed before it, whole after) |
| End (the 5,000th game), a click on a tile of the last full row; the mouse's back button | in and out; the keyboard back on that tile |
| Keyboard only: Left, Space, Alt+Left | in and out; the grid before opening and after coming back: 0 of 100,000 sampled pixels differ |
| Back 90 ms into an opening flight, the tile clicked again 90 ms later | the second opening flies; nothing frozen on screen; Back then is ordinary |
| Opened by a click, the pointer moved off the tile's place, Alt+Left | the tile pixel for pixel (0 of 7,140 sampled) as it is at rest after the pointer has crossed it and left |
| Opened by a click, back by the mouse's button with the pointer still on the tile | the tile is up, and pixel for pixel (0 of 7,140) as it is when hovered afresh: it is under the pointer, not left over |
| The published Release build as it is (Windows' Animation effects off): click, back, a cut-off tile | the page and the grid at once, nothing in the air; the grid comes back exactly where it was, the cut-off tile too (only that tile's own pixels differ: its selection) |
| The picture swap: a first opening, and the same game opened again with its picture decoded long before | the two alike: one frame with no cover as the page appears, then the tile's picture comes in faint and brightens as it flies (the platform's cross-fade into the page's cover). It reaches the header as the same picture; no change to a sharper one can be told at the end, so the page's image is not held back |

**Benchmark** (ticket 14's switches, in one sitting: the published Release builds of `197ef54` and of this branch,
six rounds per switch, the two builds alternating and their order swapped each round; 24 runs, all `ok`, none
preparing its library). Median, with the worst in brackets:

| | first frame, ms | grid ready, ms | longest frame, ms | frames over 33 ms | longest frame while looking, ms |
|---|---|---|---|---|---|
| `--benchmark`, before | 365 (785) | — | 12.9 (13.6) | 0 (0) | 24.6 (26.9) |
| `--benchmark`, after | 363 (369) | — | 13.0 (13.2) | 0 (0) | 24.3 (24.8) |
| `--benchmark-steam`, before | 334 (338) | 481 (519) | 18.8 (18.8) | 0 (0) | — |
| `--benchmark-steam`, after | 339 (355) | 483 (500) | 18.7 (18.8) | 0 (0) | — |

Within v1's acceptance (first frame within 1 s, no frame over 33 ms) and no different from before: the benchmark
never opens a page, and the tile only gained a name. The worst first frame is the sitting's first run.

**Left over**

- One frame with no cover as the opening flight begins: the grid has gone and the platform draws the flight from the
  next frame. Keeping the grid one frame longer would hide it; not done for 16 ms.
- The flight was seen only through the check build's patch, not with Windows' Animation effects really on. A person
  with them on can check it in a minute: open a game from the grid, go back.
- With animation effects off, the page's cover card is empty for one frame until its picture decodes, as after
  ticket 01.
- Light theme, high contrast and 100 % scale were not looked at here (ticket 06's pass). Only the card flies: a
  favorite's star plate and the not-installed label stay on the tile.
