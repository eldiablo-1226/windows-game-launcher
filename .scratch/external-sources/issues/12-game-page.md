# 12 — App: the game page

Status: done
Blocked by: 04, 11, 17
Spec: `.scratch/external-sources/spec.md` — acceptance criteria 6 (the page's notice), 8, 11, 12, 13, 17, 21 (page
commands); C2, C4, C14, C17, C18, C20, C21
Design: `.scratch/external-sources/design.md` — App Changes (the game page; Genre names); Events and Notices; Hero
order (games added by hand); Steam store (`StoreLanguage`); Agent Runs of the App; Light verification; Test Plan
(`ResourceTests`)

Ticket rules: `design.md`, "Tickets" — an Opus subagent of the main session, one at a time, in the main checkout, on
branch `external-sources/12-game-page`, in the order of the design's table.

## What to build

The game page shows what is known about the game, offers the link commands, and gives games added by hand hero art.

- `GamePage.xaml:27-35`: a third row; an "About" section (Level2) in row 1:
  - the description `TextBlock` (wrapping, selectable, `MaxWidth` 1000): a Steam game's store text, or RAWG's with
    `Language="en-US"` so screen readers read it in English (AC 12, C2);
  - Genres, Developer and Released pairs, each collapsed when unknown: no "unknown" placeholders (AC 11);
  - with an `Entry`, a `HyperlinkButton` to its `Page`, "RAWG: {Title}" (C17): the link RAWG's terms ask for, and how
    the player sees which game this one was taken for;
  - a command row (K8, N22):
    - for a game added by hand, "Not this game" when linked, "Find this game" otherwise (`NotAsked`, `NoMatch`,
      `UnlinkedByPlayer`; C4), both opening the link dialog of ticket 13 (a stub until then), and Unlink when linked:
      shown **whenever a RAWG key is stored**, usable or not, so a refused key still reaches the dialog and its
      explanation. Never for a Steam game (C14);
    - Refresh data: shown for a Steam game always (the store needs no key), and for a game added by hand when a RAWG or
      a SteamGridDB key is stored, unless the player unlinked it (C20).
  - **An `InfoBar` of the page's own for a command that did not work** (C21), beside `LaunchFailedBar`: when
    `RefreshDataAsync` (and `LinkAsync`, ticket 13) returns false while the page still shows the game. It has one line
    for each key that is refused or unreadable among those this game's sources need: RAWG's and SteamGridDB's for a game
    added by hand, SteamGridDB's alone for a Steam game (`GetKeyState`). With no such key it says that not everything
    could be had, and that the details are in the log folder. The command can be given again, and the bar closes when it
    is. The two key texts take the service's name, since the link dialog (ticket 13) says the same of RAWG's:
    - `Refused` → "The {0} key was refused. Check it in Settings.";
    - `Unreadable` → "The saved {0} key can't be read. Enter it again in Settings."
  - **One command at a time**: while one is on its way the command row is disabled, and the keyboard keeps its place in
    it. Of two that overlap, one comes to nothing (ticket 11, "For later tickets"). It may take some seconds.
  - The section is collapsed when nothing is known and no command shows. `Details` moves to row 2 (`:133`).
- `GamePage.xaml.cs`:
  - `Func<Game, Task<GameInfo?>> Info` and `Func<Game, Task<string?>> Description` beside `Hero` (`:99`); `Open`
    (`:105-117`) asks both and applies them only if the page still shows the game (the `ShowHero` pattern);
  - every `await` in an `async void` path sits in a `try` that drops `COMException` and `ObjectDisposedException`, as
    `Motion.Glow` does since store-ux (R7).
- `ShowHero` (`:204-231`) drops `game.Manual is not null` at `:210`, so a game added by hand asks for its hero; its
  comment (`:201-203`) and the XAML comment (`GamePage.xaml:11-16`) are updated. A hand-added game keeps the blurred
  cover fallback while it has no hero.
- **K5**: `LibraryViewModel` forwards `OnlineDataChanged` on the interface thread, coalesced as `Changed` is
  (`LibraryViewModel.cs:34-37`) with the **union** of the id sets (N17). `MainWindow.xaml.cs` (`Page()`, `:220-245`)
  re-asks Info and Description, and the hero for a hand-added game, when the shown game is in the set; after Refresh
  data returns, the page re-asks explicitly.
