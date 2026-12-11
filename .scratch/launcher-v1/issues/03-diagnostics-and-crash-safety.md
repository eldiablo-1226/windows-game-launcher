# 03 — Diagnostics and crash safety: logs, crash notice, single instance

Status: ready-for-agent
Blocked by: 01
Spec: `.scratch/launcher-v1/spec.md` — user stories 52, 53, 54

## What to build

The launcher explains itself when something goes wrong and never runs twice against the same data.

- Core: a plain-text file logger under the data folder with a bounded number of files kept, and no external
  logging library. A crash marker that can be set and that the library reports once on the next open.
- App: unhandled exceptions are written to a crash log and set the marker. On the next start an information
  bar says the launcher crashed last time and links to the log folder.
- One instance only: a second start activates the window that is already open and exits.
- No telemetry: nothing leaves the machine.

## Acceptance criteria

- [ ] Test: log files never exceed the retention limit.
- [ ] Test: with the crash marker set, the next open reports a crash; the open after that does not.
- [ ] By hand: force a crash (through a switch that is not exposed in the interface) → the next start shows the notice and the link opens the log folder containing the crash log.
- [ ] By hand: starting the launcher twice leaves one window, brought to the front.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
