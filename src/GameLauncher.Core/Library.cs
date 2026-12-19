using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Core;

/// <summary>One entry in the library.</summary>
/// <param name="TimePlayed">
/// What its store had recorded as played when the game came into the library, taken once, plus the sum of the
/// game's sessions.
/// </param>
/// <param name="LastPlayed">
/// When the latest session started, or when its store last saw it played if that was later; null for a game never
/// played anywhere the launcher knows of.
/// </param>
/// <param name="Cover">The file of the game's cover, inside the data folder; null for a game that has none.</param>
/// <param name="CoverIsIcon">
/// True when the cover is the icon of the game's executable: small and square, where other covers are portraits.
/// </param>
/// <param name="Installed">
/// Whether the game can be started now. A game its store no longer has installed stays in the library, with its
/// sessions and its cover, and is installed again when the store has it again. A game added by hand always is.
/// </param>
/// <param name="Favorite">Set by the player. Kept whatever happens to the game in its store.</param>
/// <param name="Hidden">Set by the player: the game is in the hidden view only. Kept like <paramref name="Favorite"/>.</param>
/// <param name="Manual">How a game the player added by hand is started; null for a game a store found.</param>
/// <param name="RunState">Whether the game is starting or running, launched from here.</param>
/// <param name="FileMissing">
/// Whether the executable of a game added by hand was not there when it was last looked for: at a refresh, or at a launch.
/// </param>
public sealed record Game(
    long Id, string Name, TimeSpan TimePlayed, DateTimeOffset? LastPlayed, string? Cover, bool CoverIsIcon,
    bool Installed, bool Favorite, bool Hidden, ManualDetails? Manual, RunState RunState = RunState.NotRunning,
    bool FileMissing = false);

/// <summary>How far a game launched from here is.</summary>
public enum RunState
{
    /// <summary>
    /// It was not launched, or has exited; or it has not opened in the time a game has for that
    /// (<see cref="Library.LateGames"/>).
    /// </summary>
    NotRunning,

    /// <summary>Its store was asked to start it, and no process of its own has been seen yet.</summary>
    Starting,

    Running,
}

/// <summary>How a game added by hand is started.</summary>
/// <param name="Arguments">Handed to the game exactly as the player typed them; empty for none.</param>
/// <param name="WorkingFolder">The folder the game starts in; null for the folder of its executable.</param>
public sealed record ManualDetails(string Executable, string Arguments, string? WorkingFolder);

/// <summary>When a game was played from here, for its page.</summary>
/// <param name="Since">The day the first of the weeks began.</param>
/// <param name="Weeks">The time played in each of the latest twelve weeks, the one that today is in last.</param>
/// <param name="LastSession">
/// How long the game ran when it was last played; null while it still runs, for one last played elsewhere, which nobody
/// timed, and for one never played.
/// </param>
public sealed record PlayHistory(DateOnly Since, IReadOnlyList<TimeSpan> Weeks, TimeSpan? LastSession);

/// <summary>
/// Where a window is on the screens, in the numbers Windows gives and takes (GetWindowPlacement): for one that fills its
/// screen, where it is once it no longer does.
/// </summary>
public readonly record struct WindowPlace(int Left, int Top, int Right, int Bottom, bool Maximized);

/// <summary>The order a query returns games in. Games that tie come in the order of their names.</summary>
public enum SortOrder
{
    /// <summary>As a dictionary would: whatever the case of the letters, and with "2" before "10".</summary>
    Name,

    /// <summary>The game played most recently first; games never played last.</summary>
    LastPlayed,

    /// <summary>The game played longest first; games never played last.</summary>
    TimePlayed,
}

/// <summary>
/// Which games of the library a query looks at. A hidden game is in <see cref="Hidden"/> and in no other view; within
/// every view, games that are not installed are left out unless the query asks for them.
/// </summary>
public enum View
{
    /// <summary>Every game that is not hidden.</summary>
    All,

    /// <summary>The favorites.</summary>
    Favorites,

    /// <summary>
    /// The games that were played, here or in their store, the most recent first, whatever order the query asks for.
    /// </summary>
    Recent,

    /// <summary>The hidden games, and only those.</summary>
    Hidden,

    /// <summary>The games Steam found.</summary>
    Steam,

    /// <summary>The games the player added by hand.</summary>
    Manual,
}

/// <summary>How a look at the library is wider than the one that found nothing.</summary>
public enum Widening
{
    /// <summary>Whatever the genre; with the games that are not installed, when there are no others.</summary>
    AllGenres,

    /// <summary>With the games that are not installed.</summary>
    NotInstalled,

    /// <summary>
    /// Every game that is not hidden, whatever its genre; with those that are not installed, when there are no others.
    /// </summary>
    WholeLibrary,
}

/// <summary>
/// A look at the library that finds games where another found none: what <see cref="Library.GetGames"/> is to be asked,
/// with the same search, and how many games that finds.
/// </summary>
public sealed record WiderLook(Widening By, int Count, bool IncludeNotInstalled, View View, long? Genre);

/// <summary>The games a look at the library found, and how many it left out.</summary>
/// <param name="InView">How many games the view has whatever the search and the genre.</param>
/// <param name="NotInstalled">
/// How many more there are that are not installed, when those were not asked for; <paramref name="InView"/> is without them.
/// </param>
public sealed record Look(IReadOnlyList<Game> Games, int InView, int NotInstalled);

/// <summary>The language of the interface, as the player chose it.</summary>
public enum InterfaceLanguage
{
    /// <summary>The display language of Windows, when the launcher has it; English otherwise.</summary>
    System,
    English,
    Russian,
}

/// <summary>Why a game added by hand could not be added or changed as asked. Nothing was changed.</summary>
public enum ManualGameFailure
{
    /// <summary>The name is empty, or nothing but spaces.</summary>
    NameMissing,

    /// <summary>The working folder is not a full path, or there is no such folder.</summary>
    WorkingFolderNotFound,

    /// <summary>Another game of the library has this executable.</summary>
    AlreadyInLibrary,
}

/// <summary>The game as it was added or changed, or the reason it was refused.</summary>
public sealed record ManualGameResult(Game? Game, ManualGameFailure? Failure);

/// <summary>Why a game could not be launched.</summary>
public enum LaunchFailure
{
    ExecutableMissing,

    /// <summary>The working folder set for the game is not there.</summary>
    WorkingFolderMissing,

    CouldNotStart,
    AlreadyRunning,

    /// <summary>Its store was asked to start it a moment ago, and it has not opened yet.</summary>
    AlreadyStarting,

    /// <summary>Windows could not hand the game to Steam: nothing answers Steam's links.</summary>
    CouldNotOpenSteam,

    /// <summary>The game's store no longer has it installed. Nothing was asked of the store.</summary>
    NotInstalled,
}

/// <summary>Why a source's games could not be refreshed.</summary>
public enum RefreshFailure
{
    /// <summary>The store's own files are damaged or could not be read.</summary>
    FilesUnreadable,

    /// <summary>The integration did not answer in time.</summary>
    TimedOut,

    /// <summary>The integration failed in a way nobody foresaw. The log has the details.</summary>
    Error,
}

/// <summary>How the refresh of one source went. No failure means its installed games are in the library.</summary>
public sealed record RefreshResult(string Source, RefreshFailure? Failure)
{
    /// <summary>
    /// The names of the games that can be played from now on: new to the library, or installed again. In their order, and
    /// without the hidden ones, as in <see cref="Gone"/>.
    /// </summary>
    public IReadOnlyList<string> Came { get; init; } = [];

    /// <summary>The names of the games that are no longer installed, as of this refresh.</summary>
    public IReadOnlyList<string> Gone { get; init; } = [];
}

/// <summary>Why the folder named on the command line is not used for the launcher's data.</summary>
public enum DataFolderRefusal
{
    /// <summary>The switch came without a path.</summary>
    NoPath,

    /// <summary>Not a full path on a drive: a relative path, or a network or device path.</summary>
    NotAFullPath,

    /// <summary>The launcher's own data folder, or a folder inside it.</summary>
    InsideOwnFolder,
}

/// <summary>The folder the launcher keeps its data in, or the reason the one asked for was refused.</summary>
public sealed record DataFolderChoice(string? Folder, DataFolderRefusal? Refusal);

/// <summary>A game as its integration found it: installed, and known by the store's own key for it.</summary>
/// <param name="Cover">Where the store has the game's cover; null when the integration cannot say.</param>
sealed record FoundGame(string Key, string Name, string InstallFolder, CoverSource? Cover = null);

/// <summary>What an integration found when it looked.</summary>
/// <param name="Installed">The games of its source that are installed right now.</param>
/// <param name="Unsure">
/// The folders it could not see into this time: a known game that was not found, and whose install folder is one of
/// these or lies inside one, keeps the state it had. Null when it could not look at all: then no game of its source
/// changes state. Anywhere else, a known game that was not found is no longer installed.
/// </param>
/// <param name="Played">What the store recorded as played; null when that could not be read this time.</param>
/// <param name="Facts">
/// What the store's own files say of its games, by the store's key: of every game they speak of, installed or not.
/// Null when they could not be read this time.
/// </param>
sealed record Findings(
    IReadOnlyList<FoundGame> Installed, IReadOnlyList<string>? Unsure, PlayRecord? Played = null,
    IReadOnlyDictionary<string, GameFacts>? Facts = null);

/// <summary>
/// What a store recorded as played by its player, as of when it last wrote that down: per game, by the store's key,
/// the minutes and when it was last played. A game it has no entry for was never played there.
/// </summary>
sealed record PlayRecord(IReadOnlyDictionary<string, (uint Minutes, DateTimeOffset? LastPlayed)> Games, DateTimeOffset AsOf);

/// <summary>
/// What a store's own files say of a game (D8): the names of its developers, ", "-joined, the day of its release as the
/// store shows it, and its genres, as RAWG has them. What they do not say is null, or no genres.
/// </summary>
sealed record GameFacts(string? Developer, DateOnly? Released, IReadOnlyList<Genre> Genres);

/// <summary>
/// Where a store has the cover of a game: a file the store keeps on this machine, which need not be there, and the
/// same picture on the network.
/// </summary>
sealed record CoverSource(string File, Uri Address);

/// <summary>
/// The internal contract of a store integration: say which games of your source are installed right now, and where
/// you could not look. The
/// library asks on a background thread and behind an error boundary, so an integration may throw and may be slow;
/// either costs only its own source's refresh. Integrations are built in: this is not a plugin interface.
/// </summary>
interface IIntegration
{
    /// <summary>The source of its games, as stored with them: the store's name.</summary>
    string Source { get; }

    /// <param name="note">Writes a line to the launcher's log: what was skipped, and why.</param>
    Findings FindGames(Action<string> note);
}

/// <summary>The library was written by a newer version of the launcher. It is left untouched.</summary>
public sealed class LibraryTooNewException(long found, int supported)
    : Exception($"The library has schema version {found}; this version of the launcher supports up to {supported}.");

/// <summary>
/// The library could not be opened: its file is damaged, or the disk refused. Nothing was deleted, rewritten or
/// repaired. The reason is the inner exception, and is also in the log of the day in <see cref="LogFolder"/>.
/// </summary>
public sealed class LibraryUnreadableException(string logFolder, Exception reason)
    : Exception("The library could not be opened.", reason)
{
    public string LogFolder { get; } = logFolder;
}

