using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Core;

/// <summary>One entry in the library.</summary>
/// <param name="TimePlayed">The sum of the game's sessions.</param>
/// <param name="LastPlayed">When the latest session started; null for a game that was never launched.</param>
public sealed record Game(long Id, string Name, TimeSpan TimePlayed, DateTimeOffset? LastPlayed);

/// <summary>Why a game could not be added.</summary>
public enum AddGameFailure
{
    AlreadyInLibrary,
}

/// <summary>The game that was added, or the reason it was refused.</summary>
public sealed record AddGameResult(Game? Game, AddGameFailure? Failure);

/// <summary>Why a game could not be launched.</summary>
public enum LaunchFailure
{
    ExecutableMissing,
    CouldNotStart,
    AlreadyRunning,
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
public sealed record RefreshResult(string Source, RefreshFailure? Failure);

/// <summary>A game as its integration found it: installed, and known by the store's own key for it.</summary>
sealed record FoundGame(string Key, string Name, string InstallFolder);

/// <summary>
/// The internal contract of a store integration: say which games of your source are installed right now. The
/// library asks on a background thread and behind an error boundary, so an integration may throw and may be slow;
/// either costs only its own source's refresh. Integrations are built in: this is not a plugin interface.
/// </summary>
interface IIntegration
{
    /// <summary>The source of its games, as stored with them: the store's name.</summary>
    string Source { get; }

    /// <param name="note">Writes a line to the launcher's log: what was skipped, and why.</param>
    IReadOnlyList<FoundGame> FindGames(Action<string> note);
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
public sealed class Library : IDisposable
{
    // Forward-only: append a migration, never edit one. A database's user_version is the number already applied.
    static readonly string[] Migrations =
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
    ];

    // How often an open session's last-seen time is written: a crash loses at most this much of it.
    static readonly TimeSpan LastSeenInterval = TimeSpan.FromSeconds(60);

    // Provisional: how long a refresh waits for one integration.
    internal static readonly TimeSpan IntegrationTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How many log files are kept. Writing one more deletes the oldest.</summary>
    public const int LogFilesKept = 10;

    // An empty file in the data folder, and not a row in the database: a crash must be recordable when the
    // database is the thing that failed.
    const string CrashMarker = "crashed";

    // ponytail: one connection behind one lock, held for every use of _db: timers and process exits arrive on
    // other threads. Give readers their own connection if a query ever has to wait noticeably.
    readonly Lock _gate = new();
    readonly SqliteConnection _db;
    readonly IProcessAdapter _processes;
    readonly TimeProvider _time;
    readonly HashSet<ITimer> _timers = []; // one per open session
    readonly HashSet<long> _running = []; // the games whose process this library started and has not seen exit
    bool _disposed;

