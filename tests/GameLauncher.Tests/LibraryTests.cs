using GameLauncher.Core;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Tests;

public sealed class LibraryTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;

    public void Dispose() => Directory.Delete(_dataFolder, recursive: true);

    [Fact]
    public void A_manual_game_that_was_added_is_returned_by_a_query()
    {
        using var library = Library.Open(_dataFolder);

        library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");

        Assert.Equal(["Hollow"], library.GetGames().Select(g => g.Name));
    }

    [Fact]
    public void After_closing_and_reopening_from_the_same_folder_the_game_is_still_returned()
    {
        using (var library = Library.Open(_dataFolder))
            library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");

        using var reopened = Library.Open(_dataFolder);

        Assert.Equal(["Hollow"], reopened.GetGames().Select(g => g.Name));
    }

    [Fact]
    public void Adding_an_executable_that_is_already_in_the_library_is_refused_with_a_reason_and_creates_no_duplicate()
    {
        using var library = Library.Open(_dataFolder);
        library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");

        var result = library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow again");

        Assert.Equal(ManualGameFailure.AlreadyInLibrary, result.Failure);
        Assert.Null(result.Game);
        Assert.Equal(["Hollow"], library.GetGames().Select(g => g.Name));
    }

    [Theory]
    [InlineData(@"C:\Games\Hollow\hollow.exe", @"c:\games\hollow\HOLLOW.EXE")]
    [InlineData(@"C:\Games\Hollow\hollow.exe", @"C:\Games\Other\..\Hollow\hollow.exe")]
    [InlineData(@"C:\Games\Hollow\hollow.exe", @"C:/Games/Hollow/hollow.exe")]
    [InlineData(@"D:\Игры\Сталкер\stalker.exe", @"d:\игры\сталкер\STALKER.EXE")]
    public void The_same_executable_spelled_differently_is_still_a_duplicate(string first, string second)
    {
        using var library = Library.Open(_dataFolder);
        library.AddManualGame(first, "First");

        var result = library.AddManualGame(second, "Second");

        Assert.Equal(ManualGameFailure.AlreadyInLibrary, result.Failure);
        Assert.Equal(["First"], library.GetGames().Select(g => g.Name));
    }

    [Fact]
    public void The_suggested_name_of_an_executable_without_a_product_name_is_its_file_name_without_the_extension()
    {
        var executable = Path.Combine(_dataFolder, "Hollow Knight.exe");
        File.WriteAllText(executable, "not a real executable");

        Assert.Equal("Hollow Knight", Library.SuggestName(executable));
    }

    [Fact]
    public void The_suggested_name_of_an_executable_with_a_product_name_is_that_product_name()
    {
        // The product name of this test assembly is set in its project file.
        var fileWithProductName = typeof(LibraryTests).Assembly.Location;

        Assert.Equal("Hollow Knight: Test Edition", Library.SuggestName(fileWithProductName));
    }

    [Fact]
    public void The_suggested_name_has_its_symbols_repaired_when_the_file_stores_them_as_UTF8_read_through_code_page_1252()
    {
        // Some of Windows 11's own files are built this way: charmap.exe stores "MicrosoftÂ® WindowsÂ® Operating
        // System". The fixture is a copy of this test assembly with a name mangled the same way, and of the same
        // length, written over its product name.
        var bytes = File.ReadAllBytes(typeof(LibraryTests).Assembly.Location);
        var productName = System.Text.Encoding.Unicode.GetBytes("Hollow Knight: Test Edition");
        for (int at; (at = bytes.AsSpan().IndexOf(productName)) >= 0;)
            System.Text.Encoding.Unicode.GetBytes("Hollow KnightÂ® Fan Edition").CopyTo(bytes, at);
        var fileWithMangledProductName = Path.Combine(_dataFolder, "mangled.dll");
        File.WriteAllBytes(fileWithMangledProductName, bytes);

        Assert.Equal("Hollow Knight® Fan Edition", Library.SuggestName(fileWithMangledProductName));
    }

    [Fact]
    public void How_the_player_last_had_the_library_shown_is_there_after_reopening()
    {
        using (var library = Library.Open(_dataFolder))
        {
            Assert.Equal(SortOrder.Name, library.Sort);
            Assert.False(library.ShowNotInstalled);
            Assert.Null(library.WindowPlace);

            library.Sort = SortOrder.TimePlayed;
            library.ShowNotInstalled = true;
            library.WindowPlace = new(-1920, 40, -320, 1040, Maximized: true); // on a screen to the left of the first
        }

        using (var library = Library.Open(_dataFolder))
        {
            Assert.Equal(SortOrder.TimePlayed, library.Sort);
            Assert.True(library.ShowNotInstalled);
            Assert.Equal(new WindowPlace(-1920, 40, -320, 1040, Maximized: true), library.WindowPlace);

            library.Sort = SortOrder.Name;
            library.ShowNotInstalled = false;
            library.WindowPlace = new(10, 20, 1610, 1020, Maximized: false);
        }

        using var reopened = Library.Open(_dataFolder);
        Assert.Equal(SortOrder.Name, reopened.Sort);
        Assert.False(reopened.ShowNotInstalled);
        Assert.Equal(new WindowPlace(10, 20, 1610, 1020, Maximized: false), reopened.WindowPlace);
    }

    // A library from a later version, or one edited by hand: never a reason not to start, nor for a window of no size.
    [Theory]
    [InlineData("sort", "Loudness")]
    [InlineData("sort", "7")]
    [InlineData("window", "in the corner")]
    [InlineData("window", "null")]
    [InlineData("window", "{}")]
    [InlineData("window", """{"Left":300,"Top":100,"Right":200,"Bottom":900}""")]
    public void A_way_of_showing_the_library_that_cannot_be_read_is_the_one_it_starts_with(string setting, string value)
    {
        Library.Open(_dataFolder).Dispose();
        Sql(Path.Combine(_dataFolder, "library.db"), $"INSERT INTO settings (key, value) VALUES ('{setting}', '{value}')");

        using var library = Library.Open(_dataFolder);

        Assert.Equal(SortOrder.Name, library.Sort);
        Assert.Null(library.WindowPlace);
    }

    [Fact]
    public void A_database_at_the_previous_schema_version_opens_migrates_and_keeps_its_games_and_a_copy_of_the_old_file_exists()
    {
        // Schema version 1, exactly as the first release wrote it.
        Sql(Path.Combine(_dataFolder, "library.db"), """
            CREATE TABLE games (
                id INTEGER PRIMARY KEY,
                source TEXT NOT NULL,
                source_key TEXT NOT NULL,
                name TEXT NOT NULL,
                executable TEXT,
                UNIQUE (source, source_key)
            ) STRICT;
            INSERT INTO games (source, source_key, name, executable)
            VALUES ('Manual', 'C:\GAMES\HOLLOW\HOLLOW.EXE', 'Hollow', 'C:\Games\Hollow\hollow.exe');
            PRAGMA user_version = 1
            """);

        using var library = Library.Open(_dataFolder);

        var game = Assert.Single(library.GetGames());
        Assert.Equal("Hollow", game.Name);
        Assert.Equal(TimeSpan.Zero, game.TimePlayed);
        Assert.Null(game.Cover);
        Assert.Equal(new ManualDetails(@"C:\Games\Hollow\hollow.exe", "", null), game.Manual); // no arguments, the executable's folder
        Assert.Equal(ManualGameFailure.AlreadyInLibrary, library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Again").Failure);
        var copy = Path.Combine(_dataFolder, "library.v1.db");
        Assert.Equal(1L, Sql(copy, "PRAGMA user_version"));
        Assert.Equal("Hollow", Sql(copy, "SELECT name FROM games"));
    }

    [Fact]
    public void A_database_written_by_a_newer_version_is_refused_and_left_as_it_was()
    {
        using (var library = Library.Open(_dataFolder))
            library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");
        var file = Path.Combine(_dataFolder, "library.db");
        Sql(file, "PRAGMA user_version = 99");

        Assert.Throws<LibraryTooNewException>(() => Library.Open(_dataFolder));

        Assert.Equal(99L, Sql(file, "PRAGMA user_version"));
        Assert.Equal("Hollow", Sql(file, "SELECT name FROM games"));
        Assert.Equal(["library.db"], Directory.GetFiles(_dataFolder).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(false)] // not a database at all
    [InlineData(true)] // a database cut off in the middle
    public void A_library_file_that_cannot_be_read_is_refused_with_the_reason_logged_and_left_as_it_was(bool cutOff)
    {
        var file = Path.Combine(_dataFolder, "library.db");
        if (cutOff)
        {
            using (var library = Library.Open(_dataFolder))
                library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");
            File.WriteAllBytes(file, File.ReadAllBytes(file)[..5000]);
            Directory.Delete(Path.Combine(_dataFolder, "logs"), recursive: true);
        }
        else
        {
            File.WriteAllText(file, "This was a library once. Now it is a text file of the same name.");
        }
        var damaged = File.ReadAllBytes(file);

        var refusal = Assert.Throws<LibraryUnreadableException>(() => Library.Open(_dataFolder));

        // Not deleted, not rewritten, not repaired; and a refusal is not a crash.
        Assert.Equal(damaged, File.ReadAllBytes(file));
        Assert.Equal(["library.db"], Directory.GetFiles(_dataFolder).Select(Path.GetFileName));
        // The reason is in the log folder the refusal points to.
        Assert.Equal(Path.Combine(_dataFolder, "logs"), refusal.LogFolder);
        var log = File.ReadAllText(Assert.Single(Directory.GetFiles(refusal.LogFolder)));
        Assert.Contains(refusal.InnerException!.Message, log);
    }

    // Reads and writes a database file directly, for the states no current build can produce.
    static object? Sql(string file, string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
