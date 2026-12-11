# 06 — Launch Steam games and record their sessions

Status: ready-for-agent
Blocked by: 02, 04
Spec: `.scratch/launcher-v1/spec.md` — user stories 33, 34

## What to build

A Steam game starts through Steam, so the overlay, cloud saves and updates keep working, and its time is
recorded like any other game's.

- Core: launching a Steam game opens Steam's run-game protocol link for its app id through the process
  adapter. The session starts when a process whose executable is inside the game's install folder appears
  (provisional wait: two minutes) and ends when no such process remains (provisional grace period: ten
  seconds). If no process appears, no session is recorded and no error is shown.
- App: nothing new — double-click, Enter and Play already launch.

## Acceptance criteria

- [ ] Test: launching a Steam game asks the process adapter to open the protocol link for the right app id.
- [ ] Test: a matching process appearing after 20 seconds and running 45 minutes records a 45-minute session.
- [ ] Test: a process that exits and is replaced by another from the same folder within the grace period stays one session.
- [ ] Test: no matching process within the wait records nothing and reports no failure.
- [ ] By hand: three real Steam games, including one with its own launcher, record plausible sessions.

## Notes

- Not yet verified: the wait and grace values and matching by install folder against real games, especially ones with their own launchers or anti-cheat wrappers. Record what was observed under Comments and adjust the provisional values if needed.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
