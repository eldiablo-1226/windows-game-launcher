# 12 — App: the game page

Status: ready-for-agent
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

- [ ] The page shows description, genres, developer and release date when known, and nothing for what is unknown.
      (AC 11)
- [ ] A Steam game shows the store text in the interface's language, and no description when there is none; a game
      added by hand shows RAWG's marked English. (AC 12, C2)
- [ ] The page of a game linked to RAWG links to the entry's page there and names the entry; no other page does. (C17)
- [ ] Genre names show in the interface's language. (AC 13)
- [ ] A game added by hand asks for its hero and shows it when there is one; otherwise the blurred fallback. (AC 8)
- [ ] The commands show by the rules above; "Find this game" for a game added by hand without a link (C4), and no link
      commands on a Steam game's page (C14); Refresh data asks again and the page re-asks after it. (AC 17, AC 21 page
      commands)
- [ ] The page's notice bar shares the library's state. (AC 6)
- [ ] Refresh data that could not be had says so on the page, naming a refused or unreadable key, SteamGridDB's too,
      and what the page showed stays. (C21)
- [ ] While a command is on its way no other can be given, and the keyboard keeps its place.
- [x] `ResourceTests.cs` (N8): both `Resources.resw` files parse and hold a non-empty `Genre_{id}` for all 19 ids;
      every key in one exists in the other.
      Its 21 cases pass. The 19 names were compared with the design's table by a script, too: no difference.
- [x] Every new string exists in en-US and ru-RU.
      31 in each; `Every_text_is_there_in_both_languages` would name one that is missing.
- [x] `dotnet test` passes.
      843 of 843 on the code of `7f1c4cc`. An earlier run had one failure, in a test of another ticket: see Comments.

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

2026-12-15. **Not done yet.** The code, the strings, the tests and the docs are there. The check in the app was cut
short, since the author was playing on the machine: what is left of it is under "Still to be looked at in the app". The
boxes above that need the app stay open, though much of it has been seen, for what was seen was not the final code.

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
  text to the language of its file. Compiled, not seen running: 9 below.
- **`_plain` is set only when the page asks anew.** Set by an ask that came again between the switch to high contrast and
  `ActualThemeChanged`, it would have made the page take the switch for seen, and keep the blurred cover.

### Still to be looked at in the app

Seen so far, on builds before the last changes: the section of Portal 2, without keys and in both languages; DOOM
without a section, with the fake keys, and with a made-up link (three paragraphs, a genre the strings do not have, the
date, the hero art); the bar with both keys' lines; the notice closed here and gone there, both ways; the keyboard that
stays.

With the published build, on a new folder of `seed.ps1`:
1. All of that once more, and the other pages: Character Map (linked, with nothing but a date), Portal (unlinked: "Find
   this game" alone), Broken Game (no match). The blurred cover where there is no hero art.
2. A long page left scrolled down, Back, another game: it opens at its top.
3. A window of 500 by 500: the bar is brought into view; a long title of RAWG's wraps, and the link has its name.
4. Unlink: the hero art gives way to the cover, the keyboard goes to "Find this game", Refresh data goes.
5. Pictures, light and dark.

With a check build outside the repository, whose web is made up and which writes down what each frame shows:
6. Refresh data that brings another cover, hero and text: nothing goes blank, and Play's colour goes straight from the
   old to the new. One that brings nothing new changes nothing, and the hero art is not painted again by itself.
7. Answers that fail, 401 and 500: what the bar says, and that all stays. A command that ends after Back or on another
   game's page says nothing there.
8. A Steam game's page: a kept text comes with the rest, at once; one that the store has no text for shows none; after a
   page with RAWG's text, the store's is not marked English.

With the published build again:
9. The launcher in Russian, on a Windows whose first language is English: the language that UI Automation gives for a
   text of the library, of a page, of a menu and of both dialogs is Russian, and RAWG's text is English.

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
