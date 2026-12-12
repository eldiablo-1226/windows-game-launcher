# 01 — The product's documents first

Status: ready-for-agent
Blocked by: none
Spec: `.scratch/store-ux/spec.md` — Constraints (PRODUCT.md changes), acceptance criterion 24, amendments 1–3
Design: `.scratch/store-ux/design.md` — Implementation Steps, step 0

## What to build

The documents that bind every later ticket say what the new design allows, before any code changes.

- `PRODUCT.md`:
  - `:47` (network): Steam's CDN is asked for "a missing Steam cover or Steam hero art".
  - `:54`: the left navigation pane becomes an always-compact rail with labels under icons; Hidden and Settings at
    the bottom; search in the title bar.
  - `:58`: the game page's header shows the game's Steam hero art, faded into the page, or its enlarged blurred cover;
    no longer a glow.
  - `:79`, the binding visual constraint: colour sampled from a game's cover may paint the game page's Play, the
    page header's gradient and the tile's glow. Text on it keeps at least 4.5:1, and high contrast drops it.
    Everything else stays on the system accent.
  - Say nowhere that there is an app icon: there is none, and none is invented (`:77`, `:87`).
- `.scratch/launcher-v1/spec.md` and `.scratch/game-page/spec.md`: a note under Further Notes that
  `.scratch/store-ux/spec.md` supersedes what they say about the navigation pane, the tile (name and time under the
  cover), the header's glow and the accent-coloured Play. Their own text stays as the record.

## Acceptance criteria

- [ ] `PRODUCT.md` says each of the four changes above, in its own voice, and nothing beyond them.
- [ ] Both older specs carry the superseding note; nothing else in them changes.
- [ ] No code changes in this ticket.

## Notes

- Write the documents in English.
- Read `PRODUCT.md` whole before editing: its line numbers above are from 2026-12-13 and its principles section
  explains why the accent rule existed.

## Comments
