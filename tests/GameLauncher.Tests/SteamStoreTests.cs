using System.Net;
using System.Web;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// The Steam store's descriptions of Steam games: what a page that asks for one sends, what is kept of the answer, and
// what one that cannot be used costs. The store is FakeWeb, and what it says is made up; Steam is a made-up folder.
// Closing the library while the store is asked is in PassTests.
public sealed class SteamStoreTests : IDisposable
{
    const string Host = "store.steampowered.com";
    const string Details = "/api/appdetails";

    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<Uri> _pictures = []; // every address Steam's picture CDN was asked for; it never has the picture
    readonly List<(OnlineSource, OnlineFailure)> _failures = []; // every OnlineFailed, of every library opened
    readonly List<IReadOnlyCollection<long>> _dataChanged = []; // every OnlineDataChanged, likewise
    int _changed; // how many times Changed was raised
    Library _library;

    readonly Game _portal, _halfLife; // Steam games, 620 and 220

    public SteamStoreTests()
    {
        _web = new(_time);
        StoreWorks();
        _library = Open();
        RawgTests.AddSteamGames(Data, ("620", "Portal 2"), ("220", "Half-Life 2"));
        (_portal, _halfLife) = (The("Portal 2"), The("Half-Life 2"));
    }

    string Steam => Path.Combine(_root, "Steam");
    string Data => Path.Combine(_root, "data");

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    Library Open()
    {
        var library = Library.Open(Data, time: _time, steamFolder: Steam, fetchCover: address =>
        {
            lock (_pictures) _pictures.Add(address);
            throw new HttpRequestException("Not found.", null, HttpStatusCode.NotFound);
        }, web: _web);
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

    // From now on the store has a text for every app in every language: "620 in russian".
    void StoreWorks() => _web.On(Host, Details, (request, _) =>
    {
        var asked = HttpUtility.ParseQueryString(request.RequestUri!.Query);
        return Task.FromResult(FakeWeb.Store.AppDetails(asked["appids"]!, $"{asked["appids"]} in {asked["l"]}"));
    });

    // As a game's page asks.
    Task<string?> Ask(Game game, StoreLanguage language) =>
        _time.RunWithClock(_library.GetSteamDescriptionAsync(game, language), step: 250);

    // --- Asked once, and kept (AC 12, AC 16).

    [Fact]
    public async Task A_description_is_asked_for_once_in_each_language_with_the_app_id_and_the_language_alone_and_then_kept()
    {
        // At each event, what another connection sees is stored, and whether the library's lock is held.
        var told = new List<(object? Stored, bool Held)>();
        _library.OnlineDataChanged += _ =>
            told.Add((Sql("SELECT COUNT(*) FROM steam_descriptions"), _library._gate.IsHeldByCurrentThread));

        Assert.Equal("620 in russian", await Ask(_portal, StoreLanguage.Russian));
        Assert.Equal("620 in english", await Ask(_portal, StoreLanguage.English));

        Assert.Equal(
            [
                "https://store.steampowered.com/api/appdetails?appids=620&l=russian",
                "https://store.steampowered.com/api/appdetails?appids=620&l=english",
            ],
            _web.Sent.Select(request => request.Uri.AbsoluteUri));
        Assert.All(_web.Sent, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Empty(request.Headers); // no cookie, and nothing that names the launcher or the player
            Assert.Null(request.Body);
        });
        string[] kept = [$"{_portal.Id}|english|620 in english", $"{_portal.Id}|russian|620 in russian"];
        Assert.Equal(kept, Stored());
        Assert.Equal([[_portal.Id], [_portal.Id]], _dataChanged);
        Assert.Equal([(1L, false), (2L, false)], told);
        Assert.Equal(0, _changed); // no tile shows any of it
        Assert.Contains("Online: Steam store description of \"Portal 2\" (russian): kept.", Log());
        Assert.Contains("Online: Steam store description of \"Portal 2\" (english): kept.", Log());

        // From now on it is read from the library, also from one opened again.
        _web.Forbid(OnlineSource.SteamStore);
        Assert.Equal("620 in russian", await Ask(_portal, StoreLanguage.Russian));
        Reopen();
        Assert.Equal("620 in russian", await Ask(_portal, StoreLanguage.Russian));
        Assert.Equal("620 in english", await Ask(_portal, StoreLanguage.English));
        Assert.Equal(2, _web.Sent.Count);
        Assert.Equal(2, _dataChanged.Count);
        Assert.Equal(kept, Stored());
    }

