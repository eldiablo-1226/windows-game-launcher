# 18 — Core: only a result whose name is alike

Status: ready-for-agent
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
- `Library.Online.cs`: the log says which first result was not taken.

## Acceptance criteria

- [ ] `MatchingTests`, theory: "Witcher 3" and "The Witcher 3: Wild Hunt", either way round; "quake 2" and "Quake II:
      Enhanced Edition"; "eldenring" and "ELDEN RING" are alike. "Broken Game (test)" and "Broken Age", "Character Map
      (test)" and "Character test mania 1.2.5", "I" and "1", and a name of signs alone with anything, are not.
- [ ] A game whose first result is not alike has no link, gets nothing written but that, asks for no details, and is not
      asked about again; the log names the result that was not taken.
- [ ] Only the first result is looked at: one further down with an alike name is not taken.
- [ ] `SteamGridDbTests`: the first game found with another name gives no cover, for good, and no picture is asked for.
- [ ] `dotnet test` passes.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`, and nothing else. The app is not run.

## Notes

- Links by the old rule are not looked for: the only live run known is gate 09's, on a folder made for it.
- A name in another language than RAWG's ("Ведьмак 3") is not alike, and stays without a link until the player finds the
  game on its page (tickets 12 and 13).
