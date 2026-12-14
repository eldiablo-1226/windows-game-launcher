using System.Net;
using System.Text;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// IGDB for Steam games: the pass links each one by its app id and keeps what IGDB has on what it is linked to. IGDB is
// FakeWeb, answering from made-up records; the Steam games are written into the library as a refresh writes them.
public sealed class IgdbTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<(OnlineSource, OnlineFailure)> _failures = []; // every OnlineFailed, of every library opened
    readonly List<IReadOnlyCollection<long>> _dataChanged = []; // every OnlineDataChanged, likewise
    int _changed; // how many times Changed was raised
    Library _library;

    // IGDB, made up: the IGDB games each Steam app id is, and what IGDB has on its games.
    readonly Dictionary<string, long[]> _steam = [];
    readonly Dictionary<long, FakeWeb.Igdb.Game> _igdb = [];

    // Made up, and different in every run, so that a match in a file can only be the key itself.
    readonly string _clientId = $"client{Guid.NewGuid():N}";
    readonly string _secret = $"secret{Guid.NewGuid():N}";

    public IgdbTests()
    {
        _web = new(_time);
        _web.AnswerIgdb(_steam, _igdb);
        _library = Open();
        // IGDB's keys alone: no SteamGridDB key.
        _library.SetKey(OnlineKey.TwitchClientId, _clientId);
        _library.SetKey(OnlineKey.TwitchClientSecret, _secret);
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
        await _time.RunWithClock(_library.Online.Pass);
    }

    // --- AC 18: by app id, never by name.

    [Fact]
    public async Task Steam_games_are_linked_by_app_id_through_external_games_at_most_250_to_a_request_and_never_by_a_search()
    {
        var games = Known(300);

        await Pass();

        var sent = _web.SentTo(OnlineSource.Igdb).Where(request => request.Uri.Host == "api.igdb.com").ToList();
        Assert.Equal(
            ["/v4/external_games", "/v4/games", "/v4/external_games", "/v4/games"],
            sent.Select(request => request.Uri.AbsolutePath));
        var linking = sent.Where(request => request.Uri.AbsolutePath == "/v4/external_games").ToList();
        Assert.Equal(
            $"fields game,uid; where external_game_source = 1 & uid = ({string.Join(",", Enumerable.Range(1, 250).Select(app => $"\"{app}\""))}); limit 500;",
            linking[0].Body);
        Assert.Equal([250, 50], linking.Select(request => FakeWeb.Igdb.AppIds(request.Body!).Length));
        var data = sent.Where(request => request.Uri.AbsolutePath == "/v4/games").ToList();
        Assert.Equal(
            "fields name,summary,first_release_date,genres.name,involved_companies.developer," +
            $"involved_companies.company.name,total_rating_count; where id = ({string.Join(",", Enumerable.Range(1, 250).Select(app => app * 10))}); limit 500;",
            data[0].Body);
        Assert.Equal([250, 50], data.Select(request => FakeWeb.Igdb.Ids(request.Body!).Length));
        Assert.All(sent, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.DoesNotContain("search", request.Body);
            Assert.DoesNotContain("external_games.", request.Body);
        });

        Assert.All(games, game => Assert.Equal(LinkState.Linked, Info(game).Link));
        Assert.Equal(300L, Sql("SELECT COUNT(*) FROM online WHERE link_rule = 'appid' AND igdb_id = CAST(steam_app_id AS INTEGER) * 10"));
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
        Assert.Contains("Online: IGDB linked 300 of 300 Steam game(s) in 4 request(s); 0 have no IGDB record.", Log());
    }

    // --- AC 11: what is kept, and the date as IGDB means it.

    [Theory]
    [InlineData("UTC")]
    [InlineData("Line Islands Standard Time")] // UTC+14
    [InlineData("Dateline Standard Time")] // UTC-12
    [InlineData("West Asia Standard Time")] // UTC+5
    public async Task What_IGDB_has_on_a_linked_game_is_kept_and_its_release_date_reads_as_the_UTC_date_in_any_time_zone(string zone)
    {
        var game = AddSteamGames(_dataFolder, ("220", "Half-Life 2"))[0];
        _steam["220"] = [233];
        _igdb[233] = new(233, "Half-Life 2", Summary: "  Gordon Freeman wakes up.  ",
            Released: new DateTimeOffset(1999, 12, 31, 23, 30, 0, TimeSpan.Zero).ToUnixTimeSeconds(),
            Developers: ["Valve", "Hidden Path"], Publishers: ["Sierra"], Genres: [(31, "Adventure"), (5, "Shooter")],
            Ratings: 900);

        await Pass();
        _time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById(zone));
        var info = Info(game);

        Assert.Equal("Gordon Freeman wakes up.", info.Summary);
        Assert.Equal("Valve, Hidden Path", info.Developer); // the publisher is not a developer
        Assert.Equal(new DateOnly(1999, 12, 31), info.Released);
        Assert.Equal([new Genre(5, "Shooter"), new Genre(31, "Adventure")], info.Genres);
        Assert.Equal(LinkState.Linked, info.Link);
        Assert.Equal("appid|233|220|0", Sql($"SELECT link_rule || '|' || igdb_id || '|' || steam_app_id || '|' || failed_runs FROM online WHERE game_id = {game}"));
        Assert.Equal([new Genre(5, "Shooter"), new Genre(31, "Adventure")], _library.GetGenres());
    }

    // --- C7: several IGDB games for one app id.

    [Fact]
    public async Task Of_several_IGDB_games_for_one_app_id_the_one_with_most_ratings_wins_and_of_those_the_lowest_id()
    {
        var (dota, counter, team) = AddSteamGames(_dataFolder, ("570", "Dota 2"), ("730", "Counter-Strike 2"), ("440", "Team Fortress 2")) switch
        {
            [var a, var b, var c] => (a, b, c),
            _ => throw new InvalidOperationException(),
        };
        _steam["570"] = [13, 11, 12];
        _igdb[11] = new(11, "Dota 2 (beta)", Ratings: 5);
        _igdb[12] = new(12, "Dota 2", Summary: "Twelve", Ratings: 9);
        _igdb[13] = new(13, "Dota 2 Reborn", Summary: "Thirteen", Ratings: 9);
        _steam["730"] = [22, 21]; // 22: IGDB has nothing on it
        _igdb[21] = new(21, "Counter-Strike 2", Summary: "Twenty-one");
        _steam["440"] = [32, 31]; // IGDB has nothing on either

        await Pass();

        Assert.Equal(12L, Sql($"SELECT igdb_id FROM online WHERE game_id = {dota}"));
        Assert.Equal("Twelve", Info(dota).Summary);
        Assert.Equal(21L, Sql($"SELECT igdb_id FROM online WHERE game_id = {counter}"));
        Assert.Equal(31L, Sql($"SELECT igdb_id FROM online WHERE game_id = {team}"));
        KnownOnly(LinkState.Linked, team); // IGDB had nothing on either of its games
    }

    // --- No record, and a fully fetched library (AC 16).

    [Fact]
    public async Task A_Steam_game_IGDB_has_no_record_of_stays_unlinked_and_is_not_asked_about_again()
    {
        var games = Known(2);
        var unknown = AddSteamGames(_dataFolder, ("9999", "Made-up Game"))[0];

        await Pass();
        Reopen();
        var sent = _web.Sent.Count;
        await Pass();

        Assert.Equal(sent, _web.Sent.Count);
        KnownOnly(LinkState.NoMatch, unknown);
        Assert.Equal("none||0", Sql($"SELECT link_rule || '|' || COALESCE(igdb_id, '') || '|' || failed_runs FROM online WHERE game_id = {unknown}"));
        Assert.All(games, game => Assert.Equal(LinkState.Linked, Info(game).Link));
        Assert.Contains("Online: IGDB linked 2 of 3 Steam game(s) in 2 request(s); 1 have no IGDB record.", Log());
    }

    [Fact]
    public async Task A_library_whose_Steam_games_were_all_asked_about_sends_nothing_at_the_next_start()
    {
        Known(3);
        AddSteamGames(_dataFolder, ("9999", "Made-up Game"));
        await Pass();
        Assert.NotEmpty(_web.Sent);

        Reopen();
        var sent = _web.Sent.Count;
        await Pass();
        await Pass();

        Assert.Equal(sent, _web.Sent.Count); // not even a token
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
    }

    // --- AC 4/5: IGDB on its own keys.

    [Fact]
    public async Task IGDB_works_on_its_own_keys_and_sends_nothing_to_SteamGridDB()
    {
        _web.Forbid(OnlineSource.SteamGridDb);
        var games = Known(3);

        await Pass();

        Assert.All(games, game => Assert.Equal(LinkState.Linked, Info(game).Link));
        Assert.Empty(_web.SentTo(OnlineSource.SteamGridDb));
        Assert.Empty(_failures);
    }

    // --- Pacing.

    [Fact]
    public async Task IGDBs_requests_start_at_least_275_ms_apart()
    {
        Known(600);

        await Pass();

        var starts = _web.SentTo(OnlineSource.Igdb).Select(request => request.At).ToList();
        Assert.Equal(7, starts.Count); // a token, then three chunks of two requests
        Assert.All(starts.Zip(starts.Skip(1)), pair =>
            Assert.True(pair.Second - pair.First >= TimeSpan.FromMilliseconds(275), $"{(pair.Second - pair.First).TotalMilliseconds} ms apart"));
    }

    // --- Writes: only for games still there (R3), only under the stamp they were asked under (R2, item 1).

    [Fact]
    public async Task A_game_removed_while_its_chunk_is_asked_about_gets_no_row_and_the_others_are_written()
    {
        var games = Known(3);
        var held = _web.Hold("api.igdb.com", "/v4/external_games");
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived);

        Sql($"DELETE FROM games WHERE id = {games[1]}");
        held.Release(FakeWeb.Igdb.ExternalGames((10, "1"), (20, "2"), (30, "3")));
        await _time.RunWithClock(_library.Online.Pass);

        Assert.Equal(2L, Sql("SELECT COUNT(*) FROM online WHERE link_rule = 'appid'"));
        Assert.Equal(0L, Sql($"SELECT COUNT(*) FROM online WHERE game_id = {games[1]}"));
        Assert.Equal(0L, Sql($"SELECT COUNT(*) FROM game_genres WHERE game_id = {games[1]}"));
        Assert.Equal([games[0], games[2]], _dataChanged.SelectMany(ids => ids).Order());
        Assert.DoesNotContain("a pass failed", Log());
        Assert.Contains("Online: IGDB linked 2 of 3 Steam game(s)", Log());
    }

    [Theory]
    [InlineData("relinked")] // as Link will, by the player
    [InlineData("generation")] // as Refresh data will, on a game not linked yet
    public async Task An_answer_about_a_game_whose_link_stamp_changed_while_it_was_asked_about_is_not_written(string how)
    {
        var games = Known(3);
        var held = _web.Hold("api.igdb.com", "/v4/external_games");
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived);

        // Through the database, as ticket 11's Link and Refresh data will write it, in their own transaction.
        Sql(how == "relinked"
            ? $"INSERT INTO online (game_id, generation, link_rule, igdb_id) VALUES ({games[1]}, 1, 'player', 4242)"
            : $"INSERT INTO online (game_id, generation) VALUES ({games[1]}, 1)");
        held.Release(FakeWeb.Igdb.ExternalGames((10, "1"), (20, "2"), (30, "3")));
        await _time.RunWithClock(_library.Online.Pass);

        Assert.Equal(how == "relinked" ? "player|4242|" : "||",
            Sql($"SELECT COALESCE(link_rule, '') || '|' || COALESCE(igdb_id, '') || '|' || COALESCE(summary, '') FROM online WHERE game_id = {games[1]}"));
        Assert.Empty(Info(games[1]).Genres);
        Assert.Equal("Game 1", Info(games[0]).Summary);
        Assert.Equal("Game 3", Info(games[2]).Summary);
        Assert.Equal([games[0], games[2]], _dataChanged.SelectMany(ids => ids).Order());
        // Not linked by the pass, so still waiting, unless the player linked it; and not asked again in this pass.
        Assert.Equal(how == "relinked" ? 0 : 1, _library.CountPending(OnlineSource.Igdb));
        Assert.Single(_web.Sent, request => request.Uri.AbsolutePath == "/v4/external_games");
    }

    // --- K5, S3: what the pass wrote is told, and costs no library look.

    [Fact]
    public async Task OnlineDataChanged_names_exactly_the_games_written_at_most_100_at_a_time_and_Changed_is_not_raised()
    {
        var games = Known(249);
        var unknown = AddSteamGames(_dataFolder, ("9999", "Made-up Game"))[0];

        await Pass();

        Assert.Equal([100, 100, 50], _dataChanged.Select(ids => ids.Count));
        Assert.Equal([.. games, unknown], _dataChanged.SelectMany(ids => ids).Order());
        Assert.Equal(0, _changed);
    }

    // --- Fetched once: what is stored as "none", and what is never (design, "Fetched-once failure classes").

    [Fact]
    public async Task An_empty_answer_shorter_than_its_limit_is_a_certain_none_stored_at_once_and_never_asked_again()
    {
        var games = AddSteamGames(_dataFolder, ("1", "Game 1"), ("2", "Game 2"), ("3", "Game 3"));

        await Pass(); // IGDB knows none of them: its answer is []

        Assert.All(games, game => Assert.Equal(LinkState.NoMatch, Info(game).Link));
        Assert.Contains("Online: IGDB linked 0 of 3 Steam game(s) in 1 request(s); 3 have no IGDB record.", Log());
        Reopen();
        var sent = _web.Sent.Count;
        await Pass();
        Assert.Equal(sent, _web.Sent.Count);
    }

    [Fact]
    public async Task An_answer_that_may_be_cut_short_is_asked_again_in_halves_and_nothing_of_it_is_stored_as_none()
    {
        var games = Known(250);
        // The first answer is as long as its limit, and names only two of the 250 app ids.
        _web.On("api.igdb.com", "/v4/external_games", async (request, token) =>
        {
            var query = await request.Content!.ReadAsStringAsync(token);
            return FakeWeb.Igdb.AppIds(query).Length == 250
                ? FakeWeb.Igdb.ExternalGames([.. Enumerable.Range(0, 500).Select(at => (900_000L + at, at < 250 ? "1" : "2"))])
                : FakeWeb.Igdb.ExternalGames(_steam, query);
        });

        await Pass();

        Assert.Equal([250, 125, 125], _web.Sent.Where(request => request.Uri.AbsolutePath == "/v4/external_games")
            .Select(request => FakeWeb.Igdb.AppIds(request.Body!).Length));
        Assert.Contains("Online: the IGDB answer for 250 Steam game(s) may be cut short (500 entries); asked again in halves.", Log());
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online WHERE link_rule = 'none'"));
        Assert.All(games, game => Assert.Equal(LinkState.Linked, Info(game).Link));
        Assert.Equal(10L, Sql($"SELECT igdb_id FROM online WHERE game_id = {games[0]}")); // not one of the first answer's
    }

    [Fact]
    public async Task A_single_app_id_at_the_limit_keeps_the_entries_it_got_asked_about_250_at_a_time()
    {
        var game = AddSteamGames(_dataFolder, ("570", "Dota 2"))[0];
        _steam["570"] = [.. Enumerable.Range(1, 500).Select(id => (long)id)];
        _igdb[7] = new(7, "Dota 2", Summary: "Seven", Ratings: 3);
        _igdb[300] = new(300, "Dota 2 Workshop", Ratings: 1);

        await Pass();

        Assert.Equal(7L, Sql($"SELECT igdb_id FROM online WHERE game_id = {game}"));
        Assert.Equal("Seven", Info(game).Summary);
        Assert.Equal([250, 250], _web.Sent.Where(request => request.Uri.AbsolutePath == "/v4/games")
            .Select(request => FakeWeb.Igdb.Ids(request.Body!).Length));
        Assert.DoesNotContain("asked again in halves", Log());
    }

    [Fact]
    public async Task An_answer_over_16_MB_is_halved_until_one_game_is_left_which_stays_pending_while_the_others_are_written()
    {
        var games = Known(250);
        _web.On("api.igdb.com", "/v4/games", async (request, token) =>
        {
            var query = await request.Content!.ReadAsStringAsync(token);
            return FakeWeb.Igdb.Ids(query).Contains(1370) // what IGDB has on Game 137, and on others with it
                ? WebTests.Zeros(WebSource.Cap + 1, saysLength: true)
                : FakeWeb.Igdb.Games(_igdb, query);
        });

        await Pass();

        var large = games[136];
        Assert.Equal(249L, Sql("SELECT COUNT(*) FROM online WHERE link_rule = 'appid' AND summary IS NOT NULL"));
        Assert.Equal("|1", Sql($"SELECT COALESCE(link_rule, '') || '|' || failed_runs FROM online WHERE game_id = {large}"));
        Assert.Single(_web.Sent, request => request.Uri.AbsolutePath == "/v4/games" && FakeWeb.Igdb.Ids(request.Body!) is [1370]);
        Assert.Contains("Online: the IGDB answer for 250 Steam game(s) was over 16 MB; asked again in halves.", Log());
        Assert.Contains("Online: an IGDB answer about \"Game 137\" could not be read (an answer over 16 MB from api.igdb.com " +
            "/v4/games); asked again at the next start, after the others.", Log());
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb)); // skipped for the rest of the run
        Assert.Empty(_failures);
    }

    [Fact]
    public async Task A_game_whose_answer_cannot_be_read_is_skipped_for_the_start_asked_last_at_the_next_and_its_failures_forgotten_on_a_success()
    {
        var known = Known(3);
        var failing = known[0];
        var unreadable = true;
        _web.On("api.igdb.com", "/v4/external_games", async (request, token) =>
        {
            var query = await request.Content!.ReadAsStringAsync(token);
            return unreadable && FakeWeb.Igdb.AppIds(query).Contains("1")
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>not today</html>") }
                : FakeWeb.Igdb.ExternalGames(_steam, query);
        });
        Sql($"INSERT INTO online (game_id, link_rule) VALUES ({known[1]}, 'appid'), ({known[2]}, 'appid')");

        await Pass();
        await Pass(); // again in the same start: it is skipped

        Assert.Single(_web.Sent, request => request.Uri.AbsolutePath == "/v4/external_games");
        Assert.Equal("|1", Sql($"SELECT COALESCE(link_rule, '') || '|' || failed_runs FROM online WHERE game_id = {failing}"));
        Assert.Equal(LinkState.NotAsked, Info(failing).Link);
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
        Assert.Contains("Online: an IGDB answer about \"Game 1\" could not be read (200 from api.igdb.com /v4/external_games); " +
            "asked again at the next start, after the others.", Log());
        Assert.Empty(_failures);

        // At the next start, after games that have not failed, though it came into the library before them.
        unreadable = false;
        var later = Known(5)[3..];
        Reopen();
        Assert.Equal(3, _library.CountPending(OnlineSource.Igdb));
        await Pass();

        Assert.Equal(["4", "5", "1"], FakeWeb.Igdb.AppIds(_web.Sent.Last(request => request.Uri.AbsolutePath == "/v4/external_games").Body!));
        Assert.Equal("appid|0|Game 1", Sql($"SELECT link_rule || '|' || failed_runs || '|' || summary FROM online WHERE game_id = {failing}"));
        Assert.All(later, game => Assert.Equal(LinkState.Linked, Info(game).Link));
    }

    [Fact]
    public async Task A_400_to_every_request_across_10_starts_settles_no_game_and_costs_each_start_at_most_3_requests()
    {
        var games = Known(300);
        // And games added by hand, which IGDB is asked about by name (ticket 06).
        var byHand = Enumerable.Range(1, 20)
            .Select(at => _library.AddManualGame($@"C:\Games\Hand {at}\game.exe", $"Hand {at}").Game!.Id).ToList();
        _web.On("api.igdb.com", "/v4/", FakeWeb.Status(HttpStatusCode.BadRequest));

        for (var start = 1; start <= 10; start++)
        {
            var sent = _web.Sent.Count(request => request.Uri.Host == "api.igdb.com");
            await Pass();
            Assert.InRange(_web.Sent.Count(request => request.Uri.Host == "api.igdb.com") - sent, 1, 3);
            Reopen();
        }

        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online WHERE link_rule IS NOT NULL"));
        Assert.Equal(320, _library.CountPending(OnlineSource.Igdb));
        Assert.Equal(300L, Sql("SELECT COUNT(*) FROM online WHERE failed_runs = 10"));
        Assert.All([.. games, .. byHand], game => Assert.Equal(LinkState.NotAsked, Info(game).Link));
        Assert.Contains("Online: an IGDB answer about 250 Steam game(s) could not be read (400 from api.igdb.com " +
            "/v4/external_games); asked again at the next start, after the others.", Log());
        // Each start searched one game added by hand before the breaker stopped IGDB: a new one each time, since one
        // that failed is asked after the others.
        Assert.Contains("Online: an IGDB answer about \"Hand 1\" could not be read (400 from api.igdb.com /v4/games); " +
            "asked again at the next start, after the others.", Log());
        Assert.Equal(10L, Sql("SELECT COUNT(*) FROM online o JOIN games g ON g.id = o.game_id WHERE g.source = 'Manual' AND o.failed_runs = 1"));
    }

    [Fact]
    public async Task Three_unreadable_answers_in_a_row_stop_IGDB_for_the_run_as_an_error_and_the_log_holds_no_key_or_token()
    {
        Known(800);
        _web.On("api.igdb.com", "/v4/", FakeWeb.Status(HttpStatusCode.UnprocessableEntity));

        await Pass();

        Assert.Equal(3, _web.Sent.Count(request => request.Uri.Host == "api.igdb.com")); // the fourth chunk is not asked
        Assert.Equal([(OnlineSource.Igdb, OnlineFailure.Error)], _failures);
        Assert.Contains("Online: IGDB stopped for this run: 3 answers in a row could not be read (422 from api.igdb.com " +
            "/v4/external_games).", Log());
        Assert.Equal(0, _library.CountPending(OnlineSource.Igdb));
        Assert.Equal(750L, Sql("SELECT COUNT(*) FROM online WHERE failed_runs = 1 AND link_rule IS NULL"));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb)); // not refused

        var logs = Path.Combine(_dataFolder, "logs");
        var token = _web.Sent.First(request => request.Uri.Host == "api.igdb.com").Headers["Authorization"]["Bearer ".Length..];
        Assert.Empty(KeyTests.FilesContaining(logs, _clientId));
        Assert.Empty(KeyTests.FilesContaining(logs, _secret));
        Assert.Empty(KeyTests.FilesContaining(logs, token));

        Reopen();
        Assert.Equal(800, _library.CountPending(OnlineSource.Igdb)); // a new start asks again
    }

    // --- Helpers.

    /// <summary>
    /// Steam games, written into the library as a refresh writes them, with no cover; returns their ids, in order.
    /// </summary>
    internal static List<long> AddSteamGames(string dataFolder, params (string AppId, string Name)[] games)
    {
        using var db = Connection(dataFolder);
        using var transaction = db.BeginTransaction();
        var ids = new List<long>();
        foreach (var (appId, name) in games)
        {
            using var command = db.CreateCommand();
            command.CommandText =
                "INSERT INTO games (source, source_key, name, install_folder) VALUES ('Steam', $key, $name, $folder) RETURNING id";
            command.Parameters.AddWithValue("$key", appId);
            command.Parameters.AddWithValue("$name", name);
            command.Parameters.AddWithValue("$folder", $@"C:\Steam\steamapps\common\app{appId}");
            ids.Add((long)command.ExecuteScalar()!);
        }
        transaction.Commit();
        return ids;
    }

    // Steam games 1 to count, by app ids "1" to "count", each the IGDB game whose id is ten times its app id, which
    // IGDB has a summary and a genre of. Those already in the library are not added again.
    List<long> Known(int count)
    {
        var have = (long)Sql("SELECT COUNT(*) FROM games WHERE source = 'Steam'")!;
        for (var app = 1; app <= count; app++)
        {
            _steam[$"{app}"] = [app * 10L];
            _igdb[app * 10L] = new(app * 10L, $"Game {app}", Summary: $"Game {app}", Genres: [(5, "Shooter")], Ratings: app);
        }
        AddSteamGames(_dataFolder, [.. Enumerable.Range((int)have + 1, count - (int)have).Select(app => ($"{app}", $"Game {app}"))]);
        return
        [
            .. Enumerable.Range(1, count).Select(app =>
                (long)Sql($"SELECT id FROM games WHERE source = 'Steam' AND source_key = '{app}'")!),
        ];
    }

    // Nothing is known of the game but how it is linked.
    void KnownOnly(LinkState link, long game)
    {
        var info = Info(game);
        Assert.Equal(new GameInfo(null, null, null, info.Genres, link), info);
        Assert.Empty(info.Genres);
    }

    GameInfo Info(long game) =>
        _library.GetInfo(_library.GetGames(includeNotInstalled: true).Single(each => each.Id == game));

    static SqliteConnection Connection(string dataFolder)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataFolder, "library.db"),
            Pooling = false,
        }.ToString());
        db.Open();
        return db;
    }

    object? Sql(string sql)
    {
        using var db = Connection(_dataFolder);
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
