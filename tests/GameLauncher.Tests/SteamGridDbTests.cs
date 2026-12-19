using System.Net;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// SteamGridDB's covers for games that have none, or their executable's icon for one: what the pass sends, which picture
// it takes, what it keeps, and what an answer that cannot be used costs. SteamGridDB is FakeWeb, answering from made-up
// records, and so is RAWG where a test gives it a key. Who may write a cover over whose is in CoverOriginTests, the hero
// art a page asks for in HeroTests.
public sealed class SteamGridDbTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<(OnlineSource, OnlineFailure)> _failures = []; // every OnlineFailed, of every library opened
    readonly List<IReadOnlyCollection<long>> _dataChanged = []; // every OnlineDataChanged, likewise
    int _changed; // how many times Changed was raised
    int _added; // how many games were added by hand
    Library _library;

    // SteamGridDB, made up: the games a search for each name finds, and the pictures at each path.
    readonly Dictionary<string, (long Id, string Name)[]> _found = [];
    readonly Dictionary<string, FakeWeb.Sgdb.Picture[]> _pictures = [];

    // RAWG, made up: the games a search for each name finds. It has no key unless a test saves one.
    readonly Dictionary<string, FakeWeb.Rawg.Record[]> _searches = [];

    // Steam's image CDN, for the covers of Steam games: it has none, unless a test says otherwise.
    Func<Uri, Task<byte[]>> _steamsCovers = _ => Task.FromException<byte[]>(new HttpRequestException("No such host is known."));

    // Made up, and different in every run.
    readonly string _key = $"sgdb{Guid.NewGuid():N}", _rawgKey = $"rawg{Guid.NewGuid():N}";

    const string Api = "https://www.steamgriddb.com/api/v2", Cdn = "https://cdn2.steamgriddb.com";
    const string CoverQuery =
        "?dimensions=600x900&types=static&nsfw=false&humor=false&epilepsy=false&mimes=image/png,image/jpeg";

    public SteamGridDbTests()
    {
        _web = new(_time);
        _web.AnswerRawg(_searches);
        _web.AnswerSteamGridDb(_found, _pictures);
        _library = Open();
        _library.SetKey(OnlineKey.SteamGridDb, _key); // SteamGridDB's alone: no RAWG key
    }

    string Data => Path.Combine(_root, "data");
    string Covers => Path.Combine(Data, "covers");

    // Whatever a test did, neither key is in the log.
    public void Dispose()
    {
        var log = Log();
        _library.Dispose();
        Directory.Delete(_root, recursive: true);
        Assert.DoesNotContain(_key, log);
        Assert.DoesNotContain(_rawgKey, log);
    }

    // Never the player's Steam: there is none at the folder given.
    Library Open()
    {
        var library = Library.Open(Data, time: _time, steamFolder: Path.Combine(_root, "Steam"),
            fetchCover: address => _steamsCovers(address), web: _web);
        library.OnlineFailed += (source, failure) =>
        {
            lock (_failures) _failures.Add((source, failure));
        };
        library.OnlineDataChanged += ids =>
        {
            lock (_dataChanged) _dataChanged.Add(ids);
        };
        library.Changed += () => Interlocked.Increment(ref _changed);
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

    // --- A cover by name, by app id, by the link (AC 5, 7, 20; C11, C15).

    [Fact]
    public async Task A_game_added_by_hand_gets_a_cover_by_its_name_in_place_of_its_icon_without_RAWG()
    {
        var doom = AddByHand("Doom", icon: true);
        Knows("Doom", 5247, Cover("a.png", 3), Cover("b.png", 12), Cover("c.png", 12));
        var picture = CoverTests.Png(600, 900, red: 200);
        _web.On("cdn2.steamgriddb.com", "/grid/b.png", () => FakeWeb.Bytes(picture));

        await Pass();

        Assert.Equal([$"{Api}/search/autocomplete/doom", $"{Api}/grids/game/5247{CoverQuery}", $"{Cdn}/grid/b.png"], Asked());
        Assert.All(_web.Sent, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Body);
            Assert.DoesNotContain(_key, request.Uri.AbsoluteUri);
        });
        // The key is in a header of the API's requests, and nowhere else; a picture is sent none.
        Assert.Equal([$"Bearer {_key}", $"Bearer {_key}", ""],
            _web.Sent.Select(request => request.Headers.SingleOrDefault().Value ?? ""));
        var game = Now(doom);
        Assert.False(game.CoverIsIcon);
        Assert.Equal(picture, File.ReadAllBytes(game.Cover!));
        Assert.Equal([game.Cover!], CoverFiles()); // the icon's file went
        Assert.EndsWith(".png", game.Cover);
        Assert.Equal("1|1|5247|0", Row(doom));
        // A tile changes, and a page that shows the game may ask for its hero art.
        Assert.Equal(1, _changed);
        Assert.Equal([doom], Assert.Single(_dataChanged));
        Assert.Contains("Online: \"Doom\" has a cover from SteamGridDB (/api/v2/grids/game/5247): score 12, the highest of " +
            "its 3 candidate(s) of 600x900 is 12.", Log());
        Assert.Contains("Online: SteamGridDB gave 1 cover(s) from cdn2.steamgriddb.com; 0 game(s) have none.", Log());
    }

    [Fact]
    public async Task With_a_RAWG_key_that_was_refused_a_game_gets_its_cover_by_its_own_name_and_RAWG_is_sent_nothing()
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        Sql("UPDATE settings SET value = 'Refused' WHERE key = 'rawg_key_state'");
        _searches["Doom"] = [new(2454, "DOOM (2016)")];
        var doom = AddByHand("Doom");
        Knows("Doom", 5247, Cover("a.png"));

        await Pass();

        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(Now(doom).Cover!));
        Assert.Empty(_web.SentTo(OnlineSource.Rawg));
        Assert.Equal(LinkState.NotAsked, _library.GetInfo(Now(doom)).Link);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // as nearly all are: a refresh wrote what Steam's own files say of it, and its row with that
    public async Task A_Steam_game_gets_its_cover_by_its_own_app_id_without_a_search(bool hasFacts)
    {
        var portal = RawgTests.AddSteamGames(Data, ("620", "Portal 2"))[0];
        if (hasFacts)
        {
            Sql($"INSERT INTO online (game_id, developer, released) VALUES ({portal}, 'Valve', 1303084800)");
            Sql("INSERT INTO genres (id, name) VALUES (4, 'Action')");
            Sql($"INSERT INTO game_genres (genre_id, game_id) VALUES (4, {portal})");
        }
        _library.Online.SettleCovers("Steam");
        _pictures["/grids/steam/620"] = [Cover("p.jpg") with { Mime = "image/jpeg" }];

        await Pass();

        Assert.Equal([$"{Api}/grids/steam/620{CoverQuery}", $"{Cdn}/grid/p.jpg"], Asked());
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(Now(portal).Cover!));
        Assert.EndsWith(".jpg", Now(portal).Cover);
        Assert.Equal("1|1||0", Row(portal));
        var info = _library.GetInfo(Now(portal)); // those are Steam's, and stay
        Assert.Equal((hasFacts ? "Valve" : null, hasFacts ? new DateOnly(2011, 4, 18) : null), (info.Developer, info.Released));
        Assert.Equal(hasFacts ? [4L] : [], info.Genres.Select(genre => genre.Id));
    }

    [Fact]
    public async Task The_cover_of_a_linked_game_follows_its_RAWG_entry_by_the_entrys_name_without_its_year()
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _searches["My old Doom"] = [new(2454, "DOOM (2016)")];
        Knows("Doom", 5247, Cover("a.png"));
        var doom = AddByHand("My old Doom");

        await Pass();

        Assert.Equal(["api.rawg.io", "api.rawg.io", "www.steamgriddb.com", "www.steamgriddb.com", "cdn2.steamgriddb.com"],
            _web.Sent.Select(request => request.Uri.Host));
        Assert.Equal($"{Api}/search/autocomplete/doom", Asked()[2]);
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(Now(doom).Cover!));
        Assert.Equal("My old Doom", Now(doom).Name);
    }

    [Fact]
    public async Task A_game_found_by_its_own_name_is_looked_for_anew_once_it_is_linked()
    {
        var game = AddByHand("My old Doom");
        Knows("My old Doom", 1, Cover("1.png"));
        Knows("Doom", 5247, Cover("2.png"));
        _web.On("cdn2.steamgriddb.com", "/grid/1.png", FakeWeb.Status(HttpStatusCode.Forbidden));
        await Pass();
        Assert.Equal("0|0|1|1", Row(game)); // found, but its picture did not come

        Reopen();
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _searches["My old Doom"] = [new(2454, "DOOM (2016)")];
        await Pass();

        Assert.Equal("/grid/2.png", Paths()[^1]);
        Assert.Equal("1|1|5247|0", Row(game));
    }

    [Fact]
    public async Task While_a_games_link_may_still_come_nothing_is_asked_for_its_cover()
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        (_searches["Doom"], _searches["Quake"]) = ([new(2454, "DOOM (2016)")], [new(11, "Quake II")]);
        Knows("Doom", 5247, Cover("a.png"));
        Knows("Quake II", 5248, Cover("b.png"));
        AddByHand("Doom");
        var held = _web.Hold("www.steamgriddb.com", "/api/v2/search/");
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived); // Doom is linked, and its cover looked for

        var quake = AddUnseen("Quake"); // after RAWG's part of this pass
        Assert.Equal(1, _library.CountPending(OnlineSource.SteamGridDb)); // Doom alone
        held.Release(FakeWeb.Sgdb.Search((5247, "Doom")));
        await _time.RunWithClock(_library.Online.Pass);
        Assert.DoesNotContain(_web.SentTo(OnlineSource.SteamGridDb), request => request.Uri.AbsoluteUri.Contains("quake"));
        Assert.Null(Now(quake).Cover);

        // The next pass links it, and only then is its cover looked for, under the link.
        await Pass();
        Assert.Equal($"{Api}/search/autocomplete/quake%20ii", Asked()[^3]);
        Assert.NotNull(Now(quake).Cover);
    }

    [Fact]
    public async Task A_page_that_starts_to_wait_while_covers_are_fetched_is_served_before_the_next_one()
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        foreach (var (name, id) in new[] { ("First", 1), ("Second", 2), ("Third", 3) })
        {
            _searches[name] = [new(id, name)];
            Knows(name, id, Cover($"{id}.png"));
        }
        AddByHand("First");
        AddByHand("Second");
        var held = _web.Hold("www.steamgriddb.com", "/api/v2/search/");
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived); // First's cover is looked for

        var third = AddUnseen("Third");
        Assert.True(_library.Online.Prioritise(third));
        var sent = _web.Sent.Count;
        held.Release(FakeWeb.Sgdb.Search((1, "First")));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(
            ["/api/v2/grids/game/1", "/grid/1.png", "/api/games", "/api/games/3", "/api/v2/search/autocomplete/second"],
            _web.Sent.Skip(sent).Take(5).Select(request => request.Uri.AbsolutePath));
        Assert.Equal(LinkState.Linked, _library.GetInfo(Now(third)).Link);
    }

    // --- What a name is searched by (K7, C6).

    [Fact]
    public async Task A_name_with_signs_of_an_address_is_searched_for_as_its_words_alone()
    {
        AddByHand("AC/DC Live");
        AddByHand("What? #1 Café & 100%");
        Knows("AC/DC Live", 7, Cover("a.png"));

        await Pass();

        Assert.Equal(
            [$"{Api}/search/autocomplete/ac%20dc%20live", $"{Api}/search/autocomplete/what%201%20caf%C3%A9%20100"],
            Asked().Where(asked => asked.Contains("/search/")));
    }

    [Fact]
    public async Task A_name_of_signs_alone_sends_nothing_and_has_no_cover_for_good()
    {
        var signs = AddByHand("?!");

        await Pass();

        Assert.Empty(_web.Sent);
        Assert.Equal("1|0||0", Row(signs));
        Assert.Contains("Online: SteamGridDB has no cover for \"?!\".", Log());
        Assert.Contains("Online: SteamGridDB gave 0 cover(s); 1 game(s) have none.", Log());
    }

    [Fact]
    public async Task A_first_game_found_with_another_name_is_not_taken_and_there_is_no_cover_for_good()
    {
        var broken = AddByHand("Broken Game (test)");
        _found["broken game test"] = [(1, "Broken Age"), (2, "Broken Game")]; // the second is alike, but second
        foreach (var id in new[] { 1, 2 }) _pictures[$"/grids/game/{id}"] = [Cover($"{id}.png")];

        await Pass();

        Assert.Equal([$"{Api}/search/autocomplete/broken%20game%20test"], Asked());
        Assert.Equal("1|0||0", Row(broken));
        Assert.Contains("Online: SteamGridDB has no cover for \"Broken Game (test)\": its first result, \"Broken Age\", " +
            "has another name.", Log());
        await NothingMoreIsAsked();
    }

    [Fact]
    public async Task A_game_with_no_cover_to_have_by_its_name_gets_one_by_its_new_name()
    {
        var doom = AddByHand("Microsoft Windows Operating System", icon: true);
        Knows("Doom", 5247, Cover("a.png"));
        await Pass();
        Assert.True(Now(doom).CoverIsIcon);
        var renamed = _library.EditManualGame(Now(doom), Now(doom).Manual!.Executable, "Doom", coverImage: null).Game!;

        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.True(renamed.CoverIsIcon);
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(Now(doom).Cover!));
        Assert.Equal("1|1|5247|0", Row(doom));
    }

    [Fact]
    public async Task A_cover_found_by_a_games_old_name_stays_with_it_under_the_new_one()
    {
        var doom = AddByHand("Doom");
        Knows("Doom", 5247, Cover("a.png"));
        await Pass();
        var cover = Now(doom).Cover;
        var sent = _web.Sent.Count;

        _library.EditManualGame(Now(doom), Now(doom).Manual!.Executable, "Doom (my copy)", cover);
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(cover, Now(doom).Cover);
        Assert.Equal(sent, _web.Sent.Count);
    }

    [Fact]
    public async Task Of_the_games_found_the_first_of_the_very_name_is_taken_or_else_the_first()
    {
        var (portal, unknown) = (AddByHand("Portal"), AddByHand("Some Game"));
        _found["portal"] = [(1, "Portal 2"), (2, "PORTAL™"), (3, "Portal")];
        _found["some game"] = [(4, "Some Other Game"), (5, "A Game")];
        foreach (var id in new[] { 1, 2, 3, 4, 5 }) _pictures[$"/grids/game/{id}"] = [Cover($"{id}.png")];

        await Pass();

        Assert.Equal("1|1|2|0", Row(portal));
        Assert.Equal("1|1|4|0", Row(unknown));
    }

    // --- Which picture is taken (AC 9, S6).

    [Fact]
    public async Task Pictures_that_are_flagged_of_another_format_or_elsewhere_are_passed_over_before_the_highest_score_is_taken()
    {
        AddByHand("Doom");
        Knows("Doom", 5247,
            Cover("nsfw.png", 99) with { Nsfw = true },
            Cover("humor.png", 98) with { Humor = true },
            Cover("epilepsy.png", 97) with { Epilepsy = true },
            Cover("a.webp", 96) with { Mime = "image/webp" },
            Cover("", 95) with { Url = "https://images.example.com/grid/a.png" },
            Cover("", 94) with { Url = "http://cdn2.steamgriddb.com/grid/plain.png" },
            Cover("", 93) with { Url = "https://cdn2.steamgriddb.com:8443/grid/port.png" },
            Cover("low.png", 1), Cover("first.png", 8), Cover("second.png", 8));

        await Pass();

        Assert.Equal($"{Cdn}/grid/first.png", Asked()[^1]);
        Assert.Equal(3, _web.Sent.Count);
        Assert.Contains("score 8, the highest of its 3 candidate(s) of 600x900 is 8.", Log());
        Assert.Contains("Online: some of SteamGridDB's pictures for \"Doom\" were refused, as not on its own hosts: " +
            "https://images.example.com, http://cdn2.steamgriddb.com, https://cdn2.steamgriddb.com:8443.", Log());
    }

    [Fact]
    public async Task A_picture_that_cannot_be_shown_or_is_over_the_cap_gives_way_to_the_next_of_three_at_most()
    {
        var (third, none) = (AddByHand("Third", icon: true), AddByHand("None", icon: true));
        var icon = Now(none).Cover;
        Knows("Third", 1, Cover("1a.png", 9), Cover("1b.png", 8), Cover("1c.png", 7), Cover("1d.png", 6));
        Knows("None", 2, Cover("2a.png", 9), Cover("2b.png", 8), Cover("2c.png", 7), Cover("2d.png", 6));
        foreach (var broken in new[] { "1a", "2a", "2c" })
            _web.On("cdn2.steamgriddb.com", $"/grid/{broken}.png", () => FakeWeb.Bytes("<html>Not a picture</html>"u8.ToArray()));
        foreach (var large in new[] { "1b", "2b" })
            _web.On("cdn2.steamgriddb.com", $"/grid/{large}.png", () => WebTests.Zeros(WebSource.Cap + 1, saysLength: true));

        await Pass();

        Assert.Equal(["1a", "1b", "1c", "2a", "2b", "2c"],
            _web.Sent.Where(request => request.Uri.Host == "cdn2.steamgriddb.com")
                .Select(request => Path.GetFileNameWithoutExtension(request.Uri.AbsolutePath)));
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(Now(third).Cover!));
        Assert.Equal("1|1|1|0", Row(third));
        // Three that cannot be shown are as good as none: the icon stays, for good.
        Assert.Equal((icon, true), (Now(none).Cover, Now(none).CoverIsIcon));
        Assert.Equal("1|0|2|0", Row(none));
        Assert.Equal([Now(third).Cover!, icon!], CoverFiles());
        Assert.Contains("score 7, the highest of its 4 candidate(s) of 600x900 is 9.", Log());
        Assert.Contains("Online: a picture SteamGridDB has for \"Third\" cannot be shown (200 from cdn2.steamgriddb.com /grid/1a.png): ", Log());
        Assert.Contains("Online: a picture SteamGridDB has for \"Third\" cannot be shown (an answer over 16 MB from cdn2.steamgriddb.com /grid/1b.png).", Log());
        Assert.Contains("Online: SteamGridDB has no cover for \"None\".", Log());
        Assert.Contains("Online: SteamGridDB gave 1 cover(s) from cdn2.steamgriddb.com; 1 game(s) have none.", Log());
        await NothingMoreIsAsked();
    }

    // --- What is never taken for "none" (class 2 and 3), and what is (class 1).

    [Theory]
    [InlineData("timeout", OnlineFailure.TimedOut)]
    [InlineData("503", OnlineFailure.Error)]
    [InlineData("403", null)]
    [InlineData("404", null)]
    [InlineData("302", null)]
    [InlineData("no imaging component", null)]
    public async Task A_picture_that_did_not_come_or_that_nothing_could_judge_leaves_its_game_to_be_asked_about_again(
        string what, OnlineFailure? stops)
    {
        var doom = AddByHand("Doom", icon: true);
        var icon = Now(doom).Cover!;
        Knows("Doom", 5247, Cover("a.png", 9), Cover("b.png", 8));
        FakeWeb.Answer fault = what switch
        {
            "timeout" => FakeWeb.TimesOut,
            "no imaging component" => (_, _) => Task.FromResult(FakeWeb.Bytes(FakeWeb.Art)),
            _ => FakeWeb.Status((HttpStatusCode)int.Parse(what)),
        };
        _web.On("cdn2.steamgriddb.com", "/", fault);
        // As Pictures.Check fails where Windows has no decoder to ask.
        if (what == "no imaging component")
            _library.CheckPicture = _ => throw new InvalidOperationException("Windows' imaging component could not be started (0x80040154).");

        await Pass();
        await Pass(); // not again in this start

        // The second picture is not tried for the fault of the first: it may be every picture's.
        Assert.Equal(["/api/v2/search/autocomplete/doom", "/api/v2/grids/game/5247", "/grid/a.png"], Paths());
        Assert.Equal((icon, true), (Now(doom).Cover, Now(doom).CoverIsIcon));
        Assert.Equal([icon], CoverFiles());
        Assert.Equal($"0|0|5247|{(stops is null ? 1 : 0)}", Row(doom));
        Assert.Equal(stops is { } failure ? [(OnlineSource.SteamGridDb, failure)] : [], _failures);
        if (stops is null) Assert.Contains("Online: a SteamGridDB answer about \"Doom\" could not be read (", Log());
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb)); // a picture's 403 refuses no key

        // The next start asks again, about the game it found already, and this time the picture comes.
        Reopen();
        _web.On("cdn2.steamgriddb.com", "/", () => FakeWeb.Bytes(FakeWeb.Art));
        await Pass();
        Assert.Equal(["/api/v2/grids/game/5247", "/grid/a.png"], Paths().Skip(3));
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(Now(doom).Cover!));
        Assert.Equal("1|1|5247|0", Row(doom));
    }

    public static TheoryData<string, string> Unreadable => new()
    {
        { "/search/", "<html>Just a moment...</html>" },
        { "/search/", """{"success":false,"errors":["Something went wrong"]}""" },
        { "/search/", """{"data":[{"id":5247,"name":"Doom"}]}""" },
        { "/search/", """{"success":true}""" },
        { "/search/", """{"success":true,"data":{"id":5247,"name":"Doom"}}""" },
        { "/search/", """{"success":true,"data":[{"game":5247,"title":"Doom"}]}""" },
        { "/search/", """{"success":true,"data":[7]}""" },
        { "/search/", "400" },
        { "/search/", "422" },
        { "/search/", "over the cap" },
        { "/grids/", "[]" },
        { "/grids/", """{"success":false,"data":[]}""" },
        { "/grids/", """{"success":true,"data":[{"id":1,"href":"https://cdn2.steamgriddb.com/grid/a.png"}]}""" },
        { "/grids/", """{"success":true,"data":[{"id":1,"url":"https://cdn3.steamgriddb.com/grid/a.png","mime":"image/png"}]}""" },
        { "/grids/", "over the cap" },
    };

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task An_answer_that_cannot_be_used_is_never_taken_for_none_and_costs_its_game_alone_the_start(string path, string answer)
    {
        var (broken, other) = (AddByHand("Broken"), AddByHand("Other"));
        Knows("Broken", 1, Cover("1.png"));
        Knows("Other", 2, Cover("2.png"));
        _web.On("www.steamgriddb.com", $"/api/v2{path}{(path == "/search/" ? "autocomplete/broken" : "game/1")}", () => answer switch
        {
            "400" or "422" => new((HttpStatusCode)int.Parse(answer)),
            "over the cap" => WebTests.Zeros(WebSource.Cap + 1, saysLength: false),
            _ => FakeWeb.Text(answer),
        });

        await Pass();
        var sent = _web.Sent.Count;
        await Pass();

        Assert.Equal(sent, _web.Sent.Count); // once in a start
        Assert.Null(Now(broken).Cover);
        Assert.Equal($"0|0|{(path == "/search/" ? "" : "1")}|1", Row(broken));
        Assert.Equal("1|1|2|0", Row(other));
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));
        Assert.Empty(_failures);
        Assert.Contains("Online: a SteamGridDB answer about \"Broken\" could not be read (", Log());
        Assert.Contains("); asked again at the next start, after the others.", Log());
        if (answer.Contains("cdn3"))
            Assert.Contains("(its pictures are not on its own hosts: https://cdn3.steamgriddb.com)", Log());
        Reopen();
        Assert.Equal(1, _library.CountPending(OnlineSource.SteamGridDb));
    }

    [Fact]
    public async Task A_game_SteamGridDB_failed_at_is_asked_about_after_the_others_at_the_next_start_and_a_success_forgets_it()
    {
        var games = RawgTests.AddSteamGames(Data, ("10", "Broken"), ("20", "Later"));
        (_pictures["/grids/steam/10"], _pictures["/grids/steam/20"]) = ([Cover("10.png")], [Cover("20.png")]);
        _web.On("www.steamgriddb.com", "/api/v2/grids/steam/", FakeWeb.Status(HttpStatusCode.BadRequest));
        Sql($"INSERT INTO online (game_id, sgdb_cover_asked) VALUES ({games[1]}, 1)"); // settled, for these two starts
        for (var start = 1; start <= 2; start++)
        {
            _library.Online.SettleCovers("Steam");
            await Pass();
            await Pass();
            Assert.Equal($"0|0||{start}", Row(games[0])); // once a start
            Reopen();
        }
        Assert.Equal(["/api/v2/grids/steam/10", "/api/v2/grids/steam/10"], Paths());

        _web.AnswerSteamGridDb(_found, _pictures); // it works again
        Sql($"UPDATE online SET sgdb_cover_asked = 0 WHERE game_id = {games[1]}");
        _library.Online.SettleCovers("Steam");
        await Pass();

        Assert.Equal(["/api/v2/grids/steam/20", "/grid/20.png", "/api/v2/grids/steam/10", "/grid/10.png"], Paths().Skip(2));
        Assert.Equal("1|1||0", Row(games[0]));
    }

    [Fact]
    public async Task A_game_added_with_the_id_of_one_that_was_skipped_and_removed_is_asked_about_all_the_same()
    {
        var broken = AddByHand("Broken");
        _web.On("www.steamgriddb.com", "/api/v2/search/autocomplete/broken", FakeWeb.Status(HttpStatusCode.BadRequest));
        await Pass();
        _library.RemoveManualGame(Now(broken));

        Knows("Doom", 5247, Cover("a.png"));
        Assert.Equal(broken, AddByHand("Doom")); // SQLite gives the last game's id again
        await Pass();

        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(Now(broken).Cover!));
    }

    [Fact]
    public async Task Three_games_in_a_row_that_cannot_be_read_stop_SteamGridDB_for_the_run()
    {
        // Two, then one that can be read, and the count starts again.
        foreach (var at in Enumerable.Range(1, 8)) AddByHand($"Hand {at}");
        Knows("Hand 3", 3, Cover("3.png"));
        foreach (var at in new[] { 1, 2, 4, 5, 6, 7, 8 })
            _web.On("www.steamgriddb.com", $"/api/v2/search/autocomplete/hand%20{at}", FakeWeb.Status(HttpStatusCode.BadRequest));

        await Pass();
        await Pass();

        Assert.Equal([1, 2, 3, 4, 5, 6],
            Paths().Where(path => path.Contains("/search/")).Select(path => int.Parse(path[^1..])));
        Assert.Equal([(OnlineSource.SteamGridDb, OnlineFailure.Error)], _failures);
        Assert.Contains("Online: SteamGridDB stopped for this run: 3 games in a row could not be read (400 from " +
            "www.steamgriddb.com /api/v2/search/autocomplete/hand%206).", Log());
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));
        Reopen();
        Assert.Equal(7, _library.CountPending(OnlineSource.SteamGridDb));
    }

    [Theory]
    [InlineData("a search that finds nothing")]
    [InlineData("a 404 to the search")]
    [InlineData("no pictures")]
    [InlineData("a 404 to the list")]
    [InlineData("only pictures not to be shown")]
    public async Task What_SteamGridDB_certainly_does_not_have_is_kept_as_none_and_never_asked_for_again(string what)
    {
        var doom = AddByHand("Doom", icon: true);
        var icon = Now(doom).Cover;
        if (what != "a search that finds nothing") _found["doom"] = [(5247, "Doom")];
        if (what == "a 404 to the search") _web.On("www.steamgriddb.com", "/api/v2/search/", FakeWeb.Sgdb.NotFound);
        if (what == "no pictures") _pictures["/grids/game/5247"] = [];
        if (what == "only pictures not to be shown")
            _pictures["/grids/game/5247"] = [Cover("a.png") with { Nsfw = true }, Cover("b.webp") with { Mime = "image/webp" }];

        await Pass();

        Assert.Equal(icon, Now(doom).Cover);
        Assert.StartsWith("1|0|", Row(doom));
        Assert.Empty(_failures);
        Assert.Equal(0, _changed);
        Assert.Contains("Online: SteamGridDB has no cover for \"Doom\".", Log());
        await NothingMoreIsAsked();
    }

    [Fact]
    public async Task A_key_SteamGridDB_refuses_stops_it_for_the_run_settles_nothing_and_is_not_sent_again()
    {
        var dota = RawgTests.AddSteamGames(Data, ("570", "Dota 2"), ("620", "Portal 2"))[0];
        _library.Online.SettleCovers("Steam");
        _web.On("www.steamgriddb.com", "/api/v2/", () =>
            FakeWeb.Json(new { success = false, errors = new[] { $"Invalid API key {_key}" } }, HttpStatusCode.Unauthorized));

        await Pass();

        Assert.Single(_web.Sent);
        Assert.Equal([(OnlineSource.SteamGridDb, OnlineFailure.KeyRefused)], _failures);
        Assert.Equal(KeyState.Refused, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Contains("Online: SteamGridDB stopped for this run: the key was refused (401 from www.steamgriddb.com " +
            "/api/v2/grids/steam/570).", Log());
        Assert.Null(Row(dota));
        Reopen();
        _library.Online.SettleCovers("Steam");
        await Pass();
        Assert.Single(_web.Sent);
    }

    [Fact]
    public async Task A_picture_the_disk_does_not_take_costs_its_game_the_start_and_does_not_end_the_pass()
    {
        Directory.CreateDirectory(Data);
        File.WriteAllText(Covers, "a file where the covers folder is to be");
        var doom = AddByHand("Doom");
        Knows("Doom", 5247, Cover("a.png"));

        await Pass();

        Assert.Null(Now(doom).Cover);
        Assert.Equal("0|0|5247|1", Row(doom));
        Assert.Contains("Online: a SteamGridDB answer about \"Doom\" could not be read (its picture could not be kept: ", Log());
        Assert.DoesNotContain("Online: a pass failed", Log());
        File.Delete(Covers);
        Reopen();
        await Pass();
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(Now(doom).Cover!));
    }

    // --- RAWG's failures hold back no cover (3b, AC 6).

    [Fact]
    public async Task With_RAWG_failing_at_every_request_every_game_gets_its_cover_by_its_own_name_in_every_start()
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _web.On("api.rawg.io", "/", FakeWeb.Status(HttpStatusCode.BadRequest));
        for (var start = 1; start <= 2; start++)
        {
            var names = Enumerable.Range(start * 10, 10).Select(at => $"Hand: {at}").ToList();
            foreach (var name in names)
            {
                Knows(name, _added + 1, Cover($"{_added + 1}.png"));
                AddByHand(name);
            }
            var sent = _web.Sent.Count;

            await Pass();

            Assert.All(_library.GetGames(), game => Assert.Equal(FakeWeb.Art, File.ReadAllBytes(game.Cover!)));
            Assert.Equal(names.Select(name => $"hand%20{name[^2..]}").Order(),
                Paths().Skip(sent).Where(path => path.Contains("/search/")).Select(path => path.Split('/')[^1]).Order());
            Assert.Equal(3, _web.Sent.Skip(sent).Count(request => request.Uri.Host == "api.rawg.io")); // then RAWG stopped
            Reopen();
        }

        // Nothing is settled for RAWG: every game waits for it at the next start.
        Assert.Equal(20L, Sql("SELECT COUNT(*) FROM online WHERE sgdb_cover_asked = 1 AND link_rule IS NULL"));
        Assert.Equal(20, _library.CountPending(OnlineSource.Rawg));
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));
    }

    [Fact]
    public async Task A_game_RAWG_failed_at_gets_its_cover_by_its_own_name_at_once_and_stays_last_in_RAWGs_queue()
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _searches["Quake"] = [new(11, "Quake")];
        var (broken, quake) = (AddByHand("Broken"), AddByHand("Quake"));
        Knows("Broken", 1, Cover("1.png"));
        Knows("Quake", 2, Cover("2.png"));
        _web.On("api.rawg.io", "/api/games", (request, _) => Task.FromResult(
            FakeWeb.Rawg.SearchTerm(request.RequestUri!) == "Broken"
                ? new HttpResponseMessage(HttpStatusCode.BadRequest)
                : request.RequestUri!.AbsolutePath == "/api/games/11"
                    ? FakeWeb.Rawg.Game(new(11, "Quake"))
                    : FakeWeb.Rawg.Search(request.RequestUri!, _searches["Quake"])));

        await Pass();

        Assert.Empty(_failures); // RAWG goes on
        Assert.All([broken, quake], game => Assert.NotNull(Now(game).Cover));
        Assert.Equal("1|1|1|1", Row(broken)); // the failed start is RAWG's, and is not forgotten for a cover
        Assert.Equal("1|1|2|0", Row(quake));
    }

    [Fact]
    public async Task A_game_both_sources_fail_at_in_one_start_has_one_more_failed_start_and_not_two()
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        var broken = AddByHand("Broken");
        _web.On("api.rawg.io", "/", FakeWeb.Status(HttpStatusCode.BadRequest));
        _web.On("www.steamgriddb.com", "/", FakeWeb.Status(HttpStatusCode.BadRequest));

        await Pass();

        Assert.Equal(2, _web.Sent.Count);
        Assert.Equal("0|0||1", Row(broken));
    }

    // --- Fetched once (AC 16), and what a game keeps.

    [Fact]
    public async Task A_library_whose_covers_are_all_settled_asks_nothing_at_the_next_start_nor_for_a_cover_its_player_takes_away()
    {
        var (doom, kept) = (AddByHand("Doom"), AddByHand("Mine", icon: true, picture: CoverTests.Png(60, 90, red: 200)));
        AddByHand("Unknown");
        Knows("Doom", 5247, Cover("a.png"));
        Knows("Mine", 5248, Cover("b.png"));
        var mine = Now(kept).Cover!;

        await Pass();

        Assert.DoesNotContain(Paths(), path => path.Contains("mine")); // it keeps its cover: nothing is asked for it
        Assert.Equal(mine, Now(kept).Cover);
        Assert.Equal("1|0||0", Row(kept));
        await NothingMoreIsAsked();

        // "Use the icon": the player's doing, which no pass undoes.
        var iconed = _library.EditManualGame(Now(kept), Now(kept).Manual!.Executable, "Mine", coverImage: null).Game!;
        Assert.True(iconed.CoverIsIcon);
        var sent = _web.Sent.Count;
        await Pass();
        Assert.Equal(sent, _web.Sent.Count);
        Assert.Equal(iconed.Cover, Now(kept).Cover);
        Assert.NotNull(Now(doom).Cover);
    }

    [Fact]
    public async Task Without_its_key_SteamGridDB_is_sent_nothing()
    {
        _library.SetKey(OnlineKey.SteamGridDb, null);
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _searches["Doom"] = [new(2454, "DOOM (2016)")];
        var doom = AddByHand("Doom", icon: true);
        RawgTests.AddSteamGames(Data, ("620", "Portal 2"));
        _library.Online.SettleCovers("Steam");

        await Pass();

        Assert.Equal(LinkState.Linked, _library.GetInfo(Now(doom)).Link);
        Assert.Empty(_web.SentTo(OnlineSource.SteamGridDb));
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));
        Assert.Equal("0|0||0", Row(doom)); // nor is anything settled for it
        Assert.DoesNotContain("Online: SteamGridDB", Log());
    }

    // --- Steam's own covers come first (S12), and take SteamGridDB's place.

    [Fact]
    public async Task A_Steam_game_waits_until_Steams_own_covers_are_settled_in_this_run()
    {
        _pictures["/grids/steam/620"] = [Cover("p.png")];
        var steams = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _steamsCovers = _ => steams.Task; // on its way
        await Pass();
        Find();
        Assert.Null(Assert.Single(await _library.Refresh()).Failure);
        await Pass();
        await Pass();
        Assert.Empty(_web.Sent);
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));

        steams.SetException(new HttpRequestException("No such host is known."));
        await _time.RunWithClock(Until(() => _library.GetGames().Single().Cover is not null && _library.Online.Pass.IsCompleted));
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(_library.GetGames().Single().Cover!));

        // In a run that has not refreshed yet, nothing is known of Steam's covers.
        Sql("UPDATE games SET cover = NULL, cover_from_sgdb = 0");
        Sql("UPDATE online SET sgdb_cover_asked = 0");
        Reopen();
        var sent = _web.Sent.Count;
        await Pass();
        Assert.Equal(sent, _web.Sent.Count);
    }

    [Fact]
    public async Task A_Steam_game_is_not_asked_about_while_a_later_refresh_has_its_own_cover_on_its_way()
    {
        _library.SetKey(OnlineKey.SteamGridDb, null);
        _pictures["/grids/steam/620"] = [Cover("p.png")];
        Find();
        await _library.Refresh(); // Steam's cover cannot be had, and that is settled for the run
        await _time.RunWithClock(Until(() => _library.Online.CoversSettled("Steam")));

        var (asked, steams) = (new TaskCompletionSource(), new TaskCompletionSource<byte[]>());
        _steamsCovers = _ =>
        {
            asked.TrySetResult();
            return steams.Task;
        };
        await _library.Refresh();
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _library.SetKey(OnlineKey.SteamGridDb, _key);
        await Pass();
        Assert.Empty(_web.Sent);

        var picture = CoverTests.Png(60, 90, red: 200);
        steams.SetResult(picture);
        await _time.RunWithClock(Until(() => _library.GetGames().Single().Cover is not null && _library.Online.Pass.IsCompleted));
        Assert.Equal(picture, File.ReadAllBytes(_library.GetGames().Single().Cover!));
        Assert.Empty(_web.Sent);
    }

    [Fact]
    public async Task Steams_own_cover_takes_the_place_of_SteamGridDBs_once_Steam_has_one()
    {
        _pictures["/grids/steam/620"] = [Cover("p.png")];
        await Pass();
        Find();
        await _library.Refresh();
        await _time.RunWithClock(Until(() => _library.GetGames().Single().Cover is not null && _library.Online.Pass.IsCompleted));
        var game = _library.GetGames().Single();
        File.WriteAllText(game.Cover + ".tint", "00C828"); // the colour the interface keeps beside a cover (CoverTint)
        Assert.Equal("1|1||0", Row(game.Id));

        // The next refresh asks Steam again, and this time its cover is there.
        var (asked, changed) = (_web.Sent.Count, _changed);
        var picture = CoverTests.Png(60, 90, red: 200);
        _steamsCovers = _ => Task.FromResult(picture);
        await _library.Refresh();
        await _time.RunWithClock(Until(() => _changed > changed && _library.Online.Pass.IsCompleted));

        var now = _library.GetGames().Single();
        Assert.Equal(picture, File.ReadAllBytes(now.Cover!));
        Assert.Equal("1|0||0", Row(game.Id));
        Assert.Equal([now.Cover!], CoverFiles());
        Assert.Equal(asked, _web.Sent.Count); // the slot is settled: SteamGridDB is not asked again
        // And now that it has its own, a refresh asks Steam for no other.
        _steamsCovers = _ => throw new InvalidOperationException("Steam was asked for a cover it has given.");
        await _library.Refresh();
        await _time.RunWithClock(Until(() => _library.Online.Pass.IsCompleted));
        Assert.Equal(now.Cover, _library.GetGames().Single().Cover);
        Assert.Equal("1|0||0", Row(game.Id));
    }

    // --- Helpers.

    static FakeWeb.Sgdb.Picture Cover(string file, int score = 0) => new($"{Cdn}/grid/{file}", 600, 900, score);

    // SteamGridDB has this game, found by its name, with these covers.
    void Knows(string name, long id, params FakeWeb.Sgdb.Picture[] covers)
    {
        _found[Rawg.Normalise(name)] = [(id, name)];
        _pictures[$"/grids/game/{id}"] = covers;
    }

    // A game added by hand, with its executable's icon or without a cover, or with a picture of the player's. Its id.
    long AddByHand(string name, bool icon = false, byte[]? picture = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "games", $"{++_added}")).FullName;
        var executable = Path.Combine(folder, "game.exe"); // which does not exist, unless it has an icon
        if (icon) CoverTests.WriteExecutableWithIcon(executable, CoverTests.Png(64, 64, blue: 200));
        var image = picture is null ? null : Path.Combine(folder, "cover.png");
        if (image is not null) File.WriteAllBytes(image, picture!);
        return _library.AddManualGame(executable, name, image).Game!.Id;
    }

    // A game added by hand, without a cover, put into the library where it starts no pass.
    long AddUnseen(string name) => (long)Sql(
        $"INSERT INTO games (source, source_key, name, executable) VALUES ('Manual', '{name}', '{name}', 'C:\\{name}.exe') RETURNING id")!;

    // From now on, a refresh finds one Steam game, made up, whose cover is on the CDN alone.
    void Find() => _library.Integrations[0] = new Steam(new FoundGame("620", "Portal 2", @"C:\Steam\steamapps\common\Portal 2",
        new(Path.Combine(_root, "no such file.jpg"), new("https://shared.steamstatic.com/620/library_600x900.jpg"))));

    sealed class Steam(FoundGame game) : IIntegration
    {
        public string Source => "Steam";

        public Findings FindGames(Action<string> note) => new([game], Unsure: []);
    }

    Game Now(long game) => _library.GetGames().Single(now => now.Id == game);

    // "sgdb_cover_asked|cover_from_sgdb|sgdb_id|failed_runs" of the game; null when it has no online row.
    string? Row(long game) => Sql(
        $"""
        SELECT o.sgdb_cover_asked || '|' || g.cover_from_sgdb || '|' || COALESCE(o.sgdb_id, '') || '|' || o.failed_runs
        FROM games g JOIN online o ON o.game_id = g.id WHERE g.id = {game}
        """) as string;

    string[] CoverFiles() => [.. Directory.GetFiles(Covers).Order()];

    // The addresses asked for so far, whole; and their paths alone.
    List<string> Asked() => [.. _web.Sent.Select(request => request.Uri.AbsoluteUri)];
    List<string> Paths() => [.. _web.Sent.Select(request => request.Uri.AbsolutePath)];

    // Neither a further pass nor the next start asks for anything more.
    async Task NothingMoreIsAsked()
    {
        var sent = _web.Sent.Count;
        await Pass();
        Reopen();
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));
        await Pass();
        await Pass();
        Assert.Equal(sent, _web.Sent.Count);
    }

    // Done once the condition holds; with the clock helper, fails the test after 10 s of real time.
    static async Task Until(Func<bool> done)
    {
        while (!done()) await Task.Delay(5);
    }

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
        return command.ExecuteScalar() is { } value and not DBNull ? value : null;
    }

    // Every log so far. The library may be writing a line at this very moment.
    string Log() => string.Concat(Directory.GetFiles(Path.Combine(Data, "logs")).Select(file =>
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }));
}
