using System.Net;
using System.Text;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// Games added by hand: the pass links each one to an IGDB game by a search of its name (AC 19) and keeps what IGDB has
// on it, and a game a page waits for is searched first (K6). IGDB is FakeWeb, answering searches from made-up records.
public sealed class MatchingTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<(OnlineSource, OnlineFailure)> _failures = []; // every OnlineFailed, of every library opened
    readonly List<IReadOnlyCollection<long>> _dataChanged = []; // every OnlineDataChanged, likewise
    Library _library;
    int _added; // games added by hand so far, each with an executable of its own

    // IGDB, made up: the games a search for each name finds, in IGDB's order. A name not in it finds nothing.
    readonly Dictionary<string, FakeWeb.Igdb.Game[]> _searches = [];

    // What a search sends, after the name.
    const string SearchFields =
        "fields name,summary,first_release_date,genres.name,involved_companies.developer,involved_companies.company.name," +
        "total_rating_count,external_games.uid,external_games.external_game_source; limit 10;";

    // DOOM (2016) and Doom (1993), on IGDB.
    static readonly long Released2016 = new DateTimeOffset(2016, 5, 13, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
    static readonly long Released1993 = new DateTimeOffset(1993, 12, 10, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

    public MatchingTests()
    {
        _web = new(_time);
        _web.AnswerIgdb(new Dictionary<string, long[]>(), new Dictionary<long, FakeWeb.Igdb.Game>(), _searches);
        _library = Open();
        // IGDB's keys alone: no SteamGridDB key.
        _library.SetKey(OnlineKey.TwitchClientId, $"client{Guid.NewGuid():N}");
        _library.SetKey(OnlineKey.TwitchClientSecret, $"secret{Guid.NewGuid():N}");
    }

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_dataFolder, recursive: true);
    }

    Library Open()
    {
        var library = Library.Open(_dataFolder, time: _time, web: _web);
        library.OnlineFailed += (source, failure) =>
        {
            lock (_failures) _failures.Add((source, failure));
        };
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
        await _time.RunWithClock(_library.Online.Pass);
    }

    // --- Names, as two are compared (AC 19).

    [Theory]
    [InlineData("DOOM", "Doom", "doom")]
    [InlineData("Half-Life 2", "Half Life 2", "half life 2")]
    [InlineData("Baldur's Gate", "Baldurs Gate", "baldurs gate")]
    [InlineData("Baldur\u2019s Gate", "Baldurs Gate", "baldurs gate")] // the apostrophe as a word processor types it
    [InlineData("Portal™", "Portal", "portal")]
    public void Names_that_differ_in_case_punctuation_apostrophes_or_trademark_signs_are_the_same_name(
        string one, string other, string normal)
    {
        Assert.Equal(normal, Igdb.Normalise(one));
        Assert.Equal(normal, Igdb.Normalise(other));
    }

    // --- The pick (AC 19, C6).

    [Fact]
    public async Task Of_the_games_found_with_its_name_the_one_with_most_ratings_is_linked_of_those_the_first_found_with_what_IGDB_has_on_it()
    {
        var doom = AddByHand("Doom");
        _searches["Doom"] =
        [
            new(1, "Doom II", Ratings: 999), // most rated of all, but not its name
            new(2, "Doom", Released: Released1993, Ratings: 500),
            new(7351, "DOOM", Summary: "Hell on Mars.", Released: Released2016, Developers: ["id Software"],
                Publishers: ["Bethesda"], Genres: [(5, "Shooter")], Ratings: 900, External: [(5, "1207658730"), (1, "379720")]),
            new(3, "doom", Ratings: 900), // as many ratings, found later
            new(4, "DOOM 3", Ratings: 950),
        ];

        await Pass();

        var search = Assert.Single(_web.Sent, request => request.Uri.AbsolutePath == "/v4/games");
        Assert.Equal(HttpMethod.Post, search.Method);
        Assert.Equal($"search \"Doom\"; {SearchFields}", search.Body); // never sorted
        Assert.Equal("exact|7351|379720", Sql($"SELECT link_rule || '|' || igdb_id || '|' || steam_app_id FROM online WHERE game_id = {doom}"));
        var info = Info(doom);
        Assert.Equal(new GameInfo("Hell on Mars.", "id Software", new DateOnly(2016, 5, 13), info.Genres, LinkState.Linked), info);
        Assert.Equal([new Genre(5, "Shooter")], info.Genres);
        Assert.Contains("Online: \"Doom\" linked to IGDB 7351 \"DOOM\" (2016): exact name, 3 candidate(s).", Log());
        Assert.Equal([doom], Assert.Single(_dataChanged));
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
    }

    [Fact]
    public async Task With_no_game_found_with_its_name_the_first_found_is_linked()
    {
        var game = AddByHand("Quake Champions Beta");
        _searches["Quake Champions Beta"] =
        [
            new(10, "Quake Champions", Released: new DateTimeOffset(2017, 4, 13, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds(), Ratings: 1),
            new(11, "Quake", Ratings: 900),
        ];

        await Pass();

        Assert.Equal("first|10", Sql($"SELECT link_rule || '|' || igdb_id FROM online WHERE game_id = {game}"));
        Assert.Equal(LinkState.Linked, Info(game).Link);
        Assert.Contains("Online: \"Quake Champions Beta\" linked to IGDB 10 \"Quake Champions\" (2017): first result.", Log());
    }

    [Fact]
    public async Task A_search_that_finds_nothing_leaves_the_game_unlinked_and_it_is_not_asked_about_again()
    {
        var game = AddByHand("Made-up Game (test)");

        await Pass();
        Reopen();
        var sent = _web.Sent.Count;
        await Pass();

        Assert.Equal(sent, _web.Sent.Count); // not even a token
        Assert.Equal("none||0", Sql($"SELECT link_rule || '|' || COALESCE(igdb_id, '') || '|' || failed_runs FROM online WHERE game_id = {game}"));
        var info = Info(game);
        Assert.Equal(new GameInfo(null, null, null, info.Genres, LinkState.NoMatch), info);
        Assert.Empty(info.Genres);
        Assert.Contains("Online: \"Made-up Game (test)\" not linked to IGDB: no result.", Log());
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
    }

    // --- AC 22: the name is the player's.

    [Fact]
    public async Task Linking_never_changes_the_games_name()
    {
        var doom = AddByHand("Doom");
        var quake = AddByHand("quake 2");
        _searches["Doom"] = [new(7351, "DOOM", Ratings: 900)];
        _searches["quake 2"] = [new(12, "Quake II: Enhanced Edition", Ratings: 5)];

        await Pass();

        Assert.Equal(LinkState.Linked, Info(doom).Link);
        Assert.Equal(LinkState.Linked, Info(quake).Link);
        Assert.Equal(["Doom", "quake 2"], _library.GetGames(includeNotInstalled: true).Select(game => game.Name).Order());
        Assert.Equal("Doom|quake 2", Sql("SELECT group_concat(name, '|') FROM (SELECT name FROM games ORDER BY id)"));
    }

    // --- The search term: the player's own text, which cannot end the query early.

    [Fact]
    public async Task Quotes_and_backslashes_in_a_name_are_taken_out_of_the_search_and_a_name_of_nothing_else_sends_none()
    {
        var quoted = AddByHand("The \"Quoted\" \\Back\\slash; Game");
        var signs = AddByHand("\"\\\"");
        _searches["The Quoted Backslash; Game"] = [new(21, "The Quoted Back-slash Game", Ratings: 3)]; // the same name

        await Pass();

        var search = Assert.Single(_web.Sent, request => request.Uri.AbsolutePath == "/v4/games");
        Assert.Equal($"search \"The Quoted Backslash; Game\"; {SearchFields}", search.Body);
        Assert.Equal("exact|21", Sql($"SELECT link_rule || '|' || igdb_id FROM online WHERE game_id = {quoted}"));
        // Nothing to search by: no request, and linked to nothing, as a search that finds nothing.
        Assert.Equal(LinkState.NoMatch, Info(signs).Link);
        Assert.Contains("Online: \"\"\\\"\" not linked to IGDB: no result (its name has nothing to search by).", Log());
    }

    // --- Scope: a game added asks about itself alone; a new name links nothing again.

    [Fact]
    public async Task Adding_a_game_asks_IGDB_about_it_alone_and_renaming_one_asks_nothing()
    {
        var doom = AddByHand("Doom");
        AddByHand("Quake");
        _searches["Doom"] = [new(7351, "DOOM", Ratings: 900)];
        _searches["Quake"] = [new(11, "Quake", Ratings: 900)];
        _searches["Portal"] = [new(71, "Portal", Ratings: 900)];
        await Pass();
        var sent = _web.Sent.Count;
        _dataChanged.Clear();

        // Added once the sources run: its cover is written, then a pass asks about it.
        var portal = AddByHand("Portal");
        await _time.RunWithClock(Until(() => _library.Online.PassesBegun == 2 && _library.Online.Pass.IsCompleted));

        var asked = _web.Sent.Skip(sent).ToList();
        Assert.Equal(["Portal"], asked.Select(request => FakeWeb.Igdb.SearchTerm(request.Body!))); // and no token: it is held
        Assert.Equal("exact|71", Sql($"SELECT link_rule || '|' || igdb_id FROM online WHERE game_id = {portal}"));
        Assert.Equal([portal], Assert.Single(_dataChanged));

        // A new name: the link stays as it was, and nothing is asked, now or by the next pass.
        var game = _library.GetGames(includeNotInstalled: true).Single(each => each.Id == doom);
        var renamed = _library.EditManualGame(game, game.Manual!.Executable, "Doom (my copy)", coverImage: null).Game!;
        await Pass();

        Assert.Equal("Doom (my copy)", renamed.Name);
        Assert.Equal("exact|7351", Sql($"SELECT link_rule || '|' || igdb_id FROM online WHERE game_id = {doom}"));
        Assert.Equal(sent + 1, _web.Sent.Count);
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
    }

    // --- K6: a game a page waits for.

    [Fact]
    public async Task A_game_a_page_waits_for_is_searched_alone_before_the_next_chunk()
    {
        var games = Enumerable.Range(1, 25).Select(at => AddByHand($"Hand {at}")).ToList();
        var held = _web.Hold("api.igdb.com", "/v4/games");
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived); // the first search, of the first chunk of 20

        Assert.True(_library.Online.Prioritise(games[23]));
        held.Release(FakeWeb.Igdb.Games([]));
        await _time.RunWithClock(_library.Online.Pass);

        var terms = _web.Sent.Where(request => request.Uri.AbsolutePath == "/v4/games")
            .Select(request => FakeWeb.Igdb.SearchTerm(request.Body!)).ToList();
        Assert.Equal(
            [.. Enumerable.Range(1, 20).Select(at => $"Hand {at}"), "Hand 24", "Hand 21", "Hand 22", "Hand 23", "Hand 25"],
            terms);
        // Written alone, so that its page hears of it at once.
        Assert.Equal([20, 1, 4], _dataChanged.Select(ids => ids.Count));
        Assert.Equal([games[23]], _dataChanged[1]);
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
    }

    [Fact]
    public async Task A_game_skipped_for_the_start_does_not_wait_again_when_its_page_asks_again()
    {
        var broken = AddByHand("Broken");
        Unreadable("Broken");

        await Pass();
        var sent = _web.Sent.Count;
        var waits = _library.Online.Prioritise(broken);
        await Pass();

        Assert.False(waits);
        Assert.Equal(sent, _web.Sent.Count);
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
    }

    // --- Fetched once: a search whose answer cannot be read is never final (item 2).

    [Fact]
    public async Task A_game_whose_answer_cannot_be_read_is_skipped_for_the_start_asked_last_at_the_next_and_its_failures_forgotten_on_a_success()
    {
        var failing = AddByHand("Hand 1");
        AddByHand("Hand 2");
        AddByHand("Hand 3");
        Unreadable("Hand 1");

        await Pass();
        await Pass(); // again in the same start: it is skipped

        Assert.Single(_web.Sent, request => FakeWeb.Igdb.SearchTerm(request.Body ?? "") == "Hand 1");
        Assert.Equal("|1", Sql($"SELECT COALESCE(link_rule, '') || '|' || failed_runs FROM online WHERE game_id = {failing}"));
        Assert.Equal(LinkState.NotAsked, Info(failing).Link);
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
        Assert.Contains("Online: an IGDB answer about \"Hand 1\" could not be read (200 from api.igdb.com /v4/games); " +
            "asked again at the next start, after the others.", Log());
        Assert.Empty(_failures);

        // At the next start, after games that have not failed, though it came into the library before them.
        _web.AnswerIgdb(new Dictionary<string, long[]>(), new Dictionary<long, FakeWeb.Igdb.Game>(), _searches);
        _searches["Hand 1"] = [new(41, "Hand 1", Summary: "Found at last.", Ratings: 2)];
        var sent = _web.Sent.Count;
        AddByHand("Hand 4");
        AddByHand("Hand 5");
        Reopen();
        Assert.Equal(3, _library.CountPending(OnlineSource.Igdb));
        await Pass();

        Assert.Equal(["Hand 4", "Hand 5", "Hand 1"], _web.Sent.Skip(sent).Where(request => request.Uri.AbsolutePath == "/v4/games")
            .Select(request => FakeWeb.Igdb.SearchTerm(request.Body!)));
        Assert.Equal("exact|0|Found at last.", Sql($"SELECT link_rule || '|' || failed_runs || '|' || summary FROM online WHERE game_id = {failing}"));
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
    }

    // --- Helpers.

    // A game added by hand, with no cover: its executable does not exist. Its id.
    long AddByHand(string name) =>
        _library.AddManualGame($@"C:\Games\Hand {Interlocked.Increment(ref _added)}\game.exe", name).Game!.Id;

    // IGDB answers a search for the name with a page that is not JSON.
    void Unreadable(string name) => _web.On("api.igdb.com", "/v4/games", async (request, token) =>
    {
        var term = FakeWeb.Igdb.SearchTerm(await request.Content!.ReadAsStringAsync(token)) ?? "";
        return term == name
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>not today</html>") }
            : FakeWeb.Igdb.Games(_searches.GetValueOrDefault(term) ?? []);
    });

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
