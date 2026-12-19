using System.Net;
using System.Text;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// Which game of RAWG's a game added by hand is linked to (AC 19, C15, C19), what is searched for and when, and that a game
// a page waits for is searched for first (K6). RAWG is FakeWeb, answering searches from made-up records.
public sealed class MatchingTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<IReadOnlyCollection<long>> _dataChanged = []; // every OnlineDataChanged, of every library opened
    Library _library;
    int _added; // games added by hand so far, each with an executable of its own

    // RAWG, made up: the games a search for each name finds, in RAWG's order. A name not in it finds nothing.
    readonly Dictionary<string, FakeWeb.Rawg.Record[]> _searches = [];

    public MatchingTests()
    {
        _web = new(_time);
        _web.AnswerRawg(_searches);
        _library = Open();
        _library.SetKey(OnlineKey.Rawg, $"rawg{Guid.NewGuid():N}"); // RAWG's alone: no SteamGridDB key
    }

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_dataFolder, recursive: true);
    }

    Library Open()
    {
        var library = Library.Open(_dataFolder, time: _time, web: _web);
        library.OnlineDataChanged += ids =>
        {
            lock (_dataChanged) _dataChanged.Add(ids);
        };
        return library;
    }

    void Reopen()
    {
        _library.Dispose();
        _library = Open();
    }

    // The passes of a start: the first after an open starts the online sources, a later one asks for one more pass.
    async Task Pass()
    {
        if (_library.Online.PassesBegun == 0) _library.StartOnlineSources();
        else _library.AskOnlineAgain();
        await _time.RunWithClock(_library.Online.Pass, step: 250);
    }

    // --- Names, as two are compared (AC 19).

    [Theory]
    [InlineData("DOOM", "Doom", "doom")]
    [InlineData("Half-Life 2", "Half Life 2", "half life 2")]
    [InlineData("Baldur's Gate", "Baldurs Gate", "baldurs gate")]
    [InlineData("Baldur\u2019s Gate", "Baldurs Gate", "baldurs gate")] // the apostrophe as a word processor types it
    [InlineData("Portal™", "Portal", "portal")]
    [InlineData("Portal\uFFFE2", "Portal\uFFFF2", "portal 2")] // no characters: .NET's normalisation throws at the first
    public void Names_that_differ_in_case_punctuation_apostrophes_or_trademark_signs_are_the_same_name(
        string one, string other, string normal)
    {
        Assert.Equal(normal, Rawg.Normalise(one));
        Assert.Equal(normal, Rawg.Normalise(other));
    }

    // --- The year RAWG tells games of one name apart by (C15).

    [Theory]
    [InlineData("DOOM (2016)", "DOOM")]
    [InlineData("DOOM (1993)", "DOOM")]
    [InlineData("God of War(2018) ", "God of War")]
    [InlineData("Blade Runner 2049 (2097)", "Blade Runner 2049")]
    // Anything else is part of the name.
    [InlineData("DOOM", "DOOM")]
    [InlineData("DOOM (25th anniversary)", "DOOM (25th anniversary)")]
    [InlineData("Cyberpunk 2077", "Cyberpunk 2077")]
    [InlineData("Anno (1800)", "Anno (1800)")]
    [InlineData("DOOM (2016) HD", "DOOM (2016) HD")]
    [InlineData("DOOM [2016]", "DOOM [2016]")]
    [InlineData("DOOM (٢٠١٦)", "DOOM (٢٠١٦)")]
    [InlineData("(2016)", "(2016)")] // nothing would be left
    [InlineData("", "")]
    public void A_name_goes_without_the_year_in_brackets_at_its_end(string name, string without) =>
        Assert.Equal(without, Rawg.WithoutYear(name));

    [Theory]
    [InlineData("DOOM", "DOOM (2016)", true)]
    [InlineData("doom", "DOOM (1993)", true)]
    [InlineData("Resident Evil 4 (2005)", "Resident Evil 4 (2005)", true)]
    [InlineData("Resident Evil 4 (2005)", "Resident Evil 4 (2023)", false)] // the player named one of the two
    [InlineData("Resident Evil 4 (2005)", "Resident Evil 4", false)]
    [InlineData("DOOM", "DOOM (25th anniversary)", false)]
    [InlineData("Cyberpunk", "Cyberpunk 2077", false)]
    [InlineData("Cyberpunk 2077", "Cyberpunk 2077", true)]
    public void A_game_found_has_the_name_searched_for_with_or_without_its_year(string name, string found, bool same)
    {
        // Found second, and with fewer ratings than the first: it is linked only where its name is the same. One that is
        // merely alike is linked as the first result alone (C19).
        var (entry, rule, candidates) = Rawg.Pick(name,
            [new(new(1, "Another Game", null), 9_000), new(new(2, found, null), 1)]);

        Assert.Equal(same ? (2L, "exact", 1) : (null, "none", 0), (entry?.Id, rule, candidates));
    }

    // --- The names that are alike, of which a first result is taken (C19).

    [Theory]
    [InlineData("Witcher 3", "The Witcher 3: Wild Hunt", true)]
    [InlineData("Quake Champions Beta", "Quake Champions", true)]
    [InlineData("3 Witcher", "The Witcher 3: Wild Hunt", true)] // in any order
    [InlineData("quake 2", "Quake II: Enhanced Edition", true)]
    [InlineData("Final Fantasy XVI", "FINAL FANTASY 16 Demo", true)]
    [InlineData("eldenring", "ELDEN RING", true)] // as an executable is named
    [InlineData("quake2", "Quake II", true)]
    [InlineData("Broken Game (test)", "Broken Age", false)] // these two were linked so at gate 09
    [InlineData("Character Map (test)", "Character test mania 1.2.5", false)]
    [InlineData("Portal 2", "Portal 3", false)]
    [InlineData("Witch", "The Witcher 3: Wild Hunt", false)] // a part of a word is none
    [InlineData("Part I", "Part 1", false)] // "I" is a word too
    [InlineData("?!", "Doom", false)]
    [InlineData("?!", "™", false)]
    public void Two_names_are_alike_when_all_the_words_of_one_are_in_the_other(string one, string other, bool alike)
    {
        Assert.Equal(alike, Rawg.Alike(Rawg.Normalise(one), Rawg.Normalise(other)));
        Assert.Equal(alike, Rawg.Alike(Rawg.Normalise(other), Rawg.Normalise(one)));
    }

    [Theory]
    [InlineData("Prey Digital Deluxe", "Prey (2017)")] // RAWG's year is no word of the name
    [InlineData("Prey 2017", "Prey: Digital Deluxe (2017)")] // unless the player has it too
    public void A_first_result_is_alike_with_its_year_or_without(string name, string first) =>
        Assert.Equal("first", Rawg.Pick(name, [new(new(1, first, 2017), 0)]).Rule);

    // --- The pick (AC 19, C6).

    [Fact]
    public async Task Of_the_games_found_with_its_name_the_one_with_most_ratings_is_linked_and_of_those_the_first_found()
    {
        var doom = AddByHand("Doom");
        _searches["Doom"] =
        [
            new(1, "Doom II", Ratings: 9_999), // most rated of all, but not its name
            new(2, "Doom (1993)", Released: "1993-12-10", Ratings: 500),
            new(2454, "DOOM (2016)", Released: "2016-05-13", Ratings: 900, Description: "<p>Hell on Mars.</p>",
                Developers: ["id Software"], Genres: [(2, "Shooter"), (4, "Action")]),
            new(3, "doom", Ratings: 900), // as many ratings, found later
            new(4, "DOOM 3", Ratings: 950),
        ];

        await Pass();

        Assert.Equal("exact|2454", Sql($"SELECT link_rule || '|' || rawg_id FROM online WHERE game_id = {doom}"));
        var info = Info(doom);
        Assert.Equal(
            new GameInfo("Hell on Mars.", "id Software", new DateOnly(2016, 5, 13), info.Genres, LinkState.Linked,
                new(2454, "DOOM (2016)", 2016)), info);
        Assert.Equal([new Genre(2, "Shooter"), new Genre(4, "Action")], info.Genres);
        Assert.Contains(
            "Online: \"Doom\" linked to RAWG 2454 \"DOOM (2016)\" (2016): exact name, 3 candidate(s); has a description, " +
            "a developer, a release date, 2 genre(s).", Log());
        Assert.Equal([doom], Assert.Single(_dataChanged));
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
    }

    [Fact]
    public async Task With_no_game_found_with_its_name_the_first_found_is_linked_when_its_name_is_alike()
    {
        var game = AddByHand("Quake Champions Beta");
        _searches["Quake Champions Beta"] =
        [
            new(10, "Quake Champions", Released: "2022-08-18", Ratings: 1, Genres: [(2, "Shooter")]),
            new(11, "Quake", Ratings: 900),
        ];

        await Pass();

        Assert.Equal("first|10", Sql($"SELECT link_rule || '|' || rawg_id FROM online WHERE game_id = {game}"));
        Assert.Equal(LinkState.Linked, Info(game).Link);
        Assert.Contains(
            "Online: \"Quake Champions Beta\" linked to RAWG 10 \"Quake Champions\" (2022): first result; has a release " +
            "date, 1 genre(s).", Log());
    }

    [Fact]
    public async Task A_first_result_with_another_name_is_not_taken_nor_is_one_after_it_and_the_game_is_not_asked_about_again()
    {
        var game = AddByHand("Broken Game (test)");
        _searches["Broken Game (test)"] =
        [
            new(3350, "Broken Age", Released: "2014-01-14", Ratings: 900, Description: "<p>Not this game.</p>"),
            new(3351, "Broken Game", Ratings: 900), // alike, but the search has it second
        ];

        await Pass();
        Reopen();
        await Pass();

        Assert.Equal("/api/games", Assert.Single(_web.Sent).Uri.AbsolutePath); // the search alone, and once
        AssertNone(game);
        Assert.Contains(
            "Online: \"Broken Game (test)\" not linked to RAWG: its first result, \"Broken Age (2014)\", has another name.",
            Log());
    }

    [Fact]
    public async Task A_game_found_with_no_id_or_no_name_is_passed_over()
    {
        var doom = AddByHand("Doom");
        _web.On("api.rawg.io", "/api/games", () => FakeWeb.Text(
            """{"results":[5,{"name":"Doom","ratings_count":99},{"id":"6","name":"Doom","ratings_count":99},{"id":7,"ratings_count":99},{"id":8,"name":"Doom","ratings_count":"many"}]}"""));
        _web.On("api.rawg.io", "/api/games/8", () => FakeWeb.Rawg.Game(new(8, "Doom")));

        await Pass();

        Assert.Equal("exact|8", Sql($"SELECT link_rule || '|' || rawg_id FROM online WHERE game_id = {doom}"));
        Assert.Contains("Online: \"Doom\" linked to RAWG 8 \"Doom\": exact name, 1 candidate(s); has nothing more.", Log());
    }

    // --- No result, which is final.

    [Fact]
    public async Task A_search_that_finds_nothing_leaves_the_game_unlinked_and_it_is_not_asked_about_again()
    {
        var game = AddByHand("Made-up Game (test)");

        await Pass();
        Assert.Single(_web.Sent);
        Reopen();
        await Pass();

        Assert.Single(_web.Sent);
        AssertNone(game);
        Assert.Contains("Online: \"Made-up Game (test)\" not linked to RAWG: no result.", Log());
    }

    [Fact]
    public async Task A_name_of_nothing_but_signs_is_not_searched_for_and_the_game_is_linked_to_nothing()
    {
        var signs = AddByHand("™ \"!?\"");

        await Pass();

        Assert.Empty(_web.Sent);
        AssertNone(signs);
        Assert.Contains("Online: \"™ \"!?\"\" not linked to RAWG: no result (its name has nothing to search by).", Log());
    }

    // --- AC 22: the name is the player's.

    [Fact]
    public async Task Linking_never_changes_the_games_name()
    {
        var doom = AddByHand("Doom");
        var quake = AddByHand("quake 2");
        _searches["Doom"] = [new(2454, "DOOM (2016)", Ratings: 900)];
        _searches["quake 2"] = [new(12, "Quake II: Enhanced Edition", Ratings: 5)];

        await Pass();

        Assert.Equal(LinkState.Linked, Info(doom).Link);
        Assert.Equal(LinkState.Linked, Info(quake).Link);
        Assert.Equal(["Doom", "quake 2"], _library.GetGames(includeNotInstalled: true).Select(game => game.Name).Order());
        Assert.Equal("Doom|quake 2", Sql("SELECT group_concat(name, '|') FROM (SELECT name FROM games ORDER BY id)"));
    }

    // --- Scope: a game added asks about itself alone; a new name links nothing again.

    [Fact]
    public async Task Adding_a_game_asks_RAWG_about_it_alone_and_renaming_one_asks_nothing()
    {
        var doom = AddByHand("Doom");
        AddByHand("Quake");
        _searches["Doom"] = [new(2454, "DOOM (2016)", Ratings: 900)];
        _searches["Quake"] = [new(11, "Quake", Ratings: 900)];
        _searches["Portal"] = [new(71, "Portal", Ratings: 900)];
        await Pass();
        var sent = _web.Sent.Count;
        _dataChanged.Clear();

        // Added once the sources run: its cover is written, then a pass asks about it.
        var portal = AddByHand("Portal");
        await _time.RunWithClock(Until(() => _library.Online.PassesBegun == 2 && _library.Online.Pass.IsCompleted));

        Assert.Equal(["/api/games", "/api/games/71"], _web.Sent.Skip(sent).Select(request => request.Uri.AbsolutePath));
        Assert.Equal("Portal", Searched()[^1]);
        Assert.Equal("exact|71", Sql($"SELECT link_rule || '|' || rawg_id FROM online WHERE game_id = {portal}"));
        Assert.Equal([portal], Assert.Single(_dataChanged));

        // A new name: the link stays as it was, and nothing is asked, now or by the next pass.
        var game = _library.GetGames(includeNotInstalled: true).Single(each => each.Id == doom);
        var renamed = _library.EditManualGame(game, game.Manual!.Executable, "Doom (my copy)", coverImage: null).Game!;
        await Pass();

        Assert.Equal("Doom (my copy)", renamed.Name);
        Assert.Equal("exact|2454", Sql($"SELECT link_rule || '|' || rawg_id FROM online WHERE game_id = {doom}"));
        Assert.Equal(sent + 2, _web.Sent.Count);
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
    }

    // A name nothing is found by, corrected: "Microsoft Windows Operating System" is what some programs call themselves.
    [Fact]
    public async Task A_game_nothing_was_found_for_is_asked_about_again_by_its_new_name_and_not_after_another_change()
    {
        var doom = AddByHand("Microsoft Windows Operating System");
        _searches["Doom"] = [new(2454, "DOOM (2016)", Ratings: 900)];
        await Pass();
        AssertNone(doom);

        Edit(doom, name: null, arguments: "-windowed");
        await _time.RunWithClock(_library.Online.Pass, step: 250);
        Assert.Single(Searched());

        Edit(doom, "Doom");
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(["Microsoft Windows Operating System", "Doom"], Searched());
        Assert.Equal("exact|2454", Sql($"SELECT link_rule || '|' || rawg_id FROM online WHERE game_id = {doom}"));
        Assert.Equal(doom, Assert.Single(_dataChanged[^1]));
    }

    [Fact]
    public async Task An_answer_about_a_games_old_name_that_comes_after_the_new_one_is_not_taken()
    {
        var doom = AddByHand("Doom II");
        _searches["Doom II"] = [new(11, "Doom II", Ratings: 900)];
        _searches["Doom"] = [new(2454, "DOOM (2016)", Ratings: 900)];
        var held = _web.Hold("api.rawg.io", "/api/games");
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived);

        Edit(doom, "Doom");
        held.Release(FakeWeb.Rawg.Search(_web.Sent[0].Uri, new FakeWeb.Rawg.Record(11, "Doom II", Ratings: 900)));
        await _time.RunWithClock(Until(() => _library.Online.PassesBegun == 2 && _library.Online.Pass.IsCompleted));

        Assert.Equal("exact|2454", Sql($"SELECT link_rule || '|' || rawg_id FROM online WHERE game_id = {doom}"));
    }

    [Fact]
    public async Task A_game_the_player_unlinked_is_asked_nothing_about_under_a_new_name()
    {
        var doom = AddByHand("Doom");
        _searches["Doom"] = [new(2454, "DOOM (2016)", Ratings: 900)];
        _searches["Doom 3"] = [new(3, "Doom 3", Ratings: 900)];
        await Pass();
        Assert.True(_library.Unlink(Now(doom)));

        Edit(doom, "Doom 3");
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(["Doom"], Searched());
        Assert.Equal("unlinked", Sql($"SELECT link_rule FROM online WHERE game_id = {doom}"));
    }

    // --- K6: a game a page waits for.

    [Fact]
    public async Task A_game_a_page_waits_for_is_searched_for_alone_before_the_next_chunk()
    {
        var games = Enumerable.Range(1, 25).Select(at => AddByHand($"Hand {at}")).ToList();
        var held = _web.Hold("api.rawg.io", "/api/games");
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived); // the first search, of the first chunk of 20

        Assert.True(_library.Online.Prioritise(games[23]));
        held.Release(FakeWeb.Rawg.Search(_web.Sent[0].Uri));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(
            [.. Enumerable.Range(1, 20).Select(at => $"Hand {at}"), "Hand 24", "Hand 21", "Hand 22", "Hand 23", "Hand 25"],
            Searched());
        // Written alone, so that its page hears of it at once.
        Assert.Equal([20, 1, 4], _dataChanged.Select(ids => ids.Count));
        Assert.Equal([games[23]], _dataChanged[1]);
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
    }

    [Fact]
    public async Task A_game_skipped_for_the_start_does_not_wait_again_when_its_page_asks_again()
    {
        var broken = AddByHand("Broken");
        _web.On("api.rawg.io", "/api/games", FakeWeb.Status(HttpStatusCode.BadRequest));

        await Pass();
        var waits = _library.Online.Prioritise(broken);
        await Pass();

        Assert.False(waits);
        Assert.Single(_web.Sent);
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
    }

    // --- Helpers.

    Game Now(long id) => _library.GetGames(includeNotInstalled: true).Single(game => game.Id == id);

    // What the player changes on the game's page: its name, unless it is null, and its arguments.
    void Edit(long id, string? name, string arguments = "")
    {
        var game = Now(id);
        Assert.Null(_library.EditManualGame(game, game.Manual!.Executable, name ?? game.Name, coverImage: null, arguments).Failure);
    }

    // A game added by hand, with no cover: its executable does not exist. Its id.
    long AddByHand(string name) =>
        _library.AddManualGame($@"C:\Games\Hand {Interlocked.Increment(ref _added)}\game.exe", name).Game!.Id;

    // RAWG was asked, or had nothing to be asked, and has no game for this one: nothing is known of it, for good.
    void AssertNone(long game)
    {
        Assert.Equal("none||0", Sql($"SELECT link_rule || '|' || COALESCE(rawg_id, '') || '|' || failed_runs FROM online WHERE game_id = {game}"));
        var info = Info(game);
        Assert.Equal(new GameInfo(null, null, null, info.Genres, LinkState.NoMatch, null), info);
        Assert.Empty(info.Genres);
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
    }

    // The names RAWG was searched for so far, in order.
    List<string> Searched() => [.. _web.Sent.Select(request => FakeWeb.Rawg.SearchTerm(request.Uri)).OfType<string>()];

    // Done once the condition holds; with the clock helper, fails the test after 10 s of real time.
    static async Task Until(Func<bool> done)
    {
        while (!done()) await Task.Delay(5);
    }

    GameInfo Info(long game) =>
        _library.GetInfo(_library.GetGames(includeNotInstalled: true).Single(each => each.Id == game));

    object? Sql(string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_dataFolder, "library.db"),
            Pooling = false,
        }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    // Every log so far. The library may be writing a line at this very moment.
    string Log() => string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(file =>
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), Encoding.UTF8);
        return reader.ReadToEnd();
    }));
}
