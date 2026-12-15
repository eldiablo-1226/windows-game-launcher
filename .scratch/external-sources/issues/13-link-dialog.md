# 13 — App: the link dialog

Status: ready-for-agent
Blocked by: 12, 19
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 21 (the dialog), 22 (UI); C4, C21
Design: `.scratch/external-sources/design.md` — App Changes (the link dialog); Correcting the link; Keys (RAWG
usable); Events and Notices (K5); Agent Runs of the App; Light verification

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/13-link-dialog`, in the order of the design's table.

## What to build

"Not this game" and "Find this game", on the page of a game added by hand, open a dialog that searches RAWG by name and
links the chosen entry.

- New `LinkDialog.xaml(.cs)` (pattern `GameDialog.xaml`): a `ContentDialog` with
  - a search `TextBox` prefilled with the game's name, and a Search button;
  - a `ListView` of the entries found, up to 40, each by its `Title` ("Name (Year)", the year named once), with an
    accessible name;
  - Link and Cancel.
- Link closes the dialog → `LinkAsync` → the page re-asks (K5), or shows its own bar when that returns false (C21,
  ticket 12). The game's name never changes (AC 22).
- One `InfoBar` when `SearchRawgAsync` returns null, its text from `GetKeyState(Rawg)` (K8):
  - `Refused` → "The RAWG key was refused. Check it in Settings." (ticket 12's text, with RAWG's name);
  - `Unreadable` → "The saved RAWG key can't be read. Enter it again in Settings." (the same);
  - otherwise "RAWG could not be reached."
- An empty list is no failure (ticket 11): a line in the list's place says that RAWG found nothing, and to try the game's
  English name, since RAWG has its names in English. It is said to a screen reader as well.
- `LibraryViewModel.cs`: `SearchRawg`, `Link`, off the interface thread.
- The page's stub of ticket 12 opens this dialog for both commands.
- Every `await` in an `async void` path of the dialog sits in a `try` that drops `COMException` and
  `ObjectDisposedException`, as the page does (R7; the plan lists ticket 13 under R7).
- Strings (en-US, ru-RU) for every label, button and bar text, and `LinkDialog.Language`: a dialog is not inside the
  window's content and has to say itself what language it is in (ticket 12). RAWG's names in the list are English, and
  say so.

## Acceptance criteria

- [ ] "Not this game" and "Find this game" open the dialog, prefilled with the game's name. (AC 21, C4)
- [x] Search lists results as "Name (Year)"; Link relinks the game, the page shows the new data, and the name stays.
      (AC 21, AC 22) With fake keys there are no results: this box is ticked from ticket 11's Core tests and the
      dialog's wiring here, and seen with real results by the author in ticket 15.
      `A_search_finds_RAWGs_games_in_its_order_each_with_the_year_it_came_out_and_is_sent_once_for_all_who_wait` and
      `A_game_the_player_links_has_the_data_and_the_art_of_the_game_they_chose_and_its_own_name` pass. The wiring is
      built and read through, not seen: 2, 3 and 7 of "To be looked at in the app".
- [ ] With RAWG not usable, Search shows the bar with the text for the key's state.
- [ ] A search that finds nothing says so, and the next one can be made at once.
- [ ] The dialog can be used by keyboard alone; Narrator names every control and result.
- [x] Every new string exists in en-US and ru-RU.
      10 in each; `Every_text_is_there_in_both_languages` would name one that is missing.
- [x] `dotnet test` passes.
      847 of 847 on the code of `e423a5b`, which publishes without a warning.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`.
- One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
- Then, every start through `start.ps1` on a folder made by `seed.ps1` (design "Agent Runs of the App"; fake keys
  only; never Settings' Steam-folder Reset; never Play, Enter or double-click a Steam tile; only
  `Character Map (test)` may be launched; `%LOCALAPPDATA%\GameLauncher` is never touched), with the fake RAWG key saved
  (state `Refused`):
  - the `Portal` stand-in's page shows "Find this game";
  - the dialog opens; Search shows the refused-key bar;
  - the keyboard path through the dialog; Narrator names;
  - screenshots in light, dark and high contrast.
- Real search results are the author's, in ticket 15. No benchmark.

