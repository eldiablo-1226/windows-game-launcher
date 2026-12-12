# 01 — The product's documents first

Status: done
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

- [x] `PRODUCT.md` says each of the four changes above, in its own voice, and nothing beyond them. *(`git diff --word-diff` on `PRODUCT.md`: four lines changed, `:47`, `:54`, `:58`, `:79`, one per change, nothing else; a search for "icon" and "logo" finds only the rail's icons, the tray and the existing "no logo" lines.)*
- [x] Both older specs carry the superseding note; nothing else in them changes. *(`git diff --numstat`: two lines added to each, the blank line and the note, under Further Notes; none removed.)*
- [x] No code changes in this ticket. *(`git diff --stat`: the three documents above and this ticket, all Markdown; the app was not built or run.)*

## Notes

- Write the documents in English.
- Read `PRODUCT.md` whole before editing: its line numbers above are from 2026-12-13 and its principles section
  explains why the accent rule existed.

## Comments

### 2026-12-13 — documents updated on branch `store-ux/01-documents`

The documents that bind later tickets now allow what the new design needs. No code changed.

- `PRODUCT.md`:
  - `:47`, the network rule: the only network access is downloading a missing Steam cover or Steam hero art.
  - `:54`: the grid has an always-compact navigation rail on the left, labels under its icons, Hidden and Settings at
    its foot; search is in the title bar.
  - `:58`: the game page, now also pointing to `.scratch/store-ux/spec.md`, has a header of the game's Steam hero art
    faded into the page, or of its cover enlarged and blurred, in place of the glow.
  - `:79`, the binding visual constraint, keeps its sentence and gains one exception, as in the Microsoft Store:
    colour sampled from a game's cover may paint the game page's Play, the page header's gradient and the tile's
    glow; text on it keeps at least 4.5:1, high contrast drops it, and everything else stays on the system accent.
  - No app icon is mentioned anywhere; `:77` and `:87` are unchanged.
- `.scratch/launcher-v1/spec.md`, Further Notes: a "Superseded by the Microsoft Store's UI experience" note after the
  game page's one. The store-ux spec replaces the interface section's navigation pane (now the labelled rail, no
  Sources group, search in the title bar) and grid item (name on a strip over the cover, time played on hover and in
  the screen reader's name).
- `.scratch/game-page/spec.md`, Further Notes: the same kind of note. The store-ux spec replaces the header's glow
  (hero art or the enlarged blurred cover, still at half the page's speed), the accent-coloured Play (two lines, in
  the cover's colour under `PRODUCT.md`'s rules) and the navigation pane's Back (in the title bar).
- Both older specs keep their own text as the record.
