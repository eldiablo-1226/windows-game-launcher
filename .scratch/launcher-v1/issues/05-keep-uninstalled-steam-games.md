# 05 — Keep uninstalled Steam games

Status: done
Blocked by: 04
Spec: `.scratch/launcher-v1/spec.md` — user stories 13, 14, 15

## What to build

Uninstalling a game in Steam never erases it from the library.

- Core: on refresh, a previously known Steam game that is no longer seen is marked not installed and is never
  deleted. Queries exclude not-installed games unless asked to include them. A game seen again becomes
  installed with the same identity, favorites flag and history. Launching a not-installed game returns a
  failure reason.
- App: a "show not installed" toggle, off by default. Not-installed tiles are visually distinct.

## Acceptance criteria

- [x] Test: a game present in one refresh and absent in the next is still in the library, marked not installed, with its time played intact.
- [x] Test: the default query omits it; the query that includes not-installed games returns it.
- [x] Test: when it reappears it is installed again and its history is unchanged.
- [x] Test: launching it while not installed fails with a reason and records nothing.
- [x] By hand: the toggle shows and hides not-installed games, and they are recognizable at a glance. *(On the published build with a made-up Steam, in both languages and both themes — see Comments. Not tried on the player's own library.)*

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-12 — implemented on branch `feat/05-keep-uninstalled-steam-games`

**The rule, in one sentence.** A game is marked not installed only by a refresh in which its integration answered,
and only where that integration could look; absence is never read as "uninstalled" anywhere else. Nothing is ever
deleted: not the game's row, not its sessions, not its cover file.

**What exists now**

- Core's public surface:
  - `Game` grew `Installed` (its last positional parameter). A game added by hand is always installed.
  - `GetGames(search, sort, includeNotInstalled = false)`: the default query leaves out games that are not installed;
    with the flag it returns them too, searched and sorted the same way.
  - `LaunchFailure.NotInstalled`: launching a game that is not installed asks nothing of its store (no `steam://`
    link is opened), records nothing, raises no `Changed`, and is logged ("Could not launch … : NotInstalled.").
    The state is read from the library, not from the `Game` the caller hands in, so a tile from before the refresh
    cannot get past it.
  - `Changed` is also raised by a refresh that marked a game not installed.
- The integration contract (internal): `FindGames` now returns `Findings(Installed, Unsure)`. `Unsure` lists the
  folders the integration could not see into this time; a known game that was not found and whose install folder is
  one of them, or lies inside one, keeps the state it had. `Unsure` is null when the integration could not look at
  all: then no game of its source changes state. Folders are compared without regard to case and with a separator
  at the end ("Game" is not inside "Game 2").
- Saving (`Library.Save`), in the same transaction as the games found: every game of the source that is installed,
  was not found, and is not under an unsure folder is set to `installed = 0`. A game found again is set back to 1 by
  the update that already existed, with the same id, so its sessions and cover are simply still there. No schema
  change: `installed` has been in the table since schema 3.
- The Steam integration fills `Unsure` (see the edge cases below). The log line of a refresh now says how many games
  are no longer installed and how many folders could not be looked into.
- App:
  - A **"Show not installed"** toggle (a system `ToggleSwitch`) in the row with the sort selector, Refresh and Add
    game, to the left of the sort selector. Off at every start. Its label is its content in both positions; its name
    for a screen reader is "Show games that are not installed". Reached with Tab (right before the sort selector),
    switched with Space.
  - The grid, the count next to the title and the search all follow it: the count is of the current view.
  - A not-installed tile: its card (cover, icon or name placeholder) at 40 % opacity, and a **"Not installed"
    label** on the card's lower edge, on the theme's solid base background with the card stroke, not dimmed. A
    screen reader hears the tile as "<name>, not installed". The time played under the name is unchanged.
  - Launching it (double-click, Enter, Play) shows the same error bar as every other refused launch: "Could not
    start {0}: it is not installed. Install it in Steam, then press Refresh."
  - Six new strings, each in both languages: the bar, the label, the tile's spoken name, and the toggle's two
    contents and its name.
- `dotnet build`, `dotnet test` (139 tests: the 126 from before and 13 for this ticket) and `dotnet publish -c
  Release`, all with `-p:Platform=x64`, pass with no warnings.

**The edge cases, decided** (each has a test, in `tests/GameLauncher.Tests/SteamTests.cs`)

- **A refresh in which the Steam integration fails** — an exception, the 30-second timeout, a library-folders file
  that cannot be read: nothing is saved from it, so no game changes state. This was already the error boundary of
  ticket 04; the test makes sure it holds for the new marking too, with every game really gone from the made-up
  Steam and an integration that, released after its timeout, answers "nothing installed anywhere".
- **(1) Steam not found at all** (no folder, a folder without Steam's files, an override pointing at a disconnected
  drive or a wrong folder), while Steam games are in the library: **every Steam game keeps its state.** Not finding
  Steam is not evidence that its games were uninstalled: the cause is as likely a drive that is not connected, a
  Steam being reinstalled, or a folder chosen by mistake (ticket 13's settings page already warns about the last).
  The cost of the other choice would have been the whole Steam library vanishing from the grid on such a blip.
  The cost of this one: after uninstalling Steam itself, its games still show as installed, and launching one
  ends in "Windows could not open Steam".
- **(2) One Steam library folder is not there** (a disconnected drive) while the others are read: **the games whose
  install folder lies in it keep their state** until the folder is back; the games of the folders that are there
  are judged as usual. The log says "Skipped; its games keep their state." This reverses what ticket 04's comment
  expected ("its games will show as not installed until the drive is back"): a drive that is not plugged in is not
  an uninstall, and a drive that mounts late (after sign-in, a locked BitLocker drive) would otherwise empty part of
  the grid at every start. A game of an unplugged drive therefore stays on the grid; launching it asks Steam, which
  says what it says about a missing drive.
- **(3) A game Steam is downloading, updating or repairing**: its manifest is there but the "fully installed" bit
  is not (for example `1026` while an update runs, `514` while it is paused). That is what tells it apart from an
  uninstall, which takes the manifest away. **Such a game keeps its state**: one that was installed (played
  yesterday) stays on the grid during the update; one that was not installed and is being installed again stays not
  installed until Steam is done; a new one is still not added until it is fully installed (as before).
- **A manifest that cannot be read** (cut off while Steam writes it, zeros, empty): which game it was cannot be
  told, so **no game of that library folder is marked** in that refresh. Without this, Steam writing a manifest at
  the wrong moment would have marked a game not installed.
- **A tool that got into the library earlier** (listed during a refresh in which the app cache could not be read):
  once the app cache is readable the tool is no longer listed, so it is **marked not installed** — out of the
  default view, with nothing deleted, whatever history it has. With the toggle on it shows with the "Not installed"
  label, which for a tool is not quite true; this costs no code and deletes nothing. If the app cache becomes
  unreadable again, the tool comes back as installed, as in ticket 04.
- **Switching the Steam folder** (ticket 13): the games of the folder no longer asked are now marked not installed
  by the next refresh, because the Steam that is asked does not have them. They stay in the library.
  `Clearing_the_override_returns_to_detection` was changed to say so.

**Tests behind the acceptance criteria** (`SteamTests.cs`, through the Core interface, real SQLite in a temporary
folder, Steam as a folder tree the tests write; "uninstalling" deletes the app's manifest and its folder, which is
what Steam leaves)

- absent in the next refresh —
  `A_game_present_in_one_refresh_and_absent_in_the_next_is_still_in_the_library_marked_not_installed_with_its_time_played_intact`
  (a game with a cover from Steam's cache and a 45-minute session: after the refresh the same `Game` with only
  `Installed` false, the cover file still there, `Changed` once; the same after a reopen)
- default query — `The_default_query_omits_a_game_that_is_not_installed_and_the_query_that_includes_them_returns_it`
  (a manual game stays in both; search and sort work with the flag)
- reappears — `A_game_that_reappears_is_installed_again_and_its_history_is_unchanged` (equal to the game before the
  uninstall, the cover's bytes the same, the network never asked; ten more minutes played add to the 45)
- launching — `Launching_a_game_while_it_is_not_installed_fails_with_a_reason_and_records_nothing` (with the stale
  tile and the current one; no link opened, no process started, a process appearing in the old install folder is not
  taken for the game, no `Changed`, the log line)
- the edge cases above: `A_refresh_in_which_the_Steam_integration_fails_changes_no_game` (3 cases),
  `With_no_Steam_found_at_all_the_Steam_games_already_in_the_library_keep_their_state` (2 cases),
  `The_games_of_a_Steam_library_folder_that_is_not_there_keep_their_state_while_the_other_folders_are_judged`,
  `A_game_that_Steam_is_updating_or_downloading_keeps_its_state_until_Steam_is_done`,
  `A_manifest_that_cannot_be_read_marks_no_game_of_its_library_folder_not_installed`,
  `A_tool_listed_while_the_app_cache_could_not_be_read_is_marked_not_installed_once_it_can_be_read`.
- Each rule was seen failing. Eleven deliberate breaks of `Library.cs` and `Steam.cs`, each made the tests that
  should notice fail: absence believed everywhere (3 tests failed), a failed integration saving an empty answer (4),
  the default query returning everything (8), launching ignoring the state (1), a game found again staying not
  installed (2), nothing ever marked (10), no Steam counted as "no games" (2), a missing library folder not unsure
  (1), a game being updated not unsure (1), an unreadable manifest not unsure (1), `Changed` not raised for games
  that went (1).

**Checked by hand** (display at 150 %, Windows in English and dark. Every start had `--data-folder` with a folder
under the agent's temporary folder, seeded before the first start with the Steam folder set to a made-up Steam:
four invented Steam games with generated covers, one of them on a second "drive", and one manual stand-in. One game,
Lantern Tides, had a stand-in session of 1 h 20 min. Screens read through UI Automation and looked at in
screenshots; all screenshots show only the made-up games.)

- **The real published build**, dark theme:
  - First start: 5 tiles, "Games: 5", the toggle off.
  - Lantern Tides' manifest and folder removed from the made-up Steam, Refresh: the tile went, "Games: 4".
  - Toggle on with the keyboard (focus, then Space): 5 tiles, "Games: 5"; Lantern Tides with a dimmed cover, the
    "Not installed" label and "1 h 20 min"; its tile's name "Lantern Tides, not installed".
  - Search "lantern" with the toggle on: 1 tile, "Games: 1"; toggle off: none, "Games: 0".
  - Tab from the toggle goes to the sort selector. A mouse click turned it off: 4 tiles.
  - The second drive's folder renamed away (unplugged) and another game's state set to `1026` (updating), Refresh:
    still 4 tiles, no bar; the log said "2 folder(s) could not be looked into". Both put back, Refresh: the same 4.
  - Russian chosen on the settings page and restarted: the toggle was off again and read «Показывать
    неустановленные» (for a screen reader «Показывать неустановленные игры»); with it on, «Игр: 5», the label «Не
    установлена», the tile «Lantern Tides, не установлена», «1 ч 20 мин».
  - The manifest written back, Refresh: Lantern Tides an ordinary tile again with «1 ч 20 мин».
  - The covers folder still held all four files at the end.
- **A check build** for what the real build must not do (launch a Steam tile): the same sources copied outside the
  repository, published with two changes — `WindowsProcesses.Open` throws instead of opening a link, and the
  application's theme is set to light. With Paper Comet uninstalled from the made-up Steam:
  - Light theme, toggle on: the not-installed cover reads as faded, with the label on top. Screenshot looked at.
  - Double-click on the not-installed tile: the error bar "Could not start Paper Comet: it is not installed. Install
    it in Steam, then press Refresh.", and the window stayed (a launch minimizes it). In Russian: «Не удалось
    запустить «Paper Comet»: игра не установлена. Установите её в Steam и нажмите «Обновить».»
  - Double-click on an installed Steam tile in the same build: "Windows could not open Steam", the check build's
    patch at work. So the not-installed refusal never reached the code that opens a link; the log shows it too.
- Mechanically: 70 keys in each resource file, none in only one (ticket 13's audit script, "clean").
- No `steam://` link was opened, Steam was not started, no real game was launched, and `%LOCALAPPDATA%\GameLauncher`
  was not opened, listed or written by any step.

**Left for a human to check**

- **Your own library.** Start the published build as you normally do, uninstall a Steam game you do not mind
  reinstalling (or wait until you uninstall one anyway), press Refresh: its tile goes; the toggle brings it back
  labelled "Not installed" with its hours; reinstalling it and pressing Refresh makes it an ordinary tile again.
- **Steam's real states.** That an update or download in progress leaves the manifest with the "fully installed"
  bit off and that uninstalling takes the manifest away was taken from ticket 04's look at the real installation
  and from how Steam is known to behave; nobody watched a real update or uninstall with this build. If a game you
  are updating disappears from the grid during the update, or a game you uninstalled stays, the log's "Refresh:"
  line says what was counted.
- A real disconnected drive holding a Steam library, and a real Steam uninstall: covered by tests only.
- A screen reader: the names are there; nobody listened.
- The look at a display scale other than 150 % and in a narrow window: the toggle makes the row of commands longer.

**Decided here — veto freely**

- The three edge cases and the tool, as above: all lean towards keeping a game's state when the files do not prove
  it was uninstalled.
- A manifest without the "fully installed" bit counts as work in progress whatever else its state says; Steam's
  "uninstalled" bits are not read (marked `ponytail:` in `Steam.cs`). A stale manifest Steam left behind would keep
  a game installed. Nobody has seen one.
- One unreadable manifest suspends the marking for its whole library folder for that refresh, not just for one game:
  which game it was is not known.
- The toggle is not remembered between runs: the spec keeps two settings (the Steam folder and the language) and
  this is neither. One more key in the `settings` table when wanted.
- A `ToggleSwitch` rather than a check box, because the change takes effect at once (Microsoft's guidance for
  toggles); its label is its content, the same in both positions, so it does not read "On"/"Off".
- The dimming is 40 % opacity on the whole card; the label is not dimmed. The label sits on the card's lower edge,
  so the tiles keep one height and the grid stays even.
- The refusal says "Install it in Steam, then press Refresh": only Steam games can be not installed today.
- `Game.Installed` is a positional parameter without a default; the two places that build a `Game` say it.

**Not done, for later tickets**

- Launching an installed game from an unplugged drive is left to Steam; the launcher does not look whether the
  install folder exists.
- A not-installed game's tile still offers Play in its menu; it ends in the bar above.
- The Hidden view and favorites (ticket 11) will have to combine with the flag; `GetGames` takes it as one more
  argument.
- Covers are still looked for only for games found installed (ticket 09): a game uninstalled before its cover
  arrived stays without one until it is installed again.
- The spec's reconciliation rule ("a previously known game of that source not seen is marked not installed") now
  has the exceptions above; the spec file was outside this ticket's reach.
