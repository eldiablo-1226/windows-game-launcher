using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// The genres of games, as the library hands them out: the genres present, a filter of the grid by one, and what is
// known of a game. What the online sources found is written here as the pass writes it (RawgTests).
public sealed class GenreTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly Library _library;

    public GenreTests() => _library = Library.Open(_dataFolder, time: new FakeTimeProvider());

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_dataFolder, recursive: true);
    }

    // Genre ids as RAWG has them.
    const long Shooter = 2, RolePlaying = 5, Puzzle = 7, Platformer = 83;

    // --- AC 14: the genres present, and the filter beside view, search, sort and not installed.

    [Fact]
    public void Only_genres_some_game_has_are_listed_and_a_genre_filters_within_the_view_search_sort_and_not_installed()
    {
        var (portal, halfLife, gone) = Three(RawgTests.AddSteamGames(_dataFolder,
            ("620", "Portal 2"), ("220", "Half-Life 2"), ("7", "Uninstalled Shooter")));
        var doom = _library.AddManualGame(@"C:\Games\DOOM\doom.exe", "DOOM").Game!.Id;
        var braid = _library.AddManualGame(@"C:\Games\Braid\braid.exe", "Braid").Game!.Id;
        _library.AddManualGame(@"C:\Games\Notes\notes.exe", "Notes"); // no genres
        Genres((Platformer, "Platformer"), (Shooter, "Shooter"), (Puzzle, "Puzzle"), (RolePlaying, "RPG"));
        Give(portal, Puzzle, Shooter);
        Give(halfLife, Shooter);
        Give(gone, Shooter);
        Give(doom, Shooter);
        Give(braid, Platformer, Puzzle);
        Sql($"UPDATE games SET installed = 0 WHERE id = {gone}");
        Sql($"UPDATE games SET imported_time = 60000 WHERE id = {halfLife}");
        Sql($"UPDATE games SET imported_time = 120000 WHERE id = {portal}");
        _library.SetFavorite(Game(halfLife), true);
        _library.SetHidden(Game(doom), true);

        // RPG is a genre some game had once, which none has now.
        Assert.Equal(
            [new Genre(Shooter, "Shooter"), new Genre(Puzzle, "Puzzle"), new Genre(Platformer, "Platformer")],
            _library.GetGenres());

        Assert.Equal(["Half-Life 2", "Portal 2"], Names(_library.GetGames(genre: Shooter)));
        Assert.Equal(["Portal 2", "Half-Life 2"], Names(_library.GetGames(sort: SortOrder.TimePlayed, genre: Shooter)));
        Assert.Equal(["Portal 2"], Names(_library.GetGames(search: "PORTAL", genre: Shooter)));
        Assert.Equal(["Half-Life 2", "Portal 2", "Uninstalled Shooter"],
            Names(_library.GetGames(includeNotInstalled: true, genre: Shooter)));
        Assert.Equal(["Half-Life 2"], Names(_library.GetGames(view: View.Favorites, genre: Shooter)));
        Assert.Equal(["DOOM"], Names(_library.GetGames(view: View.Hidden, genre: Shooter)));
        Assert.Equal(["Portal 2"], Names(_library.GetGames(view: View.Steam, genre: Puzzle)));
        Assert.Equal(["Braid"], Names(_library.GetGames(view: View.Manual, genre: Puzzle)));
        Assert.Empty(_library.GetGames(genre: RolePlaying));
        Assert.Empty(_library.GetGames(genre: 9999));
        // No genre: every game, as before.
        Assert.Equal(["Braid", "Half-Life 2", "Notes", "Portal 2"], Names(_library.GetGames()));

        // What the genre leaves out of the view is told, and so are its games that are not installed.
        Assert.Equal((2, 4, 1), Counts(_library.GetLook(genre: Shooter)));
        Assert.Equal((1, 4, 0), Counts(_library.GetLook(search: "portal", genre: Shooter)));
        Assert.Equal((3, 5, 0), Counts(_library.GetLook(includeNotInstalled: true, genre: Shooter)));
        Assert.Equal((1, 2, 0), Counts(_library.GetLook(view: View.Manual, genre: Puzzle)));

        static (int, int, int) Counts(Look look) => (look.Games.Count, look.InView, look.NotInstalled);
    }

    // --- AC 15 (S8): the filter is an index lookup per game; without one, the genres are not read at all.

    [Fact]
    public void A_genre_filter_looks_each_game_up_by_the_primary_key_of_game_genres_and_no_filter_does_not_read_it()
    {
        var filtered = Plan(Library.GamesQuery(byGenre: true));
        var unfiltered = Plan(Library.GamesQuery(byGenre: false));

        // One lookup of the whole key per game: by the primary key, or, as the bundled SQLite picks, by the covering
        // index on game_id, which in a WITHOUT ROWID table carries the primary key's columns too. Never a scan.
        var lookup = Assert.Single(filtered, step => step.Contains(" gg "));
        Assert.StartsWith("SEARCH gg ", lookup);
        Assert.Matches(@"USING (PRIMARY KEY|COVERING INDEX game_genres_game) \((genre_id=\? AND game_id=\?|game_id=\? AND genre_id=\?)\)", lookup);
        Assert.DoesNotContain("game_genres", Library.GamesQuery(byGenre: false));
        Assert.DoesNotContain(unfiltered, step => step.Contains("gg") || step.Contains("game_genres"));
    }

    // --- A look that finds nothing: the wider ones that do.

    [Fact]
    public void A_look_that_finds_nothing_names_the_wider_ones_that_find_games_and_how_many_the_least_wide_first()
    {
        var (portal, second, hades) = Three(RawgTests.AddSteamGames(_dataFolder,
            ("400", "Portal"), ("620", "Portal 2"), ("1145360", "Hades")));
        var braid = _library.AddManualGame(@"C:\Games\Braid\braid.exe", "Braid").Game!.Id;
        var osu = _library.AddManualGame(@"C:\Games\osu\osu.exe", "osu!").Game!.Id;
        Genres((Platformer, "Platformer"), (Shooter, "Shooter"), (Puzzle, "Puzzle"), (RolePlaying, "RPG"));
        Give(portal, Puzzle);
        Give(second, Puzzle, Shooter);
        Give(hades, RolePlaying);
        Give(braid, Platformer);
        Sql($"UPDATE games SET installed = 0 WHERE id = {hades}");
        _library.SetFavorite(Game(portal), true);
        _library.SetFavorite(Game(hades), true);
        _library.SetHidden(Game(osu), true);

        // One condition in the way: the genre, the games not installed left out, the view.
        Looks("portal", genre: Platformer, expected: new WiderLook(Widening.AllGenres, 2, false, View.All, null));
        Looks("hades", genre: RolePlaying, expected: new WiderLook(Widening.NotInstalled, 1, true, View.All, RolePlaying));
        Looks("portal", view: View.Manual, expected: new WiderLook(Widening.WholeLibrary, 2, false, View.All, null));
        Looks("portal", view: View.Hidden, expected: new WiderLook(Widening.WholeLibrary, 2, false, View.All, null));
        // Two of them: no look without one alone finds the game.
        Looks("hades", genre: Platformer, expected: new WiderLook(Widening.AllGenres, 1, true, View.All, null));
        Looks("hades", view: View.Manual, expected: new WiderLook(Widening.WholeLibrary, 1, true, View.All, null));
        Looks("hades", view: View.Manual, all: true, expected: new WiderLook(Widening.WholeLibrary, 1, true, View.All, null));
        // Several ways, but never one to the very games another leads to.
        Looks("portal", view: View.Favorites, genre: Platformer, expected:
            [new(Widening.AllGenres, 1, false, View.Favorites, null), new(Widening.WholeLibrary, 2, false, View.All, null)]);
        Looks("portal 2", view: View.Steam, genre: Platformer, expected: new WiderLook(Widening.AllGenres, 1, false, View.Steam, null));
        Looks("hades", view: View.Favorites, expected: new WiderLook(Widening.NotInstalled, 1, true, View.Favorites, null));
        // "hades" and "portal", typed with the other keyboard layout on.
        Looks("рфвуы", genre: RolePlaying, expected: new WiderLook(Widening.NotInstalled, 1, true, View.All, RolePlaying));
        Looks("зщкефд", view: View.Manual, expected: new WiderLook(Widening.WholeLibrary, 2, false, View.All, null));
        // With no search, the whole library is no answer: it is what the view was chosen from.
        Looks("", view: View.Favorites, genre: RolePlaying, expected:
            [new(Widening.AllGenres, 1, false, View.Favorites, null), new(Widening.NotInstalled, 1, true, View.Favorites, RolePlaying)]);
        Looks("  ", view: View.Manual, genre: Puzzle, expected: new WiderLook(Widening.AllGenres, 1, false, View.Manual, null));
        // Nowhere; and of a hidden game nothing is said outside its own view.
        Looks("zelda", genre: Shooter);
        Looks("zelda", view: View.Steam);
        Looks("osu");
        Looks("osu", view: View.Favorites);
        // A view that has games is never without a way to them.
        _library.SetFavorite(Game(portal), false);
        Looks("", view: View.Favorites, genre: Platformer, expected: new WiderLook(Widening.AllGenres, 1, true, View.Favorites, null));

        void Looks(string search, View view = View.All, long? genre = null, bool all = false, params WiderLook[] expected)
        {
            Assert.Empty(_library.GetGames(search, includeNotInstalled: all, view: view, genre: genre));
            Assert.Equal(expected, _library.GetWiderLooks(search, all, view, genre));
            // Asked as it says, the library has as many games.
            Assert.All(expected, look => Assert.Equal(look.Count,
                _library.GetGames(search, SortOrder.Name, look.IncludeNotInstalled, look.View, look.Genre).Count));
        }
    }

    // --- AC 11: only what is known.

    [Fact]
    public void A_games_info_holds_only_what_is_known_and_its_link_as_its_rule_says()
    {
        var games = RawgTests.AddSteamGames(_dataFolder,
            ("1", "Not asked"), ("2", "Steam's own"), ("3", "By name"), ("4", "First result"), ("5", "No match"),
            ("6", "By the player"), ("7", "Unlinked"), ("8", "Failed once"));
        Genres((Puzzle, "Puzzle"), (Shooter, "Shooter"));
        Sql($"""
            INSERT INTO online (game_id, link_rule, rawg_id, rawg_name, summary, developer, released, failed_runs) VALUES
                ({games[1]}, NULL, NULL, NULL, NULL, 'Valve', 1303084800, 0),
                ({games[2]}, 'exact', 73, 'By name (2016)', 'Portals.', NULL, NULL, 0),
                ({games[3]}, 'first', 74, 'First', NULL, NULL, 1303084800, 0),
                ({games[4]}, 'none', NULL, NULL, NULL, NULL, NULL, 0),
                ({games[5]}, 'player', 75, NULL, '', '', NULL, 0),
                ({games[6]}, 'unlinked', NULL, NULL, NULL, NULL, NULL, 0),
                ({games[7]}, NULL, NULL, NULL, NULL, NULL, NULL, 1)
            """);
        Give(games[5], Shooter, Puzzle);

        var day = new DateOnly(2011, 4, 18);
        Assert.Equal((null, null, null, LinkState.NotAsked, null), Known(games[0]));
        // Known without a link, as a Steam game's is, which is never linked.
        Assert.Equal((null, "Valve", day, LinkState.NotAsked, null), Known(games[1]));
        Assert.Equal(("Portals.", null, null, LinkState.Linked, new(73, "By name (2016)", null)), Known(games[2]));
        Assert.Equal((null, null, day, LinkState.Linked, new(74, "First", 2011)), Known(games[3]));
        Assert.Equal((null, null, null, LinkState.NoMatch, null), Known(games[4]));
        // An empty text is nothing known; and an entry is shown by its name, so there is none until that is known.
        Assert.Equal((null, null, null, LinkState.LinkedByPlayer, null), Known(games[5]));
        Assert.Equal((null, null, null, LinkState.UnlinkedByPlayer, null), Known(games[6]));
        Assert.Equal((null, null, null, LinkState.NotAsked, null), Known(games[7]));
        Assert.Equal([new Genre(Shooter, "Shooter"), new Genre(Puzzle, "Puzzle")], Info(games[5]).Genres);
        Assert.All(games.Where(game => game != games[5]), game => Assert.Empty(Info(game).Genres));

        // Once the library is closed, nothing is known, and nothing throws.
        var game = Game(games[5]);
        _library.Dispose();
        var closed = _library.GetInfo(game);
        Assert.Equal(new GameInfo(null, null, null, closed.Genres, LinkState.NotAsked, null), closed);
        Assert.Empty(closed.Genres);
        Assert.Empty(_library.GetGenres());
    }

    // --- The benchmark asks about its games anew at every run (ticket 14, N7).

    [Fact]
    public void Forgetting_what_is_known_of_the_games_leaves_the_games_and_their_covers_as_they_are()
    {
        var game = RawgTests.AddSteamGames(_dataFolder, ("620", "Portal 2"))[0];
        Genres((Puzzle, "Puzzle"));
        Give(game, Puzzle);
        Sql($"""
            INSERT INTO online (game_id, developer, sgdb_cover_asked) VALUES ({game}, 'Valve', 1);
            INSERT INTO steam_descriptions (game_id, language, text) VALUES ({game}, 'english', 'Portals.');
            UPDATE games SET cover = 'portal.png', cover_from_sgdb = 1 WHERE id = {game}
            """);
        const string games = "SELECT group_concat(name || cover || cover_from_sgdb) FROM games";
        const string known = """
            SELECT (SELECT count(*) FROM online) || (SELECT count(*) FROM steam_descriptions) ||
                (SELECT count(*) FROM game_genres) || (SELECT count(*) FROM genres)
            """;
        Assert.Equal(("Portal 2portal.png1", "1111"), (Ask(games), Ask(known)));

        _library.ForgetOnlineData();

        Assert.Equal(("Portal 2portal.png1", "0000"), (Ask(games), Ask(known)));
        Assert.Empty(_library.GetGenres());
    }

    // --- Helpers.

    static (long, long, long) Three(List<long> ids) => (ids[0], ids[1], ids[2]);

    static List<string> Names(IReadOnlyList<Game> games) => [.. games.Select(game => game.Name)];

    Game Game(long id) => _library.GetGames(includeNotInstalled: true).Concat(_library.GetGames(view: View.Hidden))
        .First(game => game.Id == id);

    GameInfo Info(long id) => _library.GetInfo(Game(id));

    // What is known of a game, but its genres.
    (string?, string?, DateOnly?, LinkState, RawgEntry?) Known(long id)
    {
        var info = Info(id);
        return (info.Summary, info.Developer, info.Released, info.Link, info.Entry);
    }

    // Genres as RAWG names them, written as the pass writes them.
    void Genres(params (long Id, string Name)[] genres)
    {
        foreach (var (id, name) in genres) Sql($"INSERT INTO genres (id, name) VALUES ({id}, '{name}')");
    }

    void Give(long game, params long[] genres)
    {
        foreach (var genre in genres) Sql($"INSERT INTO game_genres (genre_id, game_id) VALUES ({genre}, {game})");
    }

    // How SQLite runs a query of the library, step by step, on the library's own file.
    List<string> Plan(string query)
    {
        using var db = Connection();
        using var command = db.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + query;
        (string Name, object Value)[] parameters =
            [("$all", false), ("$hidden", false), ("$favorites", false), ("$recent", false), ("$source", DBNull.Value), ("$genre", Shooter)];
        foreach (var (name, value) in parameters)
        {
            if (query.Contains(name)) command.Parameters.AddWithValue(name, value);
        }
        using var reader = command.ExecuteReader();
        var steps = new List<string>();
        while (reader.Read()) steps.Add(reader.GetString(3));
        return steps;
    }

    SqliteConnection Connection()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_dataFolder, "library.db"),
            Pooling = false,
        }.ToString());
        db.Open();
        return db;
    }

    void Sql(string sql)
    {
        using var db = Connection();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    string? Ask(string sql)
    {
        using var db = Connection();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() as string;
    }
}
