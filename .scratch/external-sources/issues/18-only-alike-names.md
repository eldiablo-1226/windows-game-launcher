# 18 — Core: only a result whose name is alike

Status: done
Blocked by: 09
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 19, 20; C6, C15, C19
Design: `.scratch/external-sources/design.md` — "RAWG request shapes" (Matching a game added by hand; Names that are
alike); SteamGridDB request shapes; Logging; Test Plan (`MatchingTests`, `SteamGridDbTests`)

Ticket rules: `design.md`, "Tickets". A fix found at gate 09. Small enough for the main session itself, on branch
`external-sources/18-only-alike-names`, before 11.

## What to build

RAWG's search takes any word of a name, so a game it does not know was linked to another one. The first result of a
search is now taken only when its name is alike (C19), at RAWG and at SteamGridDB.

- `Rawg.cs`: `Alike(one, other)`, of two normalised names: all the words of one are in the other, a number being the same
  word as its Roman numeral (2 to 16), or they differ in their spaces alone. `Pick` asks it of the first result, with
  RAWG's year and without.
- `SteamGridDb.cs`: `Pick` asks it of the first game found.
- `Library.Online.cs`: the log says which first result was not taken, RAWG's and SteamGridDB's.

## Acceptance criteria

- [x] `MatchingTests`, theory: "Witcher 3" and "The Witcher 3: Wild Hunt", either way round; "quake 2" and "Quake II:
      Enhanced Edition"; "eldenring" and "ELDEN RING" are alike. "Broken Game (test)" and "Broken Age", "Character Map
      (test)" and "Character test mania 1.2.5", "I" and "1", and a name of signs alone with anything, are not.
- [x] A game whose first result is not alike has no link, gets nothing written but that, asks for no details, and is not
      asked about again; the log names the result that was not taken.
- [x] Only the first result is looked at: one further down with an alike name is not taken.
- [x] `SteamGridDbTests`: the first game found with another name gives no cover, for good, and no picture is asked for.
- [x] `dotnet test` passes. 736, 18 of them new.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not run.

## Notes

- Links by the old rule are not looked for: the only live run known is gate 09's, on a folder made for it.
- A name in another language than RAWG's ("Ведьмак 3") is not alike, and stays without a link until the player finds the
  game on its page (tickets 12 and 13).

## Comments

2026-12-15, the main session.

- `Rawg.Alike(one, other)` is the whole rule, and both `Pick`s ask it. A name without its spaces is compared after its
  numerals are numbers, so "quake2" is "Quake II" too.
- Each rule was broken once in a copy outside the repository, ten in all, and tests failed every time: the old rule, no
  numerals, spaces that tell names apart, a name of no words like any, one way only and the other way only, any result
  that is alike, not without RAWG's year, not with it, and SteamGridDB by the old rule.
- Four tests had linked a game to an entry with nothing of its name ("My old shooter" to DOOM, "Game 25" to Hollow Knight).
  What they check is as it was; their names are alike now.
- What the rule still lets through: a first result of the same series, "DOOM" for "DOOM 3" where RAWG finds no "DOOM 3";
  and one common word, "Map" for "Character Map (test)". The page names the entry, with "Not this game" beside it.

For later tickets:
- 11: a link the player chose is not asked about names: `Alike` is the pass's own rule. Refresh data on an automatic link
  matches again by it, and may come to none where the old rule came to a game.
- 13: a search in the dialog lists everything RAWG finds, alike or not.
