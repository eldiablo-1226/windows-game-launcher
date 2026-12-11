# 04 — Steam games appear in the library

Status: ready-for-agent
Blocked by: 01, 03
Spec: `.scratch/launcher-v1/spec.md` — user stories 5, 8, 9, 10, 11, 12, 18, 50, 58

## What to build

Installed Steam games show up in the grid on their own, and a broken Steam integration never takes the
library down.

- Core: the internal integration contract and its error boundary — an exception or a timeout (provisionally
  30 seconds) marks that integration as failed for this refresh with a reason, is logged, and leaves the rest
  of the library untouched.
- Core: the Steam integration. Steam's folder comes from configuration, otherwise from the registry (the
  settings page for the override arrives in ticket 13). Library folders are read from Steam's library-folders
  file, and each app manifest yields the app id, name, install folder and install state. Only fully installed
  apps are returned. Known non-game entries are skipped. Valve's text format is read by a small parser inside
  Core.
- Refresh inserts or updates the games seen and marks them installed. It runs in the background at start and
  on demand, and reports success or a failure reason per integration. A change notification lets the grid
  update.
- Steam not being installed is not a failure: the refresh succeeds with no Steam games.
- An unreadable app manifest skips that one game and is logged; an unreadable library-folders file fails the
  integration.
- App: Steam games in the grid with placeholder tiles (covers arrive in ticket 09), a Refresh button, and an
  information bar with the reason when an integration fails. The library as last saved is shown immediately at
  start, before the refresh finishes.

## Acceptance criteria

- [ ] Test: games in two library folders under different roots are both found.
- [ ] Test: a partially installed app is not returned; a redistributable or runtime entry is not returned.
- [ ] Test: one corrupt app manifest skips only that game.
- [ ] Test: a corrupt library-folders file fails the Steam integration with a reason while manual games still query, add and launch.
- [ ] Test: an integration that exceeds the timeout is reported as failed and the refresh still returns.
- [ ] Test: with no Steam folder at all, the refresh succeeds and the library works.
- [ ] By hand: on a machine with Steam, installed games appear at start without any sign-in; Refresh picks up a newly installed game.

## Notes

- Not yet verified: a reliable rule for recognizing non-game Steam entries. Check it against a real installation before fixing the rule, and record what was found under Comments.
- Fixtures are folder trees written by the tests with made-up ids and names; never copy files from a real Steam installation into the repository.
- The timeout test needs a deliberately slow integration. Making the integration list visible to the test project for this one case is acceptable.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