## Notes

- Line numbers date from `89950c2`; find the code by name if they moved.

## Comments

2026-12-15. **Not done yet.** The code, the strings, the test and the docs are there. Nothing of it has been seen in the
app, since the author was playing on the machine: what has to be seen is under "To be looked at in the app". The boxes
above that need the app stay open.

### What was done

- **`LinkDialog.xaml(.cs)`**: the dialog. It searches through the function it is handed, and says which game is chosen;
  it links nothing itself.
- **`GamePage.xaml.cs`**: `Link_Click` opens it for both commands, and links once it has closed with Link. `Command` is
  told which game it is for.
- **`LibraryViewModel.cs`**: `SearchRawg` and `Link`, away from the interface thread. When RAWG did not answer, each
  comes with what is to be said: ticket 12's text for a key that is refused or cannot be read, and otherwise that RAWG
  could not be reached, or, for Link, what Refresh data says. SteamGridDB's key is not named.
- **`MainWindow.xaml.cs`**, `Page()`: wires the two.
- Ten strings in each language. `ResourceTests` asks of every dialog with a title that it says its language.
- Core is unchanged: it lacked nothing.
- Commits on `external-sources/13-link-dialog`: `e423a5b` the dialog; then this docs commit.

### Decisions

- **Nothing shows under the box before the first search.** The name is there and selected, so that one press of Enter
  searches for it, and typing replaces it.
- **The list, the line and the bar share one place, one of them at a time.** A new search takes away what was there, the
  choice with it: Link is never enabled for a game of an earlier search.
- **"Searching…" is a line of text**, like Settings' "Checking…", and is said aloud: the launcher has no ring anywhere.
  Search is disabled until the answer is there, and keeps the keyboard if it had it.
- **How many games were found is said aloud, not shown**, in the words the library's search has for it ("Games: 40").
- **One size from the start**, so that nothing jumps when the games come: 520 high, or as high as the window where that
  is less. The list alone gives way, and scrolls by itself.
- **Enter in the box goes no further, and one held down counts once in the whole dialog.** A button of WinUI's takes the
  first press of it and leaves the rest to the dialog, which presses its default button: Enter held on Cancel would have
  linked the game that was chosen.
- **`Command` is told the game**, so that the one linked is the one the dialog was opened for, whatever the page shows
  by then. By WinUI's source it can show no other: nothing behind an open dialog hears a key, a click or the mouse's
  back button.
- **A second press while the dialog opens comes to nothing.** WinUI throws for a second dialog, and the `catch` that is
  there for a closed window drops that as well.

### Checked without a window

- WinUI 2.7.2's source, for all that the code relies on: where the keyboard is when a dialog opens and after it; what
  becomes of Enter, Esc, the shortcuts and the pointer; how it is measured; how a second one fails; what a row says to a
  screen reader.
- The height is set in the dialog's own resources, by the name WinUI's template asks for. No run has shown that yet;
  another published app, Files, sets the width of a dialog that way.
- The list Core returns is of a type that the compiler makes. The projection gives WinUI the same of it as of a `List`,
  and the row chosen comes back as the same object: tried in PowerShell with the app's own `WinRT.Runtime.dll`.
- By a script: the same 233 texts in both languages; a text for every `x:Uid`, and for every name that stands in the
  code.

### Found, and not changed

- **In the dialog that adds a game, Enter held down on Cancel, or on either Choose…, adds the game**, by the same
  source; not seen. The line that keeps it from the new dialog would do there, too.

### To be looked at in the app

Wanted for it:
- **A check build of this branch**: its `src`, `tests` and `.scratch/external-sources/check` in place of those of `w12`,
  then `c12x\sync.py`, whose replacements still fit, and a publish of `c12`. A new folder of `seed.ps1`, with the links
  of `made12.py`. The fake RAWG key saved, which the made-up web calls "Working".
- **The made-up web** (`c12x\CheckWeb.cs`) answers already for one game (`Portal`, `DOOM`), for none (any other name),
  slowly (`delay=`) and not at all (`rawg=500`, `rawg=401`). It lacks **40 games for one name**: for the search `many`,
  entries with ids of their own, among them a title of some 150 characters, two with the same name and year, and one
  whose `released` is null. `/api/games/{id}` has to know these ids, too: Link asks for the details first, and changes
  nothing without them.
