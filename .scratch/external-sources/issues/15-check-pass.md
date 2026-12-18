# 15 — The check pass

Status: ready-for-human
Blocked by: 01, 02, 03, 04, 05, 06, 08, 09, 10, 11, 12, 13, 14, 16, 17, 18, 19
Spec: `.scratch/external-sources/spec.md` — all 24 acceptance criteria, each closed with evidence in the spec's
checklist
Design: `.scratch/external-sources/design.md` — Test Plan (end to end, by hand); Agent Runs of the App; Service Facts
(the UNVERIFIED rows left to ticket 15); The benchmark (ticket 14's figures); Data Model (migration 9 frozen when this
ticket closes)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session for the agent part, in the main checkout,
on branch `external-sources/15-check-pass`, after every other ticket. The author part is the author's.

## What to build

The whole feature checked as one: first by an agent with fake keys, then by the author with real keys on a seeded
folder. The status is `ready-for-agent` for the agent part; once it is done, the ticket becomes `ready-for-human` for
the author part.

**Agent part** (seeded folders, fake keys only)
- The end-to-end list of design "Test Plan", always through `start.ps1` on a folder made by `seed.ps1`:
  - **without keys:** the library, a Steam page and a hand-added page work; Settings shows the section and links; the
    log has no SteamGridDB or RAWG line; the Genre button filters the Steam games by the genres of their own files; the
    Portal 2 page (app 620) shows its store description (C1);
  - **fake keys:** Save → "Refused" beside each; the library still works; the next start sends nothing to either
    source and shows no notice (C10);
  - every acceptance box of tickets 04, 12, 13, 14, 16 and 17 that a run of the app shows still true on this build.
- **The AC checklist**: each of the spec's 24 criteria ticked in `spec.md` with its evidence: the Core tests named
  (design "Test Plan"), ticket 14's benchmark lines for AC 15 and 23, the screenshots and checks of tickets 04, 12 and
  13, and the author's results below. A criterion that cannot be closed stays open with the reason.