    [Theory]
    [InlineData("Say &quot;cheese&quot; &amp; run&#33; It&#39;s 3 &lt; 4.", "Say \"cheese\" & run! It's 3 < 4.")]
    [InlineData("<strong>Two</strong> robots, <a href=\"https://example.com/?a>b\">one</a> door", "Two robots, one door")]
    [InlineData("A lamp.<br>A key.<br />A door.", "A lamp.\nA key.\nA door.")]
    [InlineData("  Find \r\n the\tlamp ", "Find the lamp")]
    public async Task A_description_is_kept_as_plain_text(string said, string text)
    {
        _web.On(Host, Details, () => FakeWeb.Store.AppDetails("620", said));

        Assert.Equal(text, await Ask(_portal, StoreLanguage.English));

        Assert.Equal([$"{_portal.Id}|english|{text}"], Stored());
    }

    [Theory]
    [InlineData(null)] // an app the store does not know: "success" is false
    [InlineData("")]
    [InlineData(" \r\n ")]
    [InlineData("<p><br></p>&nbsp;")]
    public async Task That_the_store_has_no_description_is_kept_too_and_it_is_never_asked_for_again(string? said)
    {
        _web.On(Host, Details, () => FakeWeb.Store.AppDetails("620", said));

        Assert.Equal("", await Ask(_portal, StoreLanguage.English));

        Assert.Equal([$"{_portal.Id}|english|"], Stored());
        Assert.Equal([_portal.Id], Assert.Single(_dataChanged));
        Assert.Contains("Online: Steam store description of \"Portal 2\" (english): the store has none.", Log());

        StoreWorks();
        Assert.Equal("", await Ask(_portal, StoreLanguage.English));
        Reopen();
        Assert.Equal("", await Ask(_portal, StoreLanguage.English));
        Assert.Single(_web.Sent);
        // In the other language it was not asked for yet.
        Assert.Equal("620 in russian", await Ask(_portal, StoreLanguage.Russian));
    }

    [Fact]
    public async Task Calls_at_the_same_time_share_one_request_for_each_language_and_the_two_start_1_5_s_apart()
    {
        var held = _web.Hold(Host, Details);
        var russian = Pages(StoreLanguage.Russian);
        await held.Arrived;
        russian.AddRange(Pages(StoreLanguage.Russian)); // some more while the request is on its way
        var english = Pages(StoreLanguage.English);
        held.Release(FakeWeb.Store.AppDetails("620", "620 in russian"));

        Assert.All(await _time.RunWithClock(Task.WhenAll(russian)), text => Assert.Equal("620 in russian", text));
        Assert.All(await _time.RunWithClock(Task.WhenAll(english)), text => Assert.Equal("620 in english", text));

        Assert.Equal(2, _web.Sent.Count);
        Assert.True(_web.Sent[1].At - _web.Sent[0].At >= TimeSpan.FromSeconds(1.5));
        Assert.Equal(2, _dataChanged.Count);

        List<Task<string?>> Pages(StoreLanguage language) =>
            [.. Enumerable.Range(0, 8).Select(_ => _library.GetSteamDescriptionAsync(_portal, language))];
    }

    // --- A store that is not to be asked any more in this run (N6).

    [Theory]
    [InlineData(403, 1)]
    [InlineData(429, 3)] // waited out twice
    public async Task A_store_that_answers_403_or_goes_on_answering_429_is_asked_nothing_more_in_this_run_and_no_key_is_refused(
        int status, int requests)
    {
        Assert.Equal("220 in english", await Ask(_halfLife, StoreLanguage.English)); // before that
        _web.On(Host, Details, FakeWeb.Status((HttpStatusCode)status));

        Assert.Null(await Ask(_portal, StoreLanguage.Russian));
        Assert.Null(await Ask(_portal, StoreLanguage.Russian));
        Assert.Null(await Ask(_portal, StoreLanguage.English));
        Assert.Null(await Ask(_halfLife, StoreLanguage.Russian));
        Assert.Equal("220 in english", await Ask(_halfLife, StoreLanguage.English)); // what is kept stays

        Assert.Equal(1 + requests, _web.Sent.Count);
        Assert.Empty(_failures);
        Assert.Equal([_halfLife.Id], Assert.Single(_dataChanged));
        Assert.Equal([$"{_halfLife.Id}|english|220 in english"], Stored());
        // Beside the line of what is kept one more, the stop's: it says nothing of a key, and nothing of the games.
        var lines = Log().Split(Environment.NewLine).Where(line => line.Contains("Online: ")).ToList();
        Assert.Equal(2, lines.Count);
        Assert.EndsWith(
            $"Online: the Steam store stopped for this run: it asked for fewer requests ({status} from " +
            "store.steampowered.com /api/appdetails).", lines[1]);
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM settings")); // where the state of a key is kept

        // The next start asks again.
        StoreWorks();
        Reopen();
        Assert.Equal("620 in russian", await Ask(_portal, StoreLanguage.Russian));
    }

