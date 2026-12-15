using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// Where a cover came from, and who may take it away (R1): the player's own is never lost to the pass, nor the pass's to
// a page that had not seen it, and no file stays in the covers folder that no game has.
public sealed class CoverOriginTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly Library _library;

    static readonly byte[] Icon = CoverTests.Png(256, 256, blue: 200), Landed = CoverTests.Png(60, 90, green: 200);

    public CoverOriginTests()
    {
        _web = new(_time);
        // Never the player's Steam: there is none at the folder given.
        _library = Library.Open(Data, time: _time, steamFolder: Path.Combine(_root, "Steam"), web: _web);
    }

    string Data => Path.Combine(_root, "data");
    string Covers => Path.Combine(Data, "covers");

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    // --- The player's page, and a cover that arrived since it was opened.

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_cover_that_arrives_while_a_page_shows_the_icon_or_no_cover_survives_a_rename_from_that_page(bool icon)
    {
        var page = Add("Hollow", icon);
        var landed = Land(page);

        // What the page gives for a game whose cover it shows as the icon, or not at all: null.
        var renamed = _library.EditManualGame(page, page.Manual!.Executable, "Hollow Knight", coverImage: null).Game!;

        Assert.Equal(("Hollow Knight", landed, false), (renamed.Name, renamed.Cover, renamed.CoverIsIcon));
        Assert.Equal(Landed, File.ReadAllBytes(landed));
        Assert.Equal("0|1", Origin(page));
        Assert.Equal([landed], Files());
    }

    [Fact]
    public void A_cover_that_arrived_since_survives_a_new_executable_too_whose_icon_is_not_read()
    {
        var page = Add("Hollow", icon: true);
        var landed = Land(page);

        var moved = _library.EditManualGame(page, Executable("moved"), "Hollow", coverImage: null).Game!;

        Assert.Equal(landed, moved.Cover);
        Assert.Equal("0|1", Origin(page));
        Assert.Equal([landed], Files());
    }

    [Fact]
    public void A_game_without_a_cover_takes_the_icon_of_its_new_executable()
    {
        var page = Add("Hollow", icon: false);

        var moved = _library.EditManualGame(page, Executable("moved"), "Hollow", coverImage: null).Game!;

        Assert.True(moved.CoverIsIcon);
        Assert.Equal(Icon, File.ReadAllBytes(moved.Cover!)[^Icon.Length..]);
        Assert.Equal([moved.Cover!], Files());
    }

    [Fact]
    public void A_new_executables_icon_gives_way_to_a_cover_that_arrives_while_it_is_read()
    {
        var game = Add("Hollow", icon: true);
        var landed = LandOnce("AFTER UPDATE OF name ON games"); // at the very write that follows the reading

        var moved = _library.EditManualGame(game, Executable("moved"), "Hollow", coverImage: null).Game!;

        Assert.Equal(landed, moved.Cover);
        Assert.Equal("0|1", Origin(game));
        // The new icon's file is gone. The old one's is the pass's to delete, which here only a trigger stood in for.
        Assert.Equal([game.Cover!, landed], Files());
    }

    [Fact]
    public void A_cover_the_player_changes_is_theirs_whatever_arrived_and_the_file_the_game_had_by_then_goes()
    {
        var page = Add("Hollow", icon: true);
        Land(page);
        var picture = CoverTests.Png(60, 90, red: 200);

        // The page shows the icon still, and a picture is chosen there.
        var changed = _library.EditManualGame(page, page.Manual!.Executable, "Hollow", Picture(picture)).Game!;

        Assert.Equal(picture, File.ReadAllBytes(changed.Cover!));
        Assert.Equal("0|0", Origin(page));
        Assert.Equal([changed.Cover!], Files());

        // "Use the icon", from a page that shows SteamGridDB's cover.
        Land(changed);
        var iconed = _library.EditManualGame(Now(page), page.Manual.Executable, "Hollow", coverImage: null).Game!;

        Assert.Equal(Icon, File.ReadAllBytes(iconed.Cover!)[^Icon.Length..]);
        Assert.Equal("1|0", Origin(page));
        Assert.Equal([iconed.Cover!], Files());
    }

    [Fact]
    public void A_SteamGridDB_cover_the_page_shows_is_kept_by_an_edit_and_stays_SteamGridDBs()
    {
        var game = Add("Hollow", icon: true);
        var landed = Land(game);
        var page = Now(game);

        var renamed = _library.EditManualGame(page, page.Manual!.Executable, "Hollow Knight", page.Cover).Game!;

        Assert.Equal(landed, renamed.Cover);
        Assert.Equal("0|1", Origin(game));
        Assert.Equal([landed], Files());
    }

    // --- A game being added, and a pass that gives it a cover before its own is read.

    [Fact]
    public void A_picture_given_when_adding_wins_over_a_cover_that_landed_first_whose_file_goes()
    {
        LandOnce("AFTER INSERT ON games");
        var picture = CoverTests.Png(60, 90, red: 200);

        var game = _library.AddManualGame(Executable("hollow"), "Hollow", Picture(picture)).Game!;

        Assert.Equal(picture, File.ReadAllBytes(game.Cover!));
        Assert.Equal("0|0", Origin(game));
        Assert.Equal([game.Cover!], Files());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // a picture that cannot be shown: the icon stands in for it, and is no more than an icon
    public void An_icon_given_when_adding_gives_way_to_a_cover_that_landed_first(bool unusablePicture)
    {
        var landed = LandOnce("AFTER INSERT ON games");

        var game = _library.AddManualGame(
            Executable("hollow"), "Hollow", unusablePicture ? Picture("not a picture"u8.ToArray()) : null).Game!;

        Assert.Equal((landed, false), (game.Cover, game.CoverIsIcon));
        Assert.Equal("0|1", Origin(game));
        Assert.Equal([landed], Files());
    }

    // --- The pass, whose picture takes a while to come: it is kept only for the game it was looked for, while that has the
    // link and the cover it had then (R1, R2, R3).

    [Theory]
    [InlineData("UPDATE online SET generation = 1")]
    [InlineData("UPDATE online SET link_rule = 'unlinked'")]
    [InlineData("UPDATE online SET rawg_id = 7")]
    public async Task A_picture_on_its_way_when_its_games_link_changes_is_dropped_though_the_icon_is_as_it_was(string change)
    {
        var game = Add("Hollow", icon: true);
        var held = await PassUntil("cdn2.steamgriddb.com", "/grid/1.png");

        Sql(change);
        held.Release(FakeWeb.Bytes(Landed));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal((game.Cover, true), (Now(game).Cover, Now(game).CoverIsIcon));
        Assert.Equal("1|0", Origin(game));
        Assert.Equal([game.Cover!], Files());
        Assert.Equal("0|0", Sql("SELECT sgdb_cover_asked || '|' || failed_runs FROM online")); // it is asked again
        await AskAgain();
        Assert.Equal(Landed, File.ReadAllBytes(Now(game).Cover!));
        Assert.Equal([Now(game).Cover!], Files());
    }

    [Fact]
    public async Task A_search_begun_before_its_game_was_linked_settles_nothing_and_the_game_is_looked_for_again_by_its_link()
    {
        var game = Add("Hollow", icon: true);
        var held = await PassUntil("www.steamgriddb.com", "/api/v2/search/");
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online")); // no row yet: its stamp is (0, null, null)

        Sql($"INSERT INTO online (game_id, link_rule, rawg_id, rawg_name) VALUES ({game.Id}, 'player', 7, 'Hollow Knight (2017)')");
        held.Release(FakeWeb.Sgdb.Search((1, "Hollow")));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Single(_web.Sent);
        Assert.Equal("0|0", Sql("SELECT sgdb_cover_asked || '|' || COALESCE(sgdb_id, 0) FROM online"));
        Assert.Equal([game.Cover!], Files());
        await AskAgain();
        Assert.Equal("/api/v2/search/autocomplete/hollow%20knight", _web.Sent[1].Uri.AbsolutePath);
        Assert.Equal(2L, Sql("SELECT sgdb_id FROM online"));
        Assert.Equal(Landed, File.ReadAllBytes(Now(game).Cover!));
    }

    [Fact]
    public async Task A_picture_on_its_way_when_the_player_links_its_game_is_dropped_and_the_link_gets_a_cover_of_its_own()
    {
        var game = Add("Hollow", icon: true);
        var held = await PassUntil("cdn2.steamgriddb.com", "/grid/1.png");
        _library.SetKey(OnlineKey.Rawg, $"rawg{Guid.NewGuid():N}"); // made up
        _web.AnswerRawg(new Dictionary<string, FakeWeb.Rawg.Record[]> { ["Hollow"] = [new(7, "Hollow Knight")] });

        var linking = _library.LinkAsync(game, 7);
        await SteamTests.Eventually(() => _library.GetInfo(game).Link == LinkState.LinkedByPlayer);
        Assert.Equal(game.Cover, Now(game).Cover); // the icon still, as when the picture was asked for
        held.Release(FakeWeb.Bytes(CoverTests.Png(60, 90, red: 200)));
        Assert.True(await _time.RunWithClock(linking, step: 250));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(Landed, File.ReadAllBytes(Now(game).Cover!));
        Assert.Equal("0|1", Origin(game));
        Assert.Equal([Now(game).Cover!], Files());
        Assert.Equal(["/grid/1.png", "/grid/2.png"], _web.Sent.Where(request => request.Uri.Host.StartsWith("cdn2"))
            .Select(request => request.Uri.AbsolutePath));
    }

    [Fact]
    public async Task A_cover_the_player_chooses_while_a_picture_is_on_its_way_is_kept_and_the_picture_leaves_no_file()
    {
        var game = Add("Hollow", icon: true);
        var held = await PassUntil("cdn2.steamgriddb.com", "/grid/1.png");

        var picture = CoverTests.Png(60, 90, red: 200);
        var chosen = _library.EditManualGame(game, game.Manual!.Executable, "Hollow", Picture(picture)).Game!;
        held.Release(FakeWeb.Bytes(Landed));
        await _time.RunWithClock(_library.Online.Pass, step: 250);
        await AskAgain();

        Assert.Equal(chosen.Cover, Now(game).Cover);
        Assert.Equal(picture, File.ReadAllBytes(chosen.Cover!));
        Assert.Equal("0|0", Origin(game));
        Assert.Equal([chosen.Cover!], Files());
        Assert.DoesNotContain(_web.Sent.Skip(3), request => request.Uri.Host.EndsWith("steamgriddb.com")); // nor is it asked again
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // another is added, and gets the id the removed one had
    public async Task A_picture_for_a_game_that_was_removed_leaves_no_file_and_is_not_given_to_the_next_one_added(bool another)
    {
        var game = Add("Hollow", icon: false);
        var held = await PassUntil("cdn2.steamgriddb.com", "/grid/1.png");

        _library.RemoveManualGame(game);
        var next = another ? Add("Other", icon: false) : null;
        Assert.Equal(another ? game.Id : null, next?.Id);
        held.Release(FakeWeb.Bytes(Landed));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(next is null ? [] : new string?[] { null }, _library.GetGames().Select(now => now.Cover));
        Assert.False(Directory.Exists(Covers));
        // The other one's slot is settled by what was asked about it, and not by the removed one's answer.
        Assert.Equal(another ? 1L : 0L, (long)_web.Sent.Count(request => request.Uri.AbsolutePath.EndsWith("/other")));
    }

    // Lets the pass run, with a key of SteamGridDB, until it waits for this; what it knows is a game for each of two names.
    async Task<FakeWeb.Held> PassUntil(string host, string path)
    {
        FakeWeb.Sgdb.Picture Cover(int id) => new($"https://cdn2.steamgriddb.com/grid/{id}.png", 600, 900);
        _web.AnswerSteamGridDb(
            new Dictionary<string, (long, string)[]> { ["hollow"] = [(1, "Hollow")], ["hollow knight"] = [(2, "Hollow Knight")] },
            new Dictionary<string, FakeWeb.Sgdb.Picture[]> { ["/grids/game/1"] = [Cover(1)], ["/grids/game/2"] = [Cover(2)] });
        _web.On("cdn2.steamgriddb.com", "/", () => FakeWeb.Bytes(Landed));
        _library.SetKey(OnlineKey.SteamGridDb, $"sgdb{Guid.NewGuid():N}"); // made up
        var held = _web.Hold(host, path);
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived, step: 250);
        // Once it is let go, what is asked again is answered at once.
        if (host.StartsWith("cdn2")) _web.On(host, "/", () => FakeWeb.Bytes(Landed));
        else _web.On(host, path, () => FakeWeb.Sgdb.Search((2, "Hollow Knight")));
        return held;
    }

    Task AskAgain()
    {
        _library.AskOnlineAgain();
        return _time.RunWithClock(_library.Online.Pass, step: 250);
    }

    // --- The rule for whoever writes a cover next.

    [Fact]
    public void Every_statement_that_sets_a_games_cover_says_where_it_came_from()
    {
        var setters = new List<string>();
        foreach (var file in new[] { "Library.cs", "Library.Online.cs" })
        {
            foreach (var sql in Literals(File.ReadAllText(Path.Combine(CoreFolder(), file))))
            {
                foreach (var statement in sql.Split(';'))
                {
                    var set = Regex.Match(statement, @"\bUPDATE\s+games\s+SET\b(.*?)(\bWHERE\b|$)", RegexOptions.Singleline);
                    if (!Regex.IsMatch(set.Groups[1].Value, @"\bcover\b")) continue;
                    setters.Add(statement);
                    // The one that takes schema 9 away again drops the flag's column after it.
                    Assert.True(
                        set.Groups[1].Value.Contains("cover_from_sgdb") || sql.Contains("DROP COLUMN cover_from_sgdb"),
                        $"{file} sets a game's cover and not where it came from: {statement}");
                }
            }
        }
        Assert.Equal(2, setters.Count); // the one every writer goes through, and UndoSchema9's: the test sees them
    }

    // The text of every string literal of a C# source, over as many lines as it has.
    static IEnumerable<string> Literals(string source) =>
        Regex.Matches(
            source,
            """
              //[^\r\n]*                         # a comment, quotes and all
            | '(?:\\.|[^'\\\r\n])+'              # a character
            | "{3,}(?<text>.*?)"{3,}             # a raw string
            | "(?<text>(?:\\.|[^"\\\r\n])*)"     # a string
            """,
            RegexOptions.Singleline | RegexOptions.IgnorePatternWhitespace)
            .Where(match => match.Groups["text"].Success)
            .Select(match => match.Groups["text"].Value);

    static string CoreFolder([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "GameLauncher.Core");

    // --- Helpers.

    // An executable of the player's, with an icon or without one.
    string Executable(string name, bool icon = true)
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "games")).FullName, $"{name}.exe");
        if (icon) return CoverTests.WriteExecutableWithIcon(path, Icon);
        File.WriteAllText(path, "not a real executable");
        return path;
    }

    string Picture(byte[] content)
    {
        var path = Path.Combine(_root, $"{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, content);
        return path;
    }

    Game Add(string name, bool icon)
    {
        var game = _library.AddManualGame(Executable(name, icon), name).Game!;
        Assert.Equal(icon, game.CoverIsIcon);
        Assert.Equal(icon, game.Cover is not null);
        return game;
    }

    Game Now(Game game) => _library.GetGames().Single(now => now.Id == game.Id);

    // SteamGridDB's cover arrives as the pass writes it: in place of what the game has, whose file goes. Its file.
    string Land(Game game)
    {
        if (Now(game).Cover is { } had) File.Delete(had);
        var file = WriteLanded();
        Sql($"UPDATE games SET cover = '{Path.GetFileName(file)}', cover_is_icon = 0, cover_from_sgdb = 1 WHERE id = {game.Id}");
        return file;
    }

    // As Land, but from within the library's own next write of this kind, as if a pass wrote between two of its steps.
    string LandOnce(string moment)
    {
        var file = WriteLanded();
        Sql($"""
            CREATE TRIGGER landing {moment} BEGIN
                UPDATE games SET cover = '{Path.GetFileName(file)}', cover_is_icon = 0, cover_from_sgdb = 1 WHERE id = NEW.id;
            END
            """);
        return file;
    }

    string WriteLanded()
    {
        var file = Path.Combine(Directory.CreateDirectory(Covers).FullName, $"landed-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(file, Landed);
        return file;
    }

    // "cover_is_icon|cover_from_sgdb" of the game's row.
    string Origin(Game game) => (string)Sql($"SELECT cover_is_icon || '|' || cover_from_sgdb FROM games WHERE id = {game.Id}")!;

    // The files in the covers folder, those of games first.
    string[] Files() => [.. Directory.GetFiles(Covers).Order()];

    object? Sql(string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(Data, "library.db"),
            Pooling = false,
        }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