**Author part** (the author's real keys, on the seeded folder `C:\Temp\gl-final`)

Preparation (the main session): `main` holds every other ticket and every fix ticket; one `dotnet publish
GameLauncher.slnx -c Release -p:Platform=x64`; `.scratch\external-sources\check\seed.ps1 C:\Temp\gl-final`; the
command line ticket 04 recorded for `start.ps1`.

The author's steps, in their own terminal:
1. Start: `.scratch\external-sources\check\start.ps1 C:\Temp\gl-final`.
2. Settings → Online sources: the SteamGridDB key → Save → "Working"; the RAWG key → Save → "Working".
3. Library; wait a minute or two. **Look:** `DOOM` and `Portal` get covers.
4. The Genre menu: choose a genre; the grid filters, Steam games and games added by hand alike, together with a search
   and another sort; "All genres" clears it.
5. Open `DOOM` (added by hand): **look:** its cover, a hero on its page, and the About section (description marked
   English, genres, developer, released, and the link to its page on RAWG). Then Back, and a double-click on the lower
   part of its tile, where the page has the description. **Look:** the page says that the game could not be started
   (the folder has no such program), and no word of the description is marked.
6. "Not this game" → search → choose another entry → Link: the data changes, the name stays. Then Refresh data: the
   link and all that came with it stay. Then Unlink: the SteamGridDB cover and hero are gone, "Find this game" shows, and
   Refresh data does not (C20). Then "Find this game" → the right entry → Link.
   6a. The same dialog with the keyboard alone, which agents do not touch (ticket 13):
   - Tab to "Not this game", Enter. **Look:** the name in the box is marked, and Link and Cancel are at the bottom. Type
     another name: it takes the marked one's place. Enter. **Look:** "Searching…", then the games; the dialog stays,
     and nothing in it jumps.
   - Tab goes to Search, the list, Link once a game is chosen, Cancel, and back to the box. The arrows choose a game.
   - A game chosen, then back in the box, Enter: a new search, and no link.
   - Enter held for two seconds, in the box and on Search: one search each time. With a game chosen, held on Cancel: the
     dialog closes when the key is let go, and the link is as it was. Held on a game in the list: that game is linked.
     If the dialog opens once more when the key is let go, say so.
   - Esc, also during "Searching…": the dialog closes. After it, after Cancel and after Link the keyboard is on the
     page's button.
   - With the dialog open: Alt+Left, Ctrl+F, a click on the title bar's Back, the mouse's back button. **Look:** nothing
     happens, and after Cancel the same page is there. A double-click on "Not this game": one dialog.
   - In the library: "Add game", any program, Tab to Cancel, Enter held for two seconds. **Look:** no game is added.
7. Open Portal 2: the English store description, genres and developer, and no link commands.
8. Settings → language Russian → restart: Portal 2's description in Russian; genre names in Russian.
9. Narrator over the Settings section, the page's section, the link dialog and the Genre menu, with the launcher in
   Russian: its texts in a Russian voice, RAWG's description and names in an English one. In the dialog: the title and
   the box when it opens; "Searching…"; how many games there are, or that there are none, or the bar.
10. Light, dark and high contrast; display scale 100 % and 150 %. In high contrast the dialog, too, with a game chosen.
11. **Offline with keys** (N2): close the launcher; turn the network off; start it again. **Look:** the window comes up
    as fast as before. Add any program as a game, so that the sources have something to ask: everything else was fetched
    once. **Look:** one notice, with a line for RAWG and one for SteamGridDB. Then open the page of `DOOM` and press
    Refresh data. **Look:** its page says that not everything could be had, and shows what it showed before (C21). No
    crash anywhere. Turn the network back on.
12. Close the launcher. Remove the keys from every gate folder, or delete `C:\Temp\gl-g09` and `C:\Temp\gl-final`
    (N11).
13. Tell the main session what each step showed.

The main session then reads only `C:\Temp\gl-final\logs\*.log`: covers from `cdn2.steamgriddb.com`; the store's
statuses, if it answered 429 or 403. This is the UNVERIFIED fact left to this ticket. What RAWG answers once a month's
requests are used up stays unknown: a run that meets it says so in its log.

**Records**
- Figures, findings and the screenshots' paths in Comments.
- When the author closes the ticket: `spec.md` gets `Status: done` (and `design.md`); from then on migration 9 is
  frozen (`Library.cs:211`: never edit a migration).

## Acceptance criteria

- [x] Agent part: `dotnet test` passes; the end-to-end list without keys and with fake keys holds on the published
      build; findings in Comments. — 850 of 850 on `70abcc3`; the list held in the starts of the published build of
      `70abcc3` on seeded folders (Comments, "What was seen"); four findings, none of them a defect of the feature.
- [x] Each of the spec's 24 criteria is ticked with its evidence, or left open with the reason. — 23 ticked; AC 6 open
      until the author's step 11, since no live notice of a stopped source was ever seen in the published build.
- [ ] Author part: both keys "Working"; covers from `cdn2.steamgriddb.com`; the Genre menu filters; a hand-added game
      gets a cover and a hero shown on its page; "Not this game" relinks, Refresh data keeps the link, Unlink takes it
      away; Russian after a restart; Narrator; light, dark and high contrast; 100 % and 150 %; offline with keys: one
      notice per keyed source once a game is added, Refresh data says on its page that it failed, no crash, start time
      unchanged.
- [ ] Author part: the link dialog by keyboard alone; Narrator names every control and result of it (ticket 13's open
      box).
- [ ] The UNVERIFIED facts left (the store's 429/403) are recorded.
- [ ] The author removed the keys from every gate folder, or deleted them.
- [ ] `spec.md` says `Status: done` once the author closes the ticket.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`.
- One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
- The agent part's app starts all go through `start.ps1` on folders made by `seed.ps1` (design "Agent Runs of the
  App": fake keys only; never Settings' Steam-folder Reset; never Play, Enter or double-click a Steam tile; only
  `Character Map (test)` may be launched; `%LOCALAPPDATA%\GameLauncher` is never touched; agents never turn the
  network off).
- Agents never start the app on `C:\Temp\gl-final` or any gate folder, and read only `logs\` there.
- No benchmark: AC 15 and AC 23 are closed with ticket 14's figures.

## Comments

### Agent part (2026-12-18)

Done on branch `external-sources/15-check-pass`, from `main` at `70abcc3`. The build checked is that commit's publish
(`GameLauncher.exe` 1.0.0+70abcc3, written 2026-12-18 21:57). `dotnet test`: 850 passed, 0 failed. No code was changed,
so there was no publish. No benchmark: AC 15 and 23 are closed with ticket 14's lines.

#### How the app was driven

- Ten starts, every one through `start.ps1` on a folder that `seed.ps1` made: `$env:TEMP\gl-15-a` to `gl-15-d`. All
  but three of the starts were on `gl-15-d`.
- `SHQueryUserNotificationState` was asked before each start. A full-screen program ran from 22:19 to 22:25, and the
  start waited for it to end.
- Each start was made under a guard, the main session's `go13.ps1`/`go14.ps1` copied as `go15.ps1`. The launcher was
  driven through UI Automation (`ui15.ps1`, from `ui14.ps1`):
  - no key was posted and the pointer was never used;
  - `x`, set by `ValuePattern`, is the only text that was entered;
  - no tile was started, and Reset was never pressed.
- The pictures are in the main session's scratchpad, `shots-15`. In each picture of Settings the Steam card's text
  is painted over before the picture is saved.
- Keys: only `x` for both sources. The launcher sent each of them once at every Save, and each was refused.

#### What was seen

Without keys (`gl-15-d`, first start):
- The library: 9 tiles, no bar (`01-library-nokeys.png`).
- The Genre button beside Sort. Its menu: "All genres", Action, Adventure, Strategy (`02-genre-menu-nokeys.png`).
  - Adventure leaves Portal 2 (`05-genre-adventure.png`), and Strategy leaves Dota 2.
  - "All genres" brings back all nine, and the button's name goes from "Genre: Strategy" back to "Genre".
- Portal 2's page: "About", the store's English text, "Genres: Adventure, Action", "Developer: Valve", no date line and
  no link command; "Refresh data" alone (`03-portal2-nokeys.png`).
- DOOM's page (added by hand): no section at all (`04-doom-nokeys.png`).
- Settings, by UI Automation, in English:
  - "Get a SteamGridDB API key", "SteamGridDB API key", "Save the SteamGridDB key", "Remove the SteamGridDB key";
  - the same four for RAWG;
  - the state lines "No key saved";
  - the attribution's links RAWG, SteamGridDB and "the Steam store" (`06-settings-nokeys.png`).
- The log has no SteamGridDB or RAWG line before the keys were saved. Its one online line:
  `Online: Steam store description of "Portal 2" (english): kept.` One TCP connection, to port 443 of an Akamai address,
  where Valve's store is served, once Portal 2's page had opened (C1).
- Steam's own files: `Refresh: Steam's files gave the genres, developer or release date of 5 game(s) anew.`

Fake keys:
- Save `x` for SteamGridDB: "Checking…" at 8 ms, then "Refused: save a new key" at 718 ms. For RAWG the same, at 1175
  ms (`07-settings-fake-keys.png`). The log:
  - `check: Refused (401 from www.steamgriddb.com /api/v2/search/autocomplete/key%20check%20…)`;
  - `check: Refused (401 from api.rawg.io /api/genres)`.
  - Both were checked again later in the run, each with a new SteamGridDB address.
- The library kept working: 9 tiles, no bar.
- The next start, with both keys refused, sent nothing to either source and showed no notice (C10). Its log ends with
  the refresh line, and the process had no TCP connection.
- DOOM's page then had "About" over "Find this game" and "Refresh data".
  - Refresh data: the page's bar came at 112 ms, "The RAWG key was refused. Check it in Settings." and the same for
    SteamGridDB (`08-doom-refresh-refused.png`).
  - The log: `RAWG's data of "DOOM" could not be had anew (nothing was sent: the RAWG key is Refused)`, and the like
    for SteamGridDB.
- "Find this game": the dialog "Find this game on RAWG", with DOOM in the box, Search, Link disabled and Cancel.
  - Search showed the bar "The RAWG key was refused. Check it in Settings." and sent nothing
    (`09-dialog-refused.png`).
  - Cancel closed the dialog.
- Remove for each key gave "No key saved". Saving `x` again gave "Refused" again.

In Russian (the language set in that folder's Settings, then a new start):
- The Genre menu: «Все жанры», «Приключения», «Стратегия», «Экшен», sorted by their Russian names
  (`10-genre-menu-ru.png`).
- Portal 2's page: the store's Russian text, «Жанры: Приключения, Экшен», «Разработчик: Valve», «Об игре»
  (`11-portal2-ru.png`). The log: `Steam store description of "Portal 2" (russian): kept.`
- UI Automation gives the page's texts as ru-RU. The cover's picture is en-US, as ticket 12 noted.

Ticket 04's `--undo-schema-9` on `gl-15-d`:
- The log: `Schema 9 undone: the library is at schema version 8 again; …`, and `library.v9.db` was kept.
- The next start logged `Migrating the library from schema version 8 to 9.`, and the refused keys were still sent
  nothing.
- The message box itself was not read: it closed by itself after 4.3 s (finding 3).

Not seen here, and why: real keys, real art, Link with results, the keyboard, Narrator, light and high contrast, 150 %,
and offline. These need real keys, a system setting or the author's own keys and screen reader, so they are the
author's steps. The same holds for a genre that goes when its last game leaves the library, which needs RAWG's genres
on a game added by hand: ticket 14's `shots-14\09-menu-gone.png` and `41-genres-gone.png` show it.

#### Findings

1. **Settings shows the real Steam's folder on a seeded folder.**
   - What happens: `LibraryViewModel`'s constructor calls `ShowSteamFolder()`, which reads
     `Library.DetectedSteamFolder`. That is `_steamFolderGiven ?? SteamIntegration.FromRegistry()`.
   - So every start of the App, a seeded one too, reads the registry's Steam path. The App never hands
     `Library.Open` a Steam folder; only `seed.cs` does.
   - Settings' Steam card then says "Detected: <the real folder>" above the seeded "Chosen" line.
   - No file under that folder is read, because the seeded override wins at every refresh.
   - Ticket 04 recorded this as existing behaviour. It is not mended: the change would be the App's (pass the seeded
     folder, or read the registry only when Settings is shown), and it is not this feature's.
   - Agents' pictures of Settings have to hide that line. Those of this ticket do. The pictures of earlier tickets
     cited here are not of Settings.
2. **With no window in the foreground, the launcher keeps the foreground it is started with.**
   - From 22:02 to about 22:14 no window had the foreground (`GetForegroundWindow` was 0). The guard minimises the
     launcher so that the window before it gets the foreground back, but there was none.
   - Agent side: at the first start (22:02, `gl-15-a`) the launcher kept the foreground for about 18 s. I stopped it,
     my own process, by its id.
   - From then on the guard let it keep the foreground while no other window would take it, its window disabled, and
     recorded for how long (below).
   - Not a defect of the launcher. It is for whoever writes the next guard.
3. **The message box of `--undo-schema-9` is not covered by the guard.**
   - The guard disables only the WinUI window, so the box could be answered. It closed 4.3 s after the start, and not
     by anything of mine.
   - Most likely the author's key or click answered it. Its OK was the only answer, and the library was undone.
4. **A genre whose only game is hidden stays in the Genre menu.**
   - Strategy was chosen, then Dota 2, its only game, was hidden from its page.
   - The library then shows "Игр: 0" and «Ни у одной игры здесь нет жанра «Стратегия». Чтобы увидеть их, выберите
     «Все жанры».», and the menu still offers Strategy (`12-after-hide.png`).
   - This is as ticket 14 built it: the genres are those of the library, and a hidden game is still in it. The text
     says what to do. Reported for the author to judge, not mended.

Nothing in the feature was found wrong, so nothing was mended. No migration was touched.

#### The foreground

- Ten starts; the launcher had the foreground 33 times.
- With another window in the foreground (the last start, 22:25), the guard gave the foreground back 11 times, after
  62 ms at most.
- Before that, while no other window had it:
  - 2 s at two starts (the guard ended one, the driver the other);
  - 1.4 s once (the driver closed it);
  - about 18 s at the first start;
  - up to 65 s in four starts, with the window disabled;
  - the undo's message box for 4.3 s (finding 3).

#### For the author's part

- Settings' Steam card shows the real Steam folder on `C:\Temp\gl-final` too (finding 1).
- AC 6 is open for step 11: the offline notice is the only live sight of it.
- The steps that confirm ticked criteria with real data:
  - 2: AC 2, "Working";
  - 3: AC 7;
  - 4: AC 14 with games added by hand;
  - 5: AC 8, AC 11 and AC 12 for RAWG;
  - 6: AC 17 and AC 21;
  - 9: AC 1 and Narrator.
- The page's bar says "The RAWG key was refused. Check it in Settings."; Settings says "Refused: save a new key". Both
  are by design.

### Installed for the author (2026-12-19)

At the author's word the published build of `e8d6bf8` was copied to `%LOCALAPPDATA%\Programs\GameLauncher`, with a Start
menu shortcut, and the two encrypted keys were carried from `C:\Temp\gl-final` into the author's own library, then at
schema 8 (a copy from before is beside it, `library.before-keys-*.db`). Its first start migrates that library, so
migration 9 is frozen from now on, before this ticket closes. The author part is still open.
