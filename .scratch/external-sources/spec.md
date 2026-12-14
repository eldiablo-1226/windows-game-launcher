# External sources — SteamGridDB, IGDB and the Steam store

Status: in progress

Requirements from a deep interview with the author (12 rounds plus the topology round, 2026-12-14; final ambiguity
20 %). A consensus plan (Planner, Architect and Critic, iterations 1–3 and 3b) was approved by the author on
2026-12-14, who accepted every clarification C1–C12 as recommended; they are listed under "Decided" below. The design
is in `design.md`, the tickets in `issues/`. The interview record and the plan stay out of git, in the main
checkout's `.omc/specs/deep-interview-external-sources.md` and `.omc/plans/ralplan-external-sources.md` (the main
checkout is the first line of `git worktree list`).

## Topology
| Component | Status | Description | Coverage / Deferral Note |
|-----------|--------|-------------|--------------------------|
| SteamGridDB artwork | active | A cover and hero art from SteamGridDB, filled in by themselves wherever a game has none | AC 7–10 |
| IGDB metadata | active | Description, genres, developer and release date on the game page, and a genre filter for the library; descriptions of Steam games from the Steam store in the interface's language | AC 11–17 |
| Game matching | active | One link per game to an IGDB entry; SteamGridDB follows the link; the player can correct or remove it | AC 18–22 |
| Access and settings | active | The player's own keys, entered in Settings, encrypted, checked; no key, no requests | AC 1–6 |

All four were confirmed by the author in Round 0 (2026-12-14); none is deferred. Round 6 confirmed that all of it
ships as one spec, the genre filter included.

## Goal
Fill the gaps in a large library from outside services, using only keys the player brings: SteamGridDB supplies a
cover and hero art to every game that has none (above all games added by hand, which today show their executable's
icon), IGDB supplies a description, genres, developer and release date for the game page and genres for a new genre
filter beside Sort, and the Steam store supplies a Steam game's description in the interface's language. Each game is
linked once to one IGDB entry, automatically, and the player can correct that link on the game page. Data is fetched
once and kept; nothing the player chose is ever overwritten; with no keys the launcher behaves exactly as it does
today.

## Constraints
- **Keys are the player's own.** A SteamGridDB API key, and a Twitch application's Client ID and Client Secret for
  IGDB, typed into Settings. No keys in the repository or the build; no proxy server. Each source works on its own
  key: SteamGridDB alone gives art, IGDB alone gives information and genres.
- **Keys are secret.** Stored encrypted for the current Windows user (DPAPI) in the data folder; never written to the
  log, to the library database in plain text, or to any request other than the one the service requires.
- **No key, no request.** Without a source's key the launcher sends that source nothing; without a network it works
  as today.
- **Network discipline as `SteamCdn` (`src/GameLauncher.Core/Steam.cs:287`).** One client per service, locked to its
  own hosts, HTTPS only, no redirects, no cookies, no header that names the launcher, the machine or the player beyond
  the credentials the service requires; a timeout and a size cap on every answer. Every picture is checked by
  `Pictures.Check` before it is kept.
- **The Steam store needs no key and no switch.** It is treated as Valve's CDN is today: the request carries the app
  id and the language and nothing else. `PRODUCT.md`'s sentence on network access is widened to say so.
- **Fetched once.** A game's external data is asked for when the game is new to the library, when its link changes,
  or when the player presses Refresh data on its page; never again by itself. No periodic refresh, no "refresh
  everything" button.
- **The player's choices are untouchable.** A name the player typed and a cover the player chose are never replaced.
  External data fills only what is empty: no cover, or a cover that is the executable's icon (`CoverIsIcon`), and no
  hero art.
- **Fast at five thousand.** All fetching runs in the background after the first frame. Window on screen within 1 s,
  never later than 2 s, with 5,000 games; scrolling never stutters. Requests are batched where the service allows it
  (IGDB takes up to 500 ids per query) and kept within the services' rate limits.
- **A failure stays in its source.** A wrong key, a rate limit, a timeout or a service that is down shows one notice
  for that source and costs only its data; the log says why.
- **Storage stays transactional.** New fields and tables go through the library's versioned schema; a crash or power
  loss leaves the library as it was before or after a change, never between.
