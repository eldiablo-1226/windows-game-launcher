# 05 — Cover tint and parallax

Status: ready-for-agent
Blocked by: 01
Spec: `.scratch/game-page/spec.md` — user stories 9, 12, 13
Design: `.scratch/game-page/design.md` — Cover tint, Motion and performance

## What to build

The header glows with the cover's own colour, and that glow sits behind the page as it scrolls.

- `CoverTint.Of(file)`: the dominant colour of a cover, or none; decoded at 32 × 48 pixels off the interface thread;
  4-bit-per-channel buckets without low-saturation, very dark and very light pixels; the fullest bucket averaged;
  cached by path and last write time for the life of the window.
- The header's background: a `RadialGradientBrush` from the colour at `CoverTintDark` or `CoverTintLight` opacity
  (new tokens in `App.xaml`) at the centre, behind the cover, to transparent at the edge. None in high contrast.
- The page shows untinted first; the tint fades in by `MotionPage` on the compositor, or at once with animation
  effects off.
- The background in a `ParallaxView` on the page's scroller, moving half as far as the page over the header's height.
- The tint and the background are not in the accessibility tree.
- The page's cover gets the far shadow of a raised tile, at rest strength (`TileShadowFarBlur`, `TileShadowFarOffset`,
  `TileShadowDark`/`TileShadowLight`), none in high contrast: the design's Layout asks for it and ticket 01 left it
  out as belonging to no ticket.

## Acceptance criteria

- [ ] Test or check: a self-check of the colour rule on small generated pixel arrays (a red poster gives red, a grey one gives none, a dark poster with one saturated area gives that area's colour), runnable without the interface.
- [ ] By hand: in dark and light themes the glow is visible but never makes text harder to read; in high contrast there is none.
- [ ] By hand: opening a page never waits for the colour; the interface thread shows no frame over 33 ms while it is computed.
- [ ] By hand: on a page that scrolls, the glow moves at half the page's speed.

## Notes

- Seeing motion on this machine (Animation effects off) takes more than ignoring the setting in `Motion.cs`: the
  platform's own animations read it too. The check-build recipe ticket 02 used is in `game-page-02-handover.md` in the
  shared side-session notes folder; never commit it.
- The colour rule is presentation and lives in App; a pure function on a pixel array keeps it checkable without a window.
- Ground rules as in ticket 01.

## Comments
