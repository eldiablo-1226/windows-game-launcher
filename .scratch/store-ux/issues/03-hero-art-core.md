# 03 — Hero art in Core

Status: ready-for-agent
Blocked by: none
Spec: `.scratch/store-ux/spec.md` — acceptance criteria 14, 15, 22
Design: `.scratch/store-ux/design.md` — D1; step 1

## What to build

The library can hand the game page a picture of a Steam game's hero art, found lazily and never at the library's
risk.

- `Library.GetHeroAsync(Game) → Task<string?>`, the path of a picture file or null. The lookup, concurrency, writes
  and logging are spelled out in design D1-A and step 1:
  - manual games → null;
  - Steam games:
    1. `<data>/heroes/steam-{source_key}.jpg`;
    2. `{steam}/appcache/librarycache/{key}/library_hero.jpg`;
    3. the newest `{steam}/appcache/librarycache/{key}/*/library_hero.jpg`;
    4. the CDN at `https://{SteamCdn.Host}/store_item_assets/steam/apps/{key}/library_hero.jpg` through
       `_fetchCover`.
  - The Steam folder comes from `SteamFolder`, read under `_gate`. Without it, only the CDN is asked.
  - One fetch per key at a time: a dictionary of tasks under `_gate`.
  - Only real failures are remembered for the run; "no source yet" never is.
  - The picture is checked, written to a temp file outside `_gate`, then moved into place with
    `File.Move(…, overwrite: true)` under `_gate`. The move happens only while the library is open; otherwise the
    temp file is deleted.
  - One log line per failure, written only while the library is open. Nothing is thrown.
- No schema change, no change to the refresh, `Steam.cs` or `FoundGame`.

## Acceptance criteria

- [ ] Tests through the library interface, in `CoverTests.cs` or a new file beside it, for each case in design
  step 1, Tests:
  - lookup order: the flat cache, then the newest hashed folder, then the CDN; a second call is served from
    `heroes/`; a game opened before any refresh is found the same way;
  - games: an uninstalled Steam game; no Steam folder; a manual game;
  - a rebuilt library with different ids;
  - failures: a CDN failure is not retried in the run, with one log line; concurrent calls share one fetch;
  - closing: a library disposed mid-fetch leaves nothing in `heroes/`.
- [ ] `dotnet test` passes.
- [ ] The benchmark figures do not move: nothing calls the new method yet.

## Notes

- Ground rules: Core changes come with behaviour tests through the library interface only.
- `source_key` for Steam is digits only (`Steam.cs:73-76`), so it is safe in a file name.
- Steam rows are never deleted (`Library.cs:722-735`), so `heroes/` needs no cleaning.

## Comments
