# 12 — Manual game details: arguments, working folder, edit, remove

Status: done
Blocked by: 02
Spec: `.scratch/launcher-v1/spec.md` — user stories 21, 22, 25, 26, 27

## What to build

A manually added game can be configured, corrected and removed.

- Core: manual games carry launch arguments and a working folder that defaults to the executable's folder;
  both are used at launch. A manual game can be edited (name, executable, arguments, working folder, cover)
  and removed. Removing deletes the game and its sessions from the library and touches no files of the game.
- App: arguments and working folder fields in the Add game dialog; Edit and Remove in the right-click menu for
  manual games only. Edit reuses the dialog. Remove asks for confirmation and says that the recorded hours
  will be lost and the game's files stay.

## Acceptance criteria

- [x] Test: a game launched with arguments and a custom working folder passes both to the process adapter; without a custom folder the executable's folder is used.
- [x] Test: editing each field is reflected in queries and at launch, and keeps the game's time played.
- [x] Test: removing a game removes it and its sessions; the executable on disk is untouched.
- [x] Test: Steam games cannot be edited or removed this way.
- [x] By hand: the dialog adds and edits; Remove asks first; the menu shows Edit and Remove only for manual games.

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-12 — implemented on branch `feat/12-manual-game-details`

**What exists now**

- Core's public surface:
  - `Game` grew a last positional parameter, `ManualDetails? Manual`: `ManualDetails(Executable, Arguments,
    WorkingFolder)` for a game added by hand, null for one a store found. `Arguments` is "" for none;
    `WorkingFolder` is null for the executable's folder.
  - `AddGameFailure` / `AddGameResult` became `ManualGameFailure { NameMissing, WorkingFolderNotFound,
    AlreadyInLibrary }` / `ManualGameResult`, shared by adding and editing. A refusal changes nothing.
  - `AddManualGame(executable, name, coverImage = null, arguments = "", workingFolder = null)`: the two new
    parameters are optional, so ticket 08's callers stand.
  - `EditManualGame(game, executable, name, coverImage, arguments = "", workingFolder = null)`: everything adding
    takes, given anew. `coverImage` is the game's own `Cover` to keep it, another picture to copy in its place, or
    null for the executable's icon. Returns the game as it now is.
  - `RemoveManualGame(game)`: false, and nothing changes, while the game is running; otherwise the game row goes
    (its sessions with it, `ON DELETE CASCADE`, one statement so one transaction), then its cover file in the data
    folder. Nothing outside the data folder is touched.
  - Both throw `InvalidOperationException` for a Steam game or a game no longer in the library.
  - `LaunchFailure.WorkingFolderMissing`: the folder set for the game is gone; nothing starts, no session.
  - The process adapter's `Start(executable, arguments, workingFolder)`. Arguments go to `ProcessStartInfo.Arguments`
    as typed: the shell hands them to the program (`lpParameters`), no command interpreter runs and nothing is
    expanded (`%TEMP%` arrives as `%TEMP%`).
- Schema 7: `arguments` and `working_folder` columns, both `TEXT` and null by default; the usual `library.v6.db`
  copy first.
- Every cover file written from now on is named `<game id>-<new guid><ext>`, for Steam covers and added games too:
  WinUI keeps showing the picture it once read under a name, so a changed cover needs a name never used before. The
  old file is deleted after the database has the new one; a file that cannot be deleted stays, unused, and the log
  says so.
- App:
  - `AddGameDialog` is now `GameDialog`, the one dialog for adding and editing: title "Add game" / "Edit game",
    primary button "Add" / "Save", Cancel. Fields in tab order: Name; Executable file (read-only text, so it can be
    read and copied); **Choose the executable file** (editing only); Launch arguments; Working folder with
    **Choose the working folder** (system folder picker); then the cover section of ticket 08.
  - Checks run before the dialog closes (`PrimaryButtonClick` with `Cancel`): the message stands under its field
    in the critical colour, is an assertive live region, and the field gets the focus. "Enter a name.", the
    working-folder message, "Another game in the library already uses this file." at the executable. Ticket 08's
    `AlreadyInLibraryBar` is gone: that message is now in the dialog.
  - The tile menu of a manual game: Play, favorite, hide, a separator, **Edit**, **Remove from library**. A Steam
    game's menu has neither.
  - Remove asks first in a system `ContentDialog`: "Remove {name} from the library?", "The time played recorded
    for this game will be lost. The game's files stay where they are: nothing is deleted from the disk.", buttons
    Remove and Cancel, **Cancel the default** (accent, the focus, Enter and Esc). A running game is not removed and
    a warning bar says why. After a removal the neighbouring tile is selected and has the focus.
  - Editing a game replaces only its own tile (its runtime id changes, every other tile keeps its own, also when a
    rename moves the tile) and keeps the selection and the focus on it. `ShowChanges` now takes out and puts back
    only the games whose name or times changed, instead of every game after the first change.
  - 22 new strings in English and Russian, one removed: 101 keys in each file; ticket 13's audit script (with the
    `GameFailure_` prefix mapped to `ManualGameFailure`) says "clean".

