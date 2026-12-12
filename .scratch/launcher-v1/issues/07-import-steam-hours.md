# 07 — Import the hours already played in Steam

Status: done
Blocked by: 04
Spec: `.scratch/launcher-v1/spec.md` — user story 16

## What to build

A Steam game enters the library with the hours Steam already recorded for it, instead of starting from zero.

Start by settling an open fact: whether Steam's local files hold per-game minutes and last-played time for
the current user, and which user to read when several have signed in on the machine. Record the finding under
Comments.

- If the data is there: the first time a Steam game is discovered, store those minutes and that last-played
  time as its baseline. The import happens once per game and is never repeated. Time played is the baseline
  plus the game's sessions; last played falls back to the imported value when there are no sessions.
- If the data is not there: leave the baseline at zero, record why under Comments, and set this ticket's status
  to `wontfix` — the import then waits for the Steam Web API work that is out of scope for v1.

## Acceptance criteria

- [x] The finding about Steam's local data is written under Comments.
- [x] Test: a newly discovered Steam game with 120 recorded minutes shows 120 minutes played.
- [x] Test: after a 30-minute session it shows 150 minutes.
- [x] Test: a later refresh in which Steam reports 500 minutes leaves the baseline at 120.
- [x] Test: a game with no sessions reports the imported last-played time.

## Notes

- Fixtures use made-up ids; never copy a real user's Steam files into the repository.
- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-12 — implemented on branch `feat/07-import-steam-hours`

**The finding: Steam's local files hold per-game minutes and last-played time, per account**

Looked at read-only on the development machine's Steam installation on 2026-12-12, with Steam not running (it was
not started: the session that started this ticket forbade it). The scripts printed the layout of the files and
counts only: no account id or name, no friend, no game's name, id or time was printed or recorded anywhere.

