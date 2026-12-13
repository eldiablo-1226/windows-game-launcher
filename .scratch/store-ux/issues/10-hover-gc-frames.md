# 10 — Garbage collections make the hover pass's few frames over 33 ms

Status: needs-triage
Blocked by: —
Spec: `.scratch/store-ux/spec.md` — AC 21
Design: `.scratch/store-ux/design.md` — step 4 (GPU pass rule: no UI-thread frame over 33 ms; the hover pass's
allowance, "no late frames from Play")

## What to build

Bring the hover pass of `--benchmark`, and its looking pass, back under 33 ms in every frame, or let the author relax
the rule for them.

- **What ticket 08 measured at 160 Hz** (`ef62802`, five alternating rounds against `.omc\baseline-build\`):
  - frames over 33 ms in the hover pass: 0, 0, 2, 1 and 1 (34.8–37.3 ms). The baseline had none;
  - in eleven more runs of `main`-like builds, one each in two of them;
  - the looking pass (the scroll again, with a look at the library every 100 ms): 0, 3, 1, 1 and 1 (33.0–46.2 ms), none in the baseline's
    five. It was not frame-logged; the same cause is likely but not shown;
  - the scroll pass and `--benchmark-steam`: none, in any run.
- **They are garbage collections.** A frame log of the hover pass with the collection counts, and the runtime's own GC
  events (an `EventListener`, in check builds never committed), show that:
  - every hover-pass frame over 28 ms falls in a frame where a gen-2 collection ran;
  - with and without Play, so Play is not their cause.

Per 8 s hover pass:

| Build | gen-2 GCs | reason | frames at a gen-2 GC, median / longest | slow frames not at a GC |
|---|---|---|---|---|
| Baseline (`4077f9c`), 5 runs | 5–15 | `InducedNotForced`, background | 12.5–15.2 / 20.0 ms | 0–1 |
| `ef62802`, 10 runs | 20–24 | `InducedNotForced`, background; 1–2 blocking `Induced` | 18.9–23.0 / 37.2 ms | 25–52 |
| `ef62802`, no glow, 2 runs | 16–18 | `InducedNotForced`, background | 18.8–18.9 / 27.0 ms | 27–32 |
| `ef62802`, no Play, 5 runs | 23–24 | not logged | 18.8–20.2 / 30.1 ms | 11–43 |

  The medians are per run; the longest is the longest of all runs.

  - "Slow" is an interval over 10 ms: one refresh missed. "At a GC" means a collection fell in that frame or the
    next.
  - The `ef62802` runs also have 6–7 blocking gen-1 collections (`AllocSmall`); without the glow, 1.
- **Reading the reasons:**
  - `InducedNotForced` background collections are how .NET answers memory pressure. XAML reports the memory of
    decoded pictures to .NET (`IReferenceTrackerHost::AddMemoryPressure`), so more covers decoded mean more of them.
    `Induced` blocking collections fit XAML asking .NET to collect under pressure.
  - The Store tile decodes more covers: 1,161 against 848 in the scroll pass and 1,250 against 911 in the hover pass.
    The tile is shorter now that its name sits on the cover, so more of them are on screen.
  - The glow decodes each hovered cover once more, at 32 × 48, for its colour (`CoverTint`).
  - Each collection also takes longer: the process ends at about 420 MB against 330.
- **Not tried:**
  - fewer cover decodes (the size the grid decodes at, or how many rows are realized ahead);
  - the cover colour read from the picture the tile already shows, or kept on disk with the cover;
  - a GC latency mode (`GCSettings.LatencyMode`) while the grid scrolls.

  None is a small change; each moves memory or picture quality, which is the author's call.
- **Play's own share:** Play adds slow frames that do not fall at a GC (ticket 06's "late frames from Play"). In
  ticket 08's frame logs there were 26–52 per pass with Play (median 47) and 11–43 without (median 26). Ticket 06
  saw 19–29 against 8–16. Whether that meets the allowance's "no late frames from Play" is the author's call, as
  ticket 06 left it.

## Acceptance criteria

- [ ] Five alternating `--benchmark` rounds at 160 Hz against the baseline: no frame over 33 ms in any pass of any
  run, and the GPU pass rule as amended still holds.
- [ ] The tile looks as approved in ticket 08 (AC 23).
- [ ] `dotnet test` passes.

## Notes

- The frame-log and GC-event check builds are recipes, not code: `mkflog.sh` and `mkgcr.sh` in ticket 08's scratchpad
  (`t08\`) patch `Benchmark.cs` of a commit from `git archive`.
- The ground rules of the store-ux tickets apply (temp data folders or benchmark switches; GPU runs only at 160 Hz).

## Comments
