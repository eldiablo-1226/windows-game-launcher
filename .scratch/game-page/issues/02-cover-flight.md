# 02 — The cover flies between the grid and the page

Status: ready-for-agent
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

- [ ] By hand, with animation effects forced on in a check build: the cover flies in and out in 250 ms by the motion curve, from the first and the last visible tile and from a tile scrolled far down.
- [ ] By hand: no tile is left lifted, scaled or with its bright edge after coming back.
- [ ] By hand: with animation effects off, the views swap at once and nothing flies.
- [ ] By hand: the swap from the tile's picture (decoded at 225 epx) to the page's (300 epx) is not visible; if it is, the page's image is shown only once loaded.

## Notes

- This machine has "Animation effects" off; a check build that ignores the setting is how the motion was seen in the polish pass (see the commit `dd4fe06`).
- Ground rules as in ticket 01.

## Comments