    Library(string dataFolder, IProcessAdapter processes, TimeProvider time, string? steamFolder)
    {
        _processes = processes;
        _time = time;
        Integrations = [new SteamIntegration(steamFolder)];
        LogFolder = LogFolderIn(dataFolder);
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

    /// <summary>Opens the library stored in <paramref name="dataFolder"/>, creating it when missing.</summary>
    /// <param name="steamFolder">
    /// Where Steam is installed. Null, as the launcher passes it, means: ask the registry. A folder without Steam in
    /// it means there is no Steam.
    /// </param>
    /// <exception cref="LibraryTooNewException">The library was written by a newer version of the launcher.</exception>
    /// <exception cref="LibraryUnreadableException">The library file is damaged, or the disk refused.</exception>
    public static Library Open(
        string dataFolder, IProcessAdapter? processes = null, TimeProvider? time = null, string? steamFolder = null)
    {
        time ??= TimeProvider.System;
        try
        {
            return new(dataFolder, processes ?? new WindowsProcesses(), time, steamFolder);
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
    /// Raised after a session ends and the times of its game have changed, and after a refresh that added or
    /// changed games. May come from any thread.
    /// </summary>
    public event Action? Changed;

    // The integrations a refresh asks. Visible to the tests for the one case no folder tree can stand in for: an
    // integration that is too slow.
    internal List<IIntegration> Integrations { get; }

    public IReadOnlyList<Game> GetGames()
    {
        lock (_gate)
        {
            using var command = Command(
                """
                SELECT g.id, g.name, COALESCE(SUM(s.last_seen - s.started), 0), MAX(s.started)
                FROM games g LEFT JOIN sessions s ON s.game_id = g.id
                GROUP BY g.id ORDER BY g.id
                """);
            using var reader = command.ExecuteReader();
            var games = new List<Game>();
            while (reader.Read())
            {
                games.Add(new Game(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    TimeSpan.FromMilliseconds(reader.GetInt64(2)),
                    reader.IsDBNull(3) ? null : DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(3))));
            }
            return games;
        }
    }

    public AddGameResult AddManualGame(string executablePath, string name)
    {
        // The source key is the path as Windows compares it: absolute and case-insensitive (SQLite's NOCASE
        // folds ASCII only).
        var path = Path.GetFullPath(executablePath);
        lock (_gate)
        {
            var id = Scalar(
                """
                INSERT INTO games (source, source_key, name, executable) VALUES ('Manual', $key, $name, $path)
                ON CONFLICT (source, source_key) DO NOTHING
                RETURNING id
                """,
                ("$key", path.ToUpperInvariant()), ("$name", name), ("$path", path));
            return id is long added
                ? new(new Game(added, name, TimeSpan.Zero, null), null)
                : new(null, AddGameFailure.AlreadyInLibrary);
        }
    }

    /// <summary>
    /// Asks every integration which games it has installed now, and adds them to the library or brings them up to
    /// date. The asking happens in the background. An integration that fails or takes too long never makes this
    /// throw: it is reported for its source and logged, and everything already in the library stays as it was.
    /// </summary>
    public async Task<IReadOnlyList<RefreshResult>> Refresh() =>
        // Every integration is started, and its time limit set, before the first one is waited for.
        await Task.WhenAll(Integrations.Select(Ask)).ConfigureAwait(false);

    // The error boundary around one integration.
    async Task<RefreshResult> Ask(IIntegration integration)
    {
        var answer = Task.Run(() => integration.FindGames(Note));
        IReadOnlyList<FoundGame> found;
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

        var changed = Save(integration.Source, found);
        Note($"Refresh: {integration.Source} has {found.Count} game(s) installed, {changed} of them new or changed.");
        if (changed > 0) Changed?.Invoke();
        return new(integration.Source, null);
    }

    // Adds the games an integration found, or brings them up to date and marks them installed, all or nothing.
    // Returns how many were new or changed.
    int Save(string source, IReadOnlyList<FoundGame> found)
    {
        lock (_gate)
        {
            if (_disposed) return 0; // the launcher was closed while the integration was still looking
            using var transaction = _db.BeginTransaction();
            var changed = 0;
            foreach (var game in found)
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
            transaction.Commit();
            return changed;
        }
    }

    /// <summary>
    /// Starts the game in the folder of its executable and records the session until its process exits.
    /// Returns null when the game started, otherwise the reason it did not; a failed launch records nothing.
    /// </summary>
    // ponytail: starting the process blocks the caller, which is the interface thread. Make this a background
    // call if a slow start ever freezes the window.
    public LaunchFailure? Launch(Game game)
    {
        string? executable;
        lock (_gate)
        {
            // A game that is still running is not started again: its two sessions would overlap and both count.
            // Claimed before the process starts, so a second request arriving during a slow start is refused too.
            if (!_running.Add(game.Id)) return LaunchFailure.AlreadyRunning;
            executable = Scalar("SELECT executable FROM games WHERE id = $id", ("$id", game.Id)) as string;
        }

        var failure = Start(game, executable);
        if (failure is not null) lock (_gate) _running.Remove(game.Id);
        Note(failure is null ? $"Launched \"{game.Name}\"." : $"Could not launch \"{game.Name}\": {failure}.");
        return failure;
    }

    LaunchFailure? Start(Game game, string? executable)
    {
        if (!File.Exists(executable)) return LaunchFailure.ExecutableMissing;

        Task exited;
        try
        {
            exited = _processes.Start(executable, Path.GetDirectoryName(executable)!);
        }
        catch (Win32Exception)
        {
            return LaunchFailure.CouldNotStart;
        }

        long session;
        ITimer timer;
        lock (_gate)
        {
            session = (long)Scalar(
                "INSERT INTO sessions (game_id, started, last_seen) VALUES ($game, $now, $now) RETURNING id",
                ("$game", game.Id), ("$now", Now()))!;
            timer = _time.CreateTimer(_ => Seen(session, exited: false), null, LastSeenInterval, LastSeenInterval);
            _timers.Add(timer);
        }
        exited.ContinueWith(
            _ =>
            {
                lock (_gate)
                {
                    timer.Dispose();
                    _timers.Remove(timer);
                    _running.Remove(game.Id);
                }
                if (!Seen(session, exited: true)) return;
                Note($"\"{game.Name}\" exited.");
                Changed?.Invoke();
            },
            TaskContinuationOptions.ExecuteSynchronously);
        return null;
    }

    /// <summary>The name to offer for a game when the player picks its executable.</summary>
    public static string SuggestName(string executablePath)
    {
        var product = FileVersionInfo.GetVersionInfo(executablePath).ProductName;
        return string.IsNullOrWhiteSpace(product) ? Path.GetFileNameWithoutExtension(executablePath) : product.Trim();
    }

    /// <summary>
    /// Closes the library and releases the database. A session still running stays open in the database and is
    /// closed at its last-seen time by the next <see cref="Open"/>.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var timer in _timers) timer.Dispose();
            _db.Dispose();
        }
    }

    // Writes "now" as the session's last-seen time and closes it once its process has exited. A session that is
    // already closed never changes again. False when there was nothing left to write to.
    bool Seen(long session, bool exited)
    {
        lock (_gate)
        {
            return !_disposed && Execute(
                "UPDATE sessions SET last_seen = $now, closed = $closed WHERE id = $id AND closed = 0",
                ("$now", Now()), ("$closed", exited), ("$id", session)) == 1;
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
