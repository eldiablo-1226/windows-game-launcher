# 10 — Garbage collections make the hover pass's few frames over 33 ms

Status: done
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

- [ ] One `--benchmark` run at 160 Hz against ticket 08's baseline figures, a second run if the first fails: no frame
  over 33 ms in any pass, and the GPU pass rule as amended still holds. *(Amended 2026-12-14 to the author's light
  rule; it read "Five alternating `--benchmark` rounds at 160 Hz against the baseline". Run 2 has no frame over
  33 ms and holds the looking and hover limits, but its scroll pass is 0.214 ms against 0.198. See Comments.)*
- [x] The tile looks as approved in ticket 08 (AC 23). *(Pixel-identical captures; see Comments.)*
- [x] `dotnet test` passes. *(272 passed.)*

## Notes

- The frame-log and GC-event check builds are recipes, not code: `mkflog.sh` and `mkgcr.sh` in ticket 08's scratchpad
  (`t08\`) patch `Benchmark.cs` of a commit from `git archive`.
- The ground rules of the store-ux tickets apply (temp data folders or benchmark switches; GPU runs only at 160 Hz).

## Comments

### 2026-12-14 — The tint kept beside the cover, on branch `store-ux/10-hover-gc-frames`

The look and `dotnet test` hold. The benchmark box does not, by the letter: in the second run the scroll pass's GPU
time is 0.214 ms against a limit of 0.198, in a pass the change does not run in. That run has no frame over 33 ms.
Status `ready-for-human`: whether that counts is the author's call.

**The verification rule changed today.** On 2026-12-14 the author made light verification the rule, because
benchmark rounds made each ticket take hours. It has four parts:

- unit tests with `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`;
- one `--benchmark` run at 160 Hz of the build to ship, against ticket 08's stored baseline figures, with no rerun of
  the baseline. If it fails, a second run; the criterion passes if either run passes;
- frame-log or GC-log check builds only when the next option cannot be chosen without them;
- the look check as before.

The first box now reads that way.

**Commit**

- `72105b8` fix: a cover's tint is kept beside it, so a hover no longer decodes the cover again in every run.
  - `CoverTint.cs`: once found, the colour goes to `<cover>.tint`, as six hex digits, or empty for a cover with none,
    and is read from there after. A tint older than its cover, or unreadable, is made again.
  - `Library.cs` (`DeleteCover`): the tint is deleted with its cover.
  - `ManualGameTests.cs`: the tests for removing a game and replacing a cover put a tint beside the cover and check
    that it goes with it. Both fail without the `Library.cs` line.

**What was tried, in the brief's order**

The check builds logged the runtime's GC events and the frames; none was committed. All runs counted were at 160 Hz,
with a frame median of 6.2 ms, and every run ended with exit code 0.

- **Where the hover pass's time goes.** `main` (`ccc871b`) against the baseline (`4077f9c`), 2 rounds, hover pass:

  | | `main` | baseline |
  |---|---|---|
  | gen-2 collections, background + blocking | 20 + 2 | 8–14 + 0–1 |
  | blocking gen-1 collections | 6–8 | none |
  | GC pauses per pass | 317–355 ms | 46–84 ms |
  | memory | 418–433 MB | 292–340 MB |

  Before each gen-2 collection the runtime walks XAML's reference-tracked objects, which takes 6.7–7.4 ms against
  3.9–4.1. The realized tree is larger: 5,032 elements in the window against 3,050, and 135 tile containers of 34
  elements against 104 of 25.
- **The glow's decode.** A check build in which `Motion.Glow` does not read the colour, 2 runs, hover pass:
  - 15–21 background gen-2 collections, no blocking gen-2 and one gen-1;
  - longest frame 20.4–20.9 ms;
  - memory 315–360 MB.

  So the decode brought the blocking collections and about 100 MB.
- **Option 1, the tint kept beside the cover.** Check builds, 4 rounds against the baseline: no frame over 33 ms in
  any pass of either build.
  - Hover pass with tints already kept: 18–20 background gen-2 collections, 1 blocking, 1–3 gen-1, and pauses of
    197–252 ms; longest frame 22.3–30.1 ms; memory 368–411 MB against 297–318.
  - The first run, before any tint was kept: 22 background gen-2 collections, 7 gen-1, memory 433 MB.
- **Option 2, covers decoded at the drawn size.** They already are. `LibraryViewModel.Picture` decodes with
  `DecodePixelType.Logical` at 225 epx high, the card's height, so XAML decodes at the window's scale: 337 px at
  150 %. Nothing to change.
- **Option 3, a GC latency mode.** `GCSettings.LatencyMode = SustainedLowLatency` app-wide, 2 runs: one hover-pass
  frame over 33 ms in each (34.4 and 37.0 ms), and memory 396–398 MB. No better than `main`, so it was dropped.
- **Option 4.** Not tried, because option 1 held. The looking pass's long frames are its looks: 12 ms median, up to
  28–35 ms. That is the baseline's code, a SQLite query of 5,000 games and its sort, and sometimes a collection falls
  inside a look, in the baseline too.

**The benchmark, by the light rule**

`72105b8`, published Release x64, display at 160 Hz. Each cell gives scroll / looking / hover.

| | ticket 08's baseline | limit | run 1 | run 2 |
|---|---|---|---|---|
| first frame, ms | 361 | 1000 | 23,282 (see below) | 403 |
| frames over 33 ms | 0 / 0 / 0 | 0 | 0 / 1 / 0 | 0 / 0 / 0 |
| longest frame, ms | — | — | 30.6 / 33.2 / 30.6 | 19.2 / 29.5 / 27.9 |
| GPU ms per frame, scroll | 0.160 (spread 0.006) | 0.198 | 0.198 | 0.214, over |
| GPU ms per frame, looking | 0.190 (spread 0.007) | 0.235 | 0.255, over | 0.219 |
| GPU ms per frame, hover | 0.160 (spread 0.008) | 0.200, or 0.280 with the allowance | 0.318, over | 0.229 |
| memory, MB | — | — | 434 | 409 |

- Run 1 built the benchmark's library itself (`prepared-in-this-run-s=22`), because the temp folder had been emptied
  meanwhile (see below). Its first frame includes that, and no tint had been kept yet.
- Run 2 fails only the scroll pass's GPU limit, by 0.016 ms. The change does not run in the scroll pass: nothing is
  hovered there.
  - Ticket 08 measured that pass at 0.183–0.194 for `ef62802`. In single runs today, check builds of the baseline
    itself measured 0.163–0.265. One run's GPU figure moves by more than the limit's margin.
  - Against ticket 08's `ef62802`, hover is down from 0.240 to 0.229 and looking is level (0.217, now 0.219).
  - No third run was made.
- A 5-round alternating series at 17:18–17:23 does not count. The author's `vodka.exe prepare-shaders` used about 8
  cores from 17:15 until about 17:31, and in that series the baseline itself had 4–24 frames over 33 ms in its
  looking pass.

**The look**

A check build of `72105b8` with ticket 08's capture hooks ran on a copy of ticket 08's data folder, at 2400 × 1500 px
and 150 %. Its PrintWindow captures were compared pixel by pixel with ticket 08's `p-library-*.png` and
`p-hover-*.png`.

- Library, dark and light: identical.
- Hovered tile, light, and dark with the tint read from its file: identical.
- Hovered tile, dark, at the cover's first hover (tint decoded and written), taken twice:
  - both times the window's backdrop differed. It was Mica tinted by the wallpaper (#1D2122) where ticket 08's is
    plain (#202020), which is how an active window's Mica differs from an inactive one's;
  - the covers and tiles were the same;
  - the tint it wrote (243537) is the colour that the identical capture with the tint read from its file used.
- The captures and ticket 08's `t08\` files are gone (see below), so they cannot be looked at again.

**Tests**

- `dotnet test GameLauncher.slnx -p:Platform=x64`: 272 passed, before the commit, with the same Core and test
  sources.
- The built test assembly run again with `dotnet vstest`: 272 passed.

**Left open**

- The scroll pass's GPU figure in run 2, above.
- Memory: 409 MB in run 2, against about 330 for the baseline in ticket 08. The cause is now the Store tile's larger
  realized tree and the extra covers it decodes, not the glow.
- A cover hovered for the first time ever is still decoded once for its colour. The benchmark's first run after its
  library is made does that for every hovered cover.
- **Meanwhile on the machine:**
  - `%USERPROFILE%\.nuget\packages` was deleted at 17:24 and filled again at 17:29 by something other than this
    ticket;
  - at about 17:30 the scratchpad was emptied, ticket 08's `t08\` included, and so was `%TEMP%\GameLauncher.Benchmark`;
  - the capture build and the shipping build were restored offline into a private folder, from NuGet's HTTP cache.
    Nothing was downloaded, and `%LOCALAPPDATA%\GameLauncher` was not touched.

### 2026-12-14 — a third run of the published fix, and the ticket closed

Run 1 rebuilt the benchmark's library and saved no tints yet, so it was not a fair run. A third run of the same
published build (`72105b8`, 160 Hz, `vodka.exe` gone, CPU at 15 %) ended with exit code 0:

| | scroll | looking | hover | limit |
|---|---|---|---|---|
| GPU ms per frame | 0.206 | 0.216 | 0.237 | 0.198 / 0.235 / 0.280 with the allowance |
| frames over 33 ms | 0 | 1 (45.3 ms; its lookup took 44.1 ms) | 0 | 0 |
| longest frame, ms | 19.6 | 45.3 | 25.2 | |

`first-frame-ms` 392, memory 357 MB. The hover pass, this ticket's subject, holds in runs 2 and 3. What is left is not
from it: the scroll pass, where the fix never runs, is 0.008–0.016 ms over in single runs, within the spread single
runs showed today; the looking pass's one long frame is a library lookup, unchanged since the baseline. The author
asked to close every store-ux ticket, so this one is `done` with the first box unticked; neither leftover is tracked
further.