- **Where.** Every account that ever signed in on the machine has a folder `<Steam>\userdata\<account id>\`, and in
  it `config\localconfig.vdf`: Valve's text format, UTF-8 without a byte-order mark, read as it is by Core's `Vdf`
  (nothing outside quoted words and braces in any of the five files on the machine, 94–175 KiB each). Besides the
  play data it holds the account's friends, settings and the like, which the launcher walks past and never keeps or
  logs. The play data is under `UserLocalConfigStore` → `Software` → `Valve` → `Steam` → `apps` (spelled `Apps` in
  the file): one block per app id, with `LastPlayed`, `Playtime`, `Playtime2wks`, `PlaytimeDisconnected`, `cloud`,
  `autocloud`, `BadgeData` and a few rarer keys, each only where there is something to say.
- **Units.** `Playtime` is whole minutes, all time; `LastPlayed` is Unix seconds (UTC). Every `LastPlayed` on the
  machine was a whole number in the range of Unix seconds up to now, none looked like milliseconds; every
  `Playtime2wks` was at most 20,160 (two weeks in minutes) and at most the app's `Playtime`, which settles minutes.
  For the account in use: 91 app records, 80 with `Playtime` (all above zero), 83 with `LastPlayed` (none zero),
  3 with `LastPlayed` and no `Playtime`, none the other way round. Of the 14 fully installed apps, 13 had a record
  and 11 a `Playtime`.
- **`PlaytimeDisconnected`** (minutes played offline) was at most `Playtime` in 42 of the 43 records that have
  both, across all accounts: it is evidently part of `Playtime` once Steam has synced it. It is not added (that
  would count it twice); the one record where it is larger would be short by the difference.
- **Which account.** `<Steam>\config\loginusers.vdf` lists the accounts that signed in here, by 64-bit Steam id,
  with `AccountName`, `PersonaName`, `RememberPassword`, `WantsOfflineMode`, `SkipOfflineModeWarning`, `AutoLogin`
  and `timestamp` (written in lower case; older clients wrote `Timestamp` and a `MostRecent` flag, which this
  client does not write at all). The account id that names the folder is the 64-bit id minus 76561197960265728,
  which is its low 32 bits. Three accounts were listed and five folders were there: a folder stays after its
  account has left the list. Five signals named the same account: the latest `timestamp`, the registry's
  `HKCU\Software\Valve\Steam\ActiveProcess\ActiveUser` (still set with Steam not running), `AutoLoginUser` matching
  its `AccountName`, the only `AutoLogin` "1", and the most recently written `localconfig.vdf`. **The rule: the
  account with the latest `timestamp` in `loginusers.vdf`**, the one that signed in last.
- **How far the file lags.** Steam keeps these numbers in memory and writes the file when it chooses. The current
  account's file was last written a few minutes before Steam's newest log file and two hours after
  `config\config.vdf`, so Steam wrote it at the end of its last run; the newest `LastPlayed` was not later than
  that write. How often it writes while running was not seen (Steam was not started). The Steam block also has
  `LastPlayedTimesSyncTime`: the values are synced with Steam's servers, so they presumably include play on other
  machines. What follows for the launcher: while Steam runs the import may miss what was played since Steam last
  wrote the file. The import takes the file's last write time as "as of" (see the double count below).
- **Checked on the real installation by counting only** (a throwaway console tool on Core: a library in a scratch
  folder, Steam detected from the registry, no process ever started, the network never asked; one refresh; the
  folder deleted after): 12 Steam games in the library (ticket 04's count), the log said "Play time imported for 12
  game(s), 12 of them with a record in Steam", 10 of them have time played above zero, 12 a last-played time, 12
  are in Recent, no "could not be read" line, no refresh failure. That matches the look above once ticket 04's two
  tools are left out.

**What exists now**

- Schema 8: `games.imported_time` (milliseconds) and `games.imported_last_played` (Unix milliseconds), both null
  until the game's import. The migration makes the usual `library.v7.db` copy.
- `Game.TimePlayed` is the import plus the sessions. `Game.LastPlayed` is the later of the latest session's start
  and the imported last-played time. `View.Recent` lists the games with either. Every sort and view goes through
  the same query, so all of them count the import.
- The Steam integration reads the account's record at every refresh (`SteamIntegration.Played` in `Steam.cs`) and
  hands it over with what it found: `Findings.Played`, a `PlayRecord` of minutes and last-played time per app id,
  and the file's last write time; null when it could not be read. `Library.Save` imports, in the same transaction
  as the refresh, for every game of the source that has had no import yet.
- The refresh's log line ends with "Play time imported for N game(s), M of them with a record in Steam." — counts
  only. A record that cannot be read writes "Steam's record of play time could not be read, so nothing is imported
  until a refresh can read it: <reason>", where the reason is a format error or the exception's type, never a path
  or an exception message about a file (the path names the account). `Changed` is raised when an import gave a game
  something to show.
- App: the hours on a tile have their thousands grouped as the interface language writes them: "12,345 h 59 min",
  «12 345 ч 59 мин» (a non-breaking space). With English or Russian chosen in the settings, numbers follow that
  language (`CultureInfo` is set next to the resource language); with "system" they follow Windows' own format. A
  game with a last-played time and no whole minute, which Steam writes for an app run for less than a minute, says
  "Less than a minute" / «Меньше минуты» instead of "Not played yet": it is in Recent. No new strings: the two
  `TimePlayed_Hours` values changed from `{0}` to `{0:N0}` in both files.
- `dotnet build`, `dotnet test` (185 tests: the 162 from before and 23 here) and `dotnet publish -c Release`, all with
  `-p:Platform=x64`: no warnings.

**Decided here, each with a test** (`tests/GameLauncher.Tests/ImportTests.cs`, through the Core interface, real
SQLite in a temporary folder, Steam as a folder tree with made-up accounts written by the test)

- **Games found before this ticket.** "Once per game" means once in the game's life in the library, not "when it is
  first discovered": a game with no import yet (null) gets it at the first refresh that can read the record,
  installed or not, and never again. The migration adds the columns as null, so the player's existing Steam games
  get theirs at the first refresh after the upgrade.
  `A_Steam_game_found_by_an_older_launcher_gets_its_import_at_the_first_refresh_after_the_upgrade_and_never_again`
  (a real schema-7 file: columns dropped, version set back; an uninstalled game gets its import too).
- **No double count.** Steam's `Playtime` already holds the time of the Steam games started from the launcher. At
  the import, the sessions whose last-seen time is not later than the file's last write time are taken off Steam's
  minutes (not below zero); later sessions are not, because the file does not hold them yet. So right after the
  import the time played is Steam's count plus what was played here since Steam wrote it.
  `Time_played_here_that_Steam_has_already_counted_is_not_counted_twice_and_time_it_has_not_written_down_yet_is_kept`,
  `Steam_recording_less_than_was_played_here_imports_nothing_and_takes_nothing_away`.
- **Three different cases.**
  - *No record of the game* in a record that was read: the game was never played in Steam by that account. Its
    import is zero with no date, done for good: later Steam play is not imported (the spec does not count time
    played outside the launcher). `A_game_Steam_has_no_record_of_starts_from_nothing_for_good`.
  - *A record without minutes* (`LastPlayed` only, or `Playtime` "0"): zero minutes and that last-played time, done
    for good. `A_record_without_minutes_imports_its_last_played_time_and_starts_from_nothing_for_good` (2 cases).
  - *A record that cannot be read*: no `loginusers.vdf`, one cut off, no account in it, no `localconfig.vdf` for
    the account, one cut off, one without the apps block, a value that is not a number. Nothing is imported and
    nothing is decided; the games are found and saved as always; the next refresh that can read the record
    imports. A record that parses but lacks the apps block counts as not understood, so that a change of layout by
    Steam cannot set every game to zero for good.
    `A_record_that_cannot_be_read_imports_nothing_and_the_next_readable_one_is_imported` (7 cases).
- **Several accounts, and a switch after the import.** The account that signed in last is read; an import once made
  is never rewritten, whoever signs in later. A game new to the library after a switch gets the new account's
  record. `The_account_that_signed_in_last_is_read_and_a_later_switch_of_account_changes_no_import`.
- **Uninstalled and back.** The row is never deleted, so the import stays with it through not installed and
  installed again, whatever Steam's record says meanwhile.
  `A_game_uninstalled_and_installed_again_keeps_its_import`.
- **Last played, sorts and Recent** (ticket 11's note). With no sessions, last played is the imported time; with
  sessions, the later of the two, so a game played in Steam after its last session here is not shown as older than
  it is. `A_game_with_no_sessions_reports_the_imported_last_played_time`,
  `Steam_s_last_played_time_counts_when_it_is_later_than_the_last_session_here`,
  `Imported_time_and_last_played_count_in_the_sort_orders_and_the_recent_view`.
- **Large values.** Imported to the minute (`Thousands_of_hours_are_imported_to_the_minute`, 12,345 h 59 min); the
  tile shows hours and minutes with grouped thousands in both languages (checked by hand, below). Minutes are kept
  at every size so that a session played here always changes the line.
- **The log** has counts only: `The_log_counts_the_imports_and_names_no_game_and_no_account` (no game name or app id,
  no account id, 64-bit id, account or persona name, friend, nor "userdata").
- The four tests of the acceptance criteria are the first four in the file.
- Each rule was seen failing. Fourteen deliberate breaks of `Library.cs` and `Steam.cs`, each made the tests that
  should notice fail: importing at every refresh (6 tests failed), no subtraction (3), subtracting every session
  whatever the file's time (1), no floor at zero (1), no record left pending (1), an unreadable record taken as
  empty (3), the first account instead of the latest (1), last played from sessions only (5), the import's date
  only when there are no sessions (1), Recent ignoring the import (2), time played without the import (10), the
  file's path in the log line (1), no `Changed` for imports (1), importing only for new games (3).

**Checked by hand** (the published build; display at 150 %, Windows in dark theme. Each start had `--data-folder`
with a folder under the agent's temporary folder, seeded before the first start with the Steam folder set to a
made-up Steam: five invented games with generated covers, two invented accounts — the one that signed in first with
other numbers, the one that signed in last with 12,345 h 59 min, 1,234 h 5 min, 2 h 30 min, a last-played time
without minutes, and no record for the fifth game — and one manual stand-in with 2 h 5 min. Screens read through UI
Automation and looked at in screenshots, which show only the made-up games. Nothing was launched.)

- English, first start: "Games: 6"; tiles "12,345 h 59 min", "1,234 h 5 min", "2 h 30 min", "Less than a minute",
  "Not played yet", and the stand-in's "2 h 5 min". By time played: the three imported games, the stand-in, then the
  two with no time by name. Recent: "Games: 5" in last-played order (3, 5, 10, 30 and 90 days ago), without the game
  Steam has no record of. The log: "Play time imported for 5 game(s), 4 of them with a record in Steam." The long
  lines fit under the tiles with room to spare.
- Russian, a new folder: «Игр: 6»; «12 345 ч 59 мин», «1 234 ч 5 мин», «2 ч 30 мин», «Меньше минуты», «Ещё не
  запускалась», «2 ч 5 мин»; the same orders; «Недавние» «Игр: 5».
- Then the made-up Steam changed under the English folder: the other account signed in last, and the first
  account's record of the biggest game raised. Restart and Refresh: every tile as before; the log said "Play time
  imported for 0 game(s)" both times.
- No log of these folders holds an account id, a 64-bit id or an account or persona name.
- No `steam://` link was opened, Steam was not started, no game was launched, and `%LOCALAPPDATA%\GameLauncher` was
  not opened, listed or written by any step.

