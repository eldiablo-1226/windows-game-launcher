# 04 — Button colours and the fallback blur

Status: ready-for-agent
Blocked by: none
Spec: `.scratch/store-ux/spec.md` — acceptance criteria 15, 17, 20; Constraints (accessibility)
Design: `.scratch/store-ux/design.md` — D5, fallback picture; step 2

## What to build

The pure colour code the game page will need, tested without a window.

- `CoverTint.ForButton((byte R, byte G, byte B) fill) → ButtonColours`, in `CoverTint.Colour.cs`, with tuples
  only (the test project has no `Windows.UI.Color`):
  - the text is black or white, whichever contrasts more with the fill;
  - pointer-over and pressed move the fill 8 % and 16 % lightness away from the text colour;
  - the second line of the button uses the same foreground at full opacity.
- `CoverTint.Blur(bgra, w, h)`: a box blur, three passes, in `CoverTint.Colour.cs` (no Windows types there).
- `CoverTint.Small(file)` in `CoverTint.cs`: the cover decoded to 32 × 48 BGRA on demand, sharing the decode code
  `Of` uses; nothing new is cached.

## Acceptance criteria

- [ ] `CoverTintTests`, over a grid of fills (dark, light, mid-grey, saturated, the 0.18-luminance crossover):
  - every state's contrast is at least 4.5:1;
  - pointer-over and pressed move away from the text.
- [ ] A test of `Blur`: a single bright pixel spreads, and the total brightness stays within 1 %.
- [ ] `dotnet test` passes; nothing on screen changes yet.

## Notes

- Disabled (not installed) uses the system's disabled button style, so `ForButton` has no disabled state.

## Comments