**Tests** (`tests/GameLauncher.Tests/ManualGameTests.cs`, through the Core interface on real SQLite in a temporary
folder, with the fake process adapter of `SessionTests`, which now records the arguments too)

- The four criteria: `A_game_is_started_with_its_arguments_in_its_working_folder_or_else_in_the_folder_of_its_executable`;
  `Editing_a_field_shows_in_queries_and_at_launch_and_keeps_the_time_played` (one case each for name, executable,
  arguments, working folder and cover); `Removing_a_game_takes_it_its_sessions_and_its_cover_out_of_the_library_and_leaves_the_players_files_alone`
  (the executable's folder and the original cover picture compared byte for byte before and after; the same
  executable added again is a new game with no time); `Steam_games_cannot_be_edited_or_removed_this_way`.
- Beyond them: `A_running_game_can_be_edited_and_its_session_goes_on_and_counts`,
  `A_running_game_is_not_removed_and_its_session_goes_on`,
  `Changing_the_executable_to_one_another_game_has_is_refused_and_changes_nothing`,
  `Changing_the_executable_keeps_the_game_its_time_its_flags_and_the_cover_the_player_chose`,
  `A_cover_that_was_the_icon_follows_the_executable_to_its_new_icon`,
  `The_cover_can_be_kept_replaced_by_another_picture_or_given_back_to_the_icon` (file names change, old files go),
  `Launching_a_game_whose_working_folder_is_gone_is_refused_with_a_reason_and_records_nothing`,
  `Details_that_cannot_be_used_are_refused_when_adding_and_when_editing_and_change_nothing` (blank name, relative
  folder, missing folder). A missing executable was already refused at launch (ticket 02's test).
- 162 tests pass (the 144 from before and these 18). `dotnet build`, `dotnet test` and `dotnet publish -c Release`,
  all with `-p:Platform=x64`: no warnings.
- Each rule was seen failing. Fourteen deliberate breaks of `Library.cs`, each made the tests that should notice
  fail: arguments not passed; working folder not passed; a missing working folder not checked; sessions left behind
  (foreign keys off); the cover file left on removal; a running game removed; the cover never kept; the icon kept
  when the executable changed; the cover file name reused; the old cover file not deleted; the duplicate not
  checked on edit; a relative folder accepted; the duplicate key not changed with the executable; a Steam game
  edited.

**Checked by hand**

(The published build; display at 150 %, Windows in dark theme. Every start had `--data-folder` with a fresh folder
under the agent's temporary folder, seeded before the first start with the Steam folder set to a made-up Steam of
four invented games, Character Map as the one launchable stand-in, two more made-up manual games. The program
launched with arguments was a small stand-in written for the check, `probe.exe`, which writes its own command line
and working folder to a file next to itself and exits on a signal. UI Automation, real keys; screenshots looked at
show only made-up games. No tile of a real game, no `steam://` link; `%LOCALAPPDATA%\GameLauncher` was not opened,
listed or written.)

- Menus: a Steam tile has Play, Add to favorites, Hide; a manual tile has those, a separator, Edit and Remove from
  library.
- Add: the dialog as described, no executable button. A blank name, a folder that does not exist and a relative
  folder each left the dialog open with the message under the field and the focus in it (screenshot). The folder
  button filled the path. Arguments `-probe "two words" %TEMP% a\b` and a folder of pictures: Add made a tile with
  the icon cover. The same executable added again: the message at the executable, nothing added.
- Launch: the stand-in's own record had exactly that command line, `%TEMP%` not expanded, and the chosen working
  folder; with the folder left empty (Russian run) it ran in its own folder with no arguments.
- Remove while it ran: the question named the game and said the hours go and the files stay; the focus was on
  Cancel; Enter cancelled, Esc cancelled; Remove gave the warning bar, the tile stayed, selected and focused.
- Edit while it ran: "Edit game", "Save", the executable button there, every field filled in. Renames, one moving
  the tile to the end: only that tile was new, the others kept their runtime ids, selection and focus stayed on it.
  The session ran on and was counted when the stand-in exited; the next launch used the new arguments.
- Cover: another picture made the tile change at once, the file got a new name and the icon file was deleted; an
  unreadable picture opened ticket 08's bar and the preview went back to the previous picture, Save kept the file;
  Save with nothing changed kept the file; Remove (back to the icon) wrote a new icon file and deleted the picture.
- The executable button: choosing Character Map (already in the library) gave the message at the field, Cancel
  left the game as it was; choosing a copy of the stand-in elsewhere saved, and the icon cover was read anew.
- The keyboard in the edit dialog: Tab goes Name, Executable file, Choose the executable file, Launch arguments,
  Working folder, Choose the working folder, Choose image, Save, Cancel (Remove skipped while disabled); Esc
  closes it and the focus is back on the tile.
- Removal of two games: each time the neighbour selected and focused, the cover file gone, the player's files
  compared unchanged; a restart showed the same games. The log says "… was removed from the library, with its
  sessions and its cover."
- Russian, in a new folder: «Изменить» / «Удалить из библиотеки» on manual tiles only; «Добавить игру» /
  «Изменить игру», «Название», «Исполняемый файл», «Параметры запуска», «Рабочая папка», «Выбрать рабочую папку»,
  «Выбрать исполняемый файл», «Добавить» / «Сохранить» / «Отмена»; «Введите название.» and the folder message under
  their fields (screenshot, they wrap); «Удалить «…» из библиотеки?» with the focus on «Отмена»; the refusal bar for
  a running game; removal after exit, the neighbour selected. Character Map given a working folder that was then
  deleted: Enter gave «Не удалось запустить «Character Map (test)»: рабочая папка не найдена.», nothing started.

**Left for a human to check**

- A screen reader: the fields are named by their headers and the messages are live regions raised when shown;
  nobody listened to Narrator say them.
- A real game added by hand with arguments, ideally one that asks for elevation: the launcher keeps
  `UseShellExecute` for the consent prompt, and arguments go through the shell's `lpParameters`.
- A real mouse and keyboard for a few minutes: add, edit, remove; the light theme and another display scale.
- Your own library on your next start: it is migrated to schema 7 (a `library.v6.db` copy is made first); your
  manual games should show with empty arguments and working folder, and launch as before.

**Decided here — veto freely**

- A running game **can be edited**: it is the same game, its session goes on and is counted, the new details are
  used from the next launch (a second launch is refused while it runs, as before). A running game **cannot be
  removed**: removing it would either leave a session nobody closes or lose the one being played; the bar asks to
  close the game first.
- Changing the executable to one another game of the library has is refused with `AlreadyInLibrary` and nothing
  changes. Changing it to a new one keeps the game's id, time, sessions, favorite, hidden and a picture the player
  chose; the duplicate key follows the executable. A cover that was the icon is read from the new executable.
- "Keep the cover" is said by passing the game's own `Cover` back; anything else is a new cover. No separate flag.
- Only the name, the working folder and duplicates are checked. The working folder must be a full path to a
  folder that exists now (a relative one would depend on where the launcher was started). The executable is not
  checked when saving (it comes from the file picker); a missing one is refused at launch, as before. Arguments
  are not checked at all.
- An empty working folder is stored as no folder, meaning the executable's folder, so it follows the executable.
- The executable is not editable as text, only by the file picker, and only when editing (adding starts from the
  picker already, as in ticket 08).
- Arguments are stored and passed as typed: no splitting, no quoting, no variables. They are not written to the
  log (a game may take a password that way).
- `EditManualGame` and `RemoveManualGame` raise no `Changed`, like `AddManualGame` and the flags: the window shows
  its own change.
- Remove's question is a `ContentDialog` with the app's dialog style, Cancel the default button; the words say the
  hours are lost and the files stay. No "don't ask again".
- A cover that cannot be deleted is left behind and logged, not retried; the database is never held back for it.

**Seen in passing, not done**

- After the launcher's window comes back from being minimized by a launch, the keyboard focus is on the pane's
  "Open Navigation" button, so Enter folds the pane instead of starting the selected game. On `main` too.
- The removal refusal bar, like the launch failure bar, stays open naming the game until it is closed or the next
  removal succeeds; after a rename it still names the old name.
- The file and folder pickers speak the system's language, not the launcher's.
- Cover files written before this ticket keep their old `<id><ext>` names until they are changed.
- Two windows could race between the duplicate check and the update of an edit (a unique-index error then); the
  launcher has one window, so nothing guards it.