    // --- A failure is the page's alone, and only logged (C12).

    [Theory]
    [InlineData("400", "400 from")]
    [InlineData("404", "404 from")]
    [InlineData("500", "500 from")]
    [InlineData("503", "503 from")]
    [InlineData("302", "302 from")]
    [InlineData("too late", "no answer in time from")]
    [InlineData("unreachable", "no connection to")]
    [InlineData("too large", "an answer over 16 MB from")]
    public async Task A_request_that_fails_costs_that_description_alone_until_the_next_start_and_no_one_is_told(string how, string told) =>
        await CostsThatDescriptionAlone(
            how switch
            {
                "too late" => FakeWeb.TimesOut,
                "unreachable" => FakeWeb.Unreachable,
                "too large" => (_, _) => Task.FromResult(WebTests.Zeros(WebSource.Cap + 1, saysLength: true)),
                _ => FakeWeb.Status((HttpStatusCode)int.Parse(how)),
            },
            told);

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>Busy</body></html>")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"220":{"success":true,"data":{"short_description":"Of another game."}}}""")]
    [InlineData("""{"620":null}""")]
    [InlineData("""{"620":{}}""")]
    [InlineData("""{"620":{"success":null}}""")]
    [InlineData("""{"620":{"success":"false"}}""")]
    [InlineData("""{"620":{"success":true}}""")]
    [InlineData("""{"620":{"success":true,"data":[]}}""")]
    [InlineData("""{"620":{"success":true,"data":{"name":"Portal 2"}}}""")]
    [InlineData("""{"620":{"success":true,"data":{"short_description":null}}}""")]
    [InlineData("""{"620":{"success":true,"data":{"short_description":7}}}""")]
    [InlineData("""{"620":{"success":true,"data":{"short_description":"Half a smile: \ud83d"}}}""")]
    [InlineData("""{"620":{"success":true,"data":{"short_description":"Cut sho""")]
    public async Task An_answer_that_cannot_be_read_costs_the_same_and_is_never_taken_for_there_being_no_description(string answer) =>
        await CostsThatDescriptionAlone((_, _) => Task.FromResult(FakeWeb.Text(answer)), "200 from");

    async Task CostsThatDescriptionAlone(FakeWeb.Answer answer, string told)
    {
        _web.On(Host, Details, answer);

        Assert.Null(await Ask(_portal, StoreLanguage.Russian));
        StoreWorks();
        Assert.Null(await Ask(_portal, StoreLanguage.Russian));

        Assert.Single(_web.Sent);
        Assert.Empty(Stored());
        Assert.Empty(_dataChanged);
        var line = Assert.Single(Log().Split(Environment.NewLine), line => line.Contains("Online: "));
        Assert.EndsWith(
            "Online: Steam store description of \"Portal 2\" (russian): could not be had; it is not asked for again until the " +
            $"launcher is next started ({told} store.steampowered.com /api/appdetails).", line);

        // Any other is asked for all the same.
        Assert.Equal("620 in english", await Ask(_portal, StoreLanguage.English));
        Assert.Equal("220 in russian", await Ask(_halfLife, StoreLanguage.Russian));
        Assert.Empty(_failures);

        Reopen();
        Assert.Equal("620 in russian", await Ask(_portal, StoreLanguage.Russian));
        Assert.Equal(4, _web.Sent.Count);
    }

    [Fact]
    public async Task A_description_that_cannot_be_written_is_a_failure_like_any_other()
    {
        Sql("CREATE TRIGGER full BEFORE INSERT ON steam_descriptions BEGIN SELECT RAISE(ABORT, 'the disk is full'); END");

        Assert.Null(await Ask(_portal, StoreLanguage.English));
        Sql("DROP TRIGGER full");
        Assert.Null(await Ask(_portal, StoreLanguage.English));

        Assert.Single(_web.Sent);
        Assert.Empty(_dataChanged);
        Assert.Contains("\"Portal 2\" (english): could not be had; it is not asked for again until", Log());
        Assert.Contains("the disk is full", Log());

        Reopen();
        Assert.Equal("620 in english", await Ask(_portal, StoreLanguage.English));
    }

    [Fact]
    public async Task Nothing_makes_it_throw_not_a_page_that_fails_at_the_news_nor_a_library_that_cannot_be_read()
    {
        _library.OnlineDataChanged += _ => throw new InvalidOperationException("This page is broken.");

        Assert.Null(await Ask(_portal, StoreLanguage.English));
        Assert.Contains("Online: the Steam store description of \"Portal 2\" could not be looked for: System.Invalid", Log());
        Assert.Equal("620 in english", await Ask(_portal, StoreLanguage.English)); // it was kept before that

        Sql("DROP TABLE steam_descriptions");
        Assert.Null(await Ask(_halfLife, StoreLanguage.English));
        Assert.Contains("Online: the Steam store description of \"Half-Life 2\" could not be looked for: Microsoft.Data", Log());
        Assert.Single(_web.Sent);
    }

    // --- Which games, and which hosts.

    [Fact]
    public async Task A_game_added_by_hand_is_never_asked_about()
    {
        var doom = _library.AddManualGame(@"C:\Games\Doom\doom.exe", "Doom").Game!;
        var log = Log();

        Assert.Null(await Ask(doom, StoreLanguage.English));
        Assert.Null(await Ask(doom, StoreLanguage.Russian));

        Assert.Empty(_web.Sent);
        Assert.Empty(Stored());
        Assert.Equal(log, Log());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_game_that_left_the_library_while_it_was_asked_about_gets_no_row_nor_does_another_that_has_its_id_now(bool another)
    {
        var held = _web.Hold(Host, Details);
        var asked = _library.GetSteamDescriptionAsync(_portal, StoreLanguage.English);
        await held.Arrived;

        Sql($"DELETE FROM games WHERE id = {_portal.Id}");
        if (another)
        {
            Sql("INSERT INTO games (id, source, source_key, name, install_folder) " +
                $"VALUES ({_portal.Id}, 'Steam', '570', 'Dota 2', 'C:\\Dota')");
        }
        held.Release(FakeWeb.Store.AppDetails("620", "620 in english"));

        Assert.Null(await _time.RunWithClock(asked));
        Assert.Empty(Stored());
        Assert.Empty(_dataChanged);
        Assert.DoesNotContain("Online: ", Log());
        if (another) Assert.Equal("570 in english", await Ask(The("Dota 2"), StoreLanguage.English));
    }

    [Fact]
    public async Task Without_keys_the_store_and_Steams_picture_CDN_are_all_that_is_ever_asked()
    {
        // A Steam that has lost the covers of its games, and a game added by hand.
        SteamTests.WriteLibraryFoldersOf(Steam, Steam);
        SteamTests.WriteManifest(Steam, 620, "Portal 2");
        SteamTests.WriteManifest(Steam, 220, "Half-Life 2");
        _library.AddManualGame(@"C:\Games\Doom\doom.exe", "Doom");

        _library.StartOnlineSources();
        Assert.Equal([new RefreshResult("Steam", null)], await _library.Refresh());
        await SteamTests.Eventually(() => _library.Online.CoversSettled("Steam") && _library.Online.Pass.IsCompleted);
        foreach (var game in _library.GetGames())
        {
            _library.GetInfo(game);
            Assert.Null(await _time.RunWithClock(_library.GetHeroAsync(game)));
            Assert.Equal(
                game.Name switch { "Portal 2" => "620 in english", "Half-Life 2" => "220 in english", _ => null },
                await Ask(game, StoreLanguage.English));
        }

        Assert.Equal([Host, Host], _web.Sent.Select(request => request.Uri.Host)); // once for each Steam game
        lock (_pictures)
        {
            Assert.Equal(["shared.steamstatic.com"], _pictures.Select(address => address.Host).Distinct());
        }
    }

    // --- Helpers.

    Game The(string name) => _library.GetGames().Single(game => game.Name == name);

    // Every description kept: the game's id, the language and the text, joined by "|".
    List<string> Stored()
    {
        using var db = Connection();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT game_id || '|' || language || '|' || text FROM steam_descriptions ORDER BY game_id, language";
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read()) rows.Add(reader.GetString(0));
        return rows;
    }

    object? Sql(string sql)
    {
        using var db = Connection();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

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

    // Every log so far; empty when nothing was logged yet. The library may be writing a line at this very moment.
    string Log()
    {
        var logs = Path.Combine(Data, "logs");
        return !Directory.Exists(logs) ? "" : string.Concat(Directory.GetFiles(logs).Select(file =>
        {
            using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            return reader.ReadToEnd();
        }));
    }
}