- `MainWindow.xaml.cs:233-236`: `Info` and `Description` wired like `Hero`. `LibraryViewModel.cs:278`: `InfoOf`,
  `DescriptionOf`, `Unlink`, `RefreshData`, off the interface thread.
- `StoreLanguage` from a resource string `StoreLanguage` (`english` in en-US, `russian` in ru-RU), so it follows the
  resolved language (`App.xaml.cs:53-65`).
- Genre names: `Genre_{id}` in both `Resources.resw`, the 19 names of design "Genre names"; a lookup that returns the
  stored English name when the resource is missing, with no exception escaping (AC 13).
- The page's `InfoBar` for `OnlineFailed` (`GamePage.xaml:124-125`), bound to the same view-model state as the
  library's bar (ticket 04), so closing one closes both.
- Strings (en-US, ru-RU) for the section, the labels and the commands.

## Acceptance criteria

- [x] The page shows description, genres, developer and release date when known, and nothing for what is unknown.
      (AC 11)
      "Looked at in the app", 1.
- [x] A Steam game shows the store text in the interface's language, and no description when there is none; a game
      added by hand shows RAWG's marked English. (AC 12, C2)
      "Looked at in the app", 1, 8 and 9. Portal 2's came in English, and in Russian once the language was switched and
      the launcher started again.
- [x] The page of a game linked to RAWG links to the entry's page there and names the entry; no other page does. (C17)
      "Looked at in the app", 1.
- [x] Genre names show in the interface's language. (AC 13)
      "Looked at in the app", 1; in Russian «Шутер, Экшен, Массовая многопользовательская, Time Travel».
- [x] A game added by hand asks for its hero and shows it when there is one; otherwise the blurred fallback. (AC 8)
      "Looked at in the app", 1, 4 and 6, with made-up art.
- [x] The commands show by the rules above; "Find this game" for a game added by hand without a link (C4), and no link
      commands on a Steam game's page (C14); Refresh data asks again and the page re-asks after it. (AC 17, AC 21 page
      commands)
      "Looked at in the app", 1, 4 and 6.
- [x] The page's notice bar shares the library's state. (AC 6)
      "Looked at in the app", 1.
- [x] Refresh data that could not be had says so on the page, naming a refused or unreadable key, SteamGridDB's too,
      and what the page showed stays. (C21)
      "Looked at in the app", 1, 3 and 7.
- [x] While a command is on its way no other can be given, and the keyboard keeps its place.
      "Looked at in the app", 1, 4, 6 and 7.
- [x] `ResourceTests.cs` (N8): both `Resources.resw` files parse and hold a non-empty `Genre_{id}` for all 19 ids;
      every key in one exists in the other.
      Its 21 cases pass. The 19 names were compared with the design's table by a script, too: no difference.
- [x] Every new string exists in en-US and ru-RU.
      31 in each; `Every_text_is_there_in_both_languages` would name one that is missing.
- [x] `dotnet test` passes.
      843 of 843 on the code of `7f1c4cc`, and 849 of 849 with what the check in the app has had mended. An earlier run
      had one failure, in a test of another ticket: see Comments.

## Verification

- `dotnet test tests/GameLauncher.Tests/GameLauncher.Tests.csproj -p:Platform=x64`.
- One `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64`.
- Then, every start through `start.ps1` on a folder made by `seed.ps1` (design "Agent Runs of the App"; fake keys
  only: `x` for SteamGridDB, `x` for RAWG; never Settings' Steam-folder Reset; never Play, Enter or double-click a
  Steam tile; only `Character Map (test)` may be launched; `%LOCALAPPDATA%\GameLauncher` is never touched):
  - no "unknown" placeholders on any page; Portal 2's has no release date, since Steam's own file has none (C18);
  - a Steam game's page shows its genres and developer with no keys at all;
  - on a hand-added game: no commands without keys; with the fake (refused) keys saved, "Find this game" and Refresh
    data, which shows the bar for a refused key;
  - a hand-added game keeps the blurred hero fallback;
  - the Portal 2 page (app 620) shows the English store text, and the Russian one after switching the language and
    restarting;
  - screenshots in light, dark and high contrast; Narrator on the section, with the English text read in English.
- No benchmark.

## Notes

