# 07 — Gate: the author's live IGDB check (about 5 minutes)

Status: wontfix
Blocked by: 04, 06

> 2026-12-15: never run. IGDB's keys come with a Twitch application, which Twitch registers only for an account with
> two-factor sign-in, and the author could not turn that on. RAWG took IGDB's place (`spec.md`, C13); gate 09 checks its
> key and SteamGridDB's in one session. What follows is as it was written.

Spec: `.scratch/external-sources/spec.md` — acceptance criteria 2, 5 (IGDB), 18, 19, with the author's real keys
Design: `.scratch/external-sources/design.md` — Service Facts (Twitch / IGDB: the rows checked by gate 07); Agent
Runs of the App (gate folders, real keys); Logging; Tickets (fix tickets found at a gate)

Ticket rules: `design.md`, "Tickets". This gate is the author's: the main session prepares the folder, the author
runs it, and agents read only its `logs\`.

## What to build

Three facts the design relies on were never seen with a real key: that IGDB's `external_game_source = 1` is Steam,
that a list of quoted uids (`uid = ("570","730")`) is accepted, and that a wrong Twitch secret gets a 403. Before
SteamGridDB is built on the links (ticket 08), the author runs the launcher once with their own Twitch keys on a
seeded folder that holds only public and made-up games.

**Preparation (the main session)**
1. `main` holds tickets 01–06.
2. One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
3. `.scratch\external-sources\check\seed.ps1 C:\Temp\gl-g07` (it refuses a folder that exists: delete an old one
   first). The folder then holds a made-up Steam with the public app ids 620 (Portal 2), 220 (Half-Life 2), 570, 730
   and 440, and four games added by hand: `DOOM`, `Portal`, `Character Map (test)` and `Broken Game (test)`.
4. Tell the author the folder is ready, with the command line ticket 04 recorded for `start.ps1`.

**The author's steps** (in their own terminal, about 5 minutes)
1. Have the Twitch application's Client ID and Client Secret at hand (`https://dev.twitch.tv/console/apps`; how to
   register one: `https://api-docs.igdb.com/#account-creation`).
2. From the repository root, start the launcher on the gate folder: `.scratch\external-sources\check\start.ps1
   C:\Temp\gl-g07` (or the exact line ticket 04 recorded).
3. Settings → Online sources → the IGDB card: type the Client ID and the Client Secret, then Save. **Look:** the state
   line beside the keys says "Working".
4. Change one character of the Client Secret (leave the Client ID as it is), then Save. **Look:** note what the state
   line says ("Refused" is expected).
5. Type the right Client Secret again, then Save. **Look:** "Working" again.
6. Go to the library and press Refresh. Wait about a minute.
7. Close the launcher.
8. Remove the keys: delete the folder `C:\Temp\gl-g07`, or start it once more, press Remove on the IGDB card and
   close it.
9. Tell the main session the gate is done, and what step 4 showed.

**What the main session reads** — only `C:\Temp\gl-g07\logs\*.log`; agents never start the app on this folder:
- the three key-check lines: Working; the wrong secret's line with its status, host and path (403 settles the
  UNVERIFIED "invalid client secret" fact; any other status is recorded, and ticket 15 takes the fact over); Working;
- `Online: IGDB linked N of 5 Steam game(s) in … request(s); …`: any N > 0 proves `external_game_source = 1` and the
  quoted uid list;
- `Online: "DOOM" linked to IGDB … : exact name, … candidate(s).` and the same for `Portal`.

**Outcome**
- **Pass:** N > 0, and `DOOM` and `Portal` linked by exact name.
- **N = 0, or no "linked" line** (for example `could not be read (400 from api.igdb.com /v4/external_games)` lines):
  the gate fails, and fix ticket 16 is written before 08 and added to 08's `Blocked by:` line. Its fallback resolves
  the Steam source id once through `external_game_sources where name = "Steam"` and caches it in `settings`.
- Any other failure: a fix ticket with the next free number, added to 08's `Blocked by:` line.

## Acceptance criteria

- [ ] Prepared: one publish of `main` with 01–06; `C:\Temp\gl-g07` seeded by `seed.ps1`.
- [ ] With the author's keys, the state line said "Working".
- [ ] The wrong secret's state and the status in its log line are recorded in Comments.
- [ ] The log shows `IGDB linked N of 5 Steam game(s)` with N > 0.
- [ ] `DOOM` and `Portal` are linked by exact name.
- [ ] The author removed the keys or deleted `C:\Temp\gl-g07`.
- [ ] The findings are in Comments; on a failure, the fix ticket exists and blocks 08.

## Verification

- The main session's one `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64` (the preparation). The gate
  changes no code, so nothing else is built or tested.
- Agents never start the app on `C:\Temp\gl-g07`, never type or see the real keys, and read only `logs\` there. The
  logs name only public or made-up games, because the folder is seeded.
