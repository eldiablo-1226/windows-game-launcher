# 01 — Documents first

Status: done
Blocked by: none
Spec: `.scratch/external-sources/spec.md` — Constraints (the Steam store sentence), Notes; no acceptance criterion
directly
Design: `.scratch/external-sources/design.md` — Tickets ("Documents to update"); The way back

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/01-documents`, in numeric order.

## What to build

The documents that bind every later ticket say what online sources allow, before any code changes.

- `PRODUCT.md:47`, the network sentence, becomes: "The network is used for: a missing Steam cover or hero art, and a
  Steam game's description, from Valve's servers, which need no key; and, only with keys the player brings, artwork
  from SteamGridDB and game information from IGDB, which are sent nothing without them."
- `PRODUCT.md:49-59`, Capabilities:
  - an "Online sources" capability pointing to `.scratch/external-sources/spec.md`;
  - `:54` adds the genre filter beside Sort;
  - `:58` (the game page) adds the description, genres, developer, release date, and hero art for games added by hand.
- `PRODUCT.md:64`: "external metadata services" is dropped from the out-of-scope list.
- A superseded note, "(superseded by `.scratch/external-sources/spec.md`)", appended to:
  - `.scratch/launcher-v1/spec.md:258` (external metadata services, descriptions, genres);
  - `.scratch/game-page/spec.md:118` (descriptions and network data);
  - `.scratch/store-ux/spec.md:55` (no external metadata services beyond Steam's CDN).

  Their own text stays as the record.
- The rollback note: it is in `spec.md`'s Notes since approval (the plan gave it to both this ticket and the
  approval). Check that it reads as the plan's "Rollback note" in its Data Model section; change nothing else in
  `spec.md`.

## Acceptance criteria

- [x] `PRODUCT.md` says each change above, in its own voice, and nothing beyond them. *(`git diff --word-diff` on
      `PRODUCT.md`: `:47`, `:54` and `:58` changed, one line added after `:58` for Online sources, and `:64` (now
      `:65`) without "external metadata services"; nothing else.)*
- [x] The three older specs carry the superseded note at the named lines; nothing else in them changes.
      *(`git diff --numstat`: one line changed in each, the named line with the note appended; its own words kept.)*
- [x] `spec.md`'s Notes hold the rollback note as the plan wrote it: `--undo-schema-9` first; the copy of
      `library.v8.db` only when the new launcher cannot start, with `library.db`, `-wal` and `-shm` moved away
      together, and what that loses. *(`spec.md:158-169` compared word for word with the plan's "Rollback note":
      identical; a lead-in sentence on schema 9 precedes it. `spec.md` is unchanged.)*
- [x] No code changes in this ticket. *(`git diff --stat`: the four documents above and this ticket, all Markdown;
      nothing was built or run.)*

## Verification

- The diff is read (`git diff --stat`, `git diff --word-diff` on the documents). Nothing is built or run: the ticket
  changes Markdown only (`design.md`, "Light verification").

## Notes

- Write the documents in English.
- Read `PRODUCT.md` whole before editing. Its line numbers are from 2026-12-14 (`89950c2`); find the lines by their
  words if they moved.

## Comments

### 2026-12-14 — documents updated on branch `external-sources/01-documents`

The documents that bind later tickets now say what online sources allow. No code changed.

- `PRODUCT.md` (the line numbers had not moved):
  - `:47`: the network sentence is the ticket's, word for word; "Everything is local: no account, no telemetry, …"
    before it stays.
  - `:54`: "Three sort orders, a genre filter beside Sort, and views for …". No "after v1" mark, as store-ux's rail
    changes to the same line had none.
  - `:58`: the header's hero art is "Steam's, or else SteamGridDB's, so that games added by hand have it too"; the
    page lists "the description, genres, developer and release date when they are known" after when the game was last
    played.
  - A new capability after the game page, in the game page's "specified after v1 in" form: Online sources, pointing
    to `.scratch/external-sources/spec.md`, in three sentences from the spec's Goal (what each source gives and that
    keys are the player's own, the one IGDB link the player can correct, fetched once and never replacing the
    player's name or cover).
  - `:64` (now `:65`): "external metadata services" dropped from the out-of-scope list.
- Superseded notes, "(superseded by `.scratch/external-sources/spec.md`)", appended to
  `.scratch/launcher-v1/spec.md:258`, `.scratch/game-page/spec.md:118` and `.scratch/store-ux/spec.md:55`; their own
  text stays as the record.
- `spec.md`'s Notes already held the rollback note as the plan wrote it; nothing changed there.

Left open:

- The notes are appended to whole lines that also name things still out of scope: screenshots
  (`launcher-v1/spec.md:258`, `game-page/spec.md:118`), and store pages, news and achievements
  (`game-page/spec.md:118`). The external-sources spec keeps screenshots and achievements as Non-Goals, so the note
  covers only what the ticket names (external metadata services, descriptions, genres, network data).
- `.scratch/store-ux/spec.md:54` ("No video trailers, screenshots gallery, ratings or descriptions — the launcher has no
  such data") also no longer holds for descriptions. The ticket names only `:55`, so `:54` is unchanged.
- The Tickets table in `design.md` still lists 01 as `ready-for-agent`; this ticket does not edit `design.md`.