**Left for a human to check**

- **Your own library.** Start the published build as you normally do. The first refresh migrates the library to
  schema 8 (the old one is kept as `library.v7.db`) and imports Steam's hours once: your Steam tiles should show
  about what Steam's own library shows for your account, plus anything played through the launcher since Steam last
  wrote its record. Recent fills with the games Steam has a last-played time for. The log of the day says how many
  games got an import. If a number looks wrong, say which way: too high suggests double counting, too low a stale
  record.
- **Steam running.** How often Steam writes `localconfig.vdf` while it runs was not seen. Play a Steam game for a
  few minutes without the launcher, quit it, leave Steam running, and look at the file's modified time.
- **Several accounts in practice.** Sign in to Steam with another account, quit Steam, and start the launcher: games
  already imported keep their numbers; a game you install meanwhile takes the new account's.
- A screen reader on the time line; the light theme; another display scale.

**Decided here — veto freely**

- The account is the one that signed in last (`timestamp`), not the one a running Steam reports in the registry:
  one rule whether Steam runs or not, and on this machine they agree. An older client's `MostRecent` flag is not
  read; it would name the same account.
- `Playtime` only; `PlaytimeDisconnected` is not added.
- The import is stored net of the sessions Steam already counted, in milliseconds, not as Steam's raw minutes: the
  spec's "imported baseline minutes" column. A session running across the moment Steam wrote the file is taken off
  whole or not at all, by its last-seen time (marked `ponytail:`).
- A readable record without the game closes its import at zero; an unreadable one leaves it open. The other choice,
  leaving a game without a record open until Steam has one, would import Steam play that happened long after the
  game came into the library, which the spec leaves out.
- Last played is the later of the latest session and the import, a little more than the spec's "the imported value
  when there are no sessions".
- The record is read at every refresh, also when every game already has its import: a few milliseconds, and the
  "could not be read" line repeats at every refresh while it cannot be.
- Thousands grouped, minutes always shown; numbers follow the chosen interface language.
- The `Findings`/`PlayRecord` contract is generic: another store's integration can hand over a play record the same
  way.

**Seen in passing, not done**

- The launcher's own launches of Steam games are counted by Steam too; after the import that is fine (sessions are
  the launcher's record from then on), but a player who plays mostly through Steam directly will see the launcher's
  number fall behind Steam's from the day of the import. That is the spec's "counting time for games started
  outside the launcher" being out of scope.
- The tile line "Not played yet" now has a sibling "Less than a minute" for a game with a date and no minute; a game
  with minutes from Steam and no date (not seen on the machine) is not in Recent.
