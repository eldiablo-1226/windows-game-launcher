# 19 — Core: a wrong SteamGridDB key is never called working

Status: done
Blocked by: 12
Spec: `.scratch/external-sources/spec.md` — acceptance criterion 2 (a key is checked when saved, with one request)
Design: `.scratch/external-sources/design.md` — Keys (Saving and checking); Logging (the line of a key check); Service
Facts (SteamGridDB); Risks

Ticket rules: `design.md`, "Tickets". A fix of what ticket 12 found in the app. Small enough for the main session
itself, on branch `external-sources/19-key-check`, before 13.

## What to build

The check of a SteamGridDB key asks for one address, always the same, and Cloudflare, which stands before SteamGridDB,
answers it from what it has kept, whatever the key. On 2026-12-15 the answer that the author's own key got at gate 09,
18:23, was still given to the fake key `x` at 21:28 (`cf-cache-status: HIT`, `Age: 11136`), and Settings called `x`
working. The check has to ask for something that nobody has been given before.

- `Library.Online.cs`, `CheckSteamGridDb`: one search (`SteamGridDb.SearchPath`) for a name made up for that one check,
  "key check" and a random number; `Bearer` only, as before.
  - 200 → `Working`, whatever was found. So is a 404: SteamGridDB has no game of that name, and says so only to a key it
    knows, for a fake one gets a 401 there. Which of the two a valid key gets is not known.
  - 401, 403 → `Refused`; anything else → `CouldNotCheck`.
  - `HeroesIn` and `CheckedApp` go, and the counted hosts and sizes of the line (N18) with them: gate 09 has read them.
- `WebTests`, `Requests_to_a_service_go_one_at_a_time_and_start_at_least_its_spacing_apart`: it fails by chance, once in
  eight runs in ticket 12. The clock of the tests moves on by 50 ms at a time, and may do so between the moment Core
  takes for a request's start and the one that the made-up web writes down. The test allows for that one step.

## Acceptance criteria

- [x] `KeyTests`: the check sends one search, with the key in its header and nothing else; two checks never ask for the
      same address.
- [x] `KeyTests`: 200, whatever it says, and 404 are `Working`; 401 and 403 are `Refused`; 400, 500 and no answer are
      `CouldNotCheck`; the log says by what.
- [x] Live, with the fake key `x`: the new address answers 401, and not from Cloudflare's cache. Twice, each time
      `cf-cache-status: BYPASS`; the old address answered 200 in the same minute, `HIT`.
- [x] The spacing test allows for one step of the clock, and still fails when Core keeps no distance, or one of 100 ms
      less than it should. 25 runs in a row: none failed.
- [x] `dotnet test` passes. 847.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`; three requests with the fake key `x`
  from a shell. The app is not run: `x` saved in Settings, "Refused" beside it, is looked at with what is left of
  ticket 12.
- That a valid key is called working is seen by the author, in ticket 15's step 2.

## Comments

2026-12-15, the main session.

- Each rule was broken once in a copy outside the repository, and a test noticed each: one address for every check; a 404
  as no working key; a 403 as no refusal; no distance between requests; one that is 100 ms short.
- What Cloudflare keeps is not the key check's trouble alone: a search or a list of pictures may be answered from there
  too. That does no harm: what it gives is what SteamGridDB said to a key that works.
- **For 15**: with the fake keys, "Refused" stands beside each again, as its agent part has it.
- **To be looked at in the app**, with what is left of ticket 12: `x` saved as the SteamGridDB key in Settings is "Refused",
  and the log's line says by which address.
