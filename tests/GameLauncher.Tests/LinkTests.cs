using System.Net;
using System.Web;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// Correcting the link: what the player's four commands on one game send, what they write, and what they leave as it was.
// The player added a game as "Hollow". RAWG has a game of that very name, which is another one, and "Hollow Knight",
// which is theirs; so has SteamGridDB, with art of its own for each. RAWG, SteamGridDB and the Steam store are FakeWeb,
// and Steam is a made-up integration with one game. What a command meets in the middle of a pass is in RawgTests and
// CoverOriginTests too, and a library closed during one in PassTests.
public sealed class LinkTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<(OnlineSource, OnlineFailure)> _failures = []; // every OnlineFailed, of every library opened
    readonly List<IReadOnlyCollection<long>> _dataChanged = []; // every OnlineDataChanged, likewise
    int _changed; // how many times Changed was raised
    int _told; // how many requests Asked() has told of
    Library _library;

    static readonly FakeWeb.Rawg.Record Hollow =
        new(10, "Hollow", "2010-05-06", 3, "<p>Another game.</p>", ["Some Studio"], [(2, "Shooter")]);
    static readonly FakeWeb.Rawg.Record HollowKnight =
        new(20, "Hollow Knight", "2017-02-24", 900, "<p>The one with the lamp.</p>", ["Team Cherry"], [(4, "Action"), (51, "Indie")]);

    // What the pages show (Page): of the game as the launcher links it by itself, of the same game once the player has
    // chosen, and of the Steam game.
    const string ByName = "Linked; Hollow (2010); Another game.; Some Studio; 2010-05-06; Shooter; /grid/1.png; /hero/1.png";
    const string ByPlayer = "LinkedByPlayer; Hollow Knight (2017); The one with the lamp.; Team Cherry; 2017-02-24; " +
        "Action, Indie; /grid/2.png; /hero/2.png";
    const string OfPortal = "NotAsked; Valve; 2011-04-18; Adventure; /grid/620.png; /hero/620.png; Two robots and a door.";

    // What the three say, made up: the games a search for each name finds, at RAWG and at SteamGridDB, SteamGridDB's
    // pictures at each path, and the store's text of Portal 2 in each language.
    readonly Dictionary<string, FakeWeb.Rawg.Record[]> _searches = new() { ["Hollow"] = [HollowKnight, Hollow] };
    readonly Dictionary<string, (long Id, string Name)[]> _found = new()
    {
        ["hollow"] = [(1, "Hollow")],
        ["hollow knight"] = [(2, "Hollow Knight")],
    };
    readonly Dictionary<string, FakeWeb.Sgdb.Picture[]> _pictures = new()
    {
        ["/grids/game/1"] = [Grid(1)], ["/heroes/game/1"] = [Hero(1)],
        ["/grids/game/2"] = [Grid(2)], ["/heroes/game/2"] = [Hero(2)],
        ["/grids/steam/620"] = [Grid(620)], ["/heroes/steam/620"] = [Hero(620)],
    };
    readonly Dictionary<string, string> _texts = new()
    {
        ["english"] = "Two robots and a door.", ["russian"] = "Два робота и дверь.",
    };

    // Made up, and different in every run.
    readonly string _sgdbKey = $"sgdb{Guid.NewGuid():N}", _rawgKey = $"rawg{Guid.NewGuid():N}";

    static readonly byte[] Own = CoverTests.Png(60, 90, blue: 250); // a cover of the player's

    public LinkTests()
    {
        _web = new(_time);
        Answer();
        _library = Open();
    }

    string Data => Path.Combine(_root, "data");

    // Whatever a test did, neither key is in the log.
    public void Dispose()
    {
        var log = Log();
        _library.Dispose();
        Directory.Delete(_root, recursive: true);
        Assert.DoesNotContain(_sgdbKey, log);
        Assert.DoesNotContain(_rawgKey, log);
    }

    // Never the player's Steam: there is none at the folder given. Its CDN says that it has no picture at all.
    Library Open()
    {
        var library = Library.Open(Data, time: _time, steamFolder: Path.Combine(_root, "Steam"), web: _web,
            fetchCover: _ => Task.FromException<byte[]>(new HttpRequestException("Not found.", null, HttpStatusCode.NotFound)));
        library.Integrations[0] = new Steam();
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

    // --- The search of the link dialog.

    [Fact]
    public async Task A_search_finds_RAWGs_games_in_its_order_each_with_the_year_it_came_out_and_is_sent_once_for_all_who_wait()
    {
        SaveKeys();
        FakeWeb.Rawg.Record[] knights = [HollowKnight, new(30, "DOOM (2016)", "2016-05-13"), new(40, "Knight & Co")];
        var held = _web.Hold("api.rawg.io", "/api/games");

        var first = _library.SearchRawgAsync("knight & co");
        var second = _library.SearchRawgAsync("knight & co");
        await _time.RunWithClock(held.Arrived);
        held.Release(FakeWeb.Rawg.Search(_web.Sent[0].Uri, knights));
        var found = (await Run(first))!;

        Assert.Equal([new(20, "Hollow Knight", 2017), new(30, "DOOM (2016)", 2016), new(40, "Knight & Co", null)], found);
        Assert.Equal(["Hollow Knight (2017)", "DOOM (2016)", "Knight & Co"], found.Select(entry => entry.Title));
        Assert.Equal(found, await Run(second));
        Assert.Equal(["RAWG: knight & co"], Asked());

        // None is an answer too, and nothing of it is kept: the next search asks again.
        Assert.Empty((await Run(_library.SearchRawgAsync("Nobody's game")))!);
        _searches["Nobody's game"] = [Hollow];
        Assert.Single((await Run(_library.SearchRawgAsync("Nobody's game")))!);
        Assert.Equal(["RAWG: Nobody's game", "RAWG: Nobody's game"], Asked());
        Assert.Empty(_dataChanged);
    }

    [Theory]
    [InlineData("™ !")]
    [InlineData(" ")]
    public async Task A_search_for_a_name_with_nothing_to_search_by_finds_none_and_sends_nothing(string name)
    {
        SaveKeys();

        Assert.Empty((await Run(_library.SearchRawgAsync(name)))!);

        Assert.Empty(_web.Sent);
    }

    [Theory]
    [InlineData(KeyState.Missing)]
    [InlineData(KeyState.Refused)]
    [InlineData(KeyState.Unreadable)]
    public async Task Without_a_key_that_may_be_used_the_commands_send_nothing_and_take_nothing_away(KeyState state)
    {
        var game = await Linked();
        foreach (var source in new[] { "rawg", "sgdb" })
        {
            Sql(state switch
            {
                KeyState.Missing => $"DELETE FROM settings WHERE key = '{source}_key'",
                KeyState.Refused => $"UPDATE settings SET value = 'Refused' WHERE key = '{source}_key_state'",
                _ => $"UPDATE settings SET value = 'nothing Windows can decrypt' WHERE key = '{source}_key'",
            });
        }

        Assert.Null(await Run(_library.SearchRawgAsync("Hollow")));
        Assert.False(await Link(game, 20));
        // A source without a key is not one it is for; one whose key is no use did not answer.
        Assert.Equal(state == KeyState.Missing, await Refresh(game));

        Assert.Empty(Asked());
        Assert.Equal(ByName, await Page(game));
        Assert.Empty(Asked());
        Assert.Empty(_failures);
        Assert.Contains("Online: \"Hollow\" could not be linked to RAWG 20, and stays as it is " +
            $"(nothing was sent: the RAWG key is {state}).", Log());
        if (state == KeyState.Missing) return;
        Assert.Contains($"Online: RAWG's data of \"Hollow\" could not be had anew (nothing was sent: the RAWG key is {state}).", Log());
        Assert.Contains("Online: a cover for \"Hollow\" could not be had from SteamGridDB " +
            $"(nothing was sent: the SteamGridDB key is {state}).", Log());
    }

    // --- Link (AC 21, 22).

    [Fact]
    public async Task A_game_the_player_links_has_the_data_and_the_art_of_the_game_they_chose_and_its_own_name()
    {
        var game = await Linked();
        var old = Files();

        Assert.True(await Link(game, 20));

        // What RAWG has on that game, with no search; then SteamGridDB's cover, by that game's name.
        Assert.Equal(
            ["/api/games/20", "/api/v2/search/autocomplete/hollow%20knight", "/api/v2/grids/game/2", "/grid/2.png"], Asked());
        Assert.Equal("Hollow", Now(game).Name);
        Assert.Equal(ByPlayer, await Page(game));
        Assert.Equal(["/api/v2/heroes/game/2", "/hero/2.png"], Asked()); // hero art is its page's to ask for
        Assert.Equal(2, Files().Length);
        Assert.Empty(Files().Intersect(old)); // nothing is left of the art it had
        Assert.Equal(["Action", "Indie"], _library.GetGenres().Select(genre => genre.Name));
        Assert.Contains("Online: \"Hollow\" linked to RAWG 20 \"Hollow Knight\" (2017): chosen by the player; has a description, " +
            "a developer, a release date, 2 genre(s).", Log());

        // It is settled: no pass asks about it any more, in this run or in the next.
        await Pass();
        Reopen();
        await Pass();
        Assert.Equal(ByPlayer, await Page(game));
        Assert.Empty(Asked());
    }

    [Fact]
    public async Task Art_that_was_found_by_the_games_own_name_goes_too_when_it_gets_a_link()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey); // without a key of RAWG's
        var game = AddByHand("Hollow");
        await Pass();
        Assert.Equal("NotAsked; /grid/1.png; /hero/1.png", await Page(game));

        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        Assert.True(await Link(game, 20));

        Assert.Equal(ByPlayer, await Page(game));
        Assert.Equal(2, Files().Length);
    }

    [Fact]
    public async Task The_entry_a_game_is_linked_to_already_keeps_its_art_when_the_player_chooses_it()
    {
        var game = await Linked();
        var files = Files();

        Assert.True(await Link(game, 10));

        Assert.Equal(["/api/games/10"], Asked());
        Assert.Equal(ByName.Replace("Linked;", "LinkedByPlayer;"), await Page(game));
        Assert.Equal(files, Files());
        Assert.Equal(0, _changed); // no tile changes
    }

    [Fact]
    public async Task The_players_own_cover_stays_through_every_command_and_SteamGridDB_is_asked_for_none()
    {
        SaveKeys();
        var game = AddByHand("Hollow", Own);
        var cover = Now(game).Cover;
        await Pass();

        Assert.True(await Link(game, 20));
        Assert.True(await Refresh(game));
        Assert.Equal(cover, Now(game).Cover);
        // Settled, as the pass has it: an icon in its place would be the player's choice, and not a slot to fill.
        Assert.Equal(1L, Sql("SELECT sgdb_cover_asked FROM online"));
        Assert.True(_library.Unlink(game));

        Assert.Equal((cover, false), (Now(game).Cover, Now(game).CoverIsIcon));
        Assert.Equal(Own, File.ReadAllBytes(cover!));
        Assert.Equal("0|0", Sql("SELECT cover_is_icon || '|' || cover_from_sgdb FROM games"));
        Assert.Empty(_web.SentTo(OnlineSource.SteamGridDb));
    }

    // --- All or nothing (C21).

    [Theory]
    [InlineData("timeout", "no answer in time from api.rawg.io /api/games/20")]
    [InlineData("unreachable", "no connection to api.rawg.io /api/games/20")]
    [InlineData("503", "503 from api.rawg.io /api/games/20")]
    [InlineData("404", "404 from api.rawg.io /api/games/20")]
    [InlineData("{", "200 from api.rawg.io /api/games/20")] // which cannot be read
    [InlineData("""{"id":10,"name":"Hollow"}""", "200 from api.rawg.io /api/games/20")] // which is about another game
    public async Task When_RAWG_does_not_say_what_it_has_on_the_game_chosen_nothing_changes(string how, string told)
    {
        var game = await Linked();
        var before = Everything();
        _web.On("api.rawg.io", "/api/games/20", How(how));

        Assert.False(await Link(game, 20));

        Assert.Equal(before, Everything());
        Assert.Equal(["/api/games/20"], Asked());
        Assert.Equal((0, 0, 0), (_dataChanged.Count, _changed, _failures.Count));
        Assert.Contains($"Online: \"Hollow\" could not be linked to RAWG 20, and stays as it is ({told}).", Log());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // Unlink
    public async Task A_link_that_cannot_be_written_whole_is_not_written_at_all_and_no_file_comes_or_goes(bool unlink)
    {
        var game = await Linked();
        var before = Everything();
        // After the first of the writes: the generation and the old link's data are changed by then.
        Sql("CREATE TRIGGER full BEFORE DELETE ON game_genres BEGIN SELECT RAISE(ABORT, 'the disk is full'); END");

        Assert.False(unlink ? _library.Unlink(game) : await Link(game, 20));

        Assert.Equal(before, Everything());
        Assert.Equal((0, 0), (_dataChanged.Count, _changed));
        Assert.Contains("the disk is full", Log());
    }

    [Fact]
    public async Task A_link_the_pass_wrote_while_the_chosen_games_data_was_on_its_way_gives_way_to_the_players()
    {
        SaveKeys();
        var game = AddByHand("Hollow");
        var passs = _web.Hold("api.rawg.io", "/api/games/10");
        var players = _web.Hold("api.rawg.io", "/api/games/20");
        _library.StartOnlineSources();
        await _time.RunWithClock(passs.Arrived);
        var linking = _library.LinkAsync(game, 20); // RAWG is asked one thing at a time, so it waits for its turn

        passs.Release(FakeWeb.Rawg.Game(Hollow));
        await _time.RunWithClock(_library.Online.Pass); // which goes on to a cover for the link it wrote
        Assert.Equal((LinkState.Linked, "/grid/1.png"), (_library.GetInfo(game).Link, Picture(Now(game).Cover!)));
        players.Release(FakeWeb.Rawg.Game(HollowKnight));

        Assert.True(await Run(linking));
        Assert.Equal(ByPlayer, await Page(game));
        Assert.Equal(2, Files().Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // and the next game added gets the id it had
    public async Task A_game_unlinked_or_removed_while_the_chosen_games_data_is_on_its_way_gets_no_link(bool removed)
    {
        var game = await Linked();
        var held = _web.Hold("api.rawg.io", "/api/games/20");
        var linking = _library.LinkAsync(game, 20);
        await _time.RunWithClock(held.Arrived);

        if (removed)
        {
            _library.RemoveManualGame(game);
            Assert.Equal(game.Id, AddByHand("Quake").Id);
        }
        else
        {
            Assert.True(_library.Unlink(game));
        }
        held.Release(FakeWeb.Rawg.Game(HollowKnight));

        Assert.False(await Run(linking));
        Assert.NotEqual(LinkState.LinkedByPlayer, _library.GetInfo(game).Link);
        Assert.Null(_library.GetInfo(game).Entry);
        Assert.Contains("Online: \"Hollow\" could not be linked to RAWG 20, and stays as it is " +
            "(another command came first, or the game was removed).", Log());
    }

    [Theory]
    [InlineData("timeout", "no answer in time from cdn2.steamgriddb.com /grid/2.png")]
    [InlineData("disk", "Cannot create ")] // the picture came, and cannot be kept
    public async Task A_link_stands_when_no_cover_could_be_had_for_it_and_the_next_start_looks_for_one(string how, string told)
    {
        var game = await Linked();
        var covers = Path.Combine(Data, "covers");
        if (how == "timeout") _web.On("cdn2.steamgriddb.com", "/grid/2.png", FakeWeb.TimesOut);
        else _library.CheckPicture = _ =>
        {
            Directory.Move(covers, covers + " elsewhere");
            File.WriteAllText(covers, "in the way of the folder");
        };

        Assert.True(await Link(game, 20));

        Assert.Equal((LinkState.LinkedByPlayer, true), (_library.GetInfo(game).Link, Now(game).CoverIsIcon));
        Assert.Contains($"Online: a cover for \"Hollow\" could not be had from SteamGridDB ({told}", Log());
        Assert.Empty(_failures);

        if (how == "disk")
        {
            File.Delete(covers);
            Directory.Move(covers + " elsewhere", covers);
        }
        Answer();
        Reopen();
        await Pass();
        Assert.Equal(ByPlayer, await Page(game));
    }

    // --- A source that stopped, and what a failure of a command's counts for (C21).

    [Fact]
    public async Task After_a_timeout_of_the_pass_the_players_commands_are_sent_all_the_same_and_what_a_page_asks_for_is_not()
    {
        var portal = await Portal();
        Sql("DELETE FROM steam_descriptions");
        Sql("UPDATE online SET sgdb_hero = NULL"); // of Portal 2, so that its page has to ask
        foreach (var source in new[] { OnlineSource.Rawg, OnlineSource.SteamGridDb }) _web.FailAll(source, FakeWeb.TimesOut);
        _web.FailAll(OnlineSource.SteamStore, FakeWeb.Status(HttpStatusCode.Forbidden));
        var game = AddByHand("Hollow");
        await Pass();
        Assert.Null(await Run(_library.GetSteamDescriptionAsync(portal, StoreLanguage.Russian)));
        Assert.Equal([(OnlineSource.Rawg, OnlineFailure.TimedOut), (OnlineSource.SteamGridDb, OnlineFailure.TimedOut)], _failures);
        Assert.All(Enum.GetValues<OnlineSource>(), source => Assert.True(_library.Online.IsStopped(source)));
        Answer(); // and they all answer again
        Asked();

        // What a page asks for waits for the next start, as the notice says, and so does the pass.
        Assert.Equal("NotAsked; the icon; no hero art", await Page(game));
        Assert.Equal("NotAsked; Valve; 2011-04-18; Adventure; /grid/620.png; no hero art; no text", await Page(portal));
        await Pass();
        Assert.Empty(Asked());

        Assert.Equal([20L, 10L], (await Run(_library.SearchRawgAsync("Hollow")))!.Select(entry => entry.Id));
        Assert.True(await Refresh(game));
        Assert.Equal(ByName.Replace("/hero/1.png", "no hero art"), await Page(game));
        Assert.True(await Link(game, 20));
        Assert.Equal(ByPlayer.Replace("/hero/2.png", "no hero art"), await Page(game));
        Assert.True(await Refresh(portal));
        Assert.Equal(OfPortal.Replace("/hero/620.png", "no hero art"), await Page(portal));
        Assert.Equal(
            [
                "RAWG: Hollow",
                "RAWG: Hollow", "/api/games/10", "/api/v2/search/autocomplete/hollow", "/api/v2/grids/game/1", "/grid/1.png",
                "/api/games/20", "/api/v2/search/autocomplete/hollow%20knight", "/api/v2/grids/game/2", "/grid/2.png",
                "Store: 620 in english", "/api/v2/grids/steam/620", "/grid/620.png",
            ],
            Asked());

        // An answer to a command starts nothing again.
        Assert.All(Enum.GetValues<OnlineSource>(), source => Assert.True(_library.Online.IsStopped(source)));
        Assert.Equal(2, _failures.Count);
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("unreachable")]
    [InlineData("503")]
    [InlineData("400")]
    [InlineData("{")]
    public async Task Commands_that_fail_count_nowhere_however_many_there_are(string how)
    {
        var portal = await Portal();
        // Put where it starts no pass, which would ask about it first.
        Sql("INSERT INTO games (source, source_key, name, executable) VALUES ('Manual', 'G1', 'Hollow', 'C:\\Hollow.exe')");
        var game = _library.GetGames().Single(game => game.Name == "Hollow");
        FailAll(how);

        List<string>? sent = null;
        for (var times = 0; times < 3; times++)
        {
            Assert.Null(await Run(_library.SearchRawgAsync("Hollow")));
            Assert.False(await Link(game, 20));
            Assert.False(await Refresh(game));
            Assert.False(await Refresh(portal));
            var asked = Asked();
            Assert.Equal(sent ??= asked, asked); // the third time as the first
        }

        Assert.Equal(
            [
                "RAWG: Hollow", "/api/games/20", "RAWG: Hollow", "/api/v2/search/autocomplete/hollow",
                "Store: 620 in english", "/api/v2/grids/steam/620",
            ],
            sent!.Take(6));
        Assert.Empty(_failures);
        Assert.All(Enum.GetValues<OnlineSource>(), source => Assert.False(_library.Online.IsStopped(source)));
        Assert.Equal(0L, Sql("SELECT SUM(failed_runs) FROM online"));
        Assert.Contains("Online: RAWG could not be searched for \"Hollow\" (", Log());

        // Nor do they count with the pass's own: its first failure is its first. The game is still asked about by it.
        FailAll("400");
        await Pass();
        Assert.Empty(_failures);
        Assert.Contains("RAWG: Hollow", Asked());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, OnlineFailure.KeyRefused)]
    [InlineData(HttpStatusCode.TooManyRequests, OnlineFailure.RateLimited)]
    public async Task A_command_whose_key_is_refused_or_that_is_asked_for_fewer_requests_stops_its_source(
        HttpStatusCode status, OnlineFailure failure)
    {
        var game = await Linked();
        _web.On("api.rawg.io", "/", () => FakeWeb.Rawg.Error(status, "The API key is not found"));
        _web.FailAll(OnlineSource.SteamGridDb, FakeWeb.Status(status));

        Assert.False(await Link(game, 20));
        Assert.False(await Refresh(game));

        Assert.Equal([(OnlineSource.Rawg, failure), (OnlineSource.SteamGridDb, failure)], _failures);
        var refused = failure == OnlineFailure.KeyRefused;
        Assert.All([OnlineSource.Rawg, OnlineSource.SteamGridDb],
            source => Assert.Equal(refused ? KeyState.Refused : KeyState.Unchecked, _library.GetKeyState(source)));
        // Hero art is not asked for after SteamGridDB said so about the cover. A key that was refused is not sent again.
        Assert.Equal(refused
            ? ["/api/games/20", "/api/v2/search/autocomplete/hollow"]
            : [.. Enumerable.Repeat("/api/games/20", 3), .. Enumerable.Repeat("RAWG: Hollow", 3),
                .. Enumerable.Repeat("/api/v2/search/autocomplete/hollow", 3)], Asked());
        Assert.Equal(ByName, await Page(game));
    }

    [Fact]
    public async Task A_key_a_command_finds_refused_at_a_source_that_had_stopped_is_kept_as_refused_and_no_one_is_told_twice()
    {
        SaveKeys();
        AddByHand("Hollow");
        _web.FailAll(OnlineSource.Rawg, FakeWeb.TimesOut);
        await Pass();
        Assert.Equal([(OnlineSource.Rawg, OnlineFailure.TimedOut)], _failures);
        _web.On("api.rawg.io", "/", () => FakeWeb.Rawg.Error(HttpStatusCode.Unauthorized, "The API key is not found"));
        Asked();

        Assert.Null(await Run(_library.SearchRawgAsync("Hollow")));
        Assert.Null(await Run(_library.SearchRawgAsync("Hollow")));

        Assert.Equal(KeyState.Refused, _library.GetKeyState(OnlineSource.Rawg));
        Assert.Equal(["RAWG: Hollow"], Asked()); // and it is not sent again (C10)
        Assert.Single(_failures);
    }

    // --- Unlink (C9, C14).

    [Fact]
    public async Task An_unlinked_game_has_its_icon_again_and_nothing_of_its_link_and_no_pass_asks_about_it()
    {
        var game = await Linked();

        Assert.True(_library.Unlink(game));

        Assert.Equal("UnlinkedByPlayer; the icon; no hero art", await Page(game));
        Assert.Equal("unlinked|1|", Sql("SELECT link_rule || '|' || sgdb_cover_asked || '|' || sgdb_hero FROM online"));
        Assert.Empty(_library.GetGenres());
        Assert.Equal([Now(game).Cover!], Files()); // the icon's, and no other
        Assert.Equal(1, _changed);
        Assert.Contains("Online: \"Hollow\" unlinked by the player.", Log());
        await Pass();
        Reopen();
        Assert.Equal((0, 0), (_library.CountPending(OnlineSource.Rawg), _library.CountPending(OnlineSource.SteamGridDb)));
        await Pass();
        Assert.Equal("UnlinkedByPlayer; the icon; no hero art", await Page(game));
        Assert.Empty(Asked());

        // "Find this game" links it again, with all that comes with a link.
        Assert.True(await Link(game, 20));
        Assert.Equal(ByPlayer, await Page(game));
    }

    [Fact]
    public async Task An_unlinked_game_whose_executable_has_no_icon_has_no_cover()
    {
        var game = await Linked();
        File.Delete(Now(game).Manual!.Executable);

        Assert.True(_library.Unlink(game));

        Assert.Null(Now(game).Cover);
        Assert.Equal("0|0", Sql("SELECT cover_is_icon || '|' || cover_from_sgdb FROM games"));
        Assert.Empty(Files());
    }

    [Fact]
    public async Task A_Steam_game_has_no_link_and_neither_Link_nor_Unlink_sends_or_changes_anything()
    {
        var portal = await Portal();
        var before = Everything();

        Assert.False(await Link(portal, 20));
        Assert.False(_library.Unlink(portal));

        Assert.Empty(Asked());
        Assert.Equal(before, Everything());
        Assert.Equal((0, 0), (_dataChanged.Count, _changed));
    }

    // --- Refresh data: whom it asks, and about what (AC 17; C5, C8, C20).

    [Fact]
    public async Task Refresh_data_matches_a_game_with_an_automatic_link_again_and_asks_about_no_other_game()
    {
        AddByHand("Quake");
        await Portal();
        var game = await Linked();
        _searches["Hollow"] = [Hollow with { Released = "2011-01-02", Description = "<p>Said anew.</p>", Genres = [(5, "RPG")] }];
        _pictures["/grids/game/1"] = [Grid(3)];
        _pictures["/heroes/game/1"] = [Hero(3)];
        var files = Files().Length;

        Assert.True(await Refresh(game));

        Assert.Equal(
            [
                "RAWG: Hollow", "/api/games/10", "/api/v2/search/autocomplete/hollow", "/api/v2/grids/game/1", "/grid/3.png",
                "/api/v2/heroes/game/1", "/hero/3.png",
            ],
            Asked());
        Assert.Equal("Linked; Hollow (2011); Said anew.; Some Studio; 2011-01-02; RPG; /grid/3.png; /hero/3.png", await Page(game));
        Assert.Empty(Asked());
        Assert.Equal(files, Files().Length); // the files of the art it had went
    }

    [Fact]
    public async Task Refresh_data_keeps_a_link_the_player_chose_and_writes_what_RAWG_has_on_that_game_now()
    {
        var game = await Linked();
        Assert.True(await Link(game, 20));
        Assert.Equal(ByPlayer, await Page(game));
        // As a search has it, its name alone would link the game to another one again.
        _searches["Hollow"] = [Hollow, HollowKnight with { Released = "2018-06-12", Description = "<p>Said anew.</p>", Genres = [(5, "RPG")] }];
        Asked();

        Assert.True(await Refresh(game));

        Assert.Equal("/api/games/20", Asked()[0]);
        Assert.Single(_web.Sent, request => FakeWeb.Rawg.SearchTerm(request.Uri) is not null); // the pass's, at the start
        Assert.Equal("LinkedByPlayer; Hollow Knight (2018); Said anew.; Team Cherry; 2018-06-12; RPG; /grid/2.png; /hero/2.png",
            await Page(game));
    }

    [Fact]
    public async Task Refresh_data_on_a_Steam_game_asks_the_store_in_the_pages_language_and_SteamGridDB_for_art_of_its_own()
    {
        await Linked();
        var portal = await Portal();
        _texts["russian"] = "Сказано заново.";
        _pictures["/grids/steam/620"] = [Grid(621)];
        _pictures["/heroes/steam/620"] = [Hero(621)];

        Assert.True(await Refresh(portal, StoreLanguage.Russian));

        Assert.Equal(
            ["Store: 620 in russian", "/api/v2/grids/steam/620", "/grid/621.png", "/api/v2/heroes/steam/620", "/hero/621.png"],
            Asked());
        // What Steam's own files say stays, and so does the text in the other language.
        Assert.Equal(OfPortal.Replace("620", "621"), await Page(portal));
        Assert.Equal("Сказано заново.", await Run(_library.GetSteamDescriptionAsync(portal, StoreLanguage.Russian)));
        _texts["russian"] = "Сказано ещё раз.";
        Assert.True(await Refresh(portal, StoreLanguage.Russian));
        Assert.Equal("Сказано ещё раз.", await Run(_library.GetSteamDescriptionAsync(portal, StoreLanguage.Russian)));
        Asked();

        // Art of Steam's own is none of SteamGridDB's business.
        Sql("UPDATE games SET cover_from_sgdb = 0 WHERE source = 'Steam'");
        Sql($"UPDATE online SET sgdb_hero = NULL WHERE game_id = {portal.Id}");
        Assert.True(await Refresh(portal));
        Assert.Equal(["Store: 620 in english"], Asked());
    }

    [Fact]
    public async Task Refresh_data_leaves_a_Steam_games_cover_to_the_pass_until_Steams_own_are_settled()
    {
        var portal = await Portal();
        Reopen(); // nothing is known of Steam's covers in this run
        Assert.True(await Refresh(portal));
        Assert.Equal(["Store: 620 in english", "/api/v2/heroes/steam/620", "/hero/620.png"], Asked());

        _library.Online.SettleCovers("Steam");
        await Pass();

        Assert.Equal(["/api/v2/grids/steam/620", "/grid/620.png"], Asked());
        Assert.Equal(OfPortal, await Page(portal));
    }

    [Fact]
    public async Task Refresh_data_looks_again_for_art_that_SteamGridDB_had_none_of()
    {
        _pictures.Clear();
        SaveKeys();
        var game = AddByHand("Hollow");
        await Pass();
        var without = ByName.Replace("/grid/1.png; /hero/1.png", "the icon; no hero art");
        Assert.Equal(without, await Page(game));
        Assert.Equal("1|", Sql("SELECT sgdb_cover_asked || '|' || sgdb_hero FROM online")); // settled

        Assert.True(await Refresh(game));
        Assert.Equal(without, await Page(game));
        _pictures["/grids/game/1"] = [Grid(1)];
        _pictures["/heroes/game/1"] = [Hero(1)];
        Assert.True(await Refresh(game));

        Assert.Equal(ByName, await Page(game));
    }

    [Fact]
    public async Task Refresh_data_on_a_game_the_player_unlinked_sends_nothing_and_changes_nothing()
    {
        var game = await Linked();
        Assert.True(_library.Unlink(game));
        var before = Everything();
        _dataChanged.Clear();

        Assert.True(await Refresh(game)); // no source was to be asked

        Assert.Empty(Asked());
        Assert.Equal(before, Everything());
        Assert.Empty(_dataChanged);
    }

    // --- Refresh data leaves no less than there was (C21).

    [Theory]
    [InlineData("timeout")]
    [InlineData("unreachable")]
    [InlineData("503")]
    [InlineData("400")]
    [InlineData("{")]
    public async Task Refresh_data_that_gets_no_answer_takes_nothing_away_and_says_so(string how)
    {
        var game = await Linked();
        Assert.True(await Link(game, 20));
        var portal = await Portal();
        Assert.Equal(ByPlayer, await Page(game));
        var files = Files();
        FailAll(how);

        Assert.False(await Refresh(game));
        Assert.False(await Refresh(portal));

        Asked();
        Assert.Equal(ByPlayer, await Page(game));
        Assert.Equal(OfPortal, await Page(portal));
        Assert.Empty(Asked()); // the pages found it all where it was
        Assert.Equal(files, Files());
        Assert.Contains("Online: RAWG's data of \"Hollow\" could not be had anew (", Log());
        Assert.Contains("Online: a cover for \"Portal 2\" could not be had from SteamGridDB (", Log());
        // An answer that cannot be used says nothing of the next one. After no answer at all the hero art is not asked for.
        Assert.Equal(how is "400" or "{", Log().Contains("Online: hero art for \"Portal 2\" could not be had from SteamGridDB ("));
        Assert.Contains("Online: Steam store description of \"Portal 2\" (english): could not be had anew (", Log());
    }

    [Theory]
    [InlineData(OnlineSource.Rawg)]
    [InlineData(OnlineSource.SteamGridDb)]
    [InlineData(OnlineSource.SteamStore)]
    public async Task Refresh_data_writes_what_one_source_says_when_another_does_not_answer_and_says_that_it_is_not_all(OnlineSource silent)
    {
        var (game, portal) = (await Linked(), await Portal());
        _searches["Hollow"] = [Hollow with { Description = "<p>Said anew.</p>" }];
        _texts["english"] = "Said anew.";
        _pictures["/grids/game/1"] = _pictures["/grids/steam/620"] = [Grid(3)];
        _pictures["/heroes/game/1"] = _pictures["/heroes/steam/620"] = [Hero(3)];
        _web.FailAll(silent, FakeWeb.TimesOut);

        // The store has nothing to do with the one, and RAWG nothing with the other.
        Assert.Equal(silent == OnlineSource.SteamStore, await Refresh(game));
        Assert.Equal(silent == OnlineSource.Rawg, await Refresh(portal));

        string Now(string page, OnlineSource source, string text, string art)
        {
            if (silent != source) page = page.Replace(text, "Said anew.");
            return silent == OnlineSource.SteamGridDb ? page : page.Replace(art, "3.png");
        }
        Assert.Equal(Now(ByName, OnlineSource.Rawg, "Another game.", "1.png"), await Page(game));
        Assert.Equal(Now(OfPortal, OnlineSource.SteamStore, "Two robots and a door.", "620.png"), await Page(portal));
    }

    [Fact]
    public async Task Refresh_data_that_is_told_there_is_none_takes_nothing_away_either()
    {
        var game = await Linked();
        Assert.True(await Link(game, 20));
        var portal = await Portal();
        Assert.Equal(ByPlayer, await Page(game));
        var files = Files();
        // RAWG still has the game the player chose, which is all that is asked of it.
        _found.Clear();
        _pictures.Clear();
        _texts.Clear();

        for (var times = 0; times < 2; times++)
        {
            Assert.True(await Refresh(game));
            Assert.True(await Refresh(portal));
        }
        // Nor does a list of no pictures, or a text with nothing in it.
        _found["hollow knight"] = [(2, "Hollow Knight")];
        foreach (var path in new[] { "/grids/game/2", "/heroes/game/2", "/grids/steam/620", "/heroes/steam/620" }) _pictures[path] = [];
        _texts["english"] = "<br>";
        Assert.True(await Refresh(game));
        Assert.True(await Refresh(portal));

        Asked();
        Assert.Equal(ByPlayer, await Page(game));
        Assert.Equal(OfPortal, await Page(portal));
        Assert.Empty(Asked());
        Assert.Equal(files, Files());
        Assert.Contains("Online: SteamGridDB has no hero art for \"Hollow\".", Log());
        // And it is settled, as after any other answer: no pass asks again.
        await Pass();
        Assert.Empty(Asked());
    }

    [Theory]
    [InlineData(true, ByName)]
    [InlineData(false, "NoMatch; /grid/1.png; /hero/1.png")] // it goes by its own name again
    public async Task An_automatic_link_that_comes_to_another_entry_or_to_none_takes_its_art_with_it(bool another, string page)
    {
        _searches["Hollow"] = [HollowKnight]; // the first result, whose name is alike
        SaveKeys();
        var game = AddByHand("Hollow");
        await Pass();
        Assert.Equal(ByPlayer.Replace("LinkedByPlayer", "Linked"), await Page(game));
        var files = Files();
        _searches["Hollow"] = another ? [Hollow] : [];
        Asked();

        Assert.True(await Refresh(game));

        Assert.DoesNotContain(Asked(), path => path.Contains("/heroes/")); // that is for its page to ask for
        Assert.Equal(page, await Page(game));
        Assert.Equal(2, Files().Length);
        Assert.Empty(Files().Intersect(files));
    }

    // --- What else is on its way (the whole link stamp).

    [Fact]
    public async Task An_answer_of_the_pass_that_is_written_after_the_player_linked_the_game_is_dropped()
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        var (game, other) = (AddByHand("Hollow"), AddByHand("Quake"));
        Sql($"INSERT INTO online (game_id, failed_runs) VALUES ({game.Id}, 1), ({other.Id}, 1)"); // as after a start that failed
        _searches["Quake"] = [new(50, "Quake")];
        var first = _web.Hold("api.rawg.io", "/api/games/10");
        var second = _web.Hold("api.rawg.io", "/api/games/50");
        _library.StartOnlineSources();
        await _time.RunWithClock(first.Arrived);

        // The player's request goes before the pass's next one. What the pass found is written once it has both games.
        var linking = _library.LinkAsync(game, 20);
        first.Release(FakeWeb.Rawg.Game(Hollow));
        Assert.True(await Run(linking));
        await _time.RunWithClock(second.Arrived);
        second.Release(FakeWeb.Rawg.Game(_searches["Quake"][0]));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(["RAWG: Hollow", "/api/games/10", "/api/games/20", "RAWG: Quake", "/api/games/50"], Asked());
        Assert.Equal(ByPlayer.Replace("/grid/2.png; /hero/2.png", "the icon; no hero art"), await Page(game));
        Assert.Equal(LinkState.Linked, _library.GetInfo(other).Link);
        Assert.DoesNotContain("linked to RAWG 10", Log());
    }

    [Fact]
    public async Task An_unlink_while_Refresh_data_waits_for_an_answer_stands_and_nothing_more_is_asked()
    {
        var game = await Linked();
        var held = _web.Hold("api.rawg.io", "/api/games/10");
        var refreshing = _library.RefreshDataAsync(game, StoreLanguage.English);
        await _time.RunWithClock(held.Arrived);

        Assert.True(_library.Unlink(game));
        held.Release(FakeWeb.Rawg.Game(Hollow));
        await Run(refreshing);

        Assert.Equal(["RAWG: Hollow", "/api/games/10"], Asked());
        Assert.Equal("UnlinkedByPlayer; the icon; no hero art", await Page(game));
        Assert.Equal([Now(game).Cover!], Files());
    }

    [Fact]
    public async Task A_text_that_Refresh_data_got_reaches_a_page_whose_own_request_failed_meanwhile()
    {
        var portal = await Portal();
        var held = _web.Hold("store.steampowered.com", "/api/appdetails");
        var page = _library.GetSteamDescriptionAsync(portal, StoreLanguage.Russian);
        await _time.RunWithClock(held.Arrived);
        var refreshing = _library.RefreshDataAsync(portal, StoreLanguage.Russian); // waits for its turn at the store

        held.Release(new(HttpStatusCode.BadRequest));
        Assert.Null(await Run(page));
        Assert.True(await Run(refreshing));

        Assert.Equal("Два робота и дверь.", await Run(_library.GetSteamDescriptionAsync(portal, StoreLanguage.Russian)));
    }

    [Fact]
    public async Task A_page_asks_again_for_a_text_it_did_not_get_in_this_run_after_Refresh_data_that_did_not_get_it_either()
    {
        var portal = await Portal();
        _web.FailAll(OnlineSource.SteamStore, FakeWeb.TimesOut);
        Assert.Null(await Text());
        Assert.False(await Refresh(portal, StoreLanguage.Russian));
        Answer();

        Assert.Equal("Два робота и дверь.", await Text());

        Task<string?> Text() => Run(_library.GetSteamDescriptionAsync(portal, StoreLanguage.Russian));
    }

    // --- What the online table has by a link (S7), whom the commands tell (K5), and that they never throw (R7).

    [Theory]
    [InlineData(true)] // Unlink
    [InlineData(false)] // Link, to an entry RAWG has only the name of
    public async Task Every_column_that_came_with_a_link_is_cleared_with_it_and_the_bookkeeping_is_not_begun_again(bool unlink)
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        var game = AddByHand("Hollow");
        // In every column something that no command writes there, so that one nobody thought of stands out.
        var columns = Rows("SELECT name, type FROM pragma_table_info('online') WHERE name <> 'game_id'")
            .Select(row => row.Split('|')).ToDictionary(row => row[0], row => row[1] == "TEXT" ? "before" : "7");
        Sql($"INSERT INTO online (game_id, {string.Join(", ", columns.Keys)}) " +
            $"VALUES ({game.Id}, {string.Join(", ", columns.Values.Select(value => $"'{value}'"))})");
        Directory.CreateDirectory(Path.Combine(Data, "heroes"));
        _searches["Hollow"] = [new(20, "Hollow Knight")];

        Assert.True(unlink ? _library.Unlink(game) : await Link(game, 20));

        Assert.All(SchemaTests.LinkData.Concat(SchemaTests.ArtData),
            column => Assert.NotEqual(columns[column], $"{Sql($"SELECT {column} FROM online")}"));
        Assert.Equal(8L, Sql("SELECT generation FROM online"));
    }

    [Fact]
    public async Task Each_command_names_its_game_and_no_other_once_it_is_written_and_the_lock_let_go()
    {
        var game = await Linked();
        var portal = await Portal();
        var told = new List<string>();
        _library.OnlineDataChanged += ids => told.Add(
            $"{string.Join(", ", ids)} {_library.GetInfo(game).Link}{(_library._gate.IsHeldByCurrentThread ? ", under the lock" : "")}");

        Assert.True(await Refresh(game));
        Assert.Equal([$"{game.Id} Linked"], Told());
        Assert.True(await Link(game, 20));
        Assert.Equal([$"{game.Id} LinkedByPlayer"], Told());
        Assert.True(_library.Unlink(game));
        Assert.Equal([$"{game.Id} UnlinkedByPlayer"], Told());
        Assert.True(await Refresh(portal));
        Assert.Equal([$"{portal.Id} UnlinkedByPlayer"], Told());
        // Also when there was nothing to be had: the page that gave the command asks again.
        FailAll("timeout");
        Assert.False(await Refresh(portal));
        Assert.Equal([$"{portal.Id} UnlinkedByPlayer"], Told());

        // What was told since the last look, without repeats: a command may tell more than once.
        List<string> Told()
        {
            List<string> since = [.. told.Distinct()];
            told.Clear();
            return since;
        }
    }

    [Fact]
    public async Task A_library_that_cannot_be_read_costs_a_command_its_work_and_a_line_in_the_log()
    {
        var game = await Linked();
        Sql("ALTER TABLE online RENAME TO elsewhere");

        Assert.False(await Link(game, 20));
        Assert.False(_library.Unlink(game));
        Assert.False(await Refresh(game));
        Sql("ALTER TABLE settings RENAME TO elsewhere_too");
        Assert.Null(await Run(_library.SearchRawgAsync("Hollow")));

        Assert.Contains("Online: \"Hollow\" could not be linked to RAWG 20: Microsoft.Data.Sqlite", Log());
        Assert.Contains("Online: \"Hollow\" could not be unlinked: Microsoft.Data.Sqlite", Log());
        Assert.Contains("Online: the data of \"Hollow\" could not be asked for again: Microsoft.Data.Sqlite", Log());
        Assert.Contains("Online: RAWG could not be searched for \"Hollow\": Microsoft.Data.Sqlite", Log());
    }

    // --- Helpers.

    internal static FakeWeb.Sgdb.Picture Grid(int number) => new($"https://cdn2.steamgriddb.com/grid/{number}.png", 600, 900);

    internal static FakeWeb.Sgdb.Picture Hero(int number) => new($"https://cdn2.steamgriddb.com/hero/{number}.png", 1920, 620);

    // The picture at an address of SteamGridDB's: another one at each.
    internal static byte[] PictureAt(string path)
    {
        var number = int.Parse(Path.GetFileNameWithoutExtension(path));
        return CoverTests.Png(path.StartsWith("/hero/") ? 96 : 60, 90, red: (byte)number, green: (byte)(number >> 8));
    }

    // All three sources answer from what is made up above, also after a test had them fail.
    void Answer()
    {
        _web.AnswerRawg(_searches);
        _web.AnswerSteamGridDb(_found, _pictures);
        _web.On("cdn2.steamgriddb.com", "/",
            (request, _) => Task.FromResult(FakeWeb.Bytes(PictureAt(request.RequestUri!.AbsolutePath))));
        _web.On("store.steampowered.com", "/api/appdetails", (request, _) =>
        {
            var asked = HttpUtility.ParseQueryString(request.RequestUri!.Query);
            return Task.FromResult(FakeWeb.Store.AppDetails(asked["appids"]!, _texts.GetValueOrDefault(asked["l"]!)));
        });
    }

    void FailAll(string how)
    {
        foreach (var source in Enum.GetValues<OnlineSource>()) _web.FailAll(source, How(how));
    }

    // A way to fail, by its name, its status or the text that comes with a 200.
    static FakeWeb.Answer How(string how) =>
        how == "timeout" ? FakeWeb.TimesOut
        : how == "unreachable" ? FakeWeb.Unreachable
        : int.TryParse(how, out var status) ? FakeWeb.Status((HttpStatusCode)status)
        : (_, _) => Task.FromResult(FakeWeb.Text(how));

    void SaveKeys()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
    }

    // A game the player adds, with its executable's icon for a cover, unless they give a picture.
    Game AddByHand(string name, byte[]? picture = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "games", name)).FullName;
        var executable = CoverTests.WriteExecutableWithIcon(Path.Combine(folder, "game.exe"), CoverTests.Png(64, 64, blue: 200));
        var image = picture is null ? null : Path.Combine(folder, "cover.png");
        if (image is not null) File.WriteAllBytes(image, picture!);
        return _library.AddManualGame(executable, name, image).Game!;
    }

    // The player's game as the launcher leaves it by itself: linked by its name to the wrong one, with the art of that.
    async Task<Game> Linked()
    {
        SaveKeys();
        var game = AddByHand("Hollow");
        await Pass();
        Assert.Equal(ByName, await Page(game));
        CountFromHere();
        return game;
    }

    // The Steam game as a refresh, a pass and its page leave it, with art of SteamGridDB's, as Steam has none.
    async Task<Game> Portal()
    {
        SaveKeys();
        await _library.Refresh();
        await _time.RunWithClock(Until(() => _library.Online.CoversSettled("Steam")));
        await Pass();
        var portal = _library.GetGames().Single(game => game.Name == "Portal 2");
        Assert.Equal(OfPortal, await Page(portal));
        CountFromHere();
        return portal;
    }

    sealed class Steam : IIntegration
    {
        public string Source => "Steam";

        public Findings FindGames(Action<string> note) => new(
            [new FoundGame("620", "Portal 2", @"C:\Steam\steamapps\common\Portal 2")], Unsure: [],
            Facts: new Dictionary<string, GameFacts> { ["620"] = new("Valve", new(2011, 4, 18), [new(3, "Adventure")]) });
    }

    // The passes of a start: the first after an open starts the online sources, a later one asks for one more pass.
    async Task Pass()
    {
        if (_library.Online.PassesBegun == 0) _library.StartOnlineSources();
        else _library.AskOnlineAgain();
        await _time.RunWithClock(_library.Online.Pass, step: 250);
    }

    Task<bool> Link(Game game, long entry) => Run(_library.LinkAsync(game, entry));

    Task<bool> Refresh(Game game, StoreLanguage language = StoreLanguage.English) =>
        Run(_library.RefreshDataAsync(game, language));

    Task<T> Run<T>(Task<T> call) => _time.RunWithClock(call, step: 250);

    // Done once the condition holds; with the clock helper, fails the test after 10 s of real time.
    static async Task Until(Func<bool> done)
    {
        while (!done()) await Task.Delay(5);
    }

    Game Now(Game game) => _library.GetGames().Single(now => now.Id == game.Id);

    // What the game's page shows, in one line: what the library says of it, its cover, and what the page asks for, its
    // hero art and a Steam game's text in English.
    async Task<string> Page(Game game)
    {
        var (info, now) = (_library.GetInfo(game), Now(game));
        var hero = await Run(_library.GetHeroAsync(game));
        var text = now.Manual is null ? await Run(_library.GetSteamDescriptionAsync(game, StoreLanguage.English)) ?? "no text" : null;
        string?[] shown =
        [
            $"{info.Link}", info.Entry?.Title, info.Summary, info.Developer, info.Released?.ToString("yyyy-MM-dd"),
            info.Genres.Count == 0 ? null : string.Join(", ", info.Genres.Select(genre => genre.Name)),
            now.CoverIsIcon ? "the icon" : now.Cover is { } cover ? Picture(cover) : "no cover",
            hero is null ? "no hero art" : Picture(hero), text,
        ];
        return string.Join("; ", shown.OfType<string>());
    }

    // Which picture of SteamGridDB's a file is, by its path there.
    string Picture(string file)
    {
        var bytes = File.ReadAllBytes(file);
        return _web.Sent.Where(request => request.Uri.Host == "cdn2.steamgriddb.com").Select(request => request.Uri.AbsolutePath)
            .FirstOrDefault(path => PictureAt(path).SequenceEqual(bytes)) ?? "another picture";
    }

    // The requests since the last look: their paths, and what a search of RAWG's or a request to the store is for.
    List<string> Asked()
    {
        List<string> asked =
        [
            .. _web.Sent.Skip(_told).Select(request => HttpUtility.ParseQueryString(request.Uri.Query) switch
            {
                var query when query["search"] is { } name => $"RAWG: {name}",
                var query when query["appids"] is { } app => $"Store: {app} in {query["l"]}",
                _ => request.Uri.AbsolutePath,
            }),
        ];
        _told += asked.Count;
        return asked;
    }

    // What was asked, and what was raised, up to now is none of the test's.
    void CountFromHere()
    {
        Asked();
        _dataChanged.Clear();
        _changed = 0;
    }

    // All a command may change: the rows of every table about games, and the files of their pictures.
    List<string> Everything() =>
    [
        .. new[] { "games", "online", "genres", "game_genres", "steam_descriptions" }.SelectMany(table => Rows($"SELECT '{table}', * FROM {table}")),
        .. Files(),
    ];

    // The files of covers and hero art.
    string[] Files() =>
    [
        .. new[] { "covers", "heroes" }.Select(folder => Path.Combine(Data, folder)).Where(Directory.Exists)
            .SelectMany(Directory.GetFiles).Order(),
    ];

    SqliteConnection Connection()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(Data, "library.db"),
            Pooling = false,
        }.ToString());
        db.Open();
        return db;
    }

    object? Sql(string sql)
    {
        using var db = Connection();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() is { } value and not DBNull ? value : null;
    }

    // Each row as its values joined by "|".
    List<string> Rows(string sql)
    {
        using var db = Connection();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read()) rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(at => reader[at])));
        return rows;
    }

    // Every log so far. The library may be writing a line at this very moment.
    string Log() => string.Concat(Directory.GetFiles(Path.Combine(Data, "logs")).Select(file =>
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }));
}
