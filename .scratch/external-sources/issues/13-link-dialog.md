# 13 — App: the link dialog

Status: done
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

- [x] "Not this game" and "Find this game" open the dialog, prefilled with the game's name. (AC 21, C4)
      "Looked at in the app", 1 and 7.
- [x] Search lists results as "Name (Year)"; Link relinks the game, the page shows the new data, and the name stays.
      (AC 21, AC 22) With fake keys there are no results: this box is ticked from ticket 11's Core tests and the
      dialog's wiring here, and seen with real results by the author in ticket 15.
      `A_search_finds_RAWGs_games_in_its_order_each_with_the_year_it_came_out_and_is_sent_once_for_all_who_wait` and
      `A_game_the_player_links_has_the_data_and_the_art_of_the_game_they_chose_and_its_own_name` pass. "Looked at in
      the app", 2, 3 and 7, with made-up answers.
- [x] With RAWG not usable, Search shows the bar with the text for the key's state.
      "Looked at in the app", 10 and 11.
- [x] A search that finds nothing says so, and the next one can be made at once.
      "Looked at in the app", 4.
- [ ] The dialog can be used by keyboard alone; Narrator names every control and result.
      Open until the author has done steps 6a and 9 of ticket 15: agents press no keys and do not start Narrator. What
      can be seen without: "Looked at in the app", 9 and 12.
- [x] Every new string exists in en-US and ru-RU.
      10 in each; `Every_text_is_there_in_both_languages` would name one that is missing.
- [x] `dotnet test` passes.
      847 of 847 on the code of `e423a5b`, which publishes without a warning, and 849 of 849 with what the checks of
      this ticket and of ticket 12 in the app have had mended.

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

2026-12-15. Done, but for one box above, which is the author's in ticket 15: the keyboard and Narrator. The check in the
app was made in the evening, once the author had finished playing: "Looked at in the app".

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
- Commits on `external-sources/13-link-dialog`: `e423a5b` the dialog; `67c2ceb`, `8acf02f` and `12743d7` what is under
  "Mended"; and what the check of ticket 12 in the app had mended.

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
- The height is set in the dialog's own resources, by the name WinUI's template asks for; another published app, Files,
  sets the width of a dialog that way. Seen in the app since.
- The list Core returns is of a type that the compiler makes. The projection gives WinUI the same of it as of a `List`,
  and the row chosen comes back as the same object: tried in PowerShell with the app's own `WinRT.Runtime.dll`.
- By a script: the same 233 texts in both languages; a text for every `x:Uid`, and for every name that stands in the
  code.

### Looked at in the app

2026-12-15, 23:17 to 23:41, after the author had finished playing. On `3bf00b7`, in a check build outside the
repository, whose web is made up and which writes down what the page and the dialog hold at each frame. On a folder of
`seed.ps1` with made-up links, with the key `x`, which that web calls "Working". The launcher was driven through UI
Automation: no key, no pointer, no game started. One defect came up, and is mended ("Mended", below). 1 to 8 were looked
at before the mend. After it came 1 to 5 once more, one link, and 9 to 11.

1. **The dialog opens right, but for its two buttons (mended).** `Portal` is in the box with the whole name selected,
   the keyboard is there, Search is enabled and Link is not, and nothing has been sent. It is 520 high in a window of
   1920 by 1024, as the resource says. Link and Cancel stood right under the box. They are at the bottom now, and the
   empty place above them looks like a list that is yet to be filled.
2. **A slow search**: "Searching…" and Search disabled at once, then one row, "Portal (2007)". In the mended dialog
   nothing else moves: the pictures before, during and after it are the same, pixel for pixel, but for the box, Search
   and what is under them. The keyboard stays on Search.
3. **40 games**: they scroll between a box and buttons that stay. The long title takes three lines, "Many Without a
   Date" has no brackets, "Many With a Year (1999)" has one year, and the two twins are both there. At 500 by 500 the
   dialog is as high as the window, the list shows five rows and a part of the sixth, scrolls to its end, and the
   buttons are in sight.
4. **A row chosen** enables Link. A name that the web does not know brings the line in the list's place and disables
   Link. The next search finds its game. A name of signs alone (`?!.`) brings the same line, and sends nothing.
5. **500 from RAWG**: "RAWG could not be reached." The next search takes the bar away and brings the row.
6. **Cancel during a search**: the dialog goes at once, and the keyboard is on the page's button. The answer came 4.8 s
   later, and nothing showed. (With `delay=5000`, not 15000.)
7. **Link**: right, the cover and the hero art too.
   - The dialog closes at once, and the page's three buttons are disabled until the link is done, its cover included.
     The texts, the link to RAWG and "Not this game" come in one frame. The game is still called Portal, and a cover
     that the player gave stays.
   - "Not this game" opens the same dialog.
   - DOOM, whose cover and hero art were SteamGridDB's, filmed at some 50 pictures a second. The old cover goes with the
     old link, as the design has it, and the card has the game's name until the new one comes. In three of six changes
     the new one was there in the same frame, in the other three a frame later: the card was empty for 4 to 5 ms. The
     old hero art stays until the new one takes its place, without a fade; it fades out when SteamGridDB has none.
