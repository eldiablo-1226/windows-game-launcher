# 04 — Button colours and the fallback blur

Status: done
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

- [x] `CoverTintTests`, over a grid of fills (dark, light, mid-grey, saturated, the 0.18-luminance crossover):
  - every state's contrast is at least 4.5:1;
  - pointer-over and pressed move away from the text.
  *(29 fills, two theories, 58 cases: the text is the one of black and white with more contrast, and every state has
  4.58 to 1 or more, the lowest 4.5835 at rest on (229, 34, 34); the shades' luminance falls under white text and
  rises under black. Contrast and luminance are written out in the tests, not taken from App. All 16.7 million sRGB
  fills, swept once outside the tests: lowest 4.5826, no shade towards the text; see Comments.)*
- [x] A test of `Blur`: a single bright pixel spreads, and the total brightness stays within 1 %. *(Three tests: the
  pixel spreads to its four neighbours and leaves a far one alone; each channel's total, alpha too, within 1 % on that
  picture and on a poster with clear areas and a block against the edges (largest change 0.70 %); a uniform picture
  comes back as it was.)*
- [x] `dotnet test` passes; nothing on screen changes yet. *(`dotnet test GameLauncher.slnx -p:Platform=x64`: 272
  passed, 61 of them new. Nothing in App calls the new code; `Of` gives the colours `main`'s gives, checked by hand.)*

## Notes

- Disabled (not installed) uses the system's disabled button style, so `ForButton` has no disabled state.

## Comments

### 2026-12-13 — implemented on branch `store-ux/04-button-colours`

The colour code the game page's Play button and fallback picture need, tested without a window. Nothing on screen
changes: no page calls it yet (ticket 07 will). Core unchanged; 61 new tests (272, green).

**What exists now**

- **`CoverTint.ForButton(fill)`** (`CoverTint.Colour.cs`) gives a `ButtonColours`: `Rest` (the fill), `PointerOver`,
  `Pressed` and `Foreground`, all `(byte R, byte G, byte B)` tuples, because the test project has no Windows types.
  - The foreground is black or white, whichever has the higher WCAG contrast with the fill. They are equal at a
    luminance of about 0.179, where each has 4.58 to 1, so every fill gets at least that.
  - Pointer-over and pressed are the fill moved 8 and 16 points of HSL lightness (on its 0–100 scale) away from the
    foreground, hue and saturation kept, clamped at black and white. In HSL every channel only grows with lightness,
    so the shades only gain contrast.
  - The button's second line uses the same foreground at full opacity, so the record has nothing for it (said on the
    record). No disabled state: a game that is not installed gets the system's disabled style.
- **`CoverTint.Blur(bgra, width, height)`** (`CoverTint.Colour.cs`): a box blur of radius 2, three passes across and
  three down, so close to a Gaussian (spread about 2.4 pixels). Pixels past an edge repeat the edge's. Alpha is
  blurred like the colours. The sums are kept as whole numbers through all six passes and divided once at the end, so
  no pass rounds away what the next would spread. The radius is a `ponytail:` constant, chosen on paper.
- **`CoverTint.Small(file)`** (`CoverTint.cs`): the cover at 32 × 48, BGRA, straight alpha, decoded off the
  interface thread each time it is asked for; null when the file cannot be read or decoded. Nothing is kept. `Of` and
  `Small` now share one decode, `Decode(file) → byte[]?`; `Of` runs `Dominant` on its pixels and keeps its cache as
  before.

**How it was checked**

`Small` needs a real file and Windows' decoder, so it is not in the test project. It was checked in a throwaway
console app in the session's scratch folder (not committed): `net10.0-windows10.0.22621.0`, compiling App's
`CoverTint.cs` and `CoverTint.Colour.cs` as they are, no packages. It wrote its own made-up covers and called the
real methods; the app itself was not run.

| Done | Seen |
|---|---|
| `Small` on a 600 × 900 PNG poster (red top, a blue band, a yellow disc) | 6,144 bytes (32 × 48 × 4); top (196, 30, 40), disc (240, 200, 20), corner (200, 30, 40), the band's row mixed with red, as in the source |
| `Small` on a 256 × 256 PNG icon, a green disc on clear | 6,144 bytes; the disc (30, 180, 60, 255), the corners (0, 0, 0, 0) |
| `Small` on a text file named `.png`, an empty `.jpg`, a missing path, a folder | null for each, nothing thrown |
| `Small` twice on the poster | two different arrays: nothing kept |
| `Of` on the same files, after the refactor, and `main`'s `Of` in a second throwaway | both: poster (168, 30, 40), icon (29, 179, 59), none for the text file, the empty file and the missing path |
| `Blur` on the poster's and icon's 32 × 48 pixels, stretched linearly to 320 × 480 PNGs and looked at | the poster a smooth wash, the band and disc soft shapes; the icon a soft disc with a dark rim (see Left over) |
| `ForButton` on all 16,777,216 sRGB fills, contrast and luminance computed apart from App | lowest contrast of any state 4.5826, at rest on (207, 13, 204); no pointer-over or pressed moved towards the text |
| The tests' grid | lowest 4.5835, at rest on (229, 34, 34). Its pointer-over (233, 71, 71) has 5.46, pressed (238, 107, 107) 6.95. Grey (117, 117, 117) takes white: 4.61, then (97, 97, 97) 6.19 and (76, 76, 76) 8.59 |

**Left over**

- Straight alpha is blurred as it comes: next to clear pixels, their black darkens the edge of the opaque area (the
  icon's dark rim). An icon gets no fallback picture (D5), so only a cover with clear areas would show it. If ticket 07
  meets one, decode `Small` premultiplied and encode the PNG as premultiplied: the blur is right for premultiplied
  pixels as it is. Noted as a `ponytail:` in `Blur`.
- With edges clamped, the total is not kept exactly: per pass, an edge pixel weighs 6/5 and its neighbour 4/5. On the
  test poster the largest change is 0.70 % (blue, whose stripes end at the edge). A lone 255 on pure black loses
  about 5 % to rounding: its spread's far reach is under half a level a pixel. The test puts it on a dark field
  instead; a cover has no empty black field.
- Fills with an HSL lightness under 0.16 have black as pressed, and under 0.08 as pointer-over too: pressing a
  near-black button shows no step from hovering it. The same goes for near-white fills under black text. It is the
  clamp the ticket asked for; ticket 07 may judge it on screen.
- The blur radius has only been seen in a stretched preview, not on the page.
