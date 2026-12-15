# 15 — The check pass

Status: ready-for-agent, then ready-for-human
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

- [ ] Agent part: `dotnet test` passes; the end-to-end list without keys and with fake keys holds on the published
      build; findings in Comments.
- [ ] Each of the spec's 24 criteria is ticked with its evidence, or left open with the reason.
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
