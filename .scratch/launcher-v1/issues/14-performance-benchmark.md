# 14 — Performance benchmark switch and acceptance run

Status: ready-for-agent
Blocked by: 08, 10
Spec: `.scratch/launcher-v1/spec.md` — user stories 2, 3, 59

## What to build

The performance promises can be checked on any build.

- App: a command-line switch that opens a generated library of 5,000 games with covers in a scratch data
  folder — never the player's real one — measures the time from process start to the first frame and the
  interface-thread frame intervals during a fixed-speed scroll (4,000 px/s for 8 seconds), writes the results
  and exits.
- The prototype's benchmark mode on branch `prototype/winui-shell` is the model, including its cover generator
  and its control figures (distance scrolled, covers requested) that prove the scroll really happened.

## Acceptance criteria

- [ ] The switch runs unattended on a published build and writes its results.
- [ ] Warm start: first frame within 1 second.
- [ ] Scroll test: no frame longer than 33 ms; the control figures show the list actually moved.
- [ ] Cold start after a reboot, run by the maintainer: first frame within 1 second as the target and 2 seconds as the limit.
- [ ] All measured figures are written under Comments.

## Notes

- The cold-start run needs a human: it has to be the first launch after a reboot.
- Agreed priority if the target is missed: native Fluent matters more than start time. Up to 2 seconds is acceptable; a move away from WinUI 3 is justified only by crashes or scroll stutter that cannot be fixed.
- Optional, if time allows: try trimming and record whether it is safe and what it does to the 279 MB published size.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
