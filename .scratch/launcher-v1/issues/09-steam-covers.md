# 09 — Covers for Steam games

Status: ready-for-agent
Blocked by: 04, 08
Spec: `.scratch/launcher-v1/spec.md` — user story 4

## What to build

Steam games show their real covers.

Start by settling two open facts and record them under Comments: how Steam's local library cache stores
covers, and the address scheme of Steam's public image CDN.

- Core: a Steam game's cover is taken from Steam's local library cache and copied into the data folder. When
  the cached file is missing, the cover is downloaded from the public CDN. Covers are fetched in the background
  after discovery, and the library notifies the interface as each one arrives.
- A cover that cannot be obtained is logged, leaves the placeholder in place and is tried again on the next
  refresh. A cover failure never fails the Steam integration or delays discovery.
- This is the only network access in v1.

## Acceptance criteria

- [ ] The two findings are written under Comments.
- [ ] Test: a discovered game whose cover is in the local cache gets a cover file inside the data folder.
- [ ] Test: with the cache file missing, the cover is fetched from the network source.
- [ ] Test: with the cache file missing and the network failing, discovery still succeeds, the game has no cover, and the next refresh tries again.
- [ ] By hand: a real Steam library shows covers, and tiles fill in without blocking the grid.

## Notes

- The network source is the third substitutable edge, used only by this ticket's tests; keep it as narrow as fetching bytes from an address.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