- The store is asked for app 620 only, a public id; the seeded folder holds no other Steam game but public ones.
- Line numbers date from `89950c2`; find the code by name if they moved.

## Comments

2026-12-15. Done. The check in the app was cut short at first, since the author was playing on the machine, and was made
in the evening: "Looked at in the app". High contrast, Narrator and the real art are the author's, in ticket 15.

### What was done

- **`LibraryViewModel.cs`**: `OnlineDataChanged` on the interface thread, one word for a burst, with the union of its
  games; `InfoOf`, `DescriptionOf`, `Unlink` and `RefreshData`, away from that thread; `GenreName`; the store's language
  from the strings. `RefreshData` returns what the page is to say, or null when all was answered.
- **`GamePage.xaml(.cs)`**: the section, in a row of its own; the command row; the page's own bar and the library's
  notice; hero art for a game added by hand. `AskAgain` asks for everything again, and what shows stays until an answer
  differs from it.
- **`MainWindow.xaml.cs`**, `Page()`: wires them, and asks again when the game shown is among those the event names.
- Commits on `external-sources/12-game-page`: `11b4080` the view model, the strings and their tests; `7f1c4cc` the page;
  then this docs commit.

### Decisions

- **`Info` returns which keys are saved, too**: the command row goes by the link and by the keys, and two questions
  would be two answers to keep together.
- **The page is handed the view model**, for the notice it shares with the library: `x:Bind` needs it there.
- **The hero is asked for again on every page**, a Steam game's too: Refresh data may bring other art of SteamGridDB's.
- **One command at a time for each game**, as in Core. Another game's page is not held up by it, and who comes back to
  the game while it runs finds its buttons disabled.
- **Unlink that could not be done says nothing on the page.** C21 gives the bar to Link and to Refresh data. The log
  says why, and the page goes on showing the link.
- **Both bars can be open at once**: the notice is the run's, and the page's own is about the command just given. The
  latter is brought into view, since the command is below it.
- **Each fact is one `TextBlock`**, the label and the value: one thing to a screen reader, not two.
- **The store's text is asked for before the rest**, so that one that is kept comes with it and pushes nothing down.
- **Play's colour and the blurred cover stay while those of a new cover are on their way.** Before, they went back to
  the accent's and to nothing for a moment whenever a cover changed, which Refresh data makes a common thing.
- **The page opens at its top.** Folded away it keeps its place, and the new texts make it long enough to matter.
- **The link to RAWG goes on in a second line** when its title is long: in the narrowest window, or with larger text,
  its end would be cut off, which is where one edition differs from another.
- **The second press of a double-click that lands on the description** counts as one on a field: it starts the game, and
  marks no word. Untried, since agents never double-click.

### Found, and not changed

- **A wrong SteamGridDB key can show as "Working" in Settings.** The check asks for one address, and Cloudflare may
  answer that from its cache whatever the key: it did for the fake key `x`, twice. The pass's first search is refused
  then, which says so a moment later. `design.md` had it that this cannot be ("Keys", "Service Facts"; corrected). Ticket
  19 changes the check.
