# 13 — Settings page and interface language

Status: done
Blocked by: 03, 04
Spec: `.scratch/launcher-v1/spec.md` — user stories 17, 47, 48

## What to build

The player points the launcher at an unusual Steam installation and chooses the interface language.

- Core: settings for the Steam folder override and the interface language (system, English, Russian), stored
  in the library's database.
- App: a Settings entry in the navigation pane's footer and a settings page showing the detected Steam folder
  with an override (browse and clear), the language choice, a link to the log folder and the version. Changing
  the Steam folder triggers a refresh. The language applies after a restart, and the page says so.
- Go through every screen built so far and confirm that no user-visible string is hard-coded and that both
  languages are complete.

## Acceptance criteria

- [x] Test: with an override set, Steam games are discovered from that folder instead of the detected one.
- [x] Test: clearing the override returns to detection.
- [x] Test: settings survive reopening the library.
- [x] By hand: on an English Windows, choosing Russian and restarting shows the whole interface in Russian, and the reverse. *(On the published build, in a test data folder with a made-up Steam; the screens were read by a script through UI Automation and looked at in screenshots — see Comments for the few names that belong to Windows and do not follow the choice.)*
- [x] By hand: no screen shows a string in the wrong language or a missing-resource placeholder. *(Every screen and message built so far, in both languages, and the two resource files compared key by key.)*

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-12 — implemented on branch `feat/13-settings-and-language`

Two commits. The first is not in the ticket: a way to run the launcher away from the player's data, asked for
after the mistake recorded in ticket 10. The second is the ticket.

**What exists now**

