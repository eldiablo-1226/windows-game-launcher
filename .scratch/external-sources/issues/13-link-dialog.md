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
- [ ] Search lists results as "Name (Year)"; Link relinks the game, the page shows the new data, and the name stays.
      (AC 21, AC 22) With fake keys there are no results: this box is ticked from ticket 11's Core tests and the
      dialog's wiring here, and seen with real results by the author in ticket 15.
- [ ] With RAWG not usable, Search shows the bar with the text for the key's state.
- [ ] A search that finds nothing says so, and the next one can be made at once.
- [ ] The dialog can be used by keyboard alone; Narrator names every control and result.
- [ ] Every new string exists in en-US and ru-RU.
- [ ] `dotnet test` passes.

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