8. **Link while RAWG cannot be reached**: the page says "Not all of the data could be fetched. The details are in the
   log folder.", and is as it was, the old link and its texts included.
9. **In Russian, on a Windows whose first language is English**: each row and its title say en-US. All else says ru-RU,
   the window of the dialog and the name of the list, «Найденные игры», among them. The texts fit, also at 500 by 500,
   in the light theme.
10. **A key that RAWG refuses (401)**: «Ключ RAWG отклонён. Проверьте его в параметрах.» The library's notice opens
    behind the dialog, once. Another search says the same and sends nothing.
11. **A key that Windows cannot decrypt**: the page still has the command, and a search says «Сохранённый ключ RAWG
    нельзя прочитать. Введите его снова в параметрах.» and sends nothing. With the key saved anew in Settings, the next
    search finds its games, without a restart.
12. **The keyboard, as far as it can be seen without a key**: it starts in the box, and is back on the page's button
    after Link and after Cancel, also during a search. The box, Search, every row, Link and Cancel can have it, and have
    their names, in that order.
13. **Enter held down**: not seen.
14. **Two presses on the page's button, one right after the other** (through UI Automation, not a double-click): one
    dialog. Nothing else of this step was seen.

### Mended

- **Link and Cancel stood right under the box until the first search**, over an empty half of the dialog, and jumped to
  the bottom when it began. `FullSizeDesired` is to blame, in WinUI 2.7.2: it stretches a dialog that was measured as
  low as its content, and the buttons stay where they had been put. Now an invisible `Border` of 520 in the list's place
  asks for the height, and gets no more than the window has.
  - It was no effect of the check, whose guard minimises the launcher for a moment whenever it comes to the front. Of 24
    openings of the old dialog in a window of 1920 by 1024, all 12 that the guard had not touched before the first
    layout were wrong, and so they would be for a player. The 12 that it had were right. At 500 by 500, where the
    dialog has no more height to take, the old one was right, too.
  - The mended one was right in all 46 openings, 25 of them untouched, at 1920 by 1024, 1000 by 700, 1000 by 540 and
    500 by 500. It is right too when the window gets lower and higher while the dialog is open. It is 519 high, and no
    longer 520.
  - There is no test: none of the App's dialogs has any. `dotnet test` with it: 849 of 849; the publish has no warning.
- **The library's notice that RAWG refused the key stayed after a new one was saved and worked** (ticket 04), and went
  on saying that nothing more is asked of RAWG until then, until the player closed it. Saving or removing a key now
  takes the line of its service out of the notice, and closes the notice when no other line is left
  (`LibraryViewModel.cs`).
  Looked at in one more start, on `12743d7`: of two lines, that of the key that is saved goes at the press, in the
  library and on a game's page, and the other stays; with one line the notice closes, and it does so too when the other
  key is removed; the keyboard stays on the button in Settings; and a refusal after that brings the line back. That a new
  key is refused, too, is said beside its field, and not by the notice: the check is no request for the library.
- **In the dialog that adds a game, Enter held down on Cancel, or on either Choose…, added the game**, by WinUI's
  source. It has the line that keeps it from the new dialog, too. Not seen: below.

### Not seen, and why

- **Every step that needs a key** (12 to 14): the check was to send none but by `PostMessage`, to the launcher's own
  window, and those never get to the dialog. Tab and Enter were tried, on the window that WinUI takes its keys from, on
  the one around it and on the launcher's. WinUI most likely drops them because its window does not have the keyboard.
- **The add-game dialog with Enter held on Cancel**: for the same reason.
- **A double-click, the title bar's Back and the mouse's** (14): they need the pointer, which is the author's.
- **Narrator and high contrast**: the author's.

What is the author's is in ticket 15, steps 6a, 9 and 10.

### Noticed, and not changed

- **After Link, the page has the new game's texts beside the old one's hero art** until SteamGridDB has answered: 1.9 s
  with answers of 0.3 s each. The card has the game's name for nearly as long (7).
- **Enter held on a game in the list** may open the dialog again, by WinUI's source. The dialog takes that Enter when it
  is pressed, not when it is let go, so the key is still down when the page's button has the keyboard again. Once the
  link is done and the button is enabled, it takes the next repeat for a press. Nothing is linked by that.
- **A cover that comes to a card without one** may be a frame late, after the name has gone (7). `PutCover` keeps a
  picture that shows, and there is none then. With a large picture of the player's it may take longer.
- At 500 by 500 the dialog begins at the window's top edge, so the window's own three buttons are drawn over its corner,
  beside the title.

### For later tickets

- **14**: `OnlineWorld` needs no answer for the dialog, which no benchmark opens. The baseline run is of a publish of
  `main` with this ticket merged.
- **15**:
  - With the fake keys, whose state is "Refused", a search in the dialog says so at once and sends nothing: the log has
    no line about it.
  - Step 6: the list is in RAWG's order, up to 40, with names that are not alike, too. How many there are is only said
    aloud. When the dialog says that RAWG could not be reached, the log has why: `RAWG could not be searched for "…"`.
  - Steps 6a, 9 and 10 have what is left of this ticket.
