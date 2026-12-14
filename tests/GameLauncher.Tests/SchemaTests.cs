using System.Globalization;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Tests;

// Schema version 9, which keeps what the online sources find, and the way back from it to 8 for an earlier
// launcher. A library of an earlier version is built here as that launcher wrote it: by its migrations, in SQL.
// LibraryTests has the migration from the first version and the refusal of a newer one.
public sealed class SchemaTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;

    public void Dispose() => Directory.Delete(_dataFolder, recursive: true);

    string LibraryFile => Path.Combine(_dataFolder, "library.db");
    string Covers => Path.Combine(_dataFolder, "covers");

    // --- Up to 9.

    [Fact]
    public void A_version_8_library_migrates_to_9_keeping_its_games_sessions_covers_and_imports_and_a_copy_of_it()
    {
        WriteVersion8();

        using var library = Library.Open(_dataFolder);

        Assert.Equal(
            [
                new Game(1, "Portal 2", TimeSpan.FromMinutes(130), DateTimeOffset.FromUnixTimeMilliseconds(946684800000),
                    Path.Combine(Covers, "1-portal.jpg"), false, true, true, false, null),
                new Game(2, "Hollow", TimeSpan.FromMinutes(15), DateTimeOffset.FromUnixTimeMilliseconds(2000000),
                    Path.Combine(Covers, "2-hollow.ico"), true, true, false, true,
                    new(@"C:\Games\Hollow\hollow.exe", "-windowed", null)),
            ],
            AllGames(library));
        Assert.Equal(9L, Sql(LibraryFile, "PRAGMA user_version"));
        Assert.Equal(0L, Sql(LibraryFile, "SELECT COUNT(*) FROM games WHERE cover_from_sgdb <> 0"));
        Assert.Equal(0L, Sql(LibraryFile,
            "SELECT (SELECT COUNT(*) FROM online) + (SELECT COUNT(*) FROM genres) + (SELECT COUNT(*) FROM game_genres) + " +
            "(SELECT COUNT(*) FROM steam_descriptions)"));
        var copy = Path.Combine(_dataFolder, "library.v8.db");
        Assert.Equal(8L, Sql(copy, "PRAGMA user_version"));
        Assert.Equal(Shape(Version8()), Shape(copy));
        Assert.Equal(2L, Sql(copy, "SELECT COUNT(*) FROM sessions"));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(99)]
    public void A_library_from_a_newer_launcher_is_refused_and_left_byte_for_byte_as_it_was(int version)
    {
        using (var library = Library.Open(_dataFolder)) library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");
        Sql(LibraryFile, $"PRAGMA user_version = {version}");
        var bytes = File.ReadAllBytes(LibraryFile);

        Assert.Throws<LibraryTooNewException>(() => Library.Open(_dataFolder));

        Assert.Equal(bytes, File.ReadAllBytes(LibraryFile));
        Assert.Equal(["library.db"], Directory.GetFiles(_dataFolder).Select(Path.GetFileName));
    }

    // What each column of "online" is. ClearLinkData is to be written from this: bookkeeping stays, link data goes with
    // the link, art data goes with it for games added by hand only. A column added to "online" has to be put in one.
    static readonly string[] Bookkeeping = ["game_id", "generation", "failed_runs"];
    static readonly string[] LinkData = ["link_rule", "igdb_id", "steam_app_id", "summary", "developer", "released"];
    static readonly string[] ArtData = ["sgdb_id", "sgdb_cover_asked", "sgdb_hero"];

    [Fact]
    public void Every_column_of_the_online_table_is_bookkeeping_link_data_or_art_data()
    {
        using (Library.Open(_dataFolder)) { }

        var columns = Rows(LibraryFile, "SELECT name FROM pragma_table_info('online')");

        string[] classified = [.. Bookkeeping, .. LinkData, .. ArtData];
        Assert.Empty(columns.Except(classified));
        // And each in one class only, and no class names a column that is not there.
        Assert.Equal(columns.Order(StringComparer.Ordinal), classified.Order(StringComparer.Ordinal));
    }

    // --- Back to 8 (R9).

    [Fact]
    public void Undoing_schema_9_takes_out_what_the_online_sources_found_and_keeps_everything_else()
    {
        string sgdbKey = $"sgdb{Guid.NewGuid():N}", clientId = $"client{Guid.NewGuid():N}", secret = $"secret{Guid.NewGuid():N}";
        using (var library = Library.Open(_dataFolder))
        {
            library.SetKey(OnlineKey.SteamGridDb, sgdbKey);
            library.SetKey(OnlineKey.TwitchClientId, clientId);
            library.SetKey(OnlineKey.TwitchClientSecret, secret);
        }
        // Portal 2 has Steam's own cover; Half-Life 2 a SteamGridDB stand-in while Steam's is missing; Hollow, added by
        // hand, a cover from SteamGridDB. Each has sessions; two are linked, with genres; Steam has descriptions.
        Sql(LibraryFile, """
            INSERT INTO games (id, source, source_key, name, install_folder, cover, cover_from_sgdb, favorite, imported_time, imported_last_played)
            VALUES (1, 'Steam', '620', 'Portal 2', 'C:\Steam\steamapps\common\Portal 2', '1-steam.jpg', 0, 1, 3600000, 946684800000),
                   (2, 'Steam', '220', 'Half-Life 2', 'C:\Steam\steamapps\common\Half-Life 2', '2-sgdb.png', 1, 0, NULL, NULL);
            INSERT INTO games (id, source, source_key, name, executable, cover, cover_is_icon, cover_from_sgdb, hidden)
            VALUES (3, 'Manual', 'C:\GAMES\HOLLOW\HOLLOW.EXE', 'Hollow', 'C:\Games\Hollow\hollow.exe', '3-sgdb.png', 0, 1, 1);
            INSERT INTO sessions (game_id, started, last_seen, closed)
            VALUES (1, 1000000, 1600000, 1), (2, 2000000, 2300000, 1), (3, 3000000, 3900000, 1), (3, 5000000, 5060000, 1);
            INSERT INTO online (game_id, generation, failed_runs, link_rule, igdb_id, steam_app_id, summary, developer, released, sgdb_id, sgdb_cover_asked, sgdb_hero)
            VALUES (1, 0, 0, 'appid', 72, '620', 'Thinking with portals.', 'Valve', 1303171200, NULL, 1, ''),
                   (2, 0, 1, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 1, NULL),
                   (3, 2, 0, 'player', 7351, NULL, 'A knight.', 'Team Cherry', 1487203200, 99, 1, '3-hero.png');
            INSERT INTO genres (id, name) VALUES (9, 'Puzzle'), (31, 'Adventure');
            INSERT INTO game_genres (genre_id, game_id) VALUES (9, 1), (31, 1), (31, 3);
            INSERT INTO steam_descriptions (game_id, language, text)
            VALUES (1, 'english', 'Portal 2.'), (1, 'russian', 'Портал 2.'), (2, 'english', '')
            """);
        Directory.CreateDirectory(Covers);
        foreach (var file in (string[])["1-steam.jpg", "2-sgdb.png", "2-sgdb.png.tint", "3-sgdb.png"])
            File.WriteAllBytes(Path.Combine(Covers, file), [1, 2, 3]);
        IReadOnlyList<Game> before;
        using (var library = Library.Open(_dataFolder)) before = AllGames(library);
        var sessions = Rows(LibraryFile, "SELECT * FROM sessions ORDER BY id");
        var settings = Rows(LibraryFile, "SELECT * FROM settings ORDER BY key");

        Assert.Equal(SchemaUndo.Done, Library.UndoSchema9(_dataFolder));

        // The tables, columns and indexes of a library that never had version 9.
        Assert.Equal(8L, Sql(LibraryFile, "PRAGMA user_version"));
        Assert.Equal(Shape(Version8()), Shape(LibraryFile));
        Assert.Equal(sessions, Rows(LibraryFile, "SELECT * FROM sessions ORDER BY id"));
        Assert.Equal(settings, Rows(LibraryFile, "SELECT * FROM settings ORDER BY key"));
        // The stand-in is gone, file and tint; Steam's own cover and the one of the game added by hand stay.
        Assert.Equal(["1-steam.jpg", "3-sgdb.png"], Directory.GetFiles(Covers).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        // The library as it was, for a way back from the way back.
        var copy = Path.Combine(_dataFolder, "library.v9.db");
        Assert.Equal(9L, Sql(copy, "PRAGMA user_version"));
        Assert.Equal(3L, Sql(copy, "SELECT COUNT(*) FROM online"));
        var log = string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(File.ReadAllText));
        Assert.Contains("Schema 9 undone", log);
        Assert.Contains("1 SteamGridDB cover(s) of Steam games were taken out", log);

        // This launcher takes it up to 9 again: every game as it was but the stand-in, the keys readable.
        using (var library = Library.Open(_dataFolder))
        {
            Assert.Equal(before.Select(game => game.Id == 2 ? game with { Cover = null } : game), AllGames(library));
            Assert.Equal(sgdbKey, library.ReadKey(OnlineKey.SteamGridDb));
            Assert.Equal(clientId, library.ReadKey(OnlineKey.TwitchClientId));
            Assert.Equal(secret, library.ReadKey(OnlineKey.TwitchClientSecret));
            Assert.Equal(KeyState.Unchecked, library.GetKeyState(OnlineSource.SteamGridDb));
            Assert.Equal(KeyState.Unchecked, library.GetKeyState(OnlineSource.Igdb));
        }
        Assert.Equal(9L, Sql(LibraryFile, "PRAGMA user_version"));
        // The cover SteamGridDB gave the game added by hand now reads as the player's own (N23).
        Assert.Equal(0L, Sql(LibraryFile, "SELECT COUNT(*) FROM games WHERE cover_from_sgdb <> 0"));
        // No key in the log, nor anywhere else.
        Assert.Empty(KeyTests.FilesContaining(_dataFolder, sgdbKey));
        Assert.Empty(KeyTests.FilesContaining(_dataFolder, clientId));
        Assert.Empty(KeyTests.FilesContaining(_dataFolder, secret));
    }

    [Theory]
    [InlineData(8, SchemaUndo.NothingToUndo)]
    [InlineData(10, SchemaUndo.TooNew)]
    public void Undoing_schema_9_of_a_library_at_another_version_leaves_it_byte_for_byte_as_it_was(int version, SchemaUndo expected)
    {
        if (version == 8)
        {
            WriteVersion8();
        }
        else
        {
            using (var library = Library.Open(_dataFolder)) library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");
            Sql(LibraryFile, $"PRAGMA user_version = {version}");
        }
        var bytes = File.ReadAllBytes(LibraryFile);
        var files = Directory.GetFiles(_dataFolder).Select(Path.GetFileName).ToList();

        Assert.Equal(expected, Library.UndoSchema9(_dataFolder));

        Assert.Equal(bytes, File.ReadAllBytes(LibraryFile));
        Assert.Equal(files, Directory.GetFiles(_dataFolder).Select(Path.GetFileName)); // no copy either
    }

    [Fact]
    public void Undoing_schema_9_where_there_is_no_library_changes_nothing_and_creates_nothing()
    {
        var empty = Path.Combine(_dataFolder, "never opened");

        Assert.Equal(SchemaUndo.NothingToUndo, Library.UndoSchema9(empty));

        Assert.False(Directory.Exists(empty));
    }

    [Fact]
    public void Undoing_schema_9_that_fails_part_way_leaves_the_library_at_9_as_it_was()
    {
        using (var library = Library.Open(_dataFolder)) library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");
        // Something the down-script does not expect: a view that names the column it drops, so that dropping it fails.
        Sql(LibraryFile, "CREATE VIEW sgdb_covers AS SELECT id FROM games WHERE cover_from_sgdb = 1");
        var shape = Shape(LibraryFile);

        Assert.Equal(SchemaUndo.Failed, Library.UndoSchema9(_dataFolder));

        Assert.Equal(9L, Sql(LibraryFile, "PRAGMA user_version"));
        Assert.Equal(shape, Shape(LibraryFile));
        Assert.Equal("Hollow", Sql(LibraryFile, "SELECT name FROM games"));
        var log = string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(File.ReadAllText));
        Assert.Contains("Schema 9 could not be undone; the library is as it was", log);
    }

    // Steam's Portal 2 and Hollow, added by hand, as the launcher before the online sources left them: each with a
    // cover, a session and a flag, Portal 2 with what Steam had recorded as played.
    void WriteVersion8()
    {
        foreach (var migration in Library.Migrations[..8]) Sql(LibraryFile, migration);
        // The journal mode last: the only statement here that answers with a row.
        Sql(LibraryFile, """
            INSERT INTO games (id, source, source_key, name, install_folder, cover, favorite, imported_time, imported_last_played)
            VALUES (1, 'Steam', '620', 'Portal 2', 'C:\Steam\steamapps\common\Portal 2', '1-portal.jpg', 1, 7200000, 946684800000);
            INSERT INTO games (id, source, source_key, name, executable, cover, cover_is_icon, hidden, arguments)
            VALUES (2, 'Manual', 'C:\GAMES\HOLLOW\HOLLOW.EXE', 'Hollow', 'C:\Games\Hollow\hollow.exe', '2-hollow.ico', 1, 1, '-windowed');
            INSERT INTO sessions (game_id, started, last_seen, closed) VALUES (1, 1000000, 1600000, 1), (2, 2000000, 2900000, 1);
            PRAGMA user_version = 8;
            PRAGMA journal_mode = WAL
            """);
    }

    // A library that never had version 9: the first eight migrations, and nothing in it. In a folder of its own.
    string Version8()
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(_dataFolder, "fresh")).FullName, "library.db");
        if (!File.Exists(file))
            foreach (var migration in Library.Migrations[..8]) Sql(file, migration);
        return file;
    }

    // Every game, hidden or not, installed or not, in the order of their ids.
    static IReadOnlyList<Game> AllGames(Library library) =>
    [
        .. library.GetGames(includeNotInstalled: true).Concat(library.GetGames(includeNotInstalled: true, view: View.Hidden))
            .OrderBy(game => game.Id),
    ];

    // The tables, their columns, indexes and foreign keys, as SQLite describes them.
    static List<string> Shape(string file) =>
    [
        .. Rows(file, """
            SELECT t.name, t.type, t.ncol, t.wr, t.strict, c.cid, c.name, c.type, c."notnull", c.dflt_value, c.pk
            FROM pragma_table_list AS t, pragma_table_info(t.name) AS c
            WHERE t.schema = 'main' AND t.name NOT LIKE 'sqlite%'
            ORDER BY t.name, c.cid
            """),
        .. Rows(file, """
            SELECT m.name, i.name, i."unique", i.origin, i.partial, c.seqno, c.name
            FROM sqlite_schema AS m, pragma_index_list(m.name) AS i, pragma_index_info(i.name) AS c
            WHERE m.type = 'table'
            ORDER BY m.name, i.name, c.seqno
            """),
        .. Rows(file, """
            SELECT m.name, f.id, f.seq, f."table", f."from", f."to", f.on_update, f.on_delete
            FROM sqlite_schema AS m, pragma_foreign_key_list(m.name) AS f
            WHERE m.type = 'table'
            ORDER BY m.name, f.id, f.seq
            """),
        .. Rows(file, "SELECT type, name FROM sqlite_schema WHERE type IN ('view', 'trigger') ORDER BY name"),
    ];

    // Reads and writes a database file directly, for the states no current build can produce.
    static object? Sql(string file, string sql)
    {
        using var db = Connect(file);
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    // Each row as its values joined by "|", null as "null".
    static List<string> Rows(string file, string sql)
    {
        using var db = Connect(file);
        using var command = db.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        List<string> rows = [];
        while (reader.Read())
        {
            rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount)
                .Select(at => reader.IsDBNull(at) ? "null" : Convert.ToString(reader.GetValue(at), CultureInfo.InvariantCulture))));
        }
        return rows;
    }

    static SqliteConnection Connect(string file)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        db.Open();
        return db;
    }
}