- **The driver** (`ui12.ps1`) opens the page and presses `LinkButton`, and has `Find-Dialog`, but no step inside this
  dialog. It needs four: tell what is in it; put a name into `NameBox` and press `SearchButton`; choose a row of
  `Entries`; press `PrimaryButton` or `CloseButton`. All are to be looked for inside the dialog: the page has a
  `NameBox` as well, and the title bar a `SearchButton`.

With the driver, the launcher in English and dark:
1. Portal's page, which has no link: "Find this game" opens the dialog, with `Portal` in the box, Search, Cancel, and
   Link disabled. `trace.txt` has no request to `/api/games` since. A picture: 520 high, and whether the empty place
   under the box looks right.
2. `web delay=3000`, a search for `Portal`: "Searching…" and Search disabled for 3 s, then one row, "Portal (2007)". The
   box and the buttons are where they were.
3. `web delay=0`, a search for `many`: 40 rows, which scroll between a box and buttons that stay; the long title in
   several lines, the one without a year without brackets. Once more at 500 by 500: the dialog is as high as the window,
   and some six rows show.
4. A row chosen: Link is enabled. A search for a name that the web does not know: the line in place of the list, and
   Link disabled again. Another search at once finds its game.
5. `web rawg=500`, a search: "RAWG could not be reached." `web rawg=ok`, a search: the bar goes, the row comes.
6. `web delay=15000`, a search, Cancel: when the answer comes, nothing shows, here or on the page.
7. `web delay=1000`, a search for `many`, a row, Link: the dialog closes at once, and the page's buttons are disabled
   until RAWG has answered. Then the page has that game's data and its title at RAWG; the game is still called Portal;
   the button is "Not this game", and opens the same dialog.
8. From there another row, with `web rawg=500` set before Link: the page's bar says that not all could be fetched, and
   the page is as it was.

Closed, put into Russian (`lang12.py`) and started with `-Theme Light`:
9. The languages (`Tell-Cultures` on the dialog): each row is its title and English, all else Russian. Pictures with a
   row chosen, with the line and with the bar: whether the texts fit.
10. `web rawg=401`, a search: the bar says that the key was refused. The library's notice opens behind the dialog, once.
    Another search says the same and sends nothing.

Closed, and `rawg_key` in the `settings` of its `library.db` made `AAAA`:
11. The page still has the command, and a search says that the key can't be read.

By hand, with the window enabled (`go12.ps1 -Enabled`), `web rawg=ok,delay=3000`, and the key saved again:
12. Enter on "Find this game": the keyboard is in the box, the name selected, and typing replaces it. Enter searches,
    the dialog stays, and Enter again meanwhile sends nothing more. Tab goes to Search, the list, Link once it is
    enabled, and Cancel; the arrows choose a row. After Link, after Cancel and after Esc, also during a search, the
    keyboard is on the page's button.
13. A row chosen, then Enter in the box: a new search, and no link. Enter held for two seconds, in the box, on Search
    and on Cancel: one search, one search, and closed without a link.
14. Alt+Left, Ctrl+F, the title bar's Back and the mouse's, with the dialog open: nothing, and the same page after
    Cancel. A double-click on "Find this game": one dialog.
15. Narrator: the title and the box on opening; "Searching…"; "Games: 40", the line or the bar; each row, in an English
    voice.
16. High contrast.

### For later tickets

- **14**: the publish folder holds the build of `e423a5b`, the last change of code here. Unless the check in the app
  brings another, the baseline run before the first edit can take it as it is. `OnlineWorld` needs no answer for the
  dialog, which no benchmark opens.
- **15**:
  - With the fake keys, whose state is "Refused", a search in the dialog says so at once and sends nothing: the log has
    no line about it.
  - Step 6: the list is in RAWG's order, up to 40, with names that are not alike, too. How many there are is only said
    aloud. When the dialog says that RAWG could not be reached, the log has why: `RAWG could not be searched for "…"`.
  - Step 9: what Narrator is to say is 15 above.