/// <summary>Everything the launcher knows about. The only entry point into Core.</summary>
public sealed partial class Library : IDisposable
{
    // Forward-only: append a migration, never edit one. A database's user_version is the number already applied.
    // Visible to the tests, which build a library of an earlier version from the first of these.
    internal static readonly string[] Migrations =
    [
        """
        CREATE TABLE games (
            id INTEGER PRIMARY KEY,
            source TEXT NOT NULL,
            source_key TEXT NOT NULL,
            name TEXT NOT NULL,
            executable TEXT,
            UNIQUE (source, source_key)
        ) STRICT
        """,
        // Times are Unix milliseconds.
        """
        CREATE TABLE sessions (
            id INTEGER PRIMARY KEY,
            game_id INTEGER NOT NULL REFERENCES games (id) ON DELETE CASCADE,
            started INTEGER NOT NULL,
            last_seen INTEGER NOT NULL,
            closed INTEGER NOT NULL DEFAULT 0
        ) STRICT;
        CREATE INDEX sessions_game ON sessions (game_id)
        """,
        // For the games an integration finds. A manual game has no install folder and is always installed.
        """
        ALTER TABLE games ADD COLUMN install_folder TEXT;
        ALTER TABLE games ADD COLUMN installed INTEGER NOT NULL DEFAULT 1
        """,
        // A cover is a file in the covers folder, kept here by its name alone.
        """
        ALTER TABLE games ADD COLUMN cover TEXT;
        ALTER TABLE games ADD COLUMN cover_is_icon INTEGER NOT NULL DEFAULT 0
        """,
        // What the player set. A setting that was never touched, or was put back, has no row.
        """
        CREATE TABLE settings (
            key TEXT PRIMARY KEY,
            value TEXT NOT NULL
        ) STRICT
        """,
        // What the player set on a game. Nothing a refresh writes touches these.
        """
        ALTER TABLE games ADD COLUMN favorite INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE games ADD COLUMN hidden INTEGER NOT NULL DEFAULT 0
        """,
        // How a manual game is started. No working folder means the executable's.
        """
        ALTER TABLE games ADD COLUMN arguments TEXT;
        ALTER TABLE games ADD COLUMN working_folder TEXT
        """,
        // What the store had recorded as played, taken once: milliseconds, less what the launcher's own sessions had
        // already added to the store's count, and when it was last played. No time: not imported yet.
        """
        ALTER TABLE games ADD COLUMN imported_time INTEGER;
        ALTER TABLE games ADD COLUMN imported_last_played INTEGER
        """,
        // What the online sources found (Library.Online.cs); UndoSchema9 takes it out again for an earlier launcher.
        // Frozen like the others since 2026-12-19, when the launcher was installed for the author's real library.
        """
        -- Where a cover came from: SteamGridDB's alone gives way when the link changes or the store's own cover arrives.
        ALTER TABLE games ADD COLUMN cover_from_sgdb INTEGER NOT NULL DEFAULT 0;
        CREATE TABLE online (
            game_id INTEGER PRIMARY KEY REFERENCES games (id) ON DELETE CASCADE,
            -- bookkeeping
            generation INTEGER NOT NULL DEFAULT 0,        -- bumped by Link, Unlink, Refresh data: older work is not written
            failed_runs INTEGER NOT NULL DEFAULT 0,       -- orders the retry queue only; 0 again on a success or new generation
            -- link data (RAWG), for games added by hand: cleared together by ClearLinkData. A Steam game has no link: its
            -- developer and released are Steam's own (C14), and the rest stays null
            link_rule TEXT,      -- null: not asked; pass: 'exact' | 'first' | 'none'; player: 'player' | 'unlinked'
            rawg_id INTEGER,
            rawg_name TEXT,                               -- the entry's name there
            summary TEXT,                                 -- RAWG's description as plain text, English
            developer TEXT,                               -- the developers' names, ", "-joined
            released INTEGER,                             -- the day of the release: its midnight in UTC, Unix seconds (N10)
            -- art data (SteamGridDB): link data for games added by hand; by app id, and kept, for Steam games (C11)
            sgdb_id INTEGER,                              -- SteamGridDB's game id, once found by name
            sgdb_cover_asked INTEGER NOT NULL DEFAULT 0,  -- the cover slot was settled: filled, not needed, or none to have
            sgdb_hero TEXT                                -- file in heroes/; '' SteamGridDB has none; null not asked
        ) STRICT;
        -- Store data: belongs to the Steam game's own app id, kept across link changes (C3). No row: not asked.
        CREATE TABLE steam_descriptions (
            game_id INTEGER NOT NULL REFERENCES games (id) ON DELETE CASCADE,
            language TEXT NOT NULL,                       -- 'english' | 'russian', the store's own names
            text TEXT NOT NULL,                           -- '' the store has none
            PRIMARY KEY (game_id, language)
        ) STRICT, WITHOUT ROWID;
        CREATE TABLE genres (
            id INTEGER PRIMARY KEY,                       -- RAWG's genre id; Steam's genres are mapped onto them (C16)
            name TEXT NOT NULL                            -- RAWG's English name, shown when no translation exists
        ) STRICT;
        CREATE TABLE game_genres (
            genre_id INTEGER NOT NULL REFERENCES genres (id),
            game_id INTEGER NOT NULL REFERENCES games (id) ON DELETE CASCADE,
            PRIMARY KEY (genre_id, game_id)
        ) STRICT, WITHOUT ROWID;
        CREATE INDEX game_genres_game ON game_genres (game_id)
        """,
    ];

    // How often an open session's last-seen time is written: a crash loses at most this much of it.
    static readonly TimeSpan LastSeenInterval = TimeSpan.FromSeconds(60);

    // Provisional, until checked against real games. How long a game that Steam was asked to run has to show a
    // process from its install folder before it is said to be late, and how long it may then be without one before its
    // session ends: a game's own launcher exits before the game it started is up.
    internal static readonly TimeSpan SteamWait = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan SteamGrace = TimeSpan.FromSeconds(10);

    // How often the running processes are looked at for a game that Steam was asked to run. A session's start
    // and end are each noticed up to this much late, which evens out in its length.
    static readonly TimeSpan ProcessCheckInterval = TimeSpan.FromSeconds(5);

    // How often they are looked at for a game that is late: it may open in an hour, when Steam has updated it, or never.
    static readonly TimeSpan LateCheckInterval = TimeSpan.FromSeconds(30);

    // Provisional: how long a refresh waits for one integration.
    internal static readonly TimeSpan IntegrationTimeout = TimeSpan.FromSeconds(30);

    // How many covers are read or downloaded at the same time.
    const int CoversAtOnce = 4;

    /// <summary>How many log files are kept. Writing one more deletes the oldest.</summary>
    public const int LogFilesKept = 10;

    // An empty file in the data folder, and not a row in the database: a crash must be recordable when the
    // database is the thing that failed.
    const string CrashMarker = "crashed";

    // ponytail: one connection behind one lock, held for every use of _db: timers and process exits arrive on
    // other threads. Give readers their own connection if a query ever has to wait noticeably.
    // Visible to the tests, which hold it to show that the online sources start without waiting for it.
    internal readonly Lock _gate = new();
    readonly SqliteConnection _db;
    readonly IProcessAdapter _processes;
    readonly TimeProvider _time;
    readonly Func<Uri, Task<byte[]>> _fetchCover;
    readonly string _covers; // the folder of the cover files
    readonly string? _steamFolderGiven; // what Open was told detection finds; null to ask the registry
    // The games launched from here, by their ids, until they have exited. One that is late is not running, and stays here
    // all the same: it is still looked for.
    readonly Dictionary<long, Run> _runs = [];
    HashSet<string> _missing = []; // the executables of games added by hand that were not there when last looked for
    readonly HashSet<long> _awaitingCover = []; // the games whose cover is being read or downloaded right now
    readonly string _heroes; // the folder of the hero art downloaded
    // The downloads of hero art and descriptions under way, and those that failed in this run: Steam's hero art by the
    // game's key, SteamGridDB's by "game-" and the game's id, a description by its language and the game's id. A failure
    // is true when it was Steam's CDN saying that it has no such picture. And the searches of RAWG under way for the link
    // dialog, by "search-" and the name: none of those is remembered.
    readonly Dictionary<string, Task> _downloads = [];
    readonly Dictionary<string, bool> _failedDownloads = [];
    bool _disposed;

    // One launch of a game.
    sealed class Run(string name)
    {
        public string Name { get; } = name;
        public RunState State { get; set; } = RunState.Starting;
        public ITimer? Timer { get; set; } // looks for the game's processes, or writes its session's last-seen time
    }

