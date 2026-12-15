using System.Diagnostics;
using System.Net;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// Hero art: the wide picture across the top of a game's page. Steam is a made-up folder tree, as in SteamTests, with
// Steam's cache of library pictures in it where a test puts one there. SteamGridDB and RAWG are FakeWeb, and are asked
// only where a test saves a key.
public sealed class HeroTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly SessionTests.FakeProcesses _processes = new();
    readonly FakeTimeProvider _time = new();
    readonly List<Library> _opened = [];
    Library _library;

    // The network, as far as the launcher uses one. Covers are never answered: no test here is about them, and none
    // arrives. Hero art is answered as each test says, by default with a picture; the addresses asked for are kept.
    readonly List<string> _asked = [];
    Func<Uri, Task<byte[]>> _heroArt = _ => Task.FromResult(CoverTests.Png(96, 31));

    const string HeroAddresses = "https://shared.steamstatic.com/store_item_assets/steam/apps/";

    // SteamGridDB and RAWG, made up: the games a search for each name finds, and SteamGridDB's pictures at each path.
    readonly FakeWeb _web;
    readonly Dictionary<string, (long Id, string Name)[]> _found = [];
    readonly Dictionary<string, FakeWeb.Sgdb.Picture[]> _pictures = [];
    readonly Dictionary<string, FakeWeb.Rawg.Record[]> _searches = [];
    readonly List<string> _keys = []; // every key saved
    readonly List<IReadOnlyCollection<long>> _dataChanged = []; // every OnlineDataChanged, of every library opened
    int _changed; // how many times Changed was raised

    public HeroTests()
    {
        SteamTests.WriteLibraryFoldersOf(Steam, Steam);
        _web = new(_time);
        _web.AnswerRawg(_searches);
        _web.AnswerSteamGridDb(_found, _pictures);
        _library = Open();
    }

    string Steam => Path.Combine(_root, "Steam");
    string Data => Path.Combine(_root, "data");
    string Heroes => Path.Combine(Data, "heroes");

    // Whatever a test did, no key is in the log.
    public void Dispose()
    {
        var log = Log();
        foreach (var library in _opened) library.Dispose();
        Directory.Delete(_root, recursive: true);
        Assert.All(_keys, key => Assert.DoesNotContain(key, log));
    }

    Library Open()
    {
        var library = Library.Open(Data, _processes, _time, Steam, address =>
        {
            if (!address.AbsoluteUri.EndsWith("/library_hero.jpg", StringComparison.Ordinal))
                return new TaskCompletionSource<byte[]>().Task;
            lock (_asked) _asked.Add(address.AbsoluteUri);
            return _heroArt(address);
        }, _web);
        library.OnlineDataChanged += ids =>
        {
            lock (_dataChanged) _dataChanged.Add(ids);
        };
        library.Changed += () => Interlocked.Increment(ref _changed);
        _opened.Add(library);
        return library;
    }

    void Reopen()
    {
        _library.Dispose();
        _library = Open();
    }

    [Fact]
    public async Task Hero_art_is_looked_for_in_Steams_cache_by_its_plain_name_then_in_its_newest_hashed_folder_then_on_the_network()
    {
        var game = await Found(990000010, "Lantern Tides");
        var plain = WriteCachedHero(990000010, "library_hero.jpg");
        // Folders named by a hash, written at different times: the newest is neither the first nor the last by name.
        WriteCachedHero(990000010, $"{Hash('1')}/library_hero.jpg", written: new(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        var newest = WriteCachedHero(990000010, $"{Hash('2')}/library_hero.jpg", written: new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        WriteCachedHero(990000010, $"{Hash('3')}/library_hero.jpg", written: new(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        // Steam's own files are read where they are: nothing is copied, and the network is not asked.
        Assert.Equal(plain, await _library.GetHeroAsync(game));
        File.Delete(plain);
        Assert.Equal(newest, await _library.GetHeroAsync(game));
        Assert.False(Directory.Exists(Heroes));
        Assert.Empty(Asked());

        Directory.Delete(Path.Combine(Steam, "appcache", "librarycache", "990000010"), recursive: true);
        var picture = CoverTests.Png(96, 31, red: 200);
        _heroArt = _ => Task.FromResult(picture);
        var saved = await _library.GetHeroAsync(game);

        Assert.Equal(Path.Combine(Heroes, "steam-990000010.jpg"), saved);
        Assert.Equal(picture, File.ReadAllBytes(saved!));
        Assert.Equal([saved!], SavedHeroes()); // and nothing half-written beside it
        Assert.Equal([HeroAddresses + "990000010/library_hero.jpg"], Asked());

        // Asked again, it is the launcher's own copy, even once Steam's cache has the picture too: the network is
        // asked once.
        WriteCachedHero(990000010, "library_hero.jpg");
        Assert.Equal(saved, await _library.GetHeroAsync(game));
        Assert.Single(Asked());
    }

    [Fact]
    public async Task A_game_opened_before_any_refresh_finds_its_hero_art_the_same_way()
    {
        await Found(990000010, "Lantern Tides");
        await Found(990000020, "Paper Comet");
        var cached = WriteCachedHero(990000010, $"{Hash('a')}/library_hero.jpg");

        Reopen(); // no refresh in this run

        var games = _library.GetGames();
        Assert.Equal(cached, await _library.GetHeroAsync(games[0]));
        Assert.Equal(Path.Combine(Heroes, "steam-990000020.jpg"), await _library.GetHeroAsync(games[1]));
        Assert.Equal([HeroAddresses + "990000020/library_hero.jpg"], Asked());
    }

    [Fact]
    public async Task An_uninstalled_Steam_game_has_the_hero_art_Steam_still_keeps_or_else_the_networks()
    {
        await Found(990000010, "Lantern Tides");
        await Found(990000020, "Paper Comet");
        var cached = WriteCachedHero(990000010, "library_hero.jpg"); // Steam keeps the art of what it uninstalled
        SteamTests.Uninstall(Steam, 990000010);
        SteamTests.Uninstall(Steam, 990000020);
        await _library.Refresh();

        var games = _library.GetGames(includeNotInstalled: true);
        Assert.All(games, game => Assert.False(game.Installed));
        Assert.Equal(cached, await _library.GetHeroAsync(games[0]));
        Assert.Equal(Path.Combine(Heroes, "steam-990000020.jpg"), await _library.GetHeroAsync(games[1]));
        Assert.Equal([HeroAddresses + "990000020/library_hero.jpg"], Asked());
    }

    [Fact]
    public async Task Without_Steam_where_the_launcher_looks_hero_art_comes_from_the_network_only()
    {
        var game = await Found(990000010, "Lantern Tides");
        WriteCachedHero(990000010, "library_hero.jpg");

        // The player points the launcher at a Steam on a drive that is not connected. (No Steam folder at all cannot
        // be had here: the library would ask the registry, which on a developer's machine names the real Steam. A
        // folder that is not there goes the same way.)
        _library.SteamFolderOverride = Path.Combine(_root, "Drive that is not connected", "Steam");

        Assert.Equal(Path.Combine(Heroes, "steam-990000010.jpg"), await _library.GetHeroAsync(game));
        Assert.Equal([HeroAddresses + "990000010/library_hero.jpg"], Asked());
    }

    [Fact]
    public async Task A_game_added_by_hand_has_no_hero_art_without_a_key()
    {
        var game = AddByHand("Hollow");

        Assert.Null(await _library.GetHeroAsync(game));
        Assert.Empty(Asked());
        Assert.Empty(_web.Sent);
        Assert.False(Directory.Exists(Heroes));
    }

    // --- SteamGridDB's, for a game added by hand.

    [Fact]
    public async Task A_game_added_by_hand_gets_the_best_hero_art_of_the_usual_size_from_SteamGridDB_once()
    {
        SaveKey(OnlineKey.SteamGridDb);
        var game = AddByHand("Hollow");
        Knows("Hollow", 7, Hero("large.png", 50, 3840, 1240), Hero("low.png", 3), Hero("high.png", 9));
        var picture = CoverTests.Png(96, 31, red: 200);
        _web.On("cdn2.steamgriddb.com", "/hero/high.png", () => FakeWeb.Bytes(picture));

        var hero = await Ask(game);

        Assert.Equal(
            [
                "https://www.steamgriddb.com/api/v2/search/autocomplete/hollow",
                "https://www.steamgriddb.com/api/v2/heroes/game/7?dimensions=1920x620,3840x1240&types=static&nsfw=false" +
                    "&humor=false&epilepsy=false&mimes=image/png,image/jpeg",
                "https://cdn2.steamgriddb.com/hero/high.png",
            ],
            _web.Sent.Select(request => request.Uri.AbsoluteUri));
        Assert.Equal([hero!], SavedHeroes()); // and nothing half-written beside it
        Assert.Matches($@"^{game.Id}-[0-9a-f]{{32}}\.png$", Path.GetFileName(hero));
        Assert.Equal(picture, File.ReadAllBytes(hero!));
        // The page is told, but no tile shows any of it.
        Assert.Equal([game.Id], Assert.Single(_dataChanged));
        Assert.Equal(0, _changed);
        Assert.Contains("Online: \"Hollow\" has hero art from SteamGridDB (/api/v2/heroes/game/7): score 9, the highest of its " +
            "2 candidate(s) of 1920x620 is 9.", Assert.Single(HeroLines()));
        Assert.Empty(Asked()); // Steam has nothing to do with it

        // From now on it is the launcher's own, in the next run too.
        Assert.Equal(hero, await Ask(game));
        Reopen();
        Assert.Equal(hero, await Ask(game));
        Assert.Equal(3, _web.Sent.Count);
    }

    [Theory]
    [InlineData(false)] // SteamGridDB knows the game, and has no hero art of it
    [InlineData(true)] // what it has cannot be shown
    public async Task That_SteamGridDB_has_no_hero_art_for_a_game_is_kept_and_not_asked_again_in_any_run(bool unusable)
    {
        SaveKey(OnlineKey.SteamGridDb);
        var game = AddByHand("Hollow");
        Knows("Hollow", 7, unusable ? [Hero("a.png", 2), Hero("b.png", 1)] : []);
        _web.On("cdn2.steamgriddb.com", "/", () => FakeWeb.Bytes("not a picture"u8.ToArray()));

        Assert.Null(await Ask(game));
        var sent = _web.Sent.Count;
        Assert.Equal(unusable ? 4 : 2, sent);
        Assert.Contains("Online: SteamGridDB has no hero art for \"Hollow\".", HeroLines()[^1]);
        Assert.Equal("", Sql("SELECT sgdb_hero FROM online"));
        Assert.Empty(_dataChanged); // there is nothing to ask again for

        Assert.Null(await Ask(game));
        Reopen();
        Assert.Null(await Ask(game));
        SaveKey(OnlineKey.Rawg); // a link may come now, and nothing waits for it any more
        Assert.Null(await Ask(game));
        Assert.Null(_library.Online.NextPriority());
        Assert.Equal(sent, _web.Sent.Count);
        Assert.Empty(SavedHeroes());
    }

    [Theory]
    [InlineData("403")]
    [InlineData("404")]
    [InlineData("500")]
    [InlineData("timeout")]
    [InlineData("no connection")]
    public async Task Hero_art_that_SteamGridDB_did_not_send_costs_its_page_the_run_and_nothing_else(string what)
    {
        SaveKey(OnlineKey.SteamGridDb);
        var game = AddByHand("Hollow");
        Knows("Hollow", 7, Hero("a.png", 2), Hero("b.png", 1));
        _pictures["/grids/game/7"] = [new("https://cdn2.steamgriddb.com/grid/a.png", 600, 900)];
        _web.On("cdn2.steamgriddb.com", "/hero/", what switch
        {
            "timeout" => FakeWeb.TimesOut,
            "no connection" => FakeWeb.Unreachable,
            _ => FakeWeb.Status((HttpStatusCode)int.Parse(what)),
        });

        Assert.Null(await Ask(game));
        Assert.Null(await Ask(game));

        Assert.Equal(["/api/v2/search/autocomplete/hollow", "/api/v2/heroes/game/7", "/hero/a.png"], Paths());
        Assert.Contains("\"Hollow\" has no hero art; it is not asked for again until the launcher is next started (",
            Assert.Single(HeroLines()));
        Assert.Equal("7||0", Sql("SELECT sgdb_id || '|' || COALESCE(sgdb_hero, '') || '|' || failed_runs FROM online"));
        Assert.Null(Sql("SELECT sgdb_hero FROM online")); // not that there is none
        // SteamGridDB is not stopped for it: the game still gets its cover.
        await Pass();
        Assert.NotNull(_library.GetGames().Single().Cover);

        Reopen();
        _web.AnswerSteamGridDb(_found, _pictures); // it works again
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes((await Ask(game))!));
    }

    [Fact]
    public async Task Hero_art_is_asked_for_again_in_the_same_run_once_a_refused_key_is_replaced()
    {
        SaveKey(OnlineKey.SteamGridDb);
        var game = AddByHand("Hollow");
        Knows("Hollow", 7, Hero("a.png"));
        _web.On("www.steamgriddb.com", "/", FakeWeb.Status(HttpStatusCode.Unauthorized));
        Assert.Null(await Ask(game));
        Assert.Null(await Ask(game));
        Assert.Single(_web.Sent); // not again with the refused one
        Assert.Equal(KeyState.Refused, _library.GetKeyState(OnlineSource.SteamGridDb));

        _web.AnswerSteamGridDb(_found, _pictures);
        SaveKey(OnlineKey.SteamGridDb);

        Assert.NotNull(await Ask(game));
        Assert.DoesNotContain(HeroLines(), line => line.Contains("has no hero art"));
    }

    // --- The link it waits for (K6, 3b).

    [Fact]
    public async Task While_a_games_link_may_come_its_hero_art_waits_for_it_and_the_page_is_told_when_to_ask_again()
    {
        SaveKey(OnlineKey.SteamGridDb);
        SaveKey(OnlineKey.Rawg);
        var games = Enumerable.Range(1, 25).Select(at => AddByHand($"Game {at}")).ToList();
        var last = games[^1];
        _searches["Game 25"] = [new(19, "Game 25: Hollow Knight (2017)")];
        Knows("Game 25: Hollow Knight", 7, Hero("a.png"));

        Assert.Null(await Ask(last));
        Assert.Empty(_web.Sent); // the online sources are not started yet

        await Pass();
        // It was looked for before all the others, and alone.
        Assert.Equal("Game 25", FakeWeb.Rawg.SearchTerm(_web.Sent[0].Uri));
        Assert.Equal([last.Id], _dataChanged[0]);
        Assert.DoesNotContain(Paths(), path => path.Contains("/heroes/"));

        Assert.NotNull(await Ask(last));
        Assert.Equal(["/api/v2/heroes/game/7", "/hero/a.png"], Paths()[^2..]); // the game its cover was looked for by already
        Assert.Equal(7L, Sql($"SELECT sgdb_id FROM online WHERE game_id = {last.Id}"));
    }

    [Fact]
    public async Task A_page_that_waits_for_a_link_while_no_pass_runs_has_one_started()
    {
        SaveKey(OnlineKey.SteamGridDb);
        SaveKey(OnlineKey.Rawg);
        _searches["Hollow"] = [new(19, "Hollow Knight (2017)")];
        Knows("Hollow Knight", 7, Hero("a.png"));
        var game = AddByHand("Hollow");
        await Pass();
        // As after an answer that was dropped, with nothing since to have it asked for again.
        Sql("UPDATE online SET link_rule = NULL, rawg_id = NULL, rawg_name = NULL, sgdb_id = NULL");
        var passes = _library.Online.PassesBegun;

        Assert.Null(await Ask(game));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(passes + 1, _library.Online.PassesBegun);
        Assert.Equal(19L, Sql("SELECT rawg_id FROM online"));
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes((await Ask(game))!));
    }

    [Theory]
    [InlineData(false)] // RAWG cannot be reached, and stops for the run
    [InlineData(true)] // its answer about this game cannot be read
    public async Task A_page_whose_games_link_does_not_come_is_told_so_and_gets_its_hero_art_by_the_games_own_name(bool thisGameAlone)
    {
        SaveKey(OnlineKey.SteamGridDb);
        SaveKey(OnlineKey.Rawg);
        _web.FailAll(OnlineSource.Rawg, thisGameAlone ? FakeWeb.Status(HttpStatusCode.BadRequest) : FakeWeb.Unreachable);
        var game = AddByHand("Hollow");
        Knows("Hollow", 7, Hero("a.png"));

        Assert.Null(await Ask(game)); // no one knows yet
        await Pass();
        Assert.Equal([game.Id], _dataChanged[0]);

        Assert.Equal(FakeWeb.Art, File.ReadAllBytes((await Ask(game))!));
        Assert.Single(_web.SentTo(OnlineSource.Rawg));
        Assert.Equal("/api/v2/search/autocomplete/hollow", Paths()[1]);
        Assert.Null(Sql("SELECT link_rule FROM online")); // RAWG is asked again at the next start
    }

    [Fact]
    public async Task Hero_art_on_its_way_when_its_games_link_changes_is_dropped_and_looked_for_again_by_the_link()
    {
        SaveKey(OnlineKey.SteamGridDb);
        var game = AddByHand("Hollow");
        Knows("Hollow", 7, Hero("a.png"));
        Knows("Hollow Knight", 8, Hero("b.png"));
        var held = _web.Hold("cdn2.steamgriddb.com", "/hero/a.png");
        var asked = _library.GetHeroAsync(game);
        await _time.RunWithClock(held.Arrived, step: 250);

        Sql("UPDATE online SET generation = 1, link_rule = 'player', rawg_id = 19, rawg_name = 'Hollow Knight', sgdb_id = NULL");
        held.Release(FakeWeb.Bytes(CoverTests.Png(96, 31, red: 200)));
        var hero = await _time.RunWithClock(asked, step: 250);

        Assert.Equal(["/api/v2/search/autocomplete/hollow%20knight", "/api/v2/heroes/game/8", "/hero/b.png"], Paths().Skip(3));
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(hero!));
        Assert.Equal([hero!], SavedHeroes());
        Assert.Equal(Path.GetFileName(hero), Sql("SELECT sgdb_hero FROM online"));
    }

    [Fact]
    public async Task A_game_the_player_unlinked_has_no_hero_art_any_more_and_its_page_asks_for_none_in_any_run()
    {
        SaveKey(OnlineKey.SteamGridDb);
        SaveKey(OnlineKey.Rawg);
        _searches["Hollow"] = [new(19, "Hollow Knight (2017)")];
        Knows("Hollow Knight", 7, Hero("a.png"));
        Knows("Hollow", 8, Hero("b.png")); // what its own name would find
        var game = AddByHand("Hollow");
        await Pass();
        Assert.Equal([(await Ask(game))!], SavedHeroes());
        var sent = _web.Sent.Count;

        Assert.True(_library.Unlink(game));

        Assert.Null(await Ask(game));
        Assert.Empty(SavedHeroes());
        Reopen();
        Assert.Null(await Ask(game));
        Assert.Equal(sent, _web.Sent.Count);
    }

    // --- SteamGridDB's, for a Steam game: only where Steam has none (R6).

    [Fact]
    public async Task A_Steam_game_gets_SteamGridDBs_hero_art_by_its_app_id_once_Steams_CDN_says_it_has_none()
    {
        var game = await Found(990000010, "Lantern Tides");
        _heroArt = _ => Task.FromException<byte[]>(new HttpRequestException("404 (Not Found).", null, HttpStatusCode.NotFound));
        _pictures["/heroes/steam/990000010"] = [Hero("a.jpg") with { Mime = "image/jpeg" }];
        Assert.Null(await Ask(game));
        Assert.Empty(_web.Sent); // without a key

        SaveKey(OnlineKey.SteamGridDb); // in the same run
        var hero = await Ask(game);

        Assert.Equal([HeroAddresses + "990000010/library_hero.jpg"], Asked()); // Steam said so once
        Assert.Equal(["/api/v2/heroes/steam/990000010", "/hero/a.jpg"], Paths());
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes(hero!));
        Assert.Equal(".jpg", Path.GetExtension(hero));
        Assert.Collection(HeroLines(),
            line => Assert.EndsWith($"Steam has no hero art for \"Lantern Tides\" ({HeroAddresses}990000010/library_hero.jpg).", line),
            line => Assert.EndsWith("Online: \"Lantern Tides\" has hero art from SteamGridDB (/api/v2/heroes/steam/990000010): " +
                "score 0, the highest of its 1 candidate(s) of 1920x620 is 0.", line));

        // It is kept, and neither is asked again, in the next run either.
        Reopen();
        Assert.Equal(hero, await Ask(game));
        Assert.Single(Asked());
        Assert.Equal(2, _web.Sent.Count);
        // Steam's own comes before it, once Steam has one.
        var cached = WriteCachedHero(990000010, "library_hero.jpg");
        Assert.Equal(cached, await Ask(game));
    }

    [Fact]
    public async Task That_neither_Steam_nor_SteamGridDB_has_hero_art_for_a_Steam_game_is_not_asked_of_SteamGridDB_again()
    {
        SaveKey(OnlineKey.SteamGridDb);
        var game = await Found(990000010, "Lantern Tides");
        _heroArt = _ => Task.FromException<byte[]>(new HttpRequestException("404 (Not Found).", null, HttpStatusCode.NotFound));

        Assert.Null(await Ask(game));
        Reopen();
        Assert.Null(await Ask(game));

        Assert.Equal(2, Asked().Count); // Steam may have one by the next run
        Assert.Equal(["/api/v2/heroes/steam/990000010"], Paths());
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("503")]
    [InlineData("403")]
    [InlineData("not a picture")]
    public async Task A_Steam_game_whose_hero_art_did_not_come_for_another_reason_asks_SteamGridDB_nothing_and_Steam_at_the_next_start(
        string what)
    {
        SaveKey(OnlineKey.SteamGridDb);
        _pictures["/heroes/steam/990000010"] = [Hero("a.png")];
        var game = await Found(990000010, "Lantern Tides");
        _heroArt = what switch
        {
            "timeout" => _ => Task.FromException<byte[]>(new TaskCanceledException("The request was canceled.", new TimeoutException())),
            "not a picture" => _ => Task.FromResult("<html>Just a moment...</html>"u8.ToArray()),
            _ => _ => Task.FromException<byte[]>(new HttpRequestException("It failed.", null, (HttpStatusCode)int.Parse(what))),
        };

        Assert.Null(await Ask(game));
        Assert.Null(await Ask(game));
        Assert.Single(Asked());

        Reopen();
        var picture = CoverTests.Png(96, 31, red: 200);
        _heroArt = _ => Task.FromResult(picture);
        Assert.Equal(picture, File.ReadAllBytes((await Ask(game))!));
        Assert.Empty(_web.Sent);
    }

    [Fact]
    public async Task A_Steam_game_whose_hero_art_did_not_come_asks_Steam_again_in_the_same_run_once_its_data_is_refreshed()
    {
        var game = await Found(990000010, "Lantern Tides");
        _heroArt = _ => Task.FromException<byte[]>(new HttpRequestException("It failed.", null, HttpStatusCode.ServiceUnavailable));
        Assert.Null(await Ask(game));
        var picture = CoverTests.Png(96, 31, red: 200);
        _heroArt = _ => Task.FromResult(picture);
        Assert.Null(await Ask(game));
        Assert.Single(Asked());

        await _time.RunWithClock(_library.RefreshDataAsync(game, StoreLanguage.English), step: 250);

        Assert.Equal(picture, File.ReadAllBytes((await Ask(game))!));
        Assert.Equal(2, Asked().Count);
    }

    // --- Its file.

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // as a page holds it that still shows the game
    public async Task Removing_a_game_deletes_its_hero_art_or_leaves_a_file_that_is_still_open(bool open)
    {
        SaveKey(OnlineKey.SteamGridDb);
        var game = AddByHand("Hollow");
        Knows("Hollow", 7, Hero("a.png"));
        var hero = (await Ask(game))!;

        using (open ? File.Open(hero, FileMode.Open, FileAccess.Read, FileShare.Read) : null)
            Assert.True(_library.RemoveManualGame(game));

        Assert.Equal(open ? [hero] : [], SavedHeroes());
        Assert.Empty(_library.GetGames());
        Assert.Null(await Ask(game)); // a page that still shows it
        Assert.Equal(open, Log().Contains($"The picture {Path.GetFileName(hero)} is no longer used and could not be deleted: "));
    }

    [Fact]
    public async Task A_game_added_with_the_id_of_one_that_got_no_hero_art_in_this_run_has_its_own_looked_for()
    {
        SaveKey(OnlineKey.SteamGridDb);
        _web.On("www.steamgriddb.com", "/api/v2/search/autocomplete/broken", FakeWeb.Status(HttpStatusCode.BadRequest));
        Knows("Hollow", 7, Hero("a.png"));
        var broken = AddByHand("Broken");
        Assert.Null(await Ask(broken));
        _library.RemoveManualGame(broken);

        var next = AddByHand("Hollow");

        Assert.Equal(broken.Id, next.Id); // SQLite gives it again
        Assert.Equal(FakeWeb.Art, File.ReadAllBytes((await Ask(next))!));
    }

    [Fact]
    public async Task Hero_art_whose_file_is_gone_is_looked_for_again()
    {
        SaveKey(OnlineKey.SteamGridDb);
        var game = AddByHand("Hollow");
        Knows("Hollow", 7, Hero("a.png"));
        File.Delete((await Ask(game))!);

        var again = await Ask(game);

        Assert.Equal([again!], SavedHeroes());
        Assert.Equal(["/api/v2/heroes/game/7", "/hero/a.png"], Paths().Skip(3));
    }

    [Fact]
    public async Task A_library_built_again_with_other_ids_serves_each_game_its_own_saved_hero_art()
    {
        byte[] lanternTides = CoverTests.Png(96, 31, red: 200), paperComet = CoverTests.Png(96, 31, green: 200);
        _heroArt = address => Task.FromResult(address.AbsoluteUri.Contains("/990000010/") ? lanternTides : paperComet);
        var first = await Found(990000010, "Lantern Tides");
        var second = await Found(990000020, "Paper Comet");
        await _library.GetHeroAsync(first);
        await _library.GetHeroAsync(second);

        // The library is deleted, as the Steam benchmark does at every run, and its games are found again in the
        // other order: each now has the id the other had.
        _library.Dispose();
        foreach (var file in Directory.GetFiles(Data, "library.db*")) File.Delete(file);
        _library = Open();
        SteamTests.Uninstall(Steam, 990000010);
        var paperCometAgain = await Found(990000020, "Paper Comet");
        var lanternTidesAgain = await Found(990000010, "Lantern Tides");
        Assert.Equal((first.Id, second.Id), (paperCometAgain.Id, lanternTidesAgain.Id));

        Assert.Equal(lanternTides, File.ReadAllBytes((await _library.GetHeroAsync(lanternTidesAgain))!));
        Assert.Equal(paperComet, File.ReadAllBytes((await _library.GetHeroAsync(paperCometAgain))!));
        Assert.Equal(2, Asked().Count); // the saved ones, not the network's
    }

    [Theory]
    [InlineData("the network fails")]
    [InlineData("the network takes too long")]
    [InlineData("what arrives is not a picture")]
    public async Task Hero_art_that_could_not_be_downloaded_is_logged_once_and_not_asked_for_again_until_the_next_run(string what)
    {
        var game = await Found(990000010, "Lantern Tides");
        _heroArt = what switch
        {
            "the network fails" => _ => Task.FromException<byte[]>(
                new HttpRequestException("Response status code does not indicate success: 404 (Not Found).")),
            // What the CDN's client throws when its time is up.
            "the network takes too long" => _ => Task.FromException<byte[]>(new TaskCanceledException(
                "The request was canceled due to the configured HttpClient.Timeout of 20 seconds elapsing.")),
            _ => _ => Task.FromResult("<html><head><title>404 Not Found</title></head></html>"u8.ToArray()),
        };

        Assert.Null(await _library.GetHeroAsync(game));
        Assert.Null(await _library.GetHeroAsync(game));

        Assert.Single(Asked());
        Assert.Contains("\"Lantern Tides\" has no hero art", Assert.Single(HeroLines()));
        Assert.Empty(SavedHeroes()); // nothing of what arrived was kept

        // What is remembered is the failed download, not that there was nothing: once Steam's cache has the
        // picture, it is found.
        var cached = WriteCachedHero(990000010, "library_hero.jpg");
        Assert.Equal(cached, await _library.GetHeroAsync(game));
        File.Delete(cached);

        // The next run asks the network again, and this time it answers.
        var picture = CoverTests.Png(96, 31);
        _heroArt = _ => Task.FromResult(picture);
        Reopen();
        Assert.Equal(picture, File.ReadAllBytes((await _library.GetHeroAsync(game))!));
        Assert.Equal(2, Asked().Count);
    }

    [Fact]
    public async Task Calls_at_the_same_time_share_one_download()
    {
        var game = await Found(990000010, "Lantern Tides");
        var answer = new TaskCompletionSource(); // the network is slow: it answers when the test lets it
        _heroArt = async _ =>
        {
            await answer.Task;
            return CoverTests.Png(96, 31);
        };

        var calls = Enumerable.Range(0, 8).Select(_ => Task.Run(() => _library.GetHeroAsync(game))).ToList();
        await Eventually(() => Asked().Count > 0);
        await Task.Delay(100); // time for every call to arrive
        Assert.All(calls, call => Assert.False(call.IsCompleted));
        answer.SetResult();

        Assert.All(await Task.WhenAll(calls), hero => Assert.Equal(Path.Combine(Heroes, "steam-990000010.jpg"), hero));
        Assert.Single(Asked());
    }

    [Fact]
    public async Task Calls_at_the_same_time_share_one_search_of_SteamGridDB_too()
    {
        SaveKey(OnlineKey.SteamGridDb);
        var game = AddByHand("Hollow");
        Knows("Hollow", 7, Hero("a.png"));
        var held = _web.Hold("www.steamgriddb.com", "/api/v2/search/");

        var calls = Enumerable.Range(0, 8).Select(_ => Task.Run(() => _library.GetHeroAsync(game))).ToList();
        await _time.RunWithClock(held.Arrived);
        await Task.Delay(100); // time for every call to arrive
        Assert.All(calls, call => Assert.False(call.IsCompleted));
        held.Release(FakeWeb.Sgdb.Search((7, "Hollow")));

        var heroes = await _time.RunWithClock(Task.WhenAll(calls), step: 250);
        Assert.All(heroes, hero => Assert.Equal(Assert.Single(SavedHeroes()), hero));
        Assert.Equal(3, _web.Sent.Count);
    }

    [Fact]
    public async Task A_library_closed_while_hero_art_is_downloading_keeps_none_of_it()
    {
        var game = await Found(990000010, "Lantern Tides");
        var answer = new TaskCompletionSource();
        _heroArt = async _ =>
        {
            await answer.Task;
            return CoverTests.Png(96, 31);
        };
        var hero = _library.GetHeroAsync(game);
        await Eventually(() => Asked().Count == 1);

        _library.Dispose();
        answer.SetResult();

        Assert.Null(await hero);
        Assert.Empty(SavedHeroes());
        Assert.Null(await _library.GetHeroAsync(game)); // a closed library has none to give
        Assert.Empty(HeroLines());
    }

    // A key, made up, and different each time.
    void SaveKey(OnlineKey key)
    {
        _keys.Add(Guid.NewGuid().ToString("N"));
        _library.SetKey(key, _keys[^1]);
    }

    // A game added by hand, without a cover: its executable does not exist.
    Game AddByHand(string name) => _library.AddManualGame(Path.Combine(_root, name, "game.exe"), name).Game!;

    // SteamGridDB has this game, found by its name, with this hero art.
    void Knows(string name, long id, params FakeWeb.Sgdb.Picture[] heroes)
    {
        _found[Rawg.Normalise(name)] = [(id, name)];
        _pictures[$"/heroes/game/{id}"] = heroes;
    }

    static FakeWeb.Sgdb.Picture Hero(string file, int score = 0, int width = 1920, int height = 620) =>
        new($"https://cdn2.steamgriddb.com/hero/{file}", width, height, score);

    // As a page asks, while the test's clock goes on: requests to SteamGridDB start some way apart.
    Task<string?> Ask(Game game) => _time.RunWithClock(_library.GetHeroAsync(game), step: 250);

    // The passes of a start: the first after an open starts the online sources, a later one asks for one more pass.
    async Task Pass()
    {
        if (_library.Online.PassesBegun == 0) _library.StartOnlineSources();
        else _library.AskOnlineAgain();
        await _time.RunWithClock(_library.Online.Pass, step: 250);
    }

    // The paths FakeWeb was asked for so far.
    List<string> Paths() => [.. _web.Sent.Select(request => request.Uri.AbsolutePath)];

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

    // Steam finds this game installed, and a refresh puts it in the library; the game as the library has it then.
    async Task<Game> Found(int id, string name)
    {
        SteamTests.WriteManifest(Steam, id, name);
        Assert.Equal([new RefreshResult("Steam", null)], await _library.Refresh());
        return _library.GetGames().Single(game => game.Name == name);
    }

    // Hero art in Steam's own cache of library pictures, under the app's id: by its plain name, or in a folder named
    // by a hash. Steam's files are read where they are and never decoded, so any bytes will do.
    string WriteCachedHero(int id, string path, DateTime? written = null)
    {
        var file = Path.Combine(Steam, "appcache", "librarycache", id.ToString(), path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, CoverTests.Png(96, 31, blue: 250));
        if (written is { } time) File.SetLastWriteTimeUtc(file, time);
        return file;
    }

    // The name of one of Steam's hash-named folders: 40 hex digits.
    static string Hash(char digit) => new(digit, 40);

    // The files in the launcher's folder of hero art.
    string[] SavedHeroes() => Directory.Exists(Heroes) ? Directory.GetFiles(Heroes) : [];

    // The hero art addresses the network was asked for so far.
    List<string> Asked()
    {
        lock (_asked) return [.. _asked];
    }

    // The lines of the log so far that are about hero art.
    List<string> HeroLines() => [.. Log().Split(Environment.NewLine).Where(line => line.Contains("hero art"))];

    // The library may be writing a line at this very moment.
    string Log()
    {
        var file = Assert.Single(Directory.GetFiles(_library.LogFolder));
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }

    // Waits, in real time, for something that is on its way.
    static async Task Eventually(Func<bool> there)
    {
        for (var waited = Stopwatch.StartNew(); !there(); await Task.Delay(10))
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(15), "What the test waited for never came.");
    }
}