- **A hidden switch, `--data-folder <path>`** (first commit). The library, the logs, the covers and the crash
  marker live in that folder and not in `%LOCALAPPDATA%\GameLauncher`.
  - Without the switch nothing changed.
  - A folder that does not exist is created.
  - Refused, with a message box that says why and nothing written anywhere: the switch with no path after it; a
    path that is not a full path on a drive (relative, `\folder`, `C:folder`, a network path, `\\?\`); the
    launcher's own data folder and anything inside it, however the path is spelled (case, forward slashes, `..`,
    a trailing dot or slash).
  - One instance per data folder: a launcher on a test folder and the player's own run side by side, and a
    second start on a folder brings up the window of that folder. The own folder keeps the instance name the
    builds from before the switch hold.
  - Nothing in the interface leads to it. The rule is Core's (`Library.ChooseDataFolder`), so it is tested.
- **Core.** The library keeps settings in a new table, `settings` (schema 5; a setting that was never touched, or
  was put back, has no row).
  - `Library.SteamFolderOverride`: the folder the player says Steam is in; null to go by detection. Setting it
    starts no refresh and takes no game out of the library; the next refresh asks the folder then in force.
  - `Library.DetectedSteamFolder`: what the registry says, or null. `Library.SteamFound`: whether Steam is in the
    folder a refresh asks now, which is the only way to tell "no Steam there" from "Steam with no games".
  - `Library.InterfaceLanguage`: `System` (the default), `English`, `Russian`.
- **App.**
  - Settings is the navigation pane's own footer item. Its page takes the place of the library, laid out as
    Windows 11 lays out its settings: one card per setting, what it is on the left and its control on the right.
    - *Steam folder*: the detected folder ("Detected: …", or that none was detected), under it the chosen one
      ("Chosen by you: …"), and two buttons: Choose folder (the system folder picker) and Reset, enabled while a
      folder is chosen. Either one refreshes the library at once.
    - A chosen folder with no Steam in it is saved and a warning under the card says so: "Steam was not found in
      the chosen folder, so Steam games are not refreshed. Choose the folder Steam is installed in: the one that
      contains steam.exe." A refresh that failed is said under the card too, as well as in the library.
    - *Interface language*: Same as Windows, English, Русский, with "Takes effect after GameLauncher is
      restarted." under the title.
    - *Logs*: a link that opens the log folder. *About*: the name and "Version 1.0.0", read from the assembly.
    - Every control is reached with Tab and has a name for a screen reader; the two titles are headings.
  - The language is put in force when the launcher starts, before the first resource is loaded, with
    `ApplicationLanguages.PrimaryLanguageOverride`. For that the library is now opened in the `App` constructor,
    ahead of `InitializeComponent`, and no longer in `OnLaunched`.
  - An exception thrown that early reached none of the four crash hooks (seen: the process ended with nothing
    recorded). The constructor now records it itself, and a fifth hidden switch, `--crash-opening`, forces one.
  - Typing in the search box while the settings are shown leads back to the library.
- Twenty-five new strings, each in both languages: three for the switch's refusals, twenty-two for the page.
- `dotnet build`, `dotnet test` (125 tests: the 91 from before, 26 for the data folder and 8 for the settings) and
  `dotnet publish -c Release`, all with `-p:Platform=x64`, pass with no warnings.

**Tests behind the acceptance criteria** (through the Core interface, real SQLite in a temporary folder; the
"detected" folder is the one `Library.Open` is handed, as in the Steam tests from before, and the second Steam
installation is as made up as the first)

- override — `With_an_override_set_Steam_games_are_discovered_from_that_folder_instead_of_the_detected_one`
- clearing — `Clearing_the_override_returns_to_detection` (the games both folders brought stay)
- reopening — `Settings_survive_reopening_the_library` (the override and the language)
- Beside them: `The_interface_language_is_the_one_last_chosen` (3 cases),
  `An_override_with_no_Steam_in_it_is_told_apart_and_its_refresh_finds_nothing`,
  `With_no_Steam_detected_and_no_override_Steam_is_not_found`. All six are in `SteamTests.cs`.
- The switch (`DataFolderTests.cs`): `Without_the_switch_the_data_folder_is_the_launchers_own`,
  `A_folder_named_by_the_switch_is_created_and_holds_the_library_the_logs_the_covers_and_the_crash_marker`,
  `The_folder_is_the_same_however_its_path_is_spelled`, `A_path_that_is_not_a_full_path_on_a_drive_is_refused`,
  `The_launchers_own_data_folder_and_any_folder_inside_it_are_refused`,
  `A_folder_next_to_the_launchers_own_is_not_inside_it`, `The_switch_without_a_path_is_refused`. None of them
  opens, lists or creates the launcher's own folder: its path is only compared as text.
- Each rule was seen failing once. Nine deliberate breaks each made the tests that should notice fail. The
  switch: its path compared with the case minded (7 failed), "inside" judged without the separator (2), any
  fully qualified path taken, network paths included (2), no look at the own folder at all (7). The settings:
  the override ignored by a refresh (4), clearing that deletes nothing (4), the settings kept in a temporary
  table (1), any folder counting as Steam (3), the language always the system's (3).

**Checked by hand** (the published build; display at 150 %, Windows in English and dark. Every start had
`--data-folder` with a folder under the agent's temporary folder, and the Steam folder set to a made-up one before
the first start: four stand-in games and five invented Steam games, none of the player's. The screens were read
through UI Automation, name by name, and looked at in screenshots.)

- **Russian, and back.** With nothing chosen the interface is English. Russian chosen: nothing changes until the
  restart, and the page says so. After the restart everything is Russian, the names WinUI supplies included
  («Закрыть навигацию», «Параметры» for the pane's item, «Значок предупреждения»). English chosen in the Russian
  interface and restarted: everything English. "Same as Windows" chosen and restarted: English, the language of
  this Windows.
- **Every screen in both languages**, on the final build: the library with its count and the three time texts,
  the sort selector, the menu of a tile, the Add game dialog with the cover that cannot be shown, "already in the
  library", the three launches that fail (file missing, not a program, already running), the settings page, the
  language selector, the warning for a folder without Steam, a refresh that failed (shown on the page and in the
  library), and the crash bar with its link. No English in the Russian run and no Russian in the English one, no
  resource key and no empty name.
- **Mechanically**: 64 keys in each resource file and none in only one; the same placeholders in both; a resource
  for every `x:Uid` and no resource unused; no text in the markup; the only literals in the App's code are
  resource keys, a file extension, the hidden switches, DLL names and the message of the forced crash. The texts
  that are the same in both files are the two names "GameLauncher" and the two language names.
- **What does not follow the choice**, and is not ours: the three buttons of the title bar ("Minimize",
  "Maximize", "Close") and the parts of a scroll bar, as a screen reader hears them, and the system file and
  folder pickers. They go by the display language of Windows.
- **The Steam folder.** A second made-up Steam chosen: its two games were added and the first folder's three
  stayed. A folder without Steam: the warning, and the library as it was. A Steam whose list of library folders
  is cut short: "Could not refresh Steam games: the files of Steam could not be read…" on the page and in the
  library, and gone after a folder that works. Reset: the card shows the detected folder alone, the button is
  disabled and the refresh ran (see the last point).
- **Keyboard.** Tab from the Settings item: Choose folder, Reset, the language box, the log link, then the pane.
  Enter on Choose folder opens the picker; the arrow keys change the language.
- **The switch.**
  - The folder held `library.db`, `logs` and `covers`, and after a forced crash the marker and the crash log.
  - Two launchers on two folders ran together. With both minimized, a second start on the first folder exited
    with code 0 and brought up the first folder's window and not the other; the same the other way round.
  - The message boxes, read as shown: no path ("The --data-folder switch needs a folder after it…"), a relative
    path ("…needs a full path on a drive, such as C:\Folder."), a path inside the own folder ("…does not take
    GameLauncher's own data folder, or a folder inside it…", with the folder named). For the last one the path
    was only ever text: first given to a scratch program that asks Core's rule and can open nothing, then to the
    launcher.
  - A library saved by a newer version and a library file that is not a database: the messages from ticket 03,
    exit code 0, the file left as it was. A drive that does not exist: the same "could not open its library"
    message naming the folder.
- **Crashes.** `--crash` and then a normal start: the bar in Russian and in English. `--crash-opening`: the crash
  log names the constructor, the marker is set and the next start shows the bar.
- **A mistake made during this check.** One start was on a new, empty test folder with no Steam folder set. The
  launcher did what it does for any new library: it detected the real Steam, and the checking script printed the
  names of the player's twelve Steam tiles into the agent's session. Nothing was launched, no screenshot was
  taken and no name was written to the repository or the notes; the folder was deleted at once, with the library
  and whatever covers the launcher had put in it. The script now refuses to start a launcher on a folder that was
  not prepared with a made-up Steam.
- **Reset, on purpose.** Going back to detection cannot be shown without the real Steam, so it was done last, in
  a folder of its own, with the window minimized and only the card and the count read: "Games: 6" became
  "Games: 18". That folder was deleted too.
- `%LOCALAPPDATA%\GameLauncher` was not opened, listed or written by any step of this work.

**Left for a human to check**

- The look of the settings page: in the light theme, in a narrow window and at a display scale other than 150 %.
- A Russian Windows: "Same as Windows" should give Russian there, and the message boxes shown before the library
  opens should be Russian. Here Windows is English and its language was not changed.
- A screen reader: the names and the two headings are there; nobody listened.
- "Open the log folder": the link is the same handler as the crash bar's, and was not clicked here.
- Your own launcher, started as you normally start it: the library as you left it, and its Steam folder shown
  on the new page.
- The version reads 1.0.0 because the project sets none. Whoever makes the release decides the number.

**Decided here — veto freely**

- **The `--data-folder` switch itself**, its name and its rules. It was built without asking, to keep every later
  check away from the player's library. Only a drive-letter path is taken; a network path would work as a data
  folder and is refused to keep the rule short.
- **"Inside the own folder" is judged by the text of the path.** A junction, or a short name such as `GAMELA~1`,
  that leads into the folder is not seen. Marked `ponytail:` in `Library.ChooseDataFolder`.
- **The language is applied by `PrimaryLanguageOverride`, set in the `App` constructor.** Microsoft's reference
  says of it: for an app without a package the value "is not persisted between app sessions and should be set
  each time the app is loaded", and it is to be set "before any resource is loaded". "Same as Windows" sets
  nothing: Windows then picks by its display language.
- **Messages shown before the library opens are in the language of Windows**, not the chosen one: the refusals of
  the switch, "saved by a newer version" and "could not open its library". The choice is in the library that
  did not open.
- **Those refusals now end the process themselves**, as there is no application to shut down yet.
- **The language names are written in their own language** ("English", "Русский") in both interfaces, so that a
  player who cannot read the current one still finds theirs.
- **A chosen folder without Steam is kept**, with the warning, and not refused: the player may be about to
  install Steam there, and the page shows what was chosen.
- **Games of the folder before stay** when the folder changes. What happens to a game that is no longer
  installed is ticket 05's.
- **The cards are plain grids with the system's card brushes**, not the Windows Community Toolkit's
  `SettingsCard`: four cards did not seem worth a dependency.
- **The detected folder is shown as the registry spells it**, with its slashes turned the Windows way:
  `c:\program files (x86)\steam`, in small letters.
- **The version is the assembly's informational version** without the commit that follows the `+`.
- **Search from the settings page goes to the library**, and the settings page is not kept open over a search.

**Not done, for later tickets**

- The sort order is still not remembered between runs (ticket 10 left it for here; this ticket names two
  settings and it is neither). It is one more key in the `settings` table when wanted.
- No screen is changed while the launcher runs: the language needs the restart the ticket asks for.
- Seen in passing, in both languages and from before this ticket: the name the Add game dialog suggests for
  `charmap.exe` reads "MicrosoftÂ® WindowsÂ® Operating System": an "Â" stands before each ®. The name comes from
  `Library.SuggestName`; why it arrives that way was not looked into.
- A data folder on a drive that does not exist gets the "could not open its library" message, whose "the reason
  is in today's log" points at a log that could not be written either.
