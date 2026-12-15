using System.Diagnostics;
using System.Net;
using System.Text;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// Tests that run alone: one of them looks for task failures nobody saw, which a test running beside it could leave,
// and one times a call to the millisecond.
[CollectionDefinition(nameof(Alone), DisableParallelization = true)]
public sealed class Alone;

// The pass that asks the online sources in the background: when it starts, how it repeats, what stops a source, and
// that closing the library while a request is on its way costs nothing. The network is FakeWeb.
[Collection(nameof(Alone))]
public sealed class PassTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<(OnlineSource, OnlineFailure)> _failures = []; // every OnlineFailed, of every library opened
    Library _library;

    // Made up, and different in every run.
    readonly string _sgdbKey = $"sgdb{Guid.NewGuid():N}";
    readonly string _rawgKey = $"rawg{Guid.NewGuid():N}";

    public PassTests()
    {
        _web = new(_time);
        _library = Open();
    }

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_dataFolder, recursive: true);
    }

    Library Open()
    {
        // Never the player's Steam: there is none at the folder given, and the registry is not asked.
        var library = Library.Open(_dataFolder, time: _time, steamFolder: Path.Combine(_dataFolder, "no Steam"), web: _web);
        library.OnlineFailed += (source, failure) =>
        {
            lock (_failures) _failures.Add((source, failure));
        };
        return library;
    }

    void Reopen()
    {
        _library.Dispose();
        _library = Open();
    }

    void SaveBothKeys()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
    }

    // Games added by hand, "Game 1" to "Game {count}", with no cover: their executables do not exist. Their ids.
    List<long> AddGames(int count) =>
    [
        .. Enumerable.Range(1, count).Select(game =>
            _library.AddManualGame($@"C:\Games\Game {game}\game.exe", $"Game {game}").Game!.Id),
    ];

    // RAWG finds "Game 1" to "Game {count}", each by its name, and has its number as its id there.
    void AnswerRawg(int count) => _web.AnswerRawg(Enumerable.Range(1, count)
        .ToDictionary(game => $"Game {game}", game => new[] { new FakeWeb.Rawg.Record(game, $"Game {game}") }));

    // SteamGridDB finds them too, with the same numbers, and has one cover and one piece of hero art for each.
    void AnswerSteamGridDb(int count) => _web.AnswerSteamGridDb(
        Enumerable.Range(1, count).ToDictionary(game => $"game {game}", game => new[] { ((long)game, $"Game {game}") }),
        Enumerable.Range(1, count).SelectMany(game => new[]
        {
            ($"/grids/game/{game}", Cover(game)),
            ($"/heroes/game/{game}", new FakeWeb.Sgdb.Picture($"https://cdn2.steamgriddb.com/hero/{game}.png", 1920, 620)),
        }).ToDictionary(art => art.Item1, art => new[] { art.Item2 }));

    static FakeWeb.Sgdb.Picture Cover(int game) => new($"https://cdn2.steamgriddb.com/grid/{game}.png", 600, 900);

    // --- Start (R8).

    [Fact]
    public async Task Nothing_is_sent_before_StartOnlineSources_which_returns_at_once_while_another_thread_holds_the_lock()
    {
        SaveBothKeys();
        AddGames(3);
        _library.AskOnlineAgain(); // what would start a pass, before the start
        Assert.Equal(0, _library.Online.PassesBegun);
        Assert.Empty(_web.Sent);

        var held = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            lock (_library._gate)
            {
                held.Set();
                Thread.Sleep(500);
            }
        });
        holder.Start();
        held.Wait();
        var call = Stopwatch.StartNew();
        _library.StartOnlineSources();
        call.Stop();
        holder.Join();
        await _time.RunWithClock(_library.Online.Pass);

        Assert.True(call.Elapsed < TimeSpan.FromMilliseconds(50), $"StartOnlineSources took {call.ElapsedMilliseconds} ms.");
        Assert.Equal(1, _library.Online.PassesBegun);
        Assert.NotEmpty(_web.Sent);
    }

    // --- Again (N1).

    [Fact]
    public async Task Something_asking_for_a_pass_while_one_runs_runs_it_once_more_and_then_the_passes_stop()
    {
        SaveBothKeys();
        // The pass is held at its start, at the lock, while two things ask for another.
        var release = new ManualResetEventSlim();
        var held = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            lock (_library._gate)
            {
                held.Set();
                release.Wait();
            }
        });
        holder.Start();
        held.Wait();
        _library.StartOnlineSources();
        _library.AskOnlineAgain();
        _library.AskOnlineAgain();
        var passes = _library.Online.Pass;
        release.Set();
        holder.Join();
        await passes.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(2, _library.Online.PassesBegun);
        await Task.Delay(100);
        Assert.Equal(2, _library.Online.PassesBegun); // and no more
        Assert.Same(passes, _library.Online.Pass);
        // Asked for when none runs, a pass starts at once; a second StartOnlineSources starts none.
        _library.StartOnlineSources();
        _library.AskOnlineAgain();
        await _library.Online.Pass.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(3, _library.Online.PassesBegun);
    }

    [Fact]
    public async Task Games_are_pending_for_each_usable_source_except_those_it_skips_and_none_for_a_stopped_source()
    {
        var ids = AddGames(3);
        RawgTests.AddSteamGames(_dataFolder, ("620", "Portal 2")); // which RAWG is not asked about
        Assert.All(Enum.GetValues<OnlineSource>(), source => Assert.Equal(0, _library.CountPending(source))); // no keys

        SaveBothKeys();
        Assert.Equal(3, _library.CountPending(OnlineSource.Rawg));
        // None has a cover, but the three wait for their links, and the fourth for Steam's own.
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));
        _library.Online.SettleCovers("Steam");
        Assert.Equal(1, _library.CountPending(OnlineSource.SteamGridDb));
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamStore)); // asked from a page only

        _library.Online.Skip(OnlineSource.Rawg, ids[0]);
        Assert.Equal(2, _library.CountPending(OnlineSource.Rawg));
        Assert.Equal(1, _library.CountPending(OnlineSource.SteamGridDb)); // skipped by RAWG only

        _web.FailAll(OnlineSource.Rawg, FakeWeb.Unreachable);
        await AskRawg();
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
        Assert.Equal(4, _library.CountPending(OnlineSource.SteamGridDb)); // no link will come: each by its own name
        _library.Online.Skip(OnlineSource.SteamGridDb, ids[1]);
        Assert.Equal(3, _library.CountPending(OnlineSource.SteamGridDb));
    }

    // --- Source stops (class 3).

    public static TheoryData<string, OnlineFailure> Stops => new()
    {
        { "timeout", OnlineFailure.TimedOut },
        { "unreachable", OnlineFailure.Unreachable },
        { "5xx", OnlineFailure.Error },
        { "3xx", OnlineFailure.Error },
    };

    [Theory]
    [MemberData(nameof(Stops))]
    public async Task A_source_that_times_out_cannot_be_reached_or_fails_stops_for_the_run_stores_nothing_and_is_pending_at_the_next_start(
        string how, OnlineFailure failure)
    {
        SaveBothKeys();
        AddGames(3);
        FakeWeb.Answer fails = how switch
        {
            "timeout" => FakeWeb.TimesOut,
            "unreachable" => FakeWeb.Unreachable,
            "5xx" => FakeWeb.Status(HttpStatusCode.ServiceUnavailable),
            _ => (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)
            {
                Headers = { Location = new("https://www.steamgriddb.com/elsewhere") },
            }),
        };
        _web.FailAll(OnlineSource.Rawg, fails);
        _web.FailAll(OnlineSource.SteamGridDb, fails);
        var settings = Sql("SELECT group_concat(key || '=' || value, ';') FROM (SELECT * FROM settings ORDER BY key)");

        await AskBoth();
        await AskBoth(); // stopped: nothing more is sent

        Assert.Equal(2, _web.Sent.Count); // one to each
        Assert.Equal([(OnlineSource.Rawg, failure), (OnlineSource.SteamGridDb, failure)], _failures);
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));
        // Nothing stored: no online data, and the keys as they were.
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online"));
        Assert.Equal(settings, Sql("SELECT group_concat(key || '=' || value, ';') FROM (SELECT * FROM settings ORDER BY key)"));
        Assert.Contains("Online: RAWG stopped for this run: ", Log());
        Assert.Contains("Online: SteamGridDB stopped for this run: ", Log());

        Reopen();

        Assert.Equal(3, _library.CountPending(OnlineSource.Rawg));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Rawg));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
        _library.SetKey(OnlineKey.Rawg, null); // whose links SteamGridDB would wait for
        Assert.Equal(3, _library.CountPending(OnlineSource.SteamGridDb));
    }

    [Fact]
    public async Task A_request_the_player_waits_for_that_times_out_does_not_stop_its_source()
    {
        SaveBothKeys();
        _web.FailAll(OnlineSource.SteamGridDb, FakeWeb.TimesOut);

        var answer = await _library.AskAsync(
            OnlineSource.SteamGridDb, key => SteamGridDb.Request(key, "/heroes/steam/570"), interactive: true);

        Assert.Equal(WebResult.TimedOut, answer.Result);
        Assert.False(_library.Online.IsStopped(OnlineSource.SteamGridDb));
        Assert.Empty(_failures);
    }

    // --- Offline (N2).

    [Fact]
    public async Task With_every_host_unreachable_each_keyed_source_tells_once_the_Steam_store_only_logs_and_the_library_works()
    {
        SaveBothKeys();
        AddGames(2);
        RawgTests.AddSteamGames(_dataFolder, ("620", "Portal 2"));
        var portal = _library.GetGames().Single(game => game.Name == "Portal 2");
        foreach (var source in Enum.GetValues<OnlineSource>()) _web.FailAll(source, FakeWeb.Unreachable);

        // The pass searches RAWG for the first game, finds no connection, and RAWG stops. No link will come, so it then
        // looks for that game's cover by its own name, and SteamGridDB stops too.
        _library.StartOnlineSources();
        await _time.RunWithClock(_library.Online.Pass);
        Assert.Equal(["api.rawg.io", "www.steamgriddb.com"], _web.Sent.Select(request => request.Uri.Host));

        // Asked again, and the store twice for a page.
        for (var each = 0; each < 2; each++)
        {
            await AskBoth();
            Assert.Null(await _time.RunWithClock(_library.GetSteamDescriptionAsync(portal, StoreLanguage.English)));
        }

        Assert.Equal(
            [(OnlineSource.Rawg, OnlineFailure.Unreachable), (OnlineSource.SteamGridDb, OnlineFailure.Unreachable)], _failures);
        Assert.Contains("Online: SteamGridDB stopped for this run: it could not be reached (no connection to " +
            "www.steamgriddb.com /api/v2/search/autocomplete/game%201).", Log());
        Assert.Contains(
            "Online: Steam store description of \"Portal 2\" (english): could not be had; it is not asked for again until the " +
            "launcher is next started (no connection to store.steampowered.com /api/appdetails).", Log());
        Assert.Contains("Online: RAWG stopped for this run: it could not be reached (no connection to api.rawg.io /api/games).", Log());
        Assert.Equal(3, _web.Sent.Count); // each asked once
        // The library goes on: its games, a search, a flag; and nothing was written by the sources.
        Assert.Equal(["Game 1", "Game 2"], _library.GetGames(search: "game").Select(game => game.Name));
        _library.SetFavorite(_library.GetGames()[0], true);
        Assert.Single(_library.GetGames(view: View.Favorites));
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online"));
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM game_genres"));
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM steam_descriptions"));
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM games WHERE cover IS NOT NULL"));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Rawg));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
    }

    [Fact]
    public async Task A_Steam_store_403_stops_the_store_as_rate_limited_never_as_a_refused_key_and_tells_no_one()
    {
        _web.FailAll(OnlineSource.SteamStore, FakeWeb.Status(HttpStatusCode.Forbidden));

        var answer = await _library.AskAsync(
            OnlineSource.SteamStore, _ => SteamStore.Request("620", "russian"), interactive: true);

        Assert.Equal(403, answer.Status);
        Assert.True(_library.Online.IsStopped(OnlineSource.SteamStore));
        Assert.Empty(_failures);
        Assert.Contains(
            "Online: the Steam store stopped for this run: it asked for fewer requests (403 from store.steampowered.com " +
            "/api/appdetails).", Log());
    }

    // --- Closing while a request is on its way (R7).

    [Theory]
    [InlineData(OnlineSource.SteamGridDb, true)]
    [InlineData(OnlineSource.SteamGridDb, false)]
    [InlineData(OnlineSource.Rawg, true)]
    [InlineData(OnlineSource.Rawg, false)]
    public async Task Closing_the_library_while_a_key_check_waits_costs_nothing_and_writes_and_logs_nothing_after(
        OnlineSource source, bool seesCancel)
    {
        await NothingUnobserved(async () =>
        {
            SaveBothKeys();
            var held = source == OnlineSource.SteamGridDb
                ? _web.Hold("www.steamgriddb.com", "/api/v2/search/autocomplete/", seesCancel)
                : _web.Hold("api.rawg.io", "/api/genres", seesCancel);
            var check = _library.CheckKeyAsync(source);
            await held.Arrived;

            _library.Dispose();
            var logAtClose = Log();
            held.Release(source == OnlineSource.SteamGridDb ? FakeWeb.Sgdb.Search() : FakeWeb.Rawg.Genres());
            var state = await check.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(KeyState.Missing, state); // what a closed library says of every key
            await NothingAfterTheClose(logAtClose);
            Assert.Equal("Unchecked", Sql($"SELECT value FROM settings WHERE key = '{(source == OnlineSource.Rawg ? "rawg" : "sgdb")}_key_state'"));
        });
    }

    [Theory]
    [InlineData("/api/games", true)] // a search
    [InlineData("/api/games", false)]
    [InlineData("/api/games/1", true)] // the details of what it found
    [InlineData("/api/games/1", false)]
    public async Task Closing_the_library_while_the_pass_waits_for_RAWG_costs_nothing_and_writes_and_logs_nothing_after(
        string path, bool seesCancel)
    {
        await NothingUnobserved(async () =>
        {
            SaveBothKeys();
            AddGames(2);
            AnswerRawg(2);
            var held = _web.Hold("api.rawg.io", path, seesCancel);
            _library.StartOnlineSources();
            await _time.RunWithClock(held.Arrived);
            var pass = _library.Online.Pass;

            _library.Dispose();
            var logAtClose = Log();
            var found = new FakeWeb.Rawg.Record(1, "Game 1");
            held.Release(path == "/api/games" ? FakeWeb.Rawg.Search(_web.Sent[0].Uri, found) : FakeWeb.Rawg.Game(found));
            await pass.WaitAsync(TimeSpan.FromSeconds(10)); // ends, and without an exception

            await NothingAfterTheClose(logAtClose);
            Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online"));
            Assert.Equal(path, _web.Sent[^1].Uri.AbsolutePath); // nothing was asked after it
        });
    }

    [Theory]
    [InlineData("www.steamgriddb.com", "/api/v2/search/autocomplete/game%201", true)]
    [InlineData("www.steamgriddb.com", "/api/v2/search/autocomplete/game%201", false)]
    [InlineData("www.steamgriddb.com", "/api/v2/grids/game/1", true)]
    [InlineData("www.steamgriddb.com", "/api/v2/grids/game/1", false)]
    [InlineData("cdn2.steamgriddb.com", "/grid/1.png", true)]
    [InlineData("cdn2.steamgriddb.com", "/grid/1.png", false)]
    public async Task Closing_the_library_while_the_pass_waits_for_SteamGridDB_costs_nothing_and_writes_and_logs_nothing_after(
        string host, string path, bool seesCancel)
    {
        await NothingUnobserved(async () =>
        {
            _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
            AddGames(2);
            AnswerSteamGridDb(2);
            var held = _web.Hold(host, path, seesCancel);
            _library.StartOnlineSources();
            await _time.RunWithClock(held.Arrived);
            var pass = _library.Online.Pass;

            _library.Dispose();
            var logAtClose = Log();
            held.Release(path switch
            {
                "/grid/1.png" => FakeWeb.Bytes(FakeWeb.Art),
                "/api/v2/grids/game/1" => FakeWeb.Sgdb.Grids(Cover(1)),
                _ => FakeWeb.Sgdb.Search((1, "Game 1")),
            });
            await pass.WaitAsync(TimeSpan.FromSeconds(10)); // ends, and without an exception

            await NothingAfterTheClose(logAtClose);
            Assert.Equal((host, path), (_web.Sent[^1].Uri.Host, _web.Sent[^1].Uri.AbsolutePath)); // nothing was asked after it
            Assert.Equal(0L, Sql("SELECT COUNT(*) FROM games WHERE cover IS NOT NULL"));
            Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online WHERE sgdb_cover_asked = 1"));
            Assert.False(Directory.Exists(Path.Combine(_dataFolder, "covers")));
        });
    }

    [Theory]
    [InlineData("www.steamgriddb.com", "/api/v2/search/autocomplete/game%201", true)]
    [InlineData("www.steamgriddb.com", "/api/v2/search/autocomplete/game%201", false)]
    [InlineData("www.steamgriddb.com", "/api/v2/heroes/game/1", true)]
    [InlineData("www.steamgriddb.com", "/api/v2/heroes/game/1", false)]
    [InlineData("cdn2.steamgriddb.com", "/hero/1.png", true)]
    [InlineData("cdn2.steamgriddb.com", "/hero/1.png", false)]
    public async Task Closing_the_library_while_a_page_waits_for_its_hero_art_gives_it_none_and_writes_and_logs_nothing_after(
        string host, string path, bool seesCancel)
    {
        await NothingUnobserved(async () =>
        {
            _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
            AddGames(1);
            AnswerSteamGridDb(1);
            var held = _web.Hold(host, path, seesCancel);
            var hero = _library.GetHeroAsync(_library.GetGames().Single());
            await _time.RunWithClock(held.Arrived);

            _library.Dispose();
            var logAtClose = Log();
            held.Release(path switch
            {
                "/hero/1.png" => FakeWeb.Bytes(FakeWeb.Art),
                "/api/v2/heroes/game/1" => FakeWeb.Sgdb.Heroes(new FakeWeb.Sgdb.Picture("https://cdn2.steamgriddb.com/hero/1.png", 1920, 620)),
                _ => FakeWeb.Sgdb.Search((1, "Game 1")),
            });
            Assert.Null(await hero.WaitAsync(TimeSpan.FromSeconds(10)));

            await NothingAfterTheClose(logAtClose);
            Assert.Equal((host, path), (_web.Sent[^1].Uri.Host, _web.Sent[^1].Uri.AbsolutePath)); // nothing was asked after it
            Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online WHERE sgdb_hero IS NOT NULL"));
            var heroes = Path.Combine(_dataFolder, "heroes");
            Assert.Empty(Directory.Exists(heroes) ? Directory.GetFiles(heroes) : []); // not even half of one
        });
    }

    // The moment those do not reach: the answer is here, and what came of it is not written yet.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Closing_the_library_while_it_looks_at_a_picture_that_came_keeps_and_logs_nothing_of_it(bool hero, bool broken)
    {
        await NothingUnobserved(async () =>
        {
            _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
            AddGames(1);
            AnswerSteamGridDb(1);
            var game = _library.GetGames().Single();
            string? logAtClose = null;
            _library.CheckPicture = _ =>
            {
                _library.Dispose();
                logAtClose = Log();
                if (broken) throw new InvalidDataException("This is no picture.");
            };

            if (hero)
            {
                Assert.Null(await _time.RunWithClock(_library.GetHeroAsync(game)));
            }
            else
            {
                _library.StartOnlineSources();
                await _time.RunWithClock(_library.Online.Pass);
            }

            Assert.NotNull(logAtClose);
            await NothingAfterTheClose(logAtClose);
            Assert.Equal(0L, Sql("SELECT COUNT(*) FROM games WHERE cover IS NOT NULL"));
            Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online WHERE sgdb_cover_asked = 1 OR sgdb_hero IS NOT NULL"));
            Assert.False(Directory.Exists(Path.Combine(_dataFolder, "covers")));
            var heroes = Path.Combine(_dataFolder, "heroes");
            Assert.Empty(Directory.Exists(heroes) ? Directory.GetFiles(heroes) : []);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Closing_the_library_while_pages_wait_for_descriptions_gives_them_none_and_writes_and_logs_nothing_after(bool seesCancel)
    {
        await NothingUnobserved(async () =>
        {
            RawgTests.AddSteamGames(_dataFolder, ("620", "Portal 2"));
            var portal = _library.GetGames().Single();
            var held = _web.Hold("store.steampowered.com", "/api/appdetails", seesCancel);
            var asked = _library.GetSteamDescriptionAsync(portal, StoreLanguage.English);
            await held.Arrived;
            var waiting = _library.GetSteamDescriptionAsync(portal, StoreLanguage.Russian); // for its turn

            _library.Dispose();
            var logAtClose = Log();
            Assert.DoesNotContain("Online: ", logAtClose); // nor was there any as the close ended their waits
            held.Release(FakeWeb.Store.AppDetails("620", "Two robots and a door."));
            Assert.All(await Task.WhenAll(asked, waiting).WaitAsync(TimeSpan.FromSeconds(10)), Assert.Null);
            Assert.Null(await _library.GetSteamDescriptionAsync(portal, StoreLanguage.English)); // closed by now

            await NothingAfterTheClose(logAtClose);
            Assert.Single(_web.Sent);
            Assert.Equal(0L, Sql("SELECT COUNT(*) FROM steam_descriptions"));
        });
    }

    // The moment that one does not reach: the answer is here, and what it says is not written yet.
    [Theory]
    [InlineData("""{"620":{"success":true,"data":{"short_description":"Two robots and a door."}}}""")]
    [InlineData("""{"620":{"success":false}}""")]
    [InlineData("{}")] // which is nothing to write, but something to log
    public async Task Closing_the_library_as_a_description_has_come_keeps_and_logs_nothing_of_it(string answer)
    {
        await NothingUnobserved(async () =>
        {
            RawgTests.AddSteamGames(_dataFolder, ("620", "Portal 2"));
            string? logAtClose = null;
            _web.On("store.steampowered.com", "/api/appdetails", () => new(HttpStatusCode.OK)
            {
                Content = new StreamContent(new Body(answer, atItsEnd: () =>
                {
                    _library.Dispose();
                    logAtClose = Log();
                })),
            });

            Assert.Null(await _library.GetSteamDescriptionAsync(_library.GetGames().Single(), StoreLanguage.English)
                .WaitAsync(TimeSpan.FromSeconds(10)));

            Assert.NotNull(logAtClose);
            await NothingAfterTheClose(logAtClose);
            Assert.Equal(0L, Sql("SELECT COUNT(*) FROM steam_descriptions"));
        });
    }

    [Theory]
    [InlineData("search", "api.rawg.io", "/api/games", true)]
    [InlineData("search", "api.rawg.io", "/api/games", false)]
    [InlineData("link", "api.rawg.io", "/api/games/1", true)]
    [InlineData("link", "api.rawg.io", "/api/games/1", false)]
    [InlineData("link", "cdn2.steamgriddb.com", "/grid/1.png", true)] // the link is written by then, and stands
    [InlineData("link", "cdn2.steamgriddb.com", "/grid/1.png", false)]
    [InlineData("refresh", "api.rawg.io", "/api/games", true)]
    [InlineData("refresh", "api.rawg.io", "/api/games", false)]
    [InlineData("refresh", "cdn2.steamgriddb.com", "/grid/1.png", true)]
    [InlineData("refresh", "cdn2.steamgriddb.com", "/grid/1.png", false)]
    [InlineData("refresh", "store.steampowered.com", "/api/appdetails", true)] // of a Steam game
    [InlineData("refresh", "store.steampowered.com", "/api/appdetails", false)]
    public async Task Closing_the_library_while_a_command_of_the_players_waits_ends_it_and_writes_and_logs_nothing_after(
        string what, string host, string path, bool seesCancel)
    {
        await NothingUnobserved(async () =>
        {
            SaveBothKeys();
            AnswerRawg(1);
            AnswerSteamGridDb(1);
            AddGames(1);
            RawgTests.AddSteamGames(_dataFolder, ("620", "Portal 2"));
            var game = _library.GetGames().Single(game => game.Name == (host.StartsWith("store") ? "Portal 2" : "Game 1"));
            var held = _web.Hold(host, path, seesCancel);
            var told = 0; // events once it was closed
            var command = Command(what, game);
            await _time.RunWithClock(held.Arrived);

            _library.Dispose();
            var (logAtClose, writtenAtClose) = (Log(), Sql(Written));
            _library.OnlineDataChanged += _ => told++;
            _library.Changed += () => told++;
            held.Release(path switch
            {
                "/api/games" => FakeWeb.Rawg.Search(_web.Sent[^1].Uri, new FakeWeb.Rawg.Record(1, "Game 1")),
                "/api/games/1" => FakeWeb.Rawg.Game(new(1, "Game 1")),
                "/grid/1.png" => FakeWeb.Bytes(FakeWeb.Art),
                _ => FakeWeb.Store.AppDetails("620", "Two robots and a door."),
            });
            var linked = what == "link" && path == "/grid/1.png";
            Assert.Equal(what == "search" ? null : linked, await command.WaitAsync(TimeSpan.FromSeconds(10)));

            await NothingAfterTheClose(logAtClose);
            // Nor was anything said as the close ended its wait.
            Assert.DoesNotContain(logAtClose.Split(Environment.NewLine), line => line.Contains("Online: ") && line.Contains("could not"));
            Assert.Equal((host, path), (_web.Sent[^1].Uri.Host, _web.Sent[^1].Uri.AbsolutePath)); // nothing was asked after it
            Assert.Equal(writtenAtClose, Sql(Written));
            Assert.False(Directory.Exists(Path.Combine(_dataFolder, "covers")));
            Assert.Equal(0, told);
        });
    }

    // The moment those do not reach: RAWG's answer is here, and what comes of it is not written yet.
    [Theory]
    [InlineData("search")]
    [InlineData("link")]
    [InlineData("refresh")]
    public async Task Closing_the_library_as_RAWGs_answer_to_a_command_has_come_writes_and_logs_nothing_of_it(string what)
    {
        await NothingUnobserved(async () =>
        {
            SaveBothKeys();
            AddGames(1);
            Sql("INSERT INTO online (game_id, link_rule, rawg_id, rawg_name) SELECT id, 'player', 2, 'Chosen' FROM games");
            var (logAtClose, writtenAtClose) = ("", (object?)null);
            _web.On("api.rawg.io", "/api/games", () => new(HttpStatusCode.OK)
            {
                Content = new StreamContent(new Body(
                    what == "search" ? """{"results":[{"id":2,"name":"Chosen"}]}""" : """{"id":2,"name":"Chosen"}""",
                    atItsEnd: () =>
                    {
                        _library.Dispose();
                        (logAtClose, writtenAtClose) = (Log(), Sql(Written));
                    })),
            });

            var said = await Command(what, _library.GetGames().Single(), entry: 2).WaitAsync(TimeSpan.FromSeconds(10));

            if (what != "search") Assert.Equal(false, said); // the search has nothing to write, and was answered
            Assert.NotNull(writtenAtClose);
            await NothingAfterTheClose(logAtClose);
            Assert.Single(_web.Sent);
            Assert.Equal(writtenAtClose, Sql(Written));
        });
    }

    [Fact]
    public async Task A_closed_library_takes_no_command_of_the_players_and_says_nothing_of_it()
    {
        SaveBothKeys();
        AddGames(1);
        var game = _library.GetGames().Single();
        _library.Dispose();
        var logAtClose = Log();

        Assert.False(_library.Unlink(game));
        Assert.Null(await Command("search", game));
        Assert.Equal(false, await Command("link", game));
        Assert.Equal(false, await Command("refresh", game));

        await NothingAfterTheClose(logAtClose);
        Assert.Empty(_web.Sent);
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online"));
    }

    // A command of the player's, and what it returns.
    async Task<object?> Command(string what, Game game, long entry = 1) => what switch
    {
        "search" => await _library.SearchRawgAsync(game.Name),
        "link" => await _library.LinkAsync(game, entry),
        _ => await _library.RefreshDataAsync(game, StoreLanguage.English),
    };

    // All that a command may write, as one value.
    const string Written =
        """
        SELECT (SELECT COALESCE(group_concat(concat_ws('|', game_id, generation, link_rule, rawg_name, sgdb_cover_asked, sgdb_hero, failed_runs)), '')
            FROM online) || ';' || (SELECT COUNT(cover) FROM games) || ';' || (SELECT COUNT(*) FROM steam_descriptions)
        """;

    // The body of an answer, and what happens once it was read to its end.
    sealed class Body(string text, Action atItsEnd) : MemoryStream(Encoding.UTF8.GetBytes(text))
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            var read = await base.ReadAsync(buffer, token);
            if (read == 0) atItsEnd();
            return read;
        }
    }

    // Runs a test, and then looks for failures of tasks that nobody saw.
    static async Task NothingUnobserved(Func<Task> test)
    {
        var unseen = new List<Exception>();
        void Unobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            lock (unseen) unseen.Add(e.Exception);
        }
        TaskScheduler.UnobservedTaskException += Unobserved;
        try
        {
            await test();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.Empty(unseen);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Unobserved;
        }
    }

    // No line in the log since the library was closed, no crash, and no source that stopped.
    async Task NothingAfterTheClose(string logAtClose)
    {
        await Task.Delay(100); // anything still to come would come by now
        Assert.Equal(logAtClose, Log());
        Assert.False(File.Exists(Path.Combine(_dataFolder, "crashed")));
        Assert.Empty(_failures);
    }

    // --- Order (K1): RAWG about every pending game, then SteamGridDB.

    [Fact]
    public async Task RAWG_is_asked_about_every_pending_game_before_SteamGridDB_is_asked_anything()
    {
        SaveBothKeys();
        AddGames(60);
        AnswerRawg(60);
        // At each request to SteamGridDB, what RAWG had still to be asked. SteamGridDB knows none of the games.
        var pendingThen = new List<int>();
        _web.On("www.steamgriddb.com", "/api/v2/", () =>
        {
            pendingThen.Add(_library.CountPending(OnlineSource.Rawg)); // one request at a time
            return FakeWeb.Sgdb.NotFound();
        });

        _library.StartOnlineSources();
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        var hosts = _web.Sent.Select(request => request.Uri.Host).ToList();
        Assert.Equal(120, hosts.Count(host => host == "api.rawg.io")); // a search and the details for each
        Assert.True(hosts.LastIndexOf("api.rawg.io") < hosts.IndexOf("www.steamgriddb.com"));
        Assert.Equal(Enumerable.Repeat(0, 60), pendingThen);
        Assert.Equal(60L, Sql("SELECT COUNT(*) FROM online WHERE link_rule = 'exact' AND sgdb_cover_asked = 1"));
    }

    // --- What starts a pass, once the online sources were started (D1).

    [Fact]
    public async Task A_refresh_that_saved_new_games_starts_a_pass_and_another_once_Steams_covers_are_settled()
    {
        SaveBothKeys();
        AnswerRawg(1);
        _library.StartOnlineSources();
        await _time.RunWithClock(_library.Online.Pass);
        Assert.False(_library.Online.CoversSettled("Steam"));
        Assert.Equal(1, _library.Online.PassesBegun);
        // A game added by hand that waits to be asked about, put where it starts no pass itself.
        Sql("INSERT INTO games (source, source_key, name, executable) VALUES ('Manual', 'G1', 'Game 1', 'C:\\Games\\Game 1\\game.exe')");

        // A new game: one pass for it, one for the covers. Never the player's Steam: a made-up one.
        _library.Integrations[0] = new FoundSteam(new FoundGame("620", "Portal 2", @"C:\Steam\steamapps\common\Portal 2"));
        await _library.Refresh();
        await _time.RunWithClock(Until(() => _library.Online.PassesBegun == 3 && _library.Online.Pass.IsCompleted));

        Assert.Equal(LinkState.Linked, _library.GetInfo(_library.GetGames().Single(game => game.Name == "Game 1")).Link);
        Assert.Equal(LinkState.NotAsked, _library.GetInfo(_library.GetGames().Single(game => game.Name == "Portal 2")).Link);
        Assert.True(_library.Online.CoversSettled("Steam"));

        // Nothing new: the covers' pass alone.
        await _library.Refresh();
        await _time.RunWithClock(Until(() => _library.Online.PassesBegun == 4 && _library.Online.Pass.IsCompleted));
        await Task.Delay(100);
        Assert.Equal(4, _library.Online.PassesBegun);
    }

    [Fact]
    public async Task What_Steams_own_files_say_of_its_games_starts_no_pass()
    {
        _library.StartOnlineSources();
        await _time.RunWithClock(_library.Online.Pass);
        var portal = new FoundGame("620", "Portal 2", @"C:\Steam\steamapps\common\Portal 2");
        _library.Integrations[0] = new FoundSteam(portal);
        await _library.Refresh();
        await _time.RunWithClock(Until(() => _library.Online.PassesBegun == 3 && _library.Online.Pass.IsCompleted));

        _library.Integrations[0] = new FoundSteam(portal)
        {
            Facts = new Dictionary<string, GameFacts> { ["620"] = new("Valve", null, []) },
        };
        await _library.Refresh();

        Assert.Equal("Valve", _library.GetInfo(_library.GetGames().Single()).Developer);
        // One pass, for the covers, as after every refresh.
        await _time.RunWithClock(Until(() => _library.Online.PassesBegun == 4 && _library.Online.Pass.IsCompleted));
        await Task.Delay(100);
        Assert.Equal(4, _library.Online.PassesBegun);
    }

    [Fact]
    public async Task A_key_that_checks_as_working_starts_a_pass_and_one_that_is_refused_does_not()
    {
        AddGames(1);
        _library.StartOnlineSources();
        await _library.Online.Pass.WaitAsync(TimeSpan.FromSeconds(10));
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _web.On("api.rawg.io", "/api/genres", () => FakeWeb.Rawg.Error(HttpStatusCode.Unauthorized, "The API key is not found"));
        Assert.Equal(KeyState.Refused, await _time.RunWithClock(_library.CheckKeyAsync(OnlineSource.Rawg)));
        await Task.Delay(100);
        Assert.Equal(1, _library.Online.PassesBegun); // saving a key starts none, nor does a refused one

        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        AnswerRawg(1);
        Assert.Equal(KeyState.Working, await _time.RunWithClock(_library.CheckKeyAsync(OnlineSource.Rawg)));
        await _time.RunWithClock(Until(() => _library.Online.PassesBegun == 2 && _library.Online.Pass.IsCompleted));

        Assert.Equal(LinkState.Linked, _library.GetInfo(_library.GetGames().Single()).Link);
    }

    // Steam as a refresh finds it, made up.
    sealed class FoundSteam(params FoundGame[] games) : IIntegration
    {
        public string Source => "Steam";

        public IReadOnlyDictionary<string, GameFacts>? Facts { get; init; }

        public Findings FindGames(Action<string> note) => new(games, Unsure: [], Facts: Facts);
    }

    // Done once the condition holds; with the clock helper, fails the test after 10 s of real time.
    static async Task Until(Func<bool> done)
    {
        while (!done()) await Task.Delay(5);
    }

    // A request to RAWG, as the pass sends one.
    Task AskRawg() => _library.AskAsync(OnlineSource.Rawg, key => Rawg.SearchRequest(key, "Game 1"), interactive: false);

    // A request to each keyed source, as the pass sends one.
    async Task AskBoth()
    {
        await AskRawg();
        await _library.AskAsync(
            OnlineSource.SteamGridDb, key => SteamGridDb.Request(key, "/grids/steam/570"), interactive: false);
    }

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
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }));
}
