# 07 — Import the hours already played in Steam

Status: ready-for-agent
Blocked by: 04
Spec: `.scratch/launcher-v1/spec.md` — user story 16

## What to build

A Steam game enters the library with the hours Steam already recorded for it, instead of starting from zero.

Start by settling an open fact: whether Steam's local files hold per-game minutes and last-played time for
the current user, and which user to read when several have signed in on the machine. Record the finding under
Comments.

- If the data is there: the first time a Steam game is discovered, store those minutes and that last-played
  time as its baseline. The import happens once per game and is never repeated. Time played is the baseline
  plus the game's sessions; last played falls back to the imported value when there are no sessions.
- If the data is not there: leave the baseline at zero, record why under Comments, and set this ticket's status
  to `wontfix` — the import then waits for the Steam Web API work that is out of scope for v1.

## Acceptance criteria

- [ ] The finding about Steam's local data is written under Comments.
- [ ] Test: a newly discovered Steam game with 120 recorded minutes shows 120 minutes played.
- [ ] Test: after a 30-minute session it shows 150 minutes.
- [ ] Test: a later refresh in which Steam reports 500 minutes leaves the baseline at 120.
- [ ] Test: a game with no sessions reports the imported last-played time.

## Notes

- Fixtures use made-up ids; never copy a real user's Steam files into the repository.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
