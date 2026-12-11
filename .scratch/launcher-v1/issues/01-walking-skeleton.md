# 01 — Walking skeleton: add a manual game and see it after a restart

Status: ready-for-agent
Blocked by: none
Spec: `.scratch/launcher-v1/spec.md` — user stories 1, 4, 19, 20, 45, 46, 51, 55, 56, 57

## What to build

The thinnest path through every layer: the player adds a game by choosing its executable, its tile appears in
the grid, and it is still there after the launcher is restarted. Together with ticket 02 this is the first
slice agreed in the interview.

- The solution with its three projects (Core, App, Tests), building, testing and publishing with the `dotnet`
  CLI alone, unpackaged and self-contained, using the project properties given in the spec.
- Core: the library interface with open (from a data folder), add manual game (executable path and name) and
  query all games. SQLite storage with write-ahead logging, transactions, the schema version in the
  user-version field and a migration runner that later tickets extend.
- App: the main window of prototype variant A — Mica backdrop, title bar, left navigation pane with Library as
  its only entry for now, and a virtualized cover grid. Each tile is a neutral placeholder showing the game's
  name (real covers arrive in tickets 08 and 09) with the name beneath it.
- An Add game button opening a dialog: choose an executable in a file picker, name prefilled from the file's
  product name when it has one, otherwise from the file name without its extension.
- The App opens the library in `%LOCALAPPDATA%\GameLauncher`; tests open it in a temporary folder.

Navigation entries, buttons and menu items appear only with the ticket that makes them work; nothing dead is
shown.

## Acceptance criteria

- [ ] `dotnet build`, `dotnet test` and `dotnet publish` succeed on a machine with only the .NET SDK; the published folder starts by double-clicking its executable.
- [ ] Test: a manual game that was added is returned by a query.
- [ ] Test: after closing and reopening the library from the same folder, the game is still returned.
- [ ] Test: adding an executable that is already in the library is refused with a reason and creates no duplicate.
- [ ] By hand: Add game → choose an executable → its tile appears without a restart; after a restart it is still there.
- [ ] By hand: the window shows Mica and follows the system light/dark theme and accent colour.

## Notes

- The prototype on branch `prototype/winui-shell` shows variant A and the build setup; read it, do not copy it — it has no tests or error handling.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.