- **When the launcher's language is not the first of Windows' list, a screen reader is told the wrong one** for all its
  texts, the old ones too: here, with the launcher in Russian, that they are English. An element that says nothing of
  its language has the first of that list (WinUI's `GetDefaultLanguageString`), not the one chosen in the launcher.
  RAWG's text is marked English and right in any case; the store's Russian one is as wrong as everything around it.
  Mended after the review, below.
- **`Requests_to_a_service_go_one_at_a_time_and_start_at_least_its_spacing_apart` (`WebTests`) can fail by chance**:
  once in the eight times it ran here, with 200 ms where 250 are asked for. The test's clock moves on between the moment
  that Core takes for the start and the one that the made-up web writes down. Core had kept its distance.

### Added after the review (the main session)

- **The window says what language its texts are in**: `Root.Language` in both strings files, on the window's content,
  from where it goes down to everything inside. A dialog is not inside it, so the dialog that adds a game has its own
  (`AddGameDialog.Language`), and the question before one is removed takes the window's. `ResourceTests` holds every such
  text to the language of its file. Seen running: 9 below.
- **`_plain` is set only when the page asks anew.** Set by an ask that came again between the switch to high contrast and
  `ActualThemeChanged`, it would have made the page take the switch for seen, and keep the blurred cover.

### Looked at in the app

2026-12-15, in the evening, once the author had finished playing. On `2e78057`: ticket 12 with what the review added,
and ticket 19. Items 1 to 5, 9 and 10 with the published build, on a folder of `seed.ps1` with made-up links written
into its `library.db` (DOOM: a text of three paragraphs, genres, a developer, a date, hero art; Character Map: a date
and a very long title). Items 6 to 8 with a check build of the same sources, outside the repository, whose web is made
up and which writes down what the page holds at each frame. The launcher was driven through UI Automation: no key, no
pointer, no game started. Two defects came up and are mended ("Mended", below); what they change was looked at again in
both builds.

1. **The pages: right, each of them.**
   - Portal 2 without keys: the store's text, genres, the developer, no date (Steam has none), no link; "Refresh data"
     alone. DOOM without keys: no section.
   - DOOM with both keys refused: "About" over "Find this game" and "Refresh data", and no bar before a command.
   - DOOM linked: the three paragraphs; "Genres: Shooter, Action, Massively multiplayer, Time Travel", the last of which
     the strings do not have; the developer; the date; "RAWG: DOOM: A Made-Up Entry (2016)"; the hero art; "Not this
     game", "Unlink", "Refresh data".
   - Character Map: the date, the link and the commands, nothing else. Portal (unlinked): "Find this game" alone, over
     its blurred cover. Broken Game (no match): "Find this game", "Refresh data". No placeholder on any page.
   - Refresh data with both keys refused: the bar has a line for each, nothing is sent (the log says so), and all that
     the page showed stays. With a RAWG key that Windows cannot decrypt: "The saved RAWG key can't be read. Enter it
     again in Settings." On Portal 2, whose hero art SteamGridDB had been asked for, the bar names SteamGridDB's key
     alone, though both are bad.
   - The buttons are disabled while a request runs.
   - A notice closed on the page is gone in the library, and one closed in the library is gone on the page. It and the
     page's own bar can be open at once, the page's own above it.
2. **A page opens at its top**: Character Map left at 39 %, Back, DOOM opened at 0 %, in a window of 500 by 500.
3. **500 by 500**: Refresh data was given with the page scrolled down to it, at 62.8 %, and the page went up to 29.5 %
   by itself, where the bar is in view. The long title goes on in a second line, and the link's name is all of it.
4. **Unlink**: the texts, the link, Unlink and Refresh data go, "Find this game" comes, and the hero art gives way to
   the blurred cover. In the check build all of it happens in one frame, but for the hero art, which fades out, and the
   keyboard, which was on Unlink, is on "Find this game" in that frame. The log: `"DOOM" unlinked by the player.` A
   cover that was SteamGridDB's goes with the link: the card has the name then, and Play the accent.
5. **Pictures**: dark from the published build, light from the check build. The launcher goes by Windows' theme, which
   an agent does not change.
6. **Refresh data, frame by frame: the cover went blank for a moment (mended); the rest is right.**
   - Nothing new: no text changes, Play's colour stays, nothing fades, the page is not scrolled. The cover and the hero
     art come under new file names all the same (ticket 11), so the hero art is painted again in its place, which cannot
     be seen.
   - Another cover, hero and text: the text changes within one frame, Play's colour goes straight from the old to the
     new, the hero art is replaced without a fade, and the keyboard stays on "Refresh data".
7. **Answers that fail: right.**
   - 401 from RAWG: "Ключ RAWG отклонён. Проверьте его в параметрах.", and the notice below it. 500 from RAWG, from
     SteamGridDB and from the store: "Удалось получить не все данные. Подробности — в папке журналов.", and no notice.
     All that showed stays. A 401 from SteamGridDB was a real one, with the published build.
   - A command that failed after Back, or while Portal's page was open, says nothing there. Who comes back to DOOM while
     it runs finds the buttons disabled; when it ends they are enabled, and the bar says so.
8. **A Steam game's page: right.** The first time, the store's text comes with its answer, in one frame; the second time
   it is there in the page's first frame, with the rest. Team Fortress 2, for which the made-up store has no text, shows
   none. After a page with RAWG's text, the store's has no language of its own, so it has the window's.
9. **The launcher in Russian, on a Windows whose first language is English: right for every text, but not for three
   other things (mended).** UI Automation gives ru-RU for the texts of the library, the sort menu, the pages, Settings
   and both dialogs, the store's Russian text among them, and en-US for RAWG's. The dialog that adds a game was looked
   at in the check build only: in the published one Windows' own file picker opens first, and takes the keyboard.
10. **Settings, both keys `x`, saved twice**: "Checking…", then "Refused: save a new key" beside each, both times. The
    log has another address for each check of SteamGridDB's:
    `Refused (401 from www.steamgriddb.com /api/v2/search/autocomplete/key%20check%205776418801548924638)`, then
    `…/key%20check%205649473353015888558`. RAWG's: `Refused (401 from api.rawg.io /api/genres)`.

### Mended

- **The cover went blank for a moment whenever its file changed**, on the card and in the small preview, also when the
  same picture came again, which Refresh data makes a common thing. An `Image` given a new `BitmapImage` has nothing to
  show until that is decoded: one or two frames with covers of 600 by 900, some 75 ms with one of 6000 by 9000, in which
  the card was seen empty. Now the new file goes into the bitmap that shows, which keeps its picture until then
  (`PutCover` in `GamePage.xaml.cs`), and the page drops both pictures when it opens for another game, so that the cover
  of the last one is never seen on it. Looked at frame by frame and filmed: the old cover goes straight to the new one.
  A picked cover, a picked file that is no picture, and the pages of three other games opened after it are right, too.
  There is no test: none of the App's pages has any. WinUI's main branch keeps the old picture by itself by now, but no
  release does yet (2.7.2 is the newest); with one that does, `PutCover` can be `Put` again.
- **Three things went on telling a screen reader that they are English**: the window that each dialog is in (a popup,
  whose name is the dialog's title), the cover's preview («Предпросмотр обложки») and the link «магазин Steam» in
  Settings. A popup, an `Image` and a link within a text do not take the language from what they are in. They are told
  it now: `MainWindow.Ask`, through which both dialogs are shown, `CoverPreview.Language` and `AttributionStoreLink`'s
  `AutomationProperties.Culture`. `ResourceTests` holds the last two to the language of their file. Looked at again with
  the launcher in Russian: both dialogs' windows, the preview and the link say ru-RU. The dialog of ticket 13 is shown
  through `Ask`, too.
- **The paragraphs of a description ran into one another** (seen in the pictures by the main session). An empty line
  sets them apart now (`Html.PlainText`, `RawgTests`). Seen in the app in the last start for ticket 13.

The three are commits of `external-sources/13-link-dialog`, which stands on this ticket's branch. `dotnet test` with all
of them: 849 of 849.

### Not seen, and why

- High contrast, Narrator, real keys and the real art: the author's, in ticket 15. So is a double-click on a tile whose
  second press lands on the description: agents never double-click.
- The published build in the light theme, and its dialog that adds a game (5 and 9).

### Noticed, and not changed

- A tile of the library most likely goes blank the same way when its cover's file changes while it shows: it is given a
  new bitmap, too (`CoverPicture`), and has been since v1. Read in the code, not seen.
- The window of a dialog still says en-US from the moment its popup opens until the dialog is loaded in it, for a frame
  or so. By WinUI's source the keyboard gets there only after that.
- Still en-US in Russian: the links "RAWG" and "SteamGridDB" in Settings, the picture of a cover, whose name is the
  game's, and the library's pictures, which have no name to read.
- In the narrowest window the bars are 213 wide, beside the cover, and a line holds two or three words. The one for a
  failed launch has always stood there.

### For later tickets

- **13**: `Link_Click` in `GamePage.xaml.cs` is the one place that "Not this game" and "Find this game" lead to, and
  does nothing yet. `Command` runs a command on the game shown, one at a time, asks again after it, and shows what it
  returns in the bar: Link goes through it as Refresh data does. What `LibraryViewModel.RefreshData` says after a false
  is what Link has to say as well, and `KeyFailure` has the two key texts for the dialog.
- **14**: `LibraryViewModel.GenreName` is the lookup. `LibraryViewModel.OnlineDataChanged` comes on the interface
  thread, once for a burst.
- **15**:
  - The step with the fake keys expects "Refused" beside each. SteamGridDB's may say "Working" first (above).
  - For the author: high contrast; Narrator on the section, for which see the language above; the real art; a
    double-click on a tile, whose second press lands on the description.