- **Interface text in English and Russian**, as everywhere. IGDB's genre names are a fixed list and are translated in
  the resource files; IGDB descriptions exist in English only.
- **Agent runs of the app** follow `design.md`, "Agent runs of the app": a seeded, made-up Steam; fake keys only;
  `%LOCALAPPDATA%\GameLauncher` is left alone.

## Non-Goals
- Logos, icons, animated art, screenshots, videos, ratings, achievements, play-time estimates.
- A gallery for choosing art by hand; art from SteamGridDB comes in by itself or not at all.
- A proxy server, keys bundled in the build, accounts of the launcher's own.
- Periodic refresh and a "refresh all" command.
- Machine translation of descriptions.
- Other sources (PCGamingWiki, HowLongToBeat, other stores' catalogues).
- Replacing a Steam game's own cover or hero art that Steam already supplies.

## Acceptance Criteria

The decided clarifications that bear on a criterion are named after it; see "Decided".

Access and settings
- [ ] 1. Settings has an Online sources section: a SteamGridDB key field, Twitch Client ID and Client Secret fields,
      and a link beside each to where it is obtained. Every control has a name a screen reader announces.
- [ ] 2. A key is checked when saved, with one request to its service, and its state shows beside it: working,
      refused, or could not be checked. *(C10)*
- [ ] 3. Keys are stored DPAPI-encrypted for the current user; a test reads the stored bytes and does not find the key
      in them; no log line contains a key, secret or access token.
- [ ] 4. With no key for a source, a test whose HTTP handler fails on any call to that source's hosts passes a full
      refresh and the opening of game pages; with no keys at all the launcher makes no request beyond today's.
      *(C1, C10)*
- [ ] 5. SteamGridDB works with only its key (it finds Steam games by app id and other games by name); IGDB works with
      only its keys.
- [ ] 6. A refused key, a rate limit, a timeout or an unreachable service each show one notice for that source per
      session; the library, covers already kept, play and every other source keep working; the log names the cause.
      *(C12)*

SteamGridDB artwork
- [ ] 7. A game with no cover, or whose cover is its executable's icon, gets a 600×900 cover from SteamGridDB; a cover
      the player chose is never replaced.
- [ ] 8. A game with no hero art gets SteamGridDB's hero; for a Steam game, Steam's own hero (cache, then CDN) comes
      first and SteamGridDB only when Steam has none. Games added by hand show hero art on their page.
- [ ] 9. Only static pictures; anything SteamGridDB marks NSFW, humour or epilepsy risk is excluded; of the rest the
      highest-scored is taken.
- [ ] 10. Every downloaded picture passes `Pictures.Check` before it is kept, and is kept as the launcher's own copy
      so that later starts make no request for it.

IGDB metadata
- [ ] 11. The game page shows description, genres, developer and release date when known; a field that is not known
      is not shown (no "unknown" placeholders).
- [ ] 12. A Steam game's description comes from the Steam store in the interface's language (English or Russian),
      asked when its page is first opened in that language and kept; a game not from Steam shows IGDB's English
      description, marked as English for screen readers. *(C2)*
- [ ] 13. Genre names show in the interface's language.
- [ ] 14. A Genre button sits beside Sort; its menu lists the genres present in the library; choosing one filters the
      grid, combined with the current view, sort order and search; one item clears the filter.
- [ ] 15. Filtering a 5,000-game library by genre shows its result without a visible pause and without stutter in the
      scroll that follows.
- [ ] 16. A game already linked, and every game whose data was already fetched, causes no request at a later start.
- [ ] 17. Refresh data on a game's page asks again for that game alone. *(C5, C8)*

Game matching
- [ ] 18. A Steam game is linked by its app id through IGDB's external game records; no name search for it. *(C7)*
- [ ] 19. A game added by hand is linked to the IGDB entry whose name equals its own ignoring case, punctuation and
      ™/®; of several, the one with most ratings; with none equal, the first search result. With no result at all it
      stays unlinked.
- [ ] 20. SteamGridDB follows the link: by the Steam app id IGDB records for the entry, else by the entry's name.
      Without IGDB keys, SteamGridDB searches by the game's own name or Steam app id. *(C6, C11)*
- [ ] 21. Not this game on a game's page opens a search of IGDB by name, listing results with their release year;
      choosing one relinks the game and replaces the data that came from the old link (art from SteamGridDB included,
      never art the player chose or Steam supplied); Unlink removes the external data and the link.
      *(C3, C4, C9, C11)*
- [ ] 22. Linking never changes the game's name in the library.

Whole feature
- [ ] 23. With 5,000 games and keys set, the window is on screen within 1 s (never later than 2 s) and the scroll
      benchmark shows no stutter: one benchmark run, as `light-verification` asks.
- [ ] 24. Every behaviour above is testable without the interface: Core tests with fake HTTP handlers.

## Decided

Questions the interview left open, answered by the author at approval (2026-12-14): every recommended default was
accepted as written.

| # | Question | Decision | AC |
|---|---|---|---|
| C1 | Does "nothing beyond today's requests" allow the keyless Steam store? | **Yes.** The store needs no key and no switch and is treated as Valve's CDN is. Valve's hosts count as today's: the CDN, plus `store.steampowered.com` once per Steam game page and language. The AC 4 test fails on any request to Twitch, IGDB or SteamGridDB hosts | 4 |
| C2 | What does a Steam game show when the store has no description? | IGDB's English summary, marked English, when the game is linked | 12 |
| C3 | Do Unlink and relink keep the Steam store description? | **Yes.** It belongs to the Steam game's own app id | 21 |
| C4 | What does a game without a link offer (unlinked, no match, or not asked yet)? | The same search as "Not this game", labelled "Find this game" | 21 |
| C5 | Does Refresh data keep a link the player set? | **Yes**, and fetches its data again. An automatic link is matched again | 17 |
| C6 | How is the SteamGridDB name search picked? | As AC 19: exact normalised name, else the first result | 20 |
| C7 | Several IGDB entries for one Steam app id? | Most ratings (`total_rating_count`) wins; on a tie, the lowest id | 18 |
| C8 | What does Refresh data ask again? | **All three sources for that game.** IGDB as C5; SteamGridDB art that came from SteamGridDB (and an empty or icon slot), never player or Steam art; the Steam store text in the current language, which is replaced only when a new answer arrives | 17 |
| C9 | After Unlink, does SteamGridDB fall back to the game's own name? | **No.** For a game added by hand, Unlink settles the SteamGridDB cover and hero to none: the player said the name led to the wrong game, and the same name would find it again. "Find this game" links again | 21 |
| C10 | Does a stored "refused" or "unreadable" key state mean no requests until the key is saved again? | **Yes.** An unreadable key is no usable key at all. A refused key stays silent until the player saves a key, which checks it again; Settings says "Refused: save a new key" | 2, 4 |
| C11 | Do Steam games always use their own app id for SteamGridDB, whatever their IGDB link? | **Yes.** A Steam game's SteamGridDB art is therefore not link data: relinking or unlinking a Steam game keeps it (AC 21's "art from SteamGridDB included" applies to games added by hand). Refresh data still asks again (C8) | 20, 21 |
| C12 | Does a Steam store failure show a notice? | **No, it is only logged**, as Steam CDN failures are today. AC 6's notices are for SteamGridDB and IGDB | 6 |

## Notes

**Going back to an earlier launcher.** Online sources raise the library to schema version 9, which an earlier
launcher refuses to open. To go back to a launcher from before online sources:
1. Close the launcher.
2. Run the new launcher once as `GameLauncher.exe --undo-schema-9` (add `--data-folder <path>` for another folder).
   It keeps `library.v9.db`, takes out what online sources stored, and says when the library is back at version 8.
   Games, sessions, hours, favourites, settings and keys stay.
3. Start the earlier launcher.

Only if the new launcher cannot start: move `library.db`, `library.db-wal` and `library.db-shm` together into a new
folder (the last two exist after a crash and belong to the library being replaced; left beside the copy, SQLite would
apply them to it), then copy `library.v8.db` to `library.db`. This loses everything since the upgrade: sessions and
hours played, favourites and hidden flags, games added or edited, settings and keys. The moved files keep that state
if it is wanted later.
