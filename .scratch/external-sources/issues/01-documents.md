# 01 — Documents first

Status: ready-for-agent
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

- [ ] `PRODUCT.md` says each change above, in its own voice, and nothing beyond them.
- [ ] The three older specs carry the superseded note at the named lines; nothing else in them changes.
- [ ] `spec.md`'s Notes hold the rollback note as the plan wrote it: `--undo-schema-9` first; the copy of
      `library.v8.db` only when the new launcher cannot start, with `library.db`, `-wal` and `-shm` moved away
      together, and what that loses.
- [ ] No code changes in this ticket.

## Verification

- The diff is read (`git diff --stat`, `git diff --word-diff` on the documents). Nothing is built or run: the ticket
  changes Markdown only (`design.md`, "Light verification").

## Notes

- Write the documents in English.
- Read `PRODUCT.md` whole before editing. Its line numbers are from 2026-12-14 (`89950c2`); find the lines by their
  words if they moved.