    Library(
        string dataFolder, IProcessAdapter processes, TimeProvider time, string? steamFolder,
        Func<Uri, Task<byte[]>> fetchCover, HttpMessageHandler? web)
    {
        _processes = processes;
        _time = time;
        _fetchCover = fetchCover;
        Online = new(time, web);
        _steamFolderGiven = steamFolder;
        // Asked at each refresh, so that a new setting counts from the next one. A library that was closed
        // meanwhile has no Steam.
        Integrations = [new SteamIntegration(() => { lock (_gate) return _disposed ? null : SteamFolder; })];
        LogFolder = LogFolderIn(dataFolder);
        _covers = Path.Combine(dataFolder, "covers");
        _heroes = Path.Combine(dataFolder, "heroes");
        Directory.CreateDirectory(dataFolder);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataFolder, "library.db"),
            Pooling = false, // a pooled connection would keep the file open after Dispose
            ForeignKeys = true,
        }.ToString());
        _db.Open();
        try
        {
            Migrate(dataFolder);
            // A session still open here was cut short by a crash or by closing the launcher: it ends at its
            // last-seen time.
            var cutShort = Execute("UPDATE sessions SET closed = 1 WHERE closed = 0");

            // Taken down only now, so that an open that fails leaves the crash for the next one to report.
            var marker = Path.Combine(dataFolder, CrashMarker);
            PreviousRunCrashed = File.Exists(marker);
            File.Delete(marker);

            Note($"Library opened: schema version {Migrations.Length}, {cutShort} session(s) left open by the " +
                $"previous run, crash recorded since the last open: {PreviousRunCrashed}.");
        }
        catch
        {
            _db.Dispose();
            throw;
        }
    }

    /// <summary>Where the launcher keeps its data when the command line names no other folder.</summary>
    public static string OwnDataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameLauncher");

    /// <summary>
    /// Where the hidden benchmark switches keep the libraries they generate and the figures they measure: a folder
    /// of their own in the temporary folder, never the player's.
    /// </summary>
    public static string BenchmarkFolder { get; } = Path.Combine(Path.GetTempPath(), "GameLauncher.Benchmark");

    /// <summary>
    /// The data folder of a launcher started with these command-line arguments: its own, unless
    /// "--data-folder &lt;path&gt;" names another. The library, the logs, the covers and the crash marker then all
    /// live in that one, which is created when missing. The switch is offered nowhere in the interface: it exists
    /// to keep checks and experiments away from the player's library. So it takes a full path on a drive, and never
    /// the launcher's own folder or one inside it. The benchmark switches, "--benchmark" and "--benchmark-steam",
    /// each have a folder of their own in <see cref="BenchmarkFolder"/>, and "--data-folder" goes unheard beside
    /// them. Nothing is read or created here.
    /// </summary>
    public static DataFolderChoice ChooseDataFolder(string[] arguments)
    {
        string path;
        if (arguments.FirstOrDefault(argument => argument is "--benchmark" or "--benchmark-steam") is { } benchmark)
        {
            path = Path.Combine(BenchmarkFolder, benchmark[2..]);
        }
        else
        {
            var at = Array.IndexOf(arguments, "--data-folder");
            if (at < 0) return new(OwnDataFolder, null);
            if (at == arguments.Length - 1) return new(null, DataFolderRefusal.NoPath);
            path = arguments[at + 1];
        }

        // A letter, a colon and a separator. Anything else is relative to a place that depends on how the launcher
        // was started, or is a network or device path, which may be the own folder by another name.
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/'))
            return new(null, DataFolderRefusal.NotAFullPath);

        // ponytail: compared as text. A junction or a short name ("GAMELA~1") leading into the own folder is not
        // seen; compare the final paths of open handles if that ever has to hold.
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var inside = (folder + Path.DirectorySeparatorChar).StartsWith(
            OwnDataFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        return inside ? new(null, DataFolderRefusal.InsideOwnFolder) : new(folder, null);
    }

    /// <summary>Opens the library stored in <paramref name="dataFolder"/>, creating it when missing.</summary>
    /// <param name="steamFolder">
    /// The folder Steam is detected in. Null, as the launcher passes it, means: ask the registry. A folder without
    /// Steam in it means there is no Steam. <see cref="SteamFolderOverride"/> goes before either.
    /// </param>
    /// <param name="fetchCover">
    /// Gets the bytes at a network address, for a Steam game's cover or hero art that is not on this machine. Null, as
    /// the launcher passes it, means: over HTTPS from Steam's public image CDN, and from nowhere else.
    /// </param>
    /// <param name="web">
    /// What the requests to the online sources (SteamGridDB, RAWG and the Steam store) are sent through, in place of
    /// the network: for the tests. Null, as the launcher passes it, means the network itself, through one client per
    /// service, made at that service's first request, which follows no redirection and keeps no cookie. Nothing is
    /// sent to a source without its key, but to the Steam store, which needs none.
    /// </param>
    /// <exception cref="LibraryTooNewException">The library was written by a newer version of the launcher.</exception>
    /// <exception cref="LibraryUnreadableException">The library file is damaged, or the disk refused.</exception>
    public static Library Open(
        string dataFolder, IProcessAdapter? processes = null, TimeProvider? time = null, string? steamFolder = null,
        Func<Uri, Task<byte[]>>? fetchCover = null, HttpMessageHandler? web = null)
    {
        time ??= TimeProvider.System;
        try
        {
            return new(dataFolder, processes ?? new WindowsProcesses(), time, steamFolder, fetchCover ?? SteamCdn.Fetch,
                web);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            // A refusal with a reason, not a crash: the file stays as it is for the player to rescue or remove.
            var logFolder = LogFolderIn(dataFolder);
            Log.Line(logFolder, time.GetLocalNow(), $"Could not open the library: {e}");
            throw new LibraryUnreadableException(logFolder, e);
        }
    }

    /// <summary>
    /// Writes <paramref name="exception"/> to a crash log under <paramref name="dataFolder"/> and sets the marker
    /// that the next <see cref="Open"/> reports. Needs no open library and does not fail when the files cannot
    /// be written: it is called while the launcher is already going down.
    /// </summary>
    public static void RecordCrash(string dataFolder, Exception exception, TimeProvider? time = null)
    {
        Log.Crash(LogFolderIn(dataFolder), (time ?? TimeProvider.System).GetLocalNow(), exception);
        try
        {
            File.WriteAllBytes(Path.Combine(dataFolder, CrashMarker), []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nobody is left to tell.
        }
    }

    /// <summary>The folder of the launcher's log files, crash logs included.</summary>
    public string LogFolder { get; }

    /// <summary>
    /// True when a crash was recorded since the library was last opened. Each crash is reported by one open only.
    /// </summary>
    public bool PreviousRunCrashed { get; }

    /// <summary>
    /// The folder the player says Steam is in, for an installation that is not detected or is not the one meant;
    /// null, as it is until set, to go by <see cref="DetectedSteamFolder"/>. Kept in the library. The next refresh
    /// asks the folder then in force: setting this starts none, and takes no game out of the library.
    /// </summary>
    public string? SteamFolderOverride
    {
        get { lock (_gate) return Setting("steam_folder"); }
        set
        {
            lock (_gate) Set("steam_folder", value);
            Note(value is null ? "Setting: Steam is looked for where it is detected." : $"Setting: Steam is looked for in \"{value}\".");
        }
    }

    /// <summary>The folder Windows says Steam is installed in; null when it knows of none.</summary>
    public string? DetectedSteamFolder => _steamFolderGiven ?? SteamIntegration.FromRegistry();

    /// <summary>
    /// Whether Steam is in <see cref="SteamFolder"/>. False also when there is no folder to ask. A refresh of a
    /// folder without Steam succeeds and finds nothing, so this is the only way to tell "no Steam there" from
    /// "Steam with no games".
    /// </summary>
    public bool SteamFound
    {
        get { lock (_gate) return SteamIntegration.IsIn(SteamFolder); }
    }

    /// <summary>
    /// The folder a refresh looks for Steam in now: <see cref="SteamFolderOverride"/>, else
    /// <see cref="DetectedSteamFolder"/>; null when there is neither.
    /// </summary>
    public string? SteamFolder
    {
        get { lock (_gate) return Setting("steam_folder") ?? DetectedSteamFolder; }
    }

    /// <summary>
    /// The language the player chose for the interface. Kept in the library, for the interface to read when it
    /// starts: Core has no texts of its own.
    /// </summary>
    public InterfaceLanguage InterfaceLanguage
    {
        get
        {
            lock (_gate)
            {
                return Enum.TryParse<InterfaceLanguage>(Setting("language"), out var language) && Enum.IsDefined(language)
                    ? language
                    : InterfaceLanguage.System;
            }
        }
        set
        {
            lock (_gate) Set("language", value == InterfaceLanguage.System ? null : value.ToString());
            Note($"Setting: the interface language is {value}.");
        }
    }

    // How the player last had the library shown, for the interface to read when it starts. None of it is in the log.

    /// <summary>The order the player last chose; by name until they choose one.</summary>
    public SortOrder Sort
    {
        get
        {
            lock (_gate)
                return Enum.TryParse<SortOrder>(Setting("sort"), out var sort) && Enum.IsDefined(sort) ? sort : SortOrder.Name;
        }
        set { lock (_gate) Set("sort", value == SortOrder.Name ? null : value.ToString()); }
    }

    /// <summary>Whether the games that are not installed were shown, too.</summary>
    public bool ShowNotInstalled
    {
        get { lock (_gate) return Setting("show_not_installed") is not null; }
        set { lock (_gate) Set("show_not_installed", value ? "yes" : null); }
    }

    /// <summary>Where the window was when it was last closed; null before that.</summary>
    public WindowPlace? WindowPlace
    {
        get
        {
            try
            {
                lock (_gate)
                    return JsonSerializer.Deserialize<WindowPlace?>(Setting("window") ?? "null") is { } place
                        && place.Right > place.Left && place.Bottom > place.Top ? place : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
        set { lock (_gate) Set("window", value is null ? null : JsonSerializer.Serialize(value)); }
    }

    /// <summary>
    /// Raised after a session ends and the times of its game have changed, after a refresh that added or changed
    /// games, and each time a cover has arrived: one of a game a refresh found, or one from SteamGridDB. What the online
    /// sources find, or a store's own files say, that no tile shows (a description, genres, a developer, a release date, a
    /// link, hero art) does not raise it, so that it costs the library no new look: <see cref="OnlineDataChanged"/> tells
    /// of that. May come from any thread.
    /// </summary>
    public event Action? Changed;

    // The integrations a refresh asks. Visible to the tests for the one case no folder tree can stand in for: an
    // integration that is too slow.
    internal List<IIntegration> Integrations { get; }

    // The order of names: every alphabet in its own order, a capital next to its small letter, and digits as the
    // number they spell. The same on every machine, whatever its language.
    static readonly StringComparer ByName = StringComparer.Create(
        CultureInfo.InvariantCulture, CompareOptions.NumericOrdering);

    /// <summary>Whether the library has no game at all: none that is hidden or not installed either.</summary>
    public bool IsEmpty
    {
        get { lock (_gate) return Scalar("SELECT 1 FROM games LIMIT 1") is null; }
    }

    /// <summary>
    /// Where there are games when <see cref="GetGames"/>, asked the same, finds none: the wider looks that find some, the
    /// least wide first, each with a game that none before it has. Only for a search is there one past the view, at the
    /// whole library. There is none at all when the view has no games, or when nothing matches the search. A hidden game
    /// is in the hidden view and nowhere else, so a look from any other view does not tell of it.
    /// </summary>
    public IReadOnlyList<WiderLook> GetWiderLooks(string search, bool includeNotInstalled, View view, long? genre)
    {
        var typed = new NameSearch(search);
        typed = MeantInOtherLayout(typed) ?? typed;
        var looks = new List<WiderLook>();
        var found = new HashSet<long>();
        if (genre is not null) Look(Widening.AllGenres, includeNotInstalled, view, null);
        if (!includeNotInstalled) Look(Widening.NotInstalled, true, view, genre);
        if (genre is not null && looks.Count == 0) Look(Widening.AllGenres, true, view, null);
        if (search.Trim() != "" && view != View.All && !Look(Widening.WholeLibrary, includeNotInstalled, View.All, null))
            Look(Widening.WholeLibrary, true, View.All, null);
        return looks;

        bool Look(Widening by, bool all, View there, long? ofGenre)
        {
            var games = GetLook(typed, SortOrder.Name, all, there, ofGenre).Games;
            if (games.All(game => found.Contains(game.Id))) return false;
            found.UnionWith(games.Select(game => game.Id));
            looks.Add(new(by, games.Count, all, there, ofGenre));
            return true;
        }
    }

    /// <summary>
    /// The games of <paramref name="view"/> that <paramref name="search"/> finds by name (<see cref="NameSearch"/>), the
    /// names nearest to it first, and those as near in the order asked for (the recent view has its own). What no name in
    /// the library has is taken for the same keys with the other layout on. An empty search, or one of nothing but spaces,
    /// is every game. Games that are not installed are left out unless <paramref name="includeNotInstalled"/> asks for
    /// them. With a <paramref name="genre"/>, by its id, only the games of that genre.
    /// </summary>
    public IReadOnlyList<Game> GetGames(
        string search = "", SortOrder sort = SortOrder.Name, bool includeNotInstalled = false, View view = View.All,
        long? genre = null) => GetLook(search, sort, includeNotInstalled, view, genre).Games;

    /// <summary><see cref="GetGames"/>, and how many games the same look leaves out.</summary>
    public Look GetLook(
        string search = "", SortOrder sort = SortOrder.Name, bool includeNotInstalled = false, View view = View.All,
        long? genre = null)
    {
        var typed = new NameSearch(search);
        var look = GetLook(typed, sort, includeNotInstalled, view, genre);
        return look.Games.Count == 0 && MeantInOtherLayout(typed) is { } other
            ? GetLook(other, sort, includeNotInstalled, view, genre) : look;
    }

    // The search in the other layout, if no name in the whole library has it as it was typed: asked of the view alone, the
    // same text would mean one thing in one view and another in the next.
    NameSearch? MeantInOtherLayout(NameSearch typed)
    {
        if (typed.InOtherLayout() is not { } other) return null;
        lock (_gate)
        {
            using var command = Command("SELECT name FROM games");
            using var reader = command.ExecuteReader();
            while (reader.Read())
                if (typed.Nearness(reader.GetString(0)) is not null) return null;
        }
        return other;
    }

    Look GetLook(NameSearch typed, SortOrder sort, bool includeNotInstalled, View view, long? genre)
    {
        if (view == View.Recent) sort = SortOrder.LastPlayed;
        var games = new List<(Game Game, int Nearness)>();
        var (inView, notInstalled) = (0, 0);
        lock (_gate)
        {
            // Those that are not installed are read whether they are asked for or not, to be counted.
            using var command = Command(GamesQuery(byGenre: genre is not null), Asked(all: true));
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var shown = includeNotInstalled || reader.GetBoolean(6);
                if (shown) inView++;
                // Searched and sorted here and not by SQLite, whose LIKE, lower() and NOCASE know the case of
                // ASCII letters only: "ведьмак" would not find "ВЕДЬМАК".
                if (typed.Nearness(reader.GetString(1)) is not { } nearness) continue;
                if (shown) games.Add((GameFrom(reader), nearness));
                else notInstalled++;
            }
            // With a genre only its games were read.
            if (genre is not null)
                inView = Convert.ToInt32(Scalar(
                    $"SELECT COUNT(*) FROM ({GamesQuery(byGenre: false)})", Asked(includeNotInstalled)));
        }

        // No two games compare as equal, so the order is the same every time it is asked for.
        games.Sort((x, y) =>
        {
            if (x.Nearness != y.Nearness) return x.Nearness.CompareTo(y.Nearness);
            var (a, b) = (x.Game, y.Game);
            var order = sort switch
            {
                SortOrder.LastPlayed => Nullable.Compare(b.LastPlayed, a.LastPlayed), // never played is less than any time
                SortOrder.TimePlayed => b.TimePlayed.CompareTo(a.TimePlayed),
                _ => 0,
            };
            if (order == 0) order = ByName.Compare(a.Name, b.Name);
            return order != 0 ? order : a.Id.CompareTo(b.Id);
        });
        return new([.. games.Select(found => found.Game)], inView, notInstalled);

        // A source's view is named as its games' source is stored: "Steam", "Manual".
        (string, object)[] Asked(bool all) =>
        [
            ("$all", all), ("$hidden", view == View.Hidden), ("$favorites", view == View.Favorites),
            ("$recent", view == View.Recent),
            ("$source", view is View.Steam or View.Manual ? view.ToString() : DBNull.Value),
            ("$genre", (object?)genre ?? DBNull.Value),
        ];
    }

    // The columns a game is read from, for GameFrom; the caller adds the conditions and "GROUP BY g.id".
    const string GameRows =
        """
        SELECT g.id, g.name, COALESCE(g.imported_time, 0) + COALESCE(SUM(s.last_seen - s.started), 0),
               NULLIF(MAX(COALESCE(MAX(s.started), 0), COALESCE(g.imported_last_played, 0)), 0), g.cover, g.cover_is_icon,
               g.installed, g.favorite, g.hidden, g.source = 'Manual', g.executable, g.arguments, g.working_folder
        FROM games g LEFT JOIN sessions s ON s.game_id = g.id

        """;

    // The query of GetLook. A genre adds one condition, which looks each game up in game_genres by the whole of its
    // key, genre and game (D3); without one, game_genres is not read at all. Visible to the tests, which look at how
    // SQLite runs it (S8).
    internal static string GamesQuery(bool byGenre) =>
        GameRows +
        """
        WHERE (g.installed = 1 OR $all) AND g.hidden = $hidden AND (g.favorite = 1 OR NOT $favorites)
          AND (g.source = $source OR $source IS NULL)

        """ +
        (byGenre
            ? """
                AND EXISTS (SELECT 1 FROM game_genres gg WHERE gg.genre_id = $genre AND gg.game_id = g.id)

              """
            : "") +
        """
        GROUP BY g.id
        HAVING MAX(s.started) IS NOT NULL OR g.imported_last_played IS NOT NULL OR NOT $recent
        """;

    Game GameFrom(SqliteDataReader row) => new(
        row.GetInt64(0),
        row.GetString(1),
        TimeSpan.FromMilliseconds(row.GetInt64(2)),
        row.IsDBNull(3) ? null : DateTimeOffset.FromUnixTimeMilliseconds(row.GetInt64(3)),
        row.IsDBNull(4) ? null : Path.Combine(_covers, row.GetString(4)),
        row.GetBoolean(5),
        row.GetBoolean(6),
        row.GetBoolean(7),
        row.GetBoolean(8),
        row.GetBoolean(9) ? new(row.GetString(10), row[11] as string ?? "", row[12] as string) : null,
        _runs.GetValueOrDefault(row.GetInt64(0))?.State ?? RunState.NotRunning,
        _missing.Count > 0 && row[10] is string executable && _missing.Contains(executable));

    /// <summary>When <paramref name="game"/> was played from here, by the calendar of where the player is.</summary>
    /// <param name="weekStarts">The day a week begins on there.</param>
    public PlayHistory GetHistory(Game game, DayOfWeek weekStarts)
    {
        var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
        var since = today.AddDays(-((today.DayOfWeek - weekStarts + 7) % 7) - 7 * 11);
        // Where each week begins, and the last one ends, as sessions have their times.
        long[] edges = [.. Enumerable.Range(0, 13).Select(week =>
        {
            var midnight = since.AddDays(7 * week).ToDateTime(TimeOnly.MinValue);
            return new DateTimeOffset(midnight, _time.LocalTimeZone.GetUtcOffset(midnight)).ToUnixTimeMilliseconds();
        })];
        var weeks = new long[12];
        TimeSpan? last = null;
        lock (_gate)
        {
            using var command = Command("SELECT started, last_seen, closed FROM sessions WHERE game_id = $id", ("$id", game.Id));
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var (started, seen) = (reader.GetInt64(0), reader.GetInt64(1));
                for (var week = 0; week < weeks.Length; week++)
                    weeks[week] += Math.Max(0, Math.Min(seen, edges[week + 1]) - Math.Max(started, edges[week]));
                if (reader.GetBoolean(2) && started == game.LastPlayed?.ToUnixTimeMilliseconds())
                    last = TimeSpan.FromMilliseconds(seen - started);
            }
        }
        return new(since, [.. weeks.Select(time => TimeSpan.FromMilliseconds(time))], last);
    }

    // Callers hold _gate.
    Game Find(long id)
    {
        using var command = Command(GameRows + "WHERE g.id = $id GROUP BY g.id", ("$id", id));
        using var reader = command.ExecuteReader();
        reader.Read();
        return GameFrom(reader);
    }

    /// <summary>
    /// Adds a game by its executable. Its cover is <paramref name="coverImage"/>, copied into the data folder; or,
    /// with no image or one that cannot be shown, the icon of the executable; or, with no icon either, nothing.
    /// A cover that could not be made never keeps the game from being added: the log says why. Once the online sources
    /// are started, they are then asked about it by its name, in the background: RAWG, and SteamGridDB for a cover if it
    /// has none yet or an icon.
    /// </summary>
    /// <param name="arguments">Handed to the game at each launch exactly as given.</param>
    /// <param name="workingFolder">
    /// A full path to the folder the game is started in; null or empty for the folder of its executable.
    /// </param>
    public ManualGameResult AddManualGame(
        string executablePath, string name, string? coverImage = null, string arguments = "", string? workingFolder = null)
    {
        if (Tidy(ref name, ref workingFolder) is { } refused) return new(null, refused);
        // The source key is the path as Windows compares it: absolute and case-insensitive (SQLite's NOCASE
        // folds ASCII only).
        var path = Path.GetFullPath(executablePath);
        long added;
        lock (_gate)
        {
            var id = Scalar(
                """
                INSERT INTO games (source, source_key, name, executable, arguments, working_folder)
                VALUES ('Manual', $key, $name, $path, $arguments, $folder)
                ON CONFLICT (source, source_key) DO NOTHING
                RETURNING id
                """,
                ("$key", path.ToUpperInvariant()), ("$name", name), ("$path", path), ("$arguments", arguments),
                ("$folder", (object?)workingFolder ?? DBNull.Value));
            if (id is null) return new(null, ManualGameFailure.AlreadyInLibrary);
            added = (long)id;
        }

        // Outside the lock: decoding a large picture takes a moment, and running games write their sessions.
        var (cover, isIcon) = SaveCover(added, name, path, coverImage);
        NoLongerMissing(path);
        string? unused = null;
        ManualGameResult result;
        lock (_gate)
        {
            // A pass that runs may have given the new game a cover from SteamGridDB already: the picture the player
            // gave takes its place, and an icon gives way to it (R1).
            if (cover is not null)
                (_, unused) = PutCover(added, cover, isIcon, fromSgdb: false, when: isIcon ? "cover IS NULL" : "TRUE");
            result = new(Find(added), null);
        }
        if (unused is not null) DeleteCover(unused);
        // Only now, with its cover written, are the online sources asked about it (R1), once they are started.
        AskOnlineAgain();
        return result;
    }

    /// <summary>
    /// Changes a game added by hand: what <see cref="AddManualGame"/> takes, given anew. The game stays the same
    /// game: its time played, its flags and its sessions stay, and a session that is running goes on. A new
    /// executable is used from the next launch on, and is what makes the game a duplicate from now on. A working folder
    /// given as it is saved is not looked for again: one that has gone since does not stop the other details being
    /// changed, and launching says it is missing. With a new name, the online sources are asked again about a game they
    /// had nothing on.
    /// </summary>
    /// <param name="coverImage">
    /// The picture to be the cover: the <see cref="Game.Cover"/> of <paramref name="game"/> to keep it, another picture
    /// to copy into the data folder in its place, or null for the icon of the executable. Null changes nothing for a
    /// <paramref name="game"/> that has the icon, or no cover, already: what it has by now stays, a cover that arrived
    /// since <paramref name="game"/> was read included, and the icon is read again only when the executable changed.
    /// </param>
    /// <exception cref="InvalidOperationException">The game was not added by hand, or is no longer in the library.</exception>
    public ManualGameResult EditManualGame(
        Game game, string executablePath, string name, string? coverImage, string arguments = "", string? workingFolder = null)
    {
        var path = Path.GetFullPath(executablePath);
        string executableWas, nameWas;
        string? coverWas;
        bool wasIcon;
        lock (_gate)
        {
            using (var command = Command(
                "SELECT executable, cover, cover_is_icon, working_folder, name FROM games WHERE id = $id AND source = 'Manual'",
                ("$id", game.Id)))
            using (var reader = command.ExecuteReader())
            {
                if (!reader.Read()) throw new InvalidOperationException($"\"{game.Name}\" is not a game added by hand.");
                (executableWas, coverWas, wasIcon, nameWas) =
                    (reader.GetString(0), reader[1] as string, reader.GetBoolean(2), reader.GetString(4));
                if (Tidy(ref name, ref workingFolder, kept: reader[3] as string) is { } refused) return new(null, refused);
            }
            if (Scalar("SELECT 1 FROM games WHERE source = 'Manual' AND source_key = $key AND id <> $id",
                    ("$key", path.ToUpperInvariant()), ("$id", game.Id)) is not null)
                return new(null, ManualGameFailure.AlreadyInLibrary);
        }

        // Whether the player changed the cover is told by the game as they saw it, not by its row: a cover that arrived
        // since then is not theirs to lose (R1). With no cover they are given null for it, as with the icon (N14).
        var changed = coverImage is null
            ? game is { Cover: not null, CoverIsIcon: false }
            : game.CoverIsIcon || coverImage != game.Cover;
        // The icon alone follows the executable, as does the want of one.
        var follows = !changed && (wasIcon || coverWas is null) &&
            !path.Equals(executableWas, StringComparison.OrdinalIgnoreCase);
        // Outside the lock, as when adding. A new cover is a new file, never the old one written over.
        var (cover, isIcon) = changed || follows ? SaveCover(game.Id, name, path, changed ? coverImage : null) : default;
        NoLongerMissing(path);
        bool written = false, asked = false;
        string? unused = null;
        lock (_gate)
        {
            using var transaction = _db.BeginTransaction();
            Execute(
                """
                UPDATE games SET source_key = $key, name = $name, executable = $path, arguments = $arguments,
                                 working_folder = $folder
                WHERE id = $id
                """,
                ("$key", path.ToUpperInvariant()), ("$name", name), ("$path", path), ("$arguments", arguments),
                ("$folder", (object?)workingFolder ?? DBNull.Value), ("$id", game.Id));
            if (changed || follows)
                (written, unused) = PutCover(game.Id, cover, isIcon, fromSgdb: false, when: changed ? "TRUE" : "cover IS $seen", coverWas);
            // Under a new name what was not found by the old one is looked for again. What was found stays, a wrong link
            // too: the player changes it on the game's page ("Not this game"). Nor does a link ever change the name (AC 22).
            asked = name != nameWas && AskByNewName(game.Id);
            transaction.Commit();
        }
        if (asked) AskOnlineAgain();
        if (unused is not null) DeleteCover(unused);
        // Not the arguments: a game may be handed a password that way.
        Note($"\"{game.Name}\" edited: now \"{name}\", {path}, working folder " +
            $"{workingFolder ?? "of the executable"}, cover {(written ? cover ?? "none" : "kept")}.");
        lock (_gate) return new(Find(game.Id), null);
    }

    // The executable the player has just given may be the one that was missing, put back in its place.
    void NoLongerMissing(string executable)
    {
        if (!File.Exists(executable)) return;
        lock (_gate) _missing.Remove(executable);
    }

    /// <summary>
    /// Takes a game added by hand out of the library, with its sessions, and its cover and hero art in the data folder.
    /// Nothing outside the data folder is touched: the game's files stay where they are. A game that is running is not
    /// removed, so that its session is neither cut off nor lost: false then, and nothing changes.
    /// </summary>
    /// <exception cref="InvalidOperationException">The game was not added by hand, or is no longer in the library.</exception>
    public bool RemoveManualGame(Game game)
    {
        ArtGame? row;
        lock (_gate)
        {
            row = ArtOf(game.Id);
            if (row is not { ByHand: true }) throw new InvalidOperationException($"\"{game.Name}\" is not a game added by hand.");
            if (_runs.ContainsKey(game.Id)) return false;
            // One statement, so one transaction: the sessions go with the game (ON DELETE CASCADE).
            Execute("DELETE FROM games WHERE id = $id", ("$id", game.Id));
            ForgetFailures(row); // the next game added may get its id
        }
        if (row.Cover is { } cover) DeleteCover(cover);
        if (row.Hero is { Length: > 0 } hero) DeletePicture(Path.Combine(_heroes, hero));
        Note($"\"{game.Name}\" was removed from the library, with its sessions and its pictures.");
        return true;
    }

    // Puts the name and the working folder as they are kept: without spaces around them, and no folder for an empty
    // one. Returns what makes them unusable, if anything does. The folder the game keeps is not looked for.
    static ManualGameFailure? Tidy(ref string name, ref string? workingFolder, string? kept = null)
    {
        name = name.Trim();
        workingFolder = string.IsNullOrWhiteSpace(workingFolder) ? null : workingFolder.Trim();
        if (name == "") return ManualGameFailure.NameMissing;
        // A relative path would be relative to wherever the launcher happens to be started from.
        if (workingFolder is not null && workingFolder != kept
            && !(Path.IsPathFullyQualified(workingFolder) && Directory.Exists(workingFolder)))
            return ManualGameFailure.WorkingFolderNotFound;
        return null;
    }

    /// <summary>
    /// Makes the game a favorite, or no longer one. The flag stays through every refresh, while the game is not
    /// installed, and when it is installed again.
    /// </summary>
    public void SetFavorite(Game game, bool favorite) => SetFavorite([game], favorite);

    /// <summary>Does for several games at once what <see cref="SetFavorite(Game, bool)"/> does for one.</summary>
    public void SetFavorite(IReadOnlyCollection<Game> games, bool favorite) => SetFlag(games, "favorite", favorite);

    /// <summary>
    /// Hides the game, which then shows in the hidden view only, or brings it back to the others. Kept as
    /// <see cref="SetFavorite(Game, bool)"/> keeps its flag.
    /// </summary>
    public void SetHidden(Game game, bool hidden) => SetHidden([game], hidden);

    /// <summary>Does for several games at once what <see cref="SetHidden(Game, bool)"/> does for one.</summary>
    public void SetHidden(IReadOnlyCollection<Game> games, bool hidden) => SetFlag(games, "hidden", hidden);

    // All of them in one transaction: a thousand are written about as fast as one.
    void SetFlag(IReadOnlyCollection<Game> games, string flag, bool on)
    {
        lock (_gate)
        {
            using var transaction = _db.BeginTransaction();
            foreach (var game in games) Execute($"UPDATE games SET {flag} = $on WHERE id = $id", ("$on", on), ("$id", game.Id));
            transaction.Commit();
        }
        Note($"{string.Join(", ", games.Select(game => $"\"{game.Name}\""))}: {flag} {(on ? "set" : "cleared")}.");
    }

    // Makes the cover file of a game added by hand and returns its name; null when the game is left without a
    // cover. The picture and the executable are files nobody vouches for: whatever is wrong with either costs
    // that cover and nothing else.
    // ponytail: the picture is kept as it was chosen, however large, and decoded at tile size every time its tile
    // comes into view. Store a copy scaled to the largest tile if big pictures ever slow the grid down.
    (string? File, bool IsIcon) SaveCover(long game, string name, string executable, string? image)
    {
        if (image is not null)
        {
            try
            {
                return (StoreCover(game, image, Pictures.Read(image)), false);
            }
            catch (Exception e)
            {
                NoteIfOpen($"The picture chosen as the cover of \"{name}\" was not used ({image}): {e.Message}");
            }
        }

        try
        {
            if (Pictures.LargestIcon(executable) is { } icon) return (StoreCover(game, ".ico", icon), true);
            NoteIfOpen($"\"{name}\" has no cover: its executable has no icon ({executable}).");
        }
        catch (Exception e)
        {
            NoteIfOpen($"\"{name}\" has no cover: the icon of its executable could not be read ({executable}): {e.Message}");
        }
        return (null, false);
    }

    // Callers hold _gate. A cover becomes its game's here and nowhere else, in one write with whether it is an icon and
    // whether SteamGridDB gave it, and only while `when` holds for the row as it is now: no writer takes away a cover it
    // has not seen (R1). No file: no cover. Says whether it was written, and which file no game has from now on, for the
    // caller to delete once it has let go of the lock: the one replaced, or the one given, if it was not written.
    (bool Written, string? Unused) PutCover(
        long game, string? file, bool isIcon, bool fromSgdb, string when, string? seen = null)
    {
        var replaced = Scalar("SELECT cover FROM games WHERE id = $id", ("$id", game)) as string;
        var written = Execute(
            $"UPDATE games SET cover = $cover, cover_is_icon = $icon, cover_from_sgdb = $sgdb WHERE id = $id AND ({when})",
            ("$cover", (object?)file ?? DBNull.Value), ("$icon", isIcon), ("$sgdb", fromSgdb), ("$id", game),
            ("$seen", (object?)seen ?? DBNull.Value)) > 0;
        return (written, written ? replaced : file);
    }

    // Writes a picture into the covers folder as the cover of this game and returns the file's name: the game's id
    // and a part never used before, since the interface keeps showing the picture it once read under a name. The
    // extension is that of where the picture came from, for whoever looks into the folder: Windows tells the format
    // by the content.
    string StoreCover(long game, string origin, byte[] picture)
    {
        var extension = Path.GetExtension(origin).ToLowerInvariant();
        if (!extension.Skip(1).All(char.IsAsciiLetterOrDigit)) extension = "";
        var file = $"{game}-{Guid.NewGuid():N}{extension}";
        Directory.CreateDirectory(_covers);
        File.WriteAllBytes(Path.Combine(_covers, file), picture);
        return file;
    }

    void DeleteCover(string file) => DeletePicture(Path.Combine(_covers, file));

    // A picture no game uses any more, with the colour the interface keeps beside a cover (CoverTint, "<cover>.tint").
    // One that cannot be deleted, as while a page still holds it open, stays behind, unused; the log says so.
    void DeletePicture(string path)
    {
        try
        {
            File.Delete(path);
            File.Delete(path + ".tint");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            NoteIfOpen($"The picture {Path.GetFileName(path)} is no longer used and could not be deleted: {e.Message}");
        }
    }

    /// <summary>
    /// Asks every integration which games it has installed now, and adds them to the library or brings them up to
    /// date. A game of the source that it no longer has installed is marked not installed; nothing is ever removed.
    /// Once in each game's life, at the first refresh that can read it, what the store recorded as played becomes
    /// the game's starting value. The genres, developer and release date that the store's own files have for its games,
    /// installed or not, are taken over every time. The asking happens in the background. An integration that fails or
    /// takes too long never makes this throw: it is reported for its source and logged, and everything already in the
    /// library stays as it was. The executables of the games added by hand are looked for too
    /// (<see cref="Game.FileMissing"/>).
    /// </summary>
    public async Task<IReadOnlyList<RefreshResult>> Refresh()
    {
        // Every integration is started, and its time limit set, before the first one is waited for.
        var results = Task.WhenAll(Integrations.Select(Ask));
        // A drive of the network may take longer to answer than anyone waits: it is heard all the same when it does.
        await Task.Run(LookForExecutables).WaitAsync(IntegrationTimeout, _time)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return await results.ConfigureAwait(false);
    }

    // Outside the lock, which a drive that takes its time must not hold.
    void LookForExecutables()
    {
        var executables = new List<string>();
        lock (_gate)
        {
            if (_disposed) return;
            using var command = Command("SELECT executable FROM games WHERE source = 'Manual'");
            using var reader = command.ExecuteReader();
            while (reader.Read()) executables.Add(reader.GetString(0));
        }
        var missing = executables.Where(executable => !File.Exists(executable)).ToHashSet();
        lock (_gate)
        {
            if (_disposed || missing.SetEquals(_missing)) return;
            _missing = missing;
        }
        Note($"{missing.Count} game(s) added by hand have no executable where it was.");
        Changed?.Invoke();
    }

    // The error boundary around one integration.
    async Task<RefreshResult> Ask(IIntegration integration)
    {
        var answer = Task.Run(() => integration.FindGames(Note));
        Findings found;
        try
        {
            found = await answer.WaitAsync(IntegrationTimeout, _time).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            var failure = e switch
            {
                TimeoutException => RefreshFailure.TimedOut,
                InvalidDataException or IOException or UnauthorizedAccessException => RefreshFailure.FilesUnreadable,
                _ => RefreshFailure.Error,
            };
            // ponytail: an integration that ran out of time is no longer waited for, but nothing stops it either.
            // It ends when it ends and its answer is dropped; so is its exception, which would otherwise be
            // recorded as a crash. Give integrations a process of their own if they ever come from third parties.
            _ = answer.ContinueWith(late => late.Exception, TaskContinuationOptions.OnlyOnFaulted);
            Note($"Refresh: {integration.Source} failed ({failure}); its games are left as they were. {e}");
            return new(integration.Source, failure);
        }

        var (result, changed, gone, imported, recorded) = Save(integration.Source, found);
        // Counts only: what was played, and by which account, stays out of the log.
        Note($"Refresh: {integration.Source} has {found.Installed.Count} game(s) installed, {changed} of them new or " +
            $"changed; {gone} no longer installed; " +
            (found.Unsure is { } unsure ? $"{unsure.Count} folder(s) could not be looked into." : "nowhere to look.") +
            (found.Played is null ? "" : $" Play time imported for {imported} game(s), {recorded} of them with a record in {integration.Source}."));
        if (changed + gone + recorded > 0) Changed?.Invoke();
        if (changed > 0) AskOnlineAgain(); // new games, which the online sources have not been asked about (N16)
        _ = GetCovers(integration.Source, found.Installed); // not waited for: the games are there, their covers follow
        SaveFacts(integration.Source, found.Facts);
        return result;
    }

    // How many games' facts are written at a time, at most: between two such writes the interface gets its turn.
    const int FactsAtOnce = 100;

    // Takes over what a store's own files say of its games, installed or not (D8). What the library has of it is read
    // once, and only the games it has something else for are written. A game the files do not speak of keeps what it has,
    // as every game does when they could not be read. The rest of a game's online row, its link and its art, is not the
    // files' to say. Whatever goes wrong here costs these facts and nothing else: the next refresh tries again.
    void SaveFacts(string source, IReadOnlyDictionary<string, GameFacts>? facts)
    {
        if (facts is null) return;
        var count = 0;
        try
        {
            var differing = new List<(long Id, GameFacts Facts)>();
            lock (_gate)
            {
                if (_disposed) return;
                using var command = Command(
                    """
                    SELECT g.id, g.source_key, o.developer, o.released,
                        (SELECT group_concat(genre_id, ',' ORDER BY genre_id) FROM game_genres WHERE game_id = g.id)
                    FROM games g LEFT JOIN online o ON o.game_id = g.id WHERE g.source = $source
                    """,
                    ("$source", source));
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    if (facts.GetValueOrDefault(reader.GetString(1)) is not { } said) continue;
                    var genres = string.Join(',', said.Genres.Select(genre => genre.Id).Distinct().Order());
                    if ((said.Developer, SecondsOf(said.Released), genres) !=
                        (reader[2] as string, reader[3] as long?, reader[4] as string ?? ""))
                        differing.Add((reader.GetInt64(0), said));
                }
            }

            foreach (var games in differing.Chunk(FactsAtOnce))
            {
                var written = new List<long>();
                lock (_gate)
                {
                    if (_disposed) return;
                    using var transaction = _db.BeginTransaction();
                    foreach (var (id, said) in games)
                    {
                        var rows = Execute(
                            """
                            INSERT INTO online (game_id, developer, released)
                            SELECT $id, $developer, $released WHERE EXISTS (SELECT 1 FROM games WHERE id = $id)
                            ON CONFLICT (game_id) DO UPDATE SET developer = excluded.developer, released = excluded.released
                            """,
                            ("$id", id), ("$developer", (object?)said.Developer ?? DBNull.Value),
                            ("$released", (object?)SecondsOf(said.Released) ?? DBNull.Value));
                        if (rows == 0) continue; // no longer in the library (R3)
                        WriteGenres(id, said.Genres);
                        written.Add(id);
                    }
                    transaction.Commit();
                }
                count += written.Count;
                if (written.Count > 0) OnlineDataChanged?.Invoke(written);
            }
        }
        catch (Exception e)
        {
            NoteIfOpen($"Refresh: what {source}'s files say of its games could not all be kept; the next refresh tries again: {e}");
        }
        if (count > 0) NoteIfOpen($"Refresh: {source}'s files gave the genres, developer or release date of {count} game(s) anew.");
    }

    // Gets the covers that the games an integration found still lack, or have from SteamGridDB for want of the store's
    // own, a few at a time. Nobody waits for it: each cover is announced as it arrives. One that cannot be had is logged,
    // leaves its game as it is, and is asked for again by the next refresh. Whatever goes wrong here costs covers and
    // nothing else.
    async Task GetCovers(string source, IReadOnlyList<FoundGame> found)
    {
        try
        {
            var lacking = new List<(long Id, FoundGame Game, CoverSource Cover)>();
            lock (_gate)
            {
                if (_disposed) return;
                var ids = new Dictionary<string, long>(); // the source's games without a cover of its own, by their key
                using (var command = Command(
                    "SELECT source_key, id FROM games WHERE source = $source AND (cover IS NULL OR cover_from_sgdb = 1)",
                    ("$source", source)))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read()) ids[reader.GetString(0)] = reader.GetInt64(1);
                }
                foreach (var game in found)
                {
                    // Claimed until it is settled, so that a refresh arriving meanwhile does not ask a second time.
                    if (game.Cover is { } cover && ids.TryGetValue(game.Key, out var id) && _awaitingCover.Add(id))
                        lacking.Add((id, game, cover));
                }
            }

            // The covers that are on this machine come first: they take no time, and do not wait behind downloads.
            await Parallel.ForEachAsync(
                lacking.OrderByDescending(lacks => File.Exists(lacks.Cover.File)),
                new ParallelOptions { MaxDegreeOfParallelism = CoversAtOnce },
                async (lacks, _) => await GetCover(lacks.Id, lacks.Game.Name, lacks.Cover).ConfigureAwait(false))
                .ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Note($"The covers of the {source} games could not be looked for: {e}");
        }
        finally
        {
            // Whatever the store has is in by now: what it lacks, SteamGridDB may fill in this run (S12).
            Online.SettleCovers(source);
            AskOnlineAgain();
        }
    }

    async Task GetCover(long game, string name, CoverSource cover)
    {
        try
        {
            var picture = await Picture().ConfigureAwait(false);
            bool written;
            string? unused;
            // Kept under the lock, the file too: once the library is closed, nothing more is written.
            lock (_gate)
            {
                _awaitingCover.Remove(game);
                if (_disposed) return;
                // The store's own cover takes the place of one SteamGridDB stood in with, and of no other.
                (written, unused) = PutCover(game, StoreCover(game, cover.File, picture), isIcon: false, fromSgdb: false,
                    when: "cover IS NULL OR cover_from_sgdb = 1");
            }
            if (unused is not null) DeleteCover(unused);
            if (written) Changed?.Invoke();
        }
        catch (Exception e)
        {
            // The claim goes before the line does: when the log says so, the next refresh is free to ask again.
            lock (_gate)
            {
                _awaitingCover.Remove(game);
                if (!_disposed) Note($"\"{name}\" has no cover yet; the next refresh asks again ({cover.Address}): {e.Message}");
            }
        }

        async Task<byte[]> Picture()
        {
            // The store's own file first. One that cannot be shown counts as one that is not there: Steam may be
            // writing it at this moment, and the network has the same picture.
            try
            {
                if (File.Exists(cover.File)) return Pictures.Read(cover.File);
            }
            catch (Exception)
            {
            }
            // What the network sends is whatever it sends, and is checked the way a picture the player chose is.
            var sent = await _fetchCover(cover.Address).ConfigureAwait(false);
            Pictures.Check(sent);
            return sent;
        }
    }

    /// <summary>
    /// The file of a game's hero art, the wide picture across the top of its page; null when it has none, or none that
    /// can be had now. Looked for when asked. Of a Steam game, in this order: the launcher's own copy, Steam's cache of
    /// library pictures, which is read where it is, and Valve's public image CDN, whose picture is checked as a cover is
    /// and kept as the launcher's own copy; and only when that says that it has none, SteamGridDB. Of a game added by
    /// hand: SteamGridDB, by what the game is linked to at RAWG, or else by its name. While that link may still come, it
    /// is looked for before those of other games, and null is returned: <see cref="OnlineDataChanged"/> names the game
    /// once it is time to ask again. What SteamGridDB has is kept, and that it has none too. A picture is downloaded once
    /// however many ask for it at the same time; one that could not be downloaded is not asked for again until the
    /// library is next opened. Never throws: whatever goes wrong costs the picture, and the log says why.
    /// </summary>
    public async Task<string?> GetHeroAsync(Game game)
    {
        try
        {
            ArtGame? row;
            string? steam;
            lock (_gate)
            {
                if (_disposed) return null;
                row = ArtOf(game.Id);
                // Only of a Steam game: where Steam is may have to be looked up in the registry.
                steam = row is { ByHand: false } ? SteamFolder : null;
            }
            if (row is null) return null; // no longer in the library

            if (row.ByHand)
            {
                if (SavedHero(row) is { } kept) return kept;
                if (row.Hero == "" || WaitsForLink(row)) return null;
            }
            else
            {
                // Named by the key and not by the id: no row points to the file, and a library built again gives its
                // games other ids, where a key always names the same game. Steam keys are digits only.
                var saved = Path.Combine(_heroes, $"steam-{row.Key}.jpg");
                if (File.Exists(saved)) return saved;
                if (steam is not null && InSteamsCache(steam, row.Key) is { } cached) return cached;
                if (SavedHero(row) is { } stoodIn) return stoodIn;
                if (await Fetched(row.Key, () => DownloadHero(row.Key, game.Name, saved)).ConfigureAwait(false) is { } steams)
                    return steams;
                lock (_gate)
                {
                    // Only a 404 says that Steam has none (R6). After anything else Steam is asked again in the next run.
                    if (!_failedDownloads.GetValueOrDefault(row.Key)) return null;
                }
            }
            return await Fetched($"game-{row.Id}", () => FindHeroAsync(row.Id)).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            lock (_gate)
            {
                if (!_disposed) Note($"The hero art of \"{game.Name}\" could not be looked for: {e}");
            }
            return null;
        }
    }

    // Fetches hero art, a description or what a search finds, for everyone who asks for it meanwhile at once; nothing
    // that failed in this run already. What is fetched under a name is always of the same type.
    async Task<T?> Fetched<T>(string name, Func<Task<T?>> fetch) where T : class
    {
        Task? download;
        lock (_gate)
        {
            if (_disposed || _failedDownloads.ContainsKey(name)) return null;
            if (!_downloads.TryGetValue(name, out download))
            {
                // On the thread pool: neither under the lock nor on the caller's thread, which may be the
                // interface's. The download takes the lock to end, so it is in the list before it leaves it.
                download = Task.Run(async () =>
                {
                    try
                    {
                        return await fetch().ConfigureAwait(false);
                    }
                    finally
                    {
                        lock (_gate) _downloads.Remove(name);
                    }
                });
                _downloads[name] = download;
            }
        }
        return await ((Task<T?>)download).ConfigureAwait(false);
    }

    // Where Steam's cache of library pictures has the hero art of this game, if it does: under the game's key, by
    // its plain name, or else in a folder named by a hash, as Steam keeps newer pictures; of several such, the one
    // written last. A folder that cannot be looked into counts as one without it.
    // ponytail: Steam's file is served as it is, unchecked, where a download is decoded first: that would be a whole
    // decode at every page open. Check it here if Steam is ever seen to leave pictures that cannot be shown.
    static string? InSteamsCache(string steam, string key)
    {
        var folder = Path.Combine(steam, "appcache", "librarycache", key);
        var plain = Path.Combine(folder, "library_hero.jpg");
        if (File.Exists(plain)) return plain;
        try
        {
            if (!Directory.Exists(folder)) return null;
            return new DirectoryInfo(folder).EnumerateDirectories()
                .Select(hashed => new FileInfo(Path.Combine(hashed.FullName, "library_hero.jpg")))
                .Where(file => file.Exists)
                .MaxBy(file => file.LastWriteTimeUtc)?.FullName;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Asks Steam's image CDN for a game's hero art, at the address its covers are found beside, and keeps what
    // arrives as the launcher's own copy; returns where that is. A failure is remembered, logged once, and costs the
    // picture until the library is next opened; null then.
    async Task<string?> DownloadHero(string key, string name, string saved)
    {
        if (File.Exists(saved)) return saved; // a download that ended since it was looked for
        var address = new Uri($"https://{SteamCdn.Host}/store_item_assets/steam/apps/{key}/library_hero.jpg");
        try
        {
            // What the network sends is checked the way a cover is. Both the check and the writing take a moment,
            // so neither holds the lock.
            var picture = await _fetchCover(address).ConfigureAwait(false);
            Pictures.Check(picture);
            return KeepHero(saved, picture, () => true) ? saved : null;
        }
        catch (Exception e)
        {
            var none = e is HttpRequestException { StatusCode: HttpStatusCode.NotFound };
            lock (_gate)
            {
                _failedDownloads[key] = none;
                if (!_disposed)
                {
                    Note(none
                        ? $"Steam has no hero art for \"{name}\" ({address})."
                        : $"\"{name}\" has no hero art; it is not asked for again until the launcher is next started " +
                            $"({address}): {e.Message}");
                }
            }
            return null;
        }
    }

    // Writes hero art to this file: put in place whole, so that a half-written one is never served, and under the lock,
    // where `row` has the say too and writes what goes with it. False, and no file, when it says no, and once the
    // library is closed.
    bool KeepHero(string file, byte[] picture, Func<bool> row)
    {
        var part = file + ".tmp";
        try
        {
            Directory.CreateDirectory(_heroes);
            File.WriteAllBytes(part, picture);
            lock (_gate)
            {
                if (_disposed || !row()) return false;
                File.Move(part, file, overwrite: true);
                return true;
            }
        }
        finally
        {
            // A part that was not put in place is not left behind.
            try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // Adds the games an integration found, or brings them up to date and marks them installed; marks the ones it
    // had installed and did not find as no longer installed; and imports what the store recorded as played for the
    // games that have had no import yet. All or nothing. Returns what the player is told of it, and for the log, how many
    // were new or changed, how many are no longer installed, how many had their import, and how many of those had a
    // record in the store.
    (RefreshResult Result, int Changed, int Gone, int Imported, int Recorded) Save(string source, Findings found)
    {
        lock (_gate)
        {
            if (_disposed) return (new(source, null), 0, 0, 0, 0); // closed while the integration was still looking
            using var transaction = _db.BeginTransaction();

            // The games of the source, as they were until now.
            var known = new List<(long Id, string Key, string Name, string? Folder, bool Installed, bool Hidden)>();
            using (var command = Command(
                "SELECT id, source_key, name, install_folder, installed, hidden FROM games WHERE source = $source",
                ("$source", source)))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    known.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader[3] as string,
                        reader.GetBoolean(4), reader.GetBoolean(5)));
                }
            }

            var changed = 0;
            foreach (var game in found.Installed)
            {
                changed += Execute(
                    """
                    INSERT INTO games (source, source_key, name, install_folder) VALUES ($source, $key, $name, $folder)
                    ON CONFLICT (source, source_key) DO UPDATE
                    SET name = excluded.name, install_folder = excluded.install_folder, installed = 1
                    WHERE name <> excluded.name OR install_folder IS NOT excluded.install_folder OR installed = 0
                    """,
                    ("$source", source), ("$key", game.Key), ("$name", game.Name), ("$folder", game.InstallFolder));
            }

            // Only where the integration looked: absence is no evidence where it could not. The game keeps its row,
            // its sessions and its cover, and is the same game when it is found again.
            var seen = found.Installed.Select(game => game.Key).ToHashSet();
            var gone = known.Where(game => found.Unsure is { } unsure && game.Installed && !seen.Contains(game.Key)
                && !Within(game.Folder, unsure)).ToList();
            foreach (var game in gone) Execute("UPDATE games SET installed = 0 WHERE id = $id", ("$id", game.Id));

            // Once in a game's life, at the first refresh that can read the store's record: the games just found,
            // and the ones found before it could be read or before there was an import at all, installed or not.
            // The store's count already holds the sessions played here up to when it wrote it down; those are
            // taken off it, to be counted once, as sessions.
            // ponytail: a session that was running when the store wrote its record is taken off whole or not at
            // all, by its last-seen time.
            var (imported, recorded) = (0, 0);
            if (found.Played is { } played)
            {
                var pending = new List<(long Id, string Key, long Counted)>();
                using (var command = Command(
                    """
                    SELECT g.id, g.source_key, COALESCE(SUM(s.last_seen - s.started) FILTER (WHERE s.last_seen <= $asOf), 0)
                    FROM games g LEFT JOIN sessions s ON s.game_id = g.id
                    WHERE g.source = $source AND g.imported_time IS NULL
                    GROUP BY g.id
                    """,
                    ("$source", source), ("$asOf", played.AsOf.ToUnixTimeMilliseconds())))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read()) pending.Add((reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2)));
                }
                foreach (var (id, key, counted) in pending)
                {
                    // A game the store has no record of was never played there: it starts from nothing, for good.
                    var (minutes, last) = played.Games.GetValueOrDefault(key);
                    Execute("UPDATE games SET imported_time = $time, imported_last_played = $last WHERE id = $id",
                        ("$time", Math.Max(0, minutes * 60_000L - counted)),
                        ("$last", (object?)last?.ToUnixTimeMilliseconds() ?? DBNull.Value), ("$id", id));
                    if (minutes > 0 || last is not null) recorded++;
                }
                imported = pending.Count;
            }
            transaction.Commit();

            // The player is told of the games that came into view or left it: not of one that was there, or is hidden.
            var there = known.Where(game => game.Installed || game.Hidden).Select(game => game.Key).ToHashSet();
            var result = new RefreshResult(source, null)
            {
                Came = [.. found.Installed.Where(game => !there.Contains(game.Key)).Select(game => game.Name).Order(ByName)],
                Gone = [.. gone.Where(game => !game.Hidden).Select(game => game.Name).Order(ByName)],
            };
            return (result, changed, gone.Count, imported, recorded);
        }

        // Folders are compared as Windows compares them, and with the separator at the end, so that "Game" is not
        // the start of "Game 2".
        static bool Within(string? folder, IReadOnlyList<string> unsure) =>
            folder is not null && unsure.Any(other => (folder + Path.DirectorySeparatorChar).StartsWith(
                Path.TrimEndingDirectorySeparator(other) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Starts the game and records its session. A game added by hand is started with its arguments in its working
    /// folder, and its session lasts until that process exits. A Steam game is started by Steam, and its session lasts
    /// while a process from its install folder is running; until one appears, nothing is recorded, and after a while the
    /// game is late (<see cref="LateGames"/>).
    /// Returns null when the game was started, or Steam was asked to start it; otherwise the reason it was not.
    /// A failed launch records nothing. A game that is not installed is not asked of its store.
    /// The game's <see cref="Game.RunState"/> is another from here on. That is not announced: the caller knows. What
    /// becomes of it later is (<see cref="Changed"/>).
    /// </summary>
    // ponytail: starting the process blocks the caller, which is the interface thread. Make this a background
    // call if a slow start ever freezes the window.
    public LaunchFailure? Launch(Game game)
    {
        string? source = null, key = null, executable = null, installFolder = null, arguments = null, workingFolder = null;
        var installed = true;
        var run = new Run(game.Name);
        lock (_gate)
        {
            using (var command = Command(
                "SELECT source, source_key, executable, install_folder, installed, arguments, working_folder FROM games WHERE id = $id",
                ("$id", game.Id)))
            using (var reader = command.ExecuteReader())
            {
                if (reader.Read())
                {
                    (source, key) = (reader.GetString(0), reader.GetString(1));
                    (executable, installFolder) = (reader[2] as string, reader[3] as string);
                    installed = reader.GetBoolean(4);
                    (arguments, workingFolder) = (reader[5] as string, reader[6] as string);
                }
            }
            // A game that is still running, or that Steam is still starting, is not started again: its two
            // sessions would overlap and both count. Claimed before the process starts, so a second request
            // arriving during a slow start is refused too. One that is late gives way to the new launch, and is no
            // longer looked for by the old one: it would be found twice.
            if (installed)
            {
                var before = _runs.GetValueOrDefault(game.Id);
                if (before?.State == RunState.Running) return LaunchFailure.AlreadyRunning;
                if (before?.State == RunState.Starting) return LaunchFailure.AlreadyStarting;
                before?.Timer?.Dispose();
                _runs[game.Id] = run;
            }
        }

        var failure = !installed ? LaunchFailure.NotInstalled
            : source == "Steam" ? StartThroughSteam(game, run, key!, installFolder)
            : Start(game, run, executable, arguments ?? "", workingFolder);
        lock (_gate)
        {
            if (failure is not null && installed) _runs.Remove(game.Id);
            if (failure == LaunchFailure.ExecutableMissing) _missing.Add(executable!);
            else if (executable is not null) _missing.Remove(executable);
        }
        Note(failure is null ? $"Launched \"{game.Name}\"." : $"Could not launch \"{game.Name}\": {failure}.");
        return failure;
    }

    /// <summary>
    /// Hands a Steam game that is not installed to Steam, to install: Steam asks the player where to, and whether at all,
    /// and what becomes of it is seen by the next refresh. Returns false when Windows could not open Steam.
    /// </summary>
    public bool Install(Game game)
    {
        string appId;
        lock (_gate) appId = (string)Scalar("SELECT source_key FROM games WHERE id = $id", ("$id", game.Id))!;
        var asked = Opens($"steam://install/{appId}");
        Note(asked ? $"Asked Steam to install \"{game.Name}\"." : $"Could not open Steam to install \"{game.Name}\".");
        return asked;
    }

    /// <summary>
    /// Brings up Steam's window, where the player sees what keeps a game from opening. Returns false when Windows could not
    /// open Steam.
    /// </summary>
    public bool OpenSteam() => Opens("steam://open/main");

    bool Opens(string link)
    {
        try
        {
            _processes.Open(link);
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    // Steam starts the game, not the launcher, so there is no process of the launcher's own to wait for. The
    // session is read off the processes whose executable lies in the game's install folder: it starts when the
    // first one is seen, and ends once none has been seen for the grace period.
    // ponytail: every look lists all running processes. Watch the ones found and list again only when they
    // exit, if the looks ever cost a game frames.
    LaunchFailure? StartThroughSteam(Game game, Run run, string appId, string? installFolder)
    {
        if (!Opens($"steam://rungameid/{appId}")) return LaunchFailure.CouldNotOpenSteam;

        // With the separator at its end, "Game" is not the start of "Game 2\game.exe".
        var inside = installFolder is null
            ? null
            : Path.TrimEndingDirectorySeparator(installFolder) + Path.DirectorySeparatorChar;
        var asked = Now();
        var looking = new Lock(); // one look at a time; what follows is only touched under it
        long? session = null; // open once a process was seen
        long started = 0, written = 0; // when that was, and when the session's last-seen time was last written
        long? gone = null; // when the game was first found without a process, while it still is
        lock (_gate) run.Timer = _time.CreateTimer(_ => Look(), null, ProcessCheckInterval, ProcessCheckInterval);
        return null;

        // Not once the run has ended, or given way to another, or the library has closed: a look may be on its way then.
        bool Going()
        {
            lock (_gate) return !_disposed && _runs.GetValueOrDefault(game.Id) == run;
        }

        void Look()
        {
            lock (looking)
            {
                if (!Going()) return;
                // Windows compares paths without regard to case, and neither Steam nor a process promises to
                // spell a folder the way the other does.
                var found = _processes.RunningExecutables()
                    .Where(path => inside is not null && path.StartsWith(inside, StringComparison.OrdinalIgnoreCase))
                    .Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var now = Now();

                // Whether the period that began at "since" is over. The periods are whole numbers of looks, and
                // a look comes a few milliseconds early or late: half a look of slack keeps those milliseconds
                // from adding a whole look to a period.
                bool Over(TimeSpan period, long since) =>
                    now - since >= (period - ProcessCheckInterval / 2).TotalMilliseconds;

                if (session is null)
                {
                    if (found.Count > 0)
                    {
                        lock (_gate)
                        {
                            if (!Going()) return;
                            session = (long)Scalar(
                                "INSERT INTO sessions (game_id, started, last_seen) VALUES ($game, $now, $now) RETURNING id",
                                ("$game", game.Id), ("$now", now))!;
                            run.State = RunState.Running;
                            run.Timer!.Change(ProcessCheckInterval, ProcessCheckInterval); // it may have been late
                        }
                        started = written = now;
                        Note($"\"{game.Name}\" is running ({string.Join(", ", found)}): its first process was seen " +
                            $"{Seconds(now - asked)} s after Steam was asked. The session has started.");
                        Changed?.Invoke();
                    }
                    else if (run.State == RunState.Starting && Over(SteamWait, asked))
                    {
                        lock (_gate)
                        {
                            if (!Going()) return;
                            run.State = RunState.NotRunning;
                            run.Timer!.Change(LateCheckInterval, LateCheckInterval);
                        }
                        Note($"\"{game.Name}\" is late: no process from {installFolder} was seen within " +
                            $"{Seconds(now - asked)} s of asking Steam. Nothing is recorded until one is.");
                        Changed?.Invoke();
                    }
                }
                else if (found.Count > 0)
                {
                    if (gone is { } since)
                    {
                        Note($"\"{game.Name}\" was without a process for about {Seconds(now - since)} s and has one " +
                            $"again ({string.Join(", ", found)}). The session goes on.");
                        gone = null;
                    }
                    if (Over(LastSeenInterval, written))
                    {
                        Seen(session.Value, exited: false, now);
                        written = now;
                    }
                }
                else if (Over(SteamGrace, gone ??= now))
                {
                    lock (_gate)
                    {
                        run.Timer!.Dispose();
                        _runs.Remove(game.Id);
                    }
                    // The session ends where the game was first found gone, not where the grace period ran out.
                    if (!Seen(session.Value, exited: true, gone)) return;
                    Note($"\"{game.Name}\" exited: no process from its install folder for {Seconds(now - gone.Value)} s. " +
                        $"The session lasted {Seconds(gone.Value - started)} s.");
                    Changed?.Invoke();
                }
            }
        }

        static long Seconds(double milliseconds) => (long)Math.Round(milliseconds / 1000);
    }

    LaunchFailure? Start(Game game, Run run, string? executable, string arguments, string? workingFolder)
    {
        if (!File.Exists(executable)) return LaunchFailure.ExecutableMissing;
        workingFolder ??= Path.GetDirectoryName(executable)!;
        if (!Directory.Exists(workingFolder)) return LaunchFailure.WorkingFolderMissing;

        Task exited;
        try
        {
            exited = _processes.Start(executable, arguments, workingFolder);
        }
        catch (Win32Exception)
        {
            return LaunchFailure.CouldNotStart;
        }

        long session;
        lock (_gate)
        {
            session = (long)Scalar(
                "INSERT INTO sessions (game_id, started, last_seen) VALUES ($game, $now, $now) RETURNING id",
                ("$game", game.Id), ("$now", Now()))!;
            run.State = RunState.Running;
            run.Timer = _time.CreateTimer(_ => Seen(session, exited: false), null, LastSeenInterval, LastSeenInterval);
        }
        exited.ContinueWith(
            _ =>
            {
                lock (_gate)
                {
                    run.Timer.Dispose();
                    _runs.Remove(game.Id);
                }
                if (!Seen(session, exited: true)) return;
                Note($"\"{game.Name}\" exited.");
                Changed?.Invoke();
            },
            TaskContinuationOptions.ExecuteSynchronously);
        return null;
    }

    /// <summary>
    /// The names of the games that a store was asked to start and that have not opened in the time a game has for that. They
    /// are looked for all the same, for as long as the library is open: a game leaves the list once it opens, and its
    /// session starts then, or once it is launched again.
    /// </summary>
    public IReadOnlyList<string> LateGames
    {
        get
        {
            lock (_gate) return [.. _runs.Values.Where(run => run.State == RunState.NotRunning).Select(run => run.Name)];
        }
    }

    /// <summary>The name to offer for a game when the player picks its executable: what the file says it is.</summary>
    public static string SuggestName(string executablePath)
    {
        var file = FileVersionInfo.GetVersionInfo(executablePath);
        return SuggestName(file.ProductName, file.FileDescription, executablePath);
    }

    // The first of these that says which game it is: the product's name, the description, the name of the file, and those
    // of the folders it is in, from the inside out. The file's name all the same when none of them does.
    internal static string SuggestName(string? product, string? description, string executablePath)
    {
        var path = Path.GetFullPath(executablePath);
        var file = Path.GetFileNameWithoutExtension(path);
        return new[] { Repaired(product), Repaired(description), file }
            .Concat(path.Split(Path.DirectorySeparatorChar)[1..^1].Reverse()) // less the drive, and the file
            .FirstOrDefault(name => name != "" && !SaysNothing().IsMatch(name)) ?? file;

        // Some files were built with their UTF-8 version strings read through code page 1252, and so store "®"
        // (bytes C2 AE) as "Â®": Windows' own charmap.exe is one. Every symbol from U+00A0 to U+00BF comes out as
        // "Â" and itself, so the "Â" is dropped.
        // ponytail: only those symbols are repaired. Accented letters and "™" mangled the same way ("Ã©", "â„¢")
        // stay as the file has them; turn such runs back into code page 1252 bytes and read those as UTF-8 when a
        // real game shows them.
        static string Repaired(string? name) => Regex.Replace(name ?? "", "\\u00C2(?=[\\u00A0-\\u00BF])", "").Trim();
    }

    // What says nothing of which game it is: the product name of Windows' own files, in whatever language; what engines
    // and runtimes put on every game made with them, and Visual Studio's template on a file nobody described; and words
    // that any program, or any folder inside a game's, may be called.
    // ponytail: a list of those met or known. Another engine is another word here.
    [GeneratedRegex(
        @"Microsoft.*Windows
        | ^( TODO:.* | BootstrapPackagedGame | Unreal\s?(Engine|Game) | UE\d\w* | Unity(\s?Player)? | Godot(\sEngine)?
           | Electron | NW\.?js | (Java|OpenJDK).*Platform.* | (Microsoft.*)?\.NET
           | games? | launch(er)? | start | play | run | main | client | app(lication)? | program | project | setup
           | bin | binaries | system | build | dist | release | windows | (win|x)(32|64) | x86 )$",
        RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex SaysNothing();

    /// <summary>
    /// The icon of an executable, which a game added from it without a picture has for a cover: the bytes of an icon file.
    /// Null when there is none that can be shown. Touches the disk.
    /// </summary>
    public static byte[]? IconOf(string executable)
    {
        try
        {
            return Pictures.LargestIcon(executable);
        }
        catch (Exception) // whatever is wrong with a file nobody vouches for
        {
            return null;
        }
    }

    /// <summary>
    /// Closes the library and releases the database. A session still running stays open in the database and is
    /// closed at its last-seen time by the next <see cref="Open"/>. Requests still on their way to an online source
    /// are ended, and what they bring is dropped.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var run in _runs.Values) run.Timer?.Dispose();
            _db.Dispose();
        }
        // Only now: a request ended here finds the library closed, and writes and logs nothing (R7).
        Online.Dispose();
    }

    // Writes the session's last-seen time, which is now unless the caller knows better, and closes it once the
    // game has exited. A session that is already closed never changes again. False when there was nothing left
    // to write to.
    bool Seen(long session, bool exited, long? at = null)
    {
        lock (_gate)
        {
            return !_disposed && Execute(
                "UPDATE sessions SET last_seen = $now, closed = $closed WHERE id = $id AND closed = 0",
                ("$now", at ?? Now()), ("$closed", exited), ("$id", session)) == 1;
        }
    }

    long Now() => _time.GetUtcNow().ToUnixTimeMilliseconds();

    static string LogFolderIn(string dataFolder) => Path.Combine(dataFolder, "logs");

    void Note(string message) => Log.Line(LogFolder, _time.GetLocalNow(), message);

    void Migrate(string dataFolder)
    {
        // Checked before anything is written, so a newer launcher's database stays exactly as it was.
        var version = (long)Scalar("PRAGMA user_version")!;
        if (version > Migrations.Length) throw new LibraryTooNewException(version, Migrations.Length);

        Execute("PRAGMA journal_mode = WAL");
        if (version == Migrations.Length) return;

        if (version > 0)
        {
            // The library as it was, kept in case a migration goes wrong. VACUUM INTO rather than a file copy,
            // because a file copy would miss what is still in the write-ahead log.
            // ponytail: the copies are never pruned, one small file per schema version.
            var copy = Path.Combine(dataFolder, $"library.v{version}.db");
            File.Delete(copy); // left by an earlier, failed attempt at this same migration
            Execute("VACUUM INTO $copy", ("$copy", copy));
            Note($"Migrating the library from schema version {version} to {Migrations.Length}. " +
                $"The library as it was is kept in {Path.GetFileName(copy)}.");
        }

        for (; version < Migrations.Length; version++)
        {
            using var transaction = _db.BeginTransaction();
            Execute(Migrations[version]);
            Execute($"PRAGMA user_version = {version + 1}");
            transaction.Commit();
        }
    }

    string? Setting(string key) => Scalar("SELECT value FROM settings WHERE key = $key", ("$key", key)) as string;

    void Set(string key, string? value)
    {
        if (value is null) Execute("DELETE FROM settings WHERE key = $key", ("$key", key));
        else
        {
            Execute(
                "INSERT INTO settings (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value",
                ("$key", key), ("$value", value));
        }
    }

    // The helpers below expect the caller to hold _gate (the constructor needs no lock).
    // A single statement is its own transaction; anything larger opens one explicitly.
    int Execute(string sql, params ReadOnlySpan<(string Name, object Value)> parameters)
    {
        using var command = Command(sql, parameters);
        return command.ExecuteNonQuery();
    }

    object? Scalar(string sql, params ReadOnlySpan<(string Name, object Value)> parameters)
    {
        using var command = Command(sql, parameters);
        return command.ExecuteScalar();
    }

    SqliteCommand Command(string sql, params ReadOnlySpan<(string Name, object Value)> parameters)
    {
        var command = _db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }
}
