# 09 — Gate: the author's live check of both keys (about 5 minutes)

Status: done
Blocked by: 08, 16, 17
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 2, 5, 7, 9, 19, 20, with the author's real keys
Design: `.scratch/external-sources/design.md` — Service Facts (the rows checked by gate 09); Network Clients (hosts);
Logging (the key checks' lines, N18; the link lines; the per-pick line); Agent Runs of the App (gate folders, real
keys); Tickets (fix tickets found at a gate)

Ticket rules: `design.md`, "Tickets". This gate is the author's: the main session prepares the folder, the author
runs it, and agents read only its `logs\`. It runs after ticket 10 and before 11, and takes the place of gate 07, which
was never run.

## What to build

RAWG and SteamGridDB were never asked anything with a real key. What the launcher expects of them comes from their
documents, from refusals of fake keys, and from what their own pages load. The author runs the launcher once with their
own two keys, on a seeded folder that holds only public and made-up games.

What was never seen:
- RAWG: that a valid key gets a 200 on `/genres`, `/games` and `/games/{id}`; that `page_size=40` is taken; that the
  details have a description, developers, a release date and genres; that its 19 genres are the ones the launcher names;
- SteamGridDB: that the key check (`/heroes/steam/220` with filters) answers 200 for a valid key; that pictures, heroes
  included, come only from `cdn2.steamgriddb.com`; that answers are ordered by score (live, the first 50 grids of
  Half-Life 2 all scored 0); that games added by hand get covers by name.

**Preparation (the main session)**
1. `main` holds tickets 01–06, 16, 17, 08 and 10.
2. One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
3. `.scratch\external-sources\check\seed.ps1 C:\Temp\gl-g09` (it refuses a folder that exists: delete an old one
   first; `C:\Temp\gl-g07`, seeded for gate 07 and never used, goes too). The folder then holds a made-up Steam with the
   public app ids 620, 220, 570, 730 and 440, all with their own covers, and four games added by hand: `DOOM` and
   `Portal`, which have **no cover** (their executables do not exist, so `SaveCover` stored none,
   `Library.cs:806-810`), `Character Map (test)` (its icon) and `Broken Game (test)` (no cover).
4. Tell the author the folder is ready, with the command line ticket 04 recorded for `start.ps1`.

**The author's steps** (in their own terminal, about 5 minutes)
1. Have both keys at hand. RAWG: `https://rawg.io/apidocs`, "Get API Key"; an account takes an email address and a
   password. SteamGridDB: `https://www.steamgriddb.com/profile/preferences/api`; one signs in through Steam.
2. From the repository root, start the launcher on the gate folder: `.scratch\external-sources\check\start.ps1
   C:\Temp\gl-g09` (or the exact line ticket 04 recorded).
3. Settings → Online sources → the RAWG card: paste the key, then Save. **Look:** the state line says "Working".
4. The SteamGridDB card: paste the key, then Save. **Look:** "Working".
5. Go to the library and wait about a minute. **Look:** the `DOOM` and `Portal` tiles now show covers; before, they had
   none.
6. Close the launcher.
7. Tell the main session the gate is done, and what steps 3–5 showed. The keys are never sent in the chat.
8. Once the main session has read the log: delete the folder `C:\Temp\gl-g09`, or start it once more, press Remove on
   both cards and close it.

**What the main session reads** — only `C:\Temp\gl-g09\logs\*.log`; agents never start the app on this folder:
- `Setting: the RAWG key was saved; check: Working (19 genres: …)`: "Working" confirms the 200, and every id and name is
  compared with design "Genre names";
- `Online: "DOOM" linked to RAWG … : exact name, … candidate(s); has a description, a developer, a release date, …
  genre(s).` and the same for `Portal`: the search, the forty results and the details are as expected;
- what `Character Map (test)` and `Broken Game (test)` were linked to, if to anything. Recorded, not judged: RAWG's
  search takes any word of a name, so a game it does not know is linked to something else by the rule of AC 19. The
  author sees the lines and says whether the rule stands;
- `Setting: the SteamGridDB key was saved; check: Working (heroes of 220 on <hosts>: <sizes>)`: the hosts must be
  `cdn2.steamgriddb.com` only, and the sizes 1920x620 and 3840x1240 (N18). This is where hero hosts and sizes are
  checked: nothing asks for a hand-added game's hero on a page before ticket 12 (`GamePage.xaml.cs:210`);
- `Online: SteamGridDB gave N cover(s) from cdn2.steamgriddb.com; …`: the only host named, and no line says a request to
  another host was refused;
