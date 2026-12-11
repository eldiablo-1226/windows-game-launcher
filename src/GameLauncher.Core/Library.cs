using System.Diagnostics;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Core;

/// <summary>One entry in the library.</summary>
public sealed record Game(string Name);

/// <summary>Why a game could not be added.</summary>
public enum AddGameFailure
{
    AlreadyInLibrary,
}

/// <summary>The game that was added, or the reason it was refused.</summary>
public sealed record AddGameResult(Game? Game, AddGameFailure? Failure);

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
    ];

    // ponytail: one connection and no locking, because every call comes from the interface thread.
    // Add a lock (or a connection per call) with the first background caller.
    readonly SqliteConnection _db;

    Library(string dataFolder)
    {
        Directory.CreateDirectory(dataFolder);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataFolder, "library.db"),
            Pooling = false, // a pooled connection would keep the file open after Dispose
        }.ToString());
        _db.Open();
        try
        {
            Execute("PRAGMA journal_mode = WAL");
            Migrate();
        }
        catch
        {
            _db.Dispose();
            throw;
        }
    }

    /// <summary>Opens the library stored in <paramref name="dataFolder"/>, creating it when missing.</summary>
    public static Library Open(string dataFolder) => new(dataFolder);

    public IReadOnlyList<Game> GetGames()
    {
        using var command = Command("SELECT name FROM games ORDER BY id");
        using var reader = command.ExecuteReader();
        var games = new List<Game>();
        while (reader.Read()) games.Add(new Game(reader.GetString(0)));
        return games;
    }

    public AddGameResult AddManualGame(string executablePath, string name)
    {
        // The source key is the path as Windows compares it: absolute and case-insensitive (SQLite's NOCASE
        // folds ASCII only).
        var path = Path.GetFullPath(executablePath);
        var added = Execute(
            """
            INSERT INTO games (source, source_key, name, executable) VALUES ('Manual', $key, $name, $path)
            ON CONFLICT (source, source_key) DO NOTHING
            """,
            ("$key", path.ToUpperInvariant()), ("$name", name), ("$path", path));
        return added == 1 ? new(new Game(name), null) : new(null, AddGameFailure.AlreadyInLibrary);
    }

    /// <summary>The name to offer for a game when the player picks its executable.</summary>
    public static string SuggestName(string executablePath)
    {
        var product = FileVersionInfo.GetVersionInfo(executablePath).ProductName;
        return string.IsNullOrWhiteSpace(product) ? Path.GetFileNameWithoutExtension(executablePath) : product.Trim();
    }

    /// <summary>Closes the library and releases the database.</summary>
    public void Dispose() => _db.Dispose();

    void Migrate()
    {
        using var read = Command("PRAGMA user_version");
        for (var version = (long)read.ExecuteScalar()!; version < Migrations.Length; version++)
        {
            using var transaction = _db.BeginTransaction();
            Execute(Migrations[version]);
            Execute($"PRAGMA user_version = {version + 1}");
            transaction.Commit();
        }
    }

    // A single statement is its own transaction; anything larger opens one explicitly.
    int Execute(string sql, params ReadOnlySpan<(string Name, object Value)> parameters)
    {
        using var command = Command(sql, parameters);
        return command.ExecuteNonQuery();
    }

    SqliteCommand Command(string sql, params ReadOnlySpan<(string Name, object Value)> parameters)
    {
        var command = _db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }
}
