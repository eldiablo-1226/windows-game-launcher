# 02 — Launch a manual game and record time played

Status: ready-for-agent
Blocked by: 01
Spec: `.scratch/launcher-v1/spec.md` — user stories 28, 29, 30, 31, 32, 34, 35, 36, 37, 38

## What to build

The player starts a manually added game from the grid and the launcher records how long it ran.

- Core: launch a game through the process adapter, with the executable's folder as the working folder
  (arguments and a custom working folder arrive in ticket 12). A session opens at start, its last-seen time is
  written every 60 seconds, and it closes when the process exits. On open, any session left open is closed at
  its last-seen time. Time played is the sum of a game's sessions; last played is its latest session start.
- A missing executable makes launch return a failure reason and creates no session.
- The first schema migration (sessions). The database file is copied aside before a migration runs.
- App: single click selects a tile, double-click launches, Enter launches the selection, and a right-click
  menu offers Play. On a successful launch the window minimizes to the taskbar. A failed launch shows an
  information bar with the reason. Each tile shows the time played beneath the name, or "not played yet".

## Acceptance criteria

- [ ] Test: launch, advance the clock 90 minutes, end the process → the game's time played is 90 minutes and last played is the launch time.
- [ ] Test: launch, advance 5 minutes 30 seconds, reopen the library without closing it first (as a crash would) → 5 minutes are recorded and the session is closed.
- [ ] Test: two games running at once are tracked independently.
- [ ] Test: launching a game whose executable is gone returns a failure reason and records nothing.
- [ ] Test: a database at the previous schema version opens, migrates and keeps its games; a copy of the old file exists.
- [ ] By hand: double-click starts the game and minimizes the launcher; single click only selects; Enter and the menu's Play both launch; the tile's time grows after a session.

## Notes

- Only the process adapter and the clock (`TimeProvider`) are substituted in tests.
- Known ceiling, recorded in the spec: an executable that starts another process and exits records a short session.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