- each pick's line: the picked score is the highest among its candidates (the ordering);
- that the log holds no key. The main session has not seen the keys: it looks for `key=`, and for any run of 32
  hexadecimal digits that is not part of a cover's file name.

**Outcome**
- **Pass:** "Working" twice; `DOOM` and `Portal` linked by exact name with everything the details can bring, and with
  covers; only `cdn2.steamgriddb.com`; every pick took its highest score; the genres are the 19.
- **Anything else** is a fix ticket with the next free number (18 or later), written before 11 and added to 11's
  `Blocked by:` line.

## Acceptance criteria

- [x] Prepared: one publish of `main` with 01–06, 16, 17, 08 and 10; `C:\Temp\gl-g09` seeded by `seed.ps1`.
      2026-12-15: published from 5abc222 without warnings, 718 tests pass on it; `C:\Temp\gl-g07` deleted, where nothing
      had changed since it was seeded; `C:\Temp\gl-g09` seeded. The same build was started once on a seeded folder in
      `%TEMP%`, without keys: nine tiles, no connection, no error in the log.
- [x] With the author's keys, both state lines said "Working". The author's word, and both lines of the log.
- [x] `DOOM` and `Portal` are linked by exact name, and their lines name a description, a developer, a release date and
      genres. 2454 "DOOM (2016)" and 13536 "Portal" (2007), two genres each.
- [x] The genres of RAWG's answer are the 19 of design "Genre names". Compared one by one.
- [x] `DOOM` and `Portal` got covers. From `/grids/game/2460` and `/grids/game/9022`.
- [x] The check's log line names only `cdn2.steamgriddb.com` with heroes of 1920x620 and 3840x1240; pictures came from
      no other host, and no request to another host was refused. 31 and 19 heroes.
- [x] Each pick's log line shows its score as the highest of its candidates. Met, but it shows nothing: every candidate of
      all three games scores 0.
- [x] The log holds no key. No `key=`, no `Bearer`, and no run of 32 hexadecimal digits.
- [ ] The author removed the keys or deleted `C:\Temp\gl-g09`. Asked for on 2026-12-15; nothing waits for it.
- [x] The findings are in Comments, and the author's word on the first-result rule; on a failure, the fix ticket exists
      and blocks 11.

## Verification

- The main session's one `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64` (the preparation). The gate
  changes no code, so nothing else is built or tested.
- Agents never start the app on `C:\Temp\gl-g09`, never type or see the real keys, and read only `logs\` there. The
  logs name only public or made-up games, because the folder is seeded.

## Comments

2026-12-15, 18:22 to 18:23, the author with both real keys on `C:\Temp\gl-g09`. The main session read the log alone, with
anything like a key cut out before it was shown; nothing had to be.

**Passed.** Both keys work, and every value the launcher reads is where it looks for it.

    18:22:44 Setting: the RAWG key was saved; check: Working (19 genres: 1 Racing, 2 Shooter, … 83 Platformer).
    18:22:53 Online: "Character Map (test)" linked to RAWG 689134 "Character test mania 1.2.5" (2021): first result; has a description, a developer, a release date.
    18:22:53 Online: "Broken Game (test)" linked to RAWG 3350 "Broken Age" (2014): first result; has a description, a developer, a release date, 5 genre(s).
    18:22:53 Online: "DOOM" linked to RAWG 2454 "DOOM (2016)" (2016): exact name, 2 candidate(s); has a description, a developer, a release date, 2 genre(s).
    18:22:53 Online: "Portal" linked to RAWG 13536 "Portal" (2007): exact name, 2 candidate(s); has a description, a developer, a release date, 2 genre(s).
    18:23:09 Setting: the SteamGridDB key was saved; check: Working (heroes of 220 on cdn2.steamgriddb.com: 3840x1240 ×19, 1920x620 ×31).
    18:23:10 Online: SteamGridDB has no cover for "Character Map (test)".
    18:23:20 Online: SteamGridDB gave 3 cover(s) from cdn2.steamgriddb.com; 1 game(s) have none.

- **The first-result rule does harm.** Both made-up names were given another game: "Broken Game (test)" the description,
  the genres and the cover of Broken Age, "Character Map (test)" the description of Character test mania. The author
  narrowed the rule (`spec.md`, C19): the first result only when all the words of one name are in the other. That is
  ticket 18, which blocks 11.
- **SteamGridDB's scores say nothing.** All 34, 50 and 50 covers of three games score 0, so the first in its own order was
  taken. How that order is made is not known.
- Not seen here: hero art on a page, and descriptions from the Steam store. Both need ticket 12.
