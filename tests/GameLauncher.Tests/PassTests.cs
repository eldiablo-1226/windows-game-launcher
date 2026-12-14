using System.Diagnostics;
using System.Net;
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
    readonly string _clientId = $"client{Guid.NewGuid():N}";
    readonly string _secret = $"secret{Guid.NewGuid():N}";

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
        var library = Library.Open(_dataFolder, time: _time, web: _web);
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

    void SaveAllKeys()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _library.SetKey(OnlineKey.TwitchClientId, _clientId);
        _library.SetKey(OnlineKey.TwitchClientSecret, _secret);
    }

    // Games added by hand, with no cover: their executables do not exist.
    void AddGames(int count)
    {
        for (var game = 1; game <= count; game++) _library.AddManualGame($@"C:\Games\Game {game}\game.exe", $"Game {game}");
    }

    // --- Start (R8).

    [Fact]
    public async Task Nothing_is_sent_before_StartOnlineSources_which_returns_at_once_while_another_thread_holds_the_lock()
    {
        SaveAllKeys();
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
        await _library.Online.Pass.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(call.Elapsed < TimeSpan.FromMilliseconds(50), $"StartOnlineSources took {call.ElapsedMilliseconds} ms.");
        Assert.Equal(1, _library.Online.PassesBegun);
    }

    // --- Again (N1).

    [Fact]
    public async Task Something_asking_for_a_pass_while_one_runs_runs_it_once_more_and_then_the_passes_stop()
    {
        SaveAllKeys();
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
        AddGames(3);
        var ids = _library.GetGames().Select(game => game.Id).ToList();
        Assert.All(Enum.GetValues<OnlineSource>(), source => Assert.Equal(0, _library.CountPending(source))); // no keys

        SaveAllKeys();
        Assert.Equal(3, _library.CountPending(OnlineSource.Igdb));
        Assert.Equal(3, _library.CountPending(OnlineSource.SteamGridDb)); // none has a cover
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamStore)); // asked from a page only

        _library.Online.Skip(OnlineSource.Igdb, ids[0]);
        Assert.Equal(2, _library.CountPending(OnlineSource.Igdb));
        Assert.Equal(3, _library.CountPending(OnlineSource.SteamGridDb)); // skipped by IGDB only

        _web.FailAll(OnlineSource.Igdb, FakeWeb.Unreachable);
        await _library.AskIgdbAsync("games", "fields name;", interactive: false);
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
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
        SaveAllKeys();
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
        _web.FailAll(OnlineSource.Igdb, fails);
        _web.FailAll(OnlineSource.SteamGridDb, fails);
        var settings = Sql("SELECT group_concat(key || '=' || value, ';') FROM (SELECT * FROM settings ORDER BY key)");

        await AskBoth();
        await AskBoth(); // stopped: nothing more is sent

        Assert.Equal(2, _web.Sent.Count); // Twitch's token service, and SteamGridDB
        Assert.Equal(
            [(OnlineSource.Igdb, failure), (OnlineSource.SteamGridDb, failure)],
            _failures.OrderBy(each => each.Item1.ToString()));
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));
        // Nothing stored: no online data, and the keys as they were.
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online"));
        Assert.Equal(settings, Sql("SELECT group_concat(key || '=' || value, ';') FROM (SELECT * FROM settings ORDER BY key)"));
        Assert.Contains("Online: IGDB stopped for this run: ", Log());
        Assert.Contains("Online: SteamGridDB stopped for this run: ", Log());

        Reopen();

        Assert.Equal(3, _library.CountPending(OnlineSource.Igdb));
        Assert.Equal(3, _library.CountPending(OnlineSource.SteamGridDb));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
    }

    [Fact]
    public async Task A_request_the_player_waits_for_that_times_out_does_not_stop_its_source()
    {
        SaveAllKeys();
        _web.FailAll(OnlineSource.SteamGridDb, FakeWeb.TimesOut);

        var answer = await _library.AskAsync(
            OnlineSource.SteamGridDb, keys => Library.SteamGridDbRequest(keys[0], "/heroes/steam/570"), interactive: true);

        Assert.Equal(WebResult.TimedOut, answer.Result);
        Assert.False(_library.Online.IsStopped(OnlineSource.SteamGridDb));
        Assert.Empty(_failures);
    }

    // --- Offline (N2).

    [Fact]
    public async Task With_every_host_unreachable_each_keyed_source_tells_once_the_Steam_store_only_logs_and_the_library_works()
    {
        SaveAllKeys();
        AddGames(2);
        foreach (var source in Enum.GetValues<OnlineSource>()) _web.FailAll(source, FakeWeb.Unreachable);

        // The pass has no source step yet: it sends nothing, so it tells nothing.
        _library.StartOnlineSources();
        await _library.Online.Pass.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Empty(_web.Sent);
        Assert.Empty(_failures);

        // What the steps send, as they will send it: each source asked twice.
        for (var each = 0; each < 2; each++)
        {
            await AskBoth();
            await _library.AskAsync(OnlineSource.SteamStore,
                _ => new(HttpMethod.Get, "https://store.steampowered.com/api/appdetails?appids=620&l=english"),
                interactive: false);
        }

        Assert.Equal(
            [(OnlineSource.Igdb, OnlineFailure.Unreachable), (OnlineSource.SteamGridDb, OnlineFailure.Unreachable)],
            _failures.OrderBy(each => each.Item1.ToString()));
        Assert.Contains(
            "Online: the Steam store stopped for this run: it could not be reached (no connection to " +
            "store.steampowered.com /api/appdetails).", Log());
        Assert.Contains("Online: IGDB stopped for this run: it could not be reached (no connection to id.twitch.tv /oauth2/token).", Log());
        // The library goes on: its games, a search, a flag; and nothing was written by the sources.
        Assert.Equal(["Game 1", "Game 2"], _library.GetGames(search: "game").Select(game => game.Name));
        _library.SetFavorite(_library.GetGames()[0], true);
        Assert.Single(_library.GetGames(view: View.Favorites));
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online"));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
    }

    [Fact]
    public async Task A_Steam_store_403_stops_the_store_as_rate_limited_never_as_a_refused_key_and_tells_no_one()
    {
        _web.FailAll(OnlineSource.SteamStore, FakeWeb.Status(HttpStatusCode.Forbidden));

        var answer = await _library.AskAsync(OnlineSource.SteamStore,
            _ => new(HttpMethod.Get, "https://store.steampowered.com/api/appdetails?appids=620&l=russian"),
            interactive: true);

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
    [InlineData(OnlineSource.Igdb, true)]
    [InlineData(OnlineSource.Igdb, false)]
    public async Task Closing_the_library_while_a_key_check_waits_costs_nothing_and_writes_and_logs_nothing_after(
        OnlineSource source, bool seesCancel)
    {
        var unseen = new List<Exception>();
        void Unobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            lock (unseen) unseen.Add(e.Exception);
        }
        TaskScheduler.UnobservedTaskException += Unobserved;
        try
        {
            SaveAllKeys();
            var held = source == OnlineSource.SteamGridDb
                ? _web.Hold("www.steamgriddb.com", "/api/v2/heroes/steam/220", seesCancel)
                : _web.Hold("id.twitch.tv", "/oauth2/token", seesCancel);
            var check = _library.CheckKeyAsync(source);
            await held.Arrived;

            _library.Dispose();
            var logAtClose = Log();
            held.Release(source == OnlineSource.SteamGridDb ? FakeWeb.Sgdb.Heroes() : FakeWeb.Twitch.Token("made-up-token"));
            var state = await check.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(KeyState.Missing, state); // what a closed library says of every key
            await Task.Delay(100); // anything still to come would come by now
            Assert.Equal(logAtClose, Log());
            Assert.False(File.Exists(Path.Combine(_dataFolder, "crashed")));
            Assert.Equal("Unchecked", Sql($"SELECT value FROM settings WHERE key = '{(source == OnlineSource.Igdb ? "igdb" : "sgdb")}_key_state'"));
            Assert.Equal(0L, Sql("SELECT COUNT(*) FROM settings WHERE key = 'igdb_token'"));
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

    // A request to each keyed source, as the pass sends one.
    async Task AskBoth()
    {
        await _library.AskIgdbAsync("games", "fields name;", interactive: false);
        await _library.AskAsync(
            OnlineSource.SteamGridDb, keys => Library.SteamGridDbRequest(keys[0], "/grids/steam/570"), interactive: false);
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
