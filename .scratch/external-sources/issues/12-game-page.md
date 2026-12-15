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
- [ ] `ResourceTests.cs` (N8): both `Resources.resw` files parse and hold a non-empty `Genre_{id}` for all 19 ids;
      every key in one exists in the other.
- [ ] Every new string exists in en-US and ru-RU.
- [ ] `dotnet test` passes.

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
