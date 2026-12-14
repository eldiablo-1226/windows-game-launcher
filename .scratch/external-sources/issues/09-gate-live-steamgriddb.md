# 09 — Gate: the author's live SteamGridDB check (about 3 minutes)

Status: ready-for-human
Blocked by: 08
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 2, 5 (SteamGridDB on its key alone), 7, 9, with the
author's real key
Design: `.scratch/external-sources/design.md` — Service Facts (SteamGridDB: the rows checked by gate 09); Network
Clients (hosts); Logging (the key check's line, N18; the per-pick line); Agent Runs of the App (gate folders, real
keys); Tickets (fix tickets found at a gate)

Ticket rules: `design.md`, "Tickets". This gate is the author's: the main session prepares the folder, the author
runs it, and agents read only its `logs\`.

## What to build

Four facts were never seen with a real SteamGridDB key: that the key check (`/heroes/steam/220` with filters) answers
200 for a valid key, that pictures, heroes included, come only from `cdn2.steamgriddb.com`, that its answers are
ordered by score (live, the first 50 grids of Half-Life 2 all scored 0), and that games added by hand get covers by
name on the SteamGridDB key alone (AC 5). The author runs the launcher once with their own key, and no Twitch keys,
on a seeded folder that holds only public and made-up games.

**Preparation (the main session)**
1. `main` holds tickets 01–08 (and any fix ticket gate 07 produced).
2. One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
3. `.scratch\external-sources\check\seed.ps1 C:\Temp\gl-g09` (it refuses a folder that exists: delete an old one
   first). The folder then holds a made-up Steam with the public app ids 620, 220, 570, 730 and 440, all with their own
   covers, and four games added by hand: `DOOM` and `Portal`, which have **no cover** (their executables do not exist,
   so `SaveCover` stored none, `Library.cs:806-810`), `Character Map (test)` (its icon) and `Broken Game (test)` (no
   cover).
4. Tell the author the folder is ready, with the command line ticket 04 recorded for `start.ps1`.

**The author's steps** (in their own terminal, about 3 minutes)
1. Have the SteamGridDB API key at hand (`https://www.steamgriddb.com/profile/preferences/api`).
2. From the repository root, start the launcher on the gate folder: `.scratch\external-sources\check\start.ps1
   C:\Temp\gl-g09` (or the exact line ticket 04 recorded).
3. Settings → Online sources → the SteamGridDB card: paste the key, then Save. Leave the IGDB card empty. **Look:** the
   state line says "Working".
4. Go to the library and press Refresh. Wait about a minute. **Look:** the `DOOM` and `Portal` tiles now show covers;
   before, they had none.
5. Close the launcher.
6. Remove the key: delete the folder `C:\Temp\gl-g09`, or start it once more, press Remove on the SteamGridDB card and
   close it.
7. Tell the main session the gate is done, and what steps 3 and 4 showed.

**What the main session reads** — only `C:\Temp\gl-g09\logs\*.log`; agents never start the app on this folder:
- the key check's line, `Setting: the SteamGridDB key was saved; check: Working (heroes of 220 on <hosts>: <sizes>)`:
  "Working" confirms the 200; the hosts must be `cdn2.steamgriddb.com` only, and the sizes 1920x620 and 3840x1240
  (N18). This is where hero hosts and sizes are checked: nothing asks for a hand-added game's hero on a page before
  ticket 12 (`GamePage.xaml.cs:210`), so a hero on a page is first seen in ticket 15;
- `Online: SteamGridDB gave N cover(s) from cdn2.steamgriddb.com; …`: the only host named is `cdn2.steamgriddb.com`,
  and no line says a request to another host was refused;
- each pick's line: the picked score is the highest among its candidates (the ordering);
- no IGDB line at all (no Twitch keys).

What `Character Map (test)` and `Broken Game (test)` get is recorded, not judged.

**Outcome**
- **Pass:** "Working"; `DOOM` and `Portal` got covers by name; only `cdn2.steamgriddb.com`; every pick took its
  highest score.
- **A wrong host or ordering**, or any other failure: a fix ticket with the next free number, written before 10 and
  added to 10's `Blocked by:` line.

## Acceptance criteria

- [ ] Prepared: one publish of `main` with 01–08; `C:\Temp\gl-g09` seeded by `seed.ps1`.
- [ ] With the author's key, the state line said "Working"; the check's log line names only `cdn2.steamgriddb.com`
      with heroes of 1920x620 and 3840x1240.
- [ ] `DOOM` and `Portal` got covers by name with no IGDB keys (AC 5).
- [ ] The log names only `cdn2.steamgriddb.com` for pictures, and no request to another host was refused.
- [ ] Each pick's log line shows its score as the highest of its candidates.
- [ ] The author removed the key or deleted `C:\Temp\gl-g09`.
- [ ] The findings are in Comments; on a failure, the fix ticket exists and blocks 10.

## Verification

- The main session's one `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64` (the preparation). The gate
  changes no code, so nothing else is built or tested.
- Agents never start the app on `C:\Temp\gl-g09`, never type or see the real key, and read only `logs\` there. The
  logs name only public or made-up games, because the folder is seeded.
