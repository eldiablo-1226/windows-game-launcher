using System.Net;
using System.Text;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// The keys the player brings for the online sources, as the library keeps them: encrypted by Windows for the
// player's account, in rows of the settings table. Checking one sends one request, here to a stand-in for the network.
public sealed class KeyTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<(OnlineSource, OnlineFailure)> _failures = []; // every OnlineFailed, of every library opened
    Library _library;

    // Made up, and different in every run, so that a match in a file can only be the key itself.
    readonly string _sgdbKey = $"sgdb{Guid.NewGuid():N}";
    readonly string _rawgKey = $"rawg{Guid.NewGuid():N}";

    public KeyTests()
    {
        _web = new(_time);
        _library = Open();
    }

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_dataFolder, recursive: true);
    }

    string LibraryFile => Path.Combine(_dataFolder, "library.db");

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

    void SaveBothKeys()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
    }

    // --- At rest.

    [Fact]
    public void Saved_keys_are_in_no_file_of_the_data_folder_in_UTF8_or_UTF16_while_the_library_is_open_or_after()
    {
        // What the library writes is found where it is: a name, in the database's own files. So the scan reads them.
        var marker = $"Marker {Guid.NewGuid():N}";
        _library.AddManualGame(@"C:\Games\Hollow\hollow.exe", marker);

        SaveBothKeys();

        Assert.Contains(FilesContaining(_dataFolder, marker), file => file.StartsWith("library.db", StringComparison.Ordinal));
        AssertNowhere();
        Reopen(); // the write-ahead log is folded into the database by then
        _library.Dispose();
        Assert.Contains(FilesContaining(_dataFolder, marker), file => file == "library.db");
        AssertNowhere();
        // What the log says instead.
        var log = string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(File.ReadAllText));
        Assert.Contains("Setting: the SteamGridDB key was saved.", log);
        Assert.Contains("Setting: the RAWG key was saved.", log);

        void AssertNowhere()
        {
            Assert.Empty(FilesContaining(_dataFolder, _sgdbKey));
            Assert.Empty(FilesContaining(_dataFolder, _rawgKey));
        }
    }

    // --- DPAPI.

    [Theory]
    [InlineData("")]
    [InlineData("ключ-")] // not only ASCII
    public void A_saved_key_reads_back_as_it_was_typed_without_the_spaces_around_it_also_after_a_reopen(string prefix)
    {
        var key = prefix + _sgdbKey;

        _library.SetKey(OnlineKey.SteamGridDb, $"  {key}\t\r\n");

        Assert.Equal(key, _library.ReadKey(OnlineKey.SteamGridDb));
        Assert.True(_library.HasKey(OnlineKey.SteamGridDb));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
        // What is stored is a blob of Windows', as base64, and not the key in any form.
        var stored = (string)Sql("SELECT value FROM settings WHERE key = 'sgdb_key'")!;
        Assert.DoesNotContain(key, stored);
        Assert.True(Convert.FromBase64String(stored).AsSpan().IndexOf(Encoding.UTF8.GetBytes(key)) < 0);
        Reopen();
        Assert.Equal(key, _library.ReadKey(OnlineKey.SteamGridDb));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
    }

    [Theory]
    [InlineData("flipped")] // a byte of the blob changed: Windows' own check of it fails
    [InlineData("not base64")]
    [InlineData("empty")]
    [InlineData("cut short")]
    public void A_damaged_key_reads_as_unreadable_and_nothing_throws_until_a_key_is_saved_again(string damage)
    {
        SaveBothKeys();
        var stored = (string)Sql("SELECT value FROM settings WHERE key = 'rawg_key'")!;
        var blob = Convert.FromBase64String(stored);
        blob[^5] ^= 0x5A;
        var damaged = damage switch
        {
            "flipped" => Convert.ToBase64String(blob),
            "not base64" => "%% not a blob %%",
            "empty" => "",
            _ => stored[..(stored.Length / 2)],
        };
        Sql($"UPDATE settings SET value = '{damaged}' WHERE key = 'rawg_key'");

        Assert.Equal(KeyState.Unreadable, _library.GetKeyState(OnlineSource.Rawg));
        Assert.True(_library.HasKey(OnlineKey.Rawg)); // saved still, only not readable
        Assert.Null(_library.ReadKey(OnlineKey.Rawg));
        // The other source is not touched by it.
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));

        _library.SetKey(OnlineKey.Rawg, _rawgKey);

        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Rawg));
        Assert.Equal(_rawgKey, _library.ReadKey(OnlineKey.Rawg));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_value_removes_the_key(string? value)
    {
        SaveBothKeys();

        _library.SetKey(OnlineKey.SteamGridDb, value);

        Assert.False(_library.HasKey(OnlineKey.SteamGridDb));
        Assert.Null(_library.ReadKey(OnlineKey.SteamGridDb));
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM settings WHERE key = 'sgdb_key'"));
        Assert.Equal("Missing", Sql("SELECT value FROM settings WHERE key = 'sgdb_key_state'"));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Rawg)); // each source on its own key
    }

    [Fact]
    public void Saving_a_key_again_makes_it_unchecked_whatever_the_last_check_found()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        Sql("UPDATE settings SET value = 'Refused' WHERE key = 'sgdb_key_state'"); // as a check will write it
        Assert.Equal(KeyState.Refused, _library.GetKeyState(OnlineSource.SteamGridDb));

        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);

        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
    }

    // --- Checks (AC 2): one request each, and the state it found kept beside the key.

    // SteamGridDB's is a search for a name made up for it: this, and a number.
    const string SgdbCheck = "/api/v2/search/autocomplete/key%20check%20";

    [Fact]
    public async Task A_SteamGridDB_key_is_checked_with_one_search_for_a_made_up_name_and_the_key_alone()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _web.On("www.steamgriddb.com", SgdbCheck, () => FakeWeb.Sgdb.Search());

        Assert.Equal(KeyState.Working, await _library.CheckKeyAsync(OnlineSource.SteamGridDb));

        var sent = Assert.Single(_web.Sent);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Matches($"^https://www.steamgriddb.com{SgdbCheck}[0-9]+$", sent.Uri.AbsoluteUri);
        Assert.Equal(["Authorization"], sent.Headers.Keys);
        Assert.Equal($"Bearer {_sgdbKey}", sent.Headers["Authorization"]);
        Assert.Null(sent.Body);
        Assert.Equal(KeyState.Working, _library.GetKeyState(OnlineSource.SteamGridDb));
        Reopen();
        Assert.Equal(KeyState.Working, _library.GetKeyState(OnlineSource.SteamGridDb));
    }

    // Cloudflare, which stands before SteamGridDB, gave one key's answer to another for three hours after (2026-12-15).
    [Fact]
    public async Task No_two_checks_of_SteamGridDB_keys_ask_for_one_address()
    {
        _web.On("www.steamgriddb.com", SgdbCheck, () => FakeWeb.Sgdb.Search());

        foreach (var key in new[] { _sgdbKey, "x", "x" })
        {
            _library.SetKey(OnlineKey.SteamGridDb, key);
            await _time.RunWithClock(_library.CheckKeyAsync(OnlineSource.SteamGridDb));
        }

        Assert.Equal(3, _web.Sent.Count);
        Assert.Equal(3, _web.Sent.Select(sent => sent.Uri).Distinct().Count());
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, KeyState.Working)] // whatever it says: here, no list of games at all
    [InlineData(HttpStatusCode.NotFound, KeyState.Working)] // no game has the name
    [InlineData(HttpStatusCode.Unauthorized, KeyState.Refused)]
    [InlineData(HttpStatusCode.Forbidden, KeyState.Refused)]
    [InlineData(HttpStatusCode.BadRequest, KeyState.CouldNotCheck)]
    [InlineData(HttpStatusCode.InternalServerError, KeyState.CouldNotCheck)]
    public async Task The_status_of_the_answer_says_what_a_SteamGridDB_key_is_worth_and_the_log_names_it(
        HttpStatusCode status, KeyState state)
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _web.On("www.steamgriddb.com", SgdbCheck, FakeWeb.Status(status));

        Assert.Equal(state, await _library.CheckKeyAsync(OnlineSource.SteamGridDb));

        var sent = Assert.Single(_web.Sent);
        Assert.Equal(state, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Contains(
            $"Setting: the SteamGridDB key was saved; check: {state} " +
            $"({(int)status} from www.steamgriddb.com {sent.Uri.AbsolutePath}).", Log());
        Assert.Empty(_failures); // Settings shows a check's outcome; it is no notice
    }

    [Fact]
    public async Task A_SteamGridDB_key_with_no_answer_within_20_s_could_not_be_checked()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        var held = _web.Hold("www.steamgriddb.com", SgdbCheck); // never answered
        var check = _library.CheckKeyAsync(OnlineSource.SteamGridDb);
        await held.Arrived;

        _time.Advance(TimeSpan.FromSeconds(20) - TimeSpan.FromMilliseconds(1));
        await Task.Delay(50);
        Assert.False(check.IsCompleted);
        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(KeyState.CouldNotCheck, await check.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(KeyState.CouldNotCheck, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Contains(
            "Setting: the SteamGridDB key was saved; check: CouldNotCheck " +
            $"(no answer in time from www.steamgriddb.com {_web.Sent[0].Uri.AbsolutePath}).", Log());
    }

    [Fact]
    public async Task A_RAWG_key_is_checked_with_one_request_for_its_genres_with_the_key_in_the_address_and_the_log_names_each()
    {
        _library.SetKey(OnlineKey.Rawg, $"{_rawgKey}&#+ж");
        _web.On("api.rawg.io", "/api/genres", FakeWeb.Rawg.Genres);

        Assert.Equal(KeyState.Working, await _library.CheckKeyAsync(OnlineSource.Rawg));

        var sent = Assert.Single(_web.Sent);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal($"https://api.rawg.io/api/genres?key={_rawgKey}%26%23%2B%D0%B6", sent.Uri.AbsoluteUri);
        Assert.Empty(sent.Headers);
        Assert.Null(sent.Body);
        Assert.Equal(KeyState.Working, _library.GetKeyState(OnlineSource.Rawg));
        Reopen();
        Assert.Equal(KeyState.Working, _library.GetKeyState(OnlineSource.Rawg));
        // Every genre RAWG has, by which the names the interface has for them are checked.
        Assert.Contains(
            "Setting: the RAWG key was saved; check: Working (19 genres: 1 Racing, 2 Shooter, 3 Adventure, 4 Action, " +
            "5 RPG, 6 Fighting, 7 Puzzle, 10 Strategy, 11 Arcade, 14 Simulation, 15 Sports, 17 Card, 19 Family, " +
            "28 Board games, 34 Educational, 40 Casual, 51 Indie, 59 Massively multiplayer, 83 Platformer).", Log());
    }

    [Theory]
    [InlineData("""{"results":[]}""")]
    [InlineData("<html>not today</html>")]
    public async Task A_RAWG_key_is_working_whatever_its_200_says_and_the_log_says_that_it_has_no_genres(string body)
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _web.On("api.rawg.io", "/api/genres", () => FakeWeb.Text(body));

        Assert.Equal(KeyState.Working, await _library.CheckKeyAsync(OnlineSource.Rawg));

        Assert.Contains("Setting: the RAWG key was saved; check: Working (its answer has no genres that could be read).", Log());
    }

    [Theory]
    [InlineData(401, "The API key is not found", KeyState.Refused)]
    [InlineData(401, "The key parameter is not provided", KeyState.Refused)]
    [InlineData(401, "The monthly limit is reached", KeyState.CouldNotCheck)] // made up: RAWG documents no such answer
    [InlineData(403, "The API key is not found", KeyState.CouldNotCheck)]
    [InlineData(404, "Not found", KeyState.CouldNotCheck)]
    [InlineData(503, "Not today", KeyState.CouldNotCheck)]
    public async Task A_RAWG_key_is_refused_by_a_401_that_names_it_and_could_not_be_checked_by_anything_else(
        int status, string error, KeyState state)
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _web.On("api.rawg.io", "/api/genres", () => FakeWeb.Rawg.Error((HttpStatusCode)status, error));

        Assert.Equal(state, await _library.CheckKeyAsync(OnlineSource.Rawg));

        Assert.Single(_web.Sent);
        Assert.Equal(state, _library.GetKeyState(OnlineSource.Rawg));
        var why = status is 401 or 403 && state != KeyState.Refused ? ", which does not say that the key is wrong" : "";
        Assert.Contains($"Setting: the RAWG key was saved; check: {state} ({status} from api.rawg.io /api/genres{why}).", Log());
        Assert.Empty(_failures); // Settings shows a check's outcome; it is no notice
    }

    [Fact]
    public async Task A_key_that_is_missing_is_not_checked_and_nothing_is_sent()
    {
        foreach (var source in Enum.GetValues<OnlineSource>()) _web.Forbid(source);

        Assert.Equal(KeyState.Missing, await _library.CheckKeyAsync(OnlineSource.SteamGridDb));
        Assert.Equal(KeyState.Missing, await _library.CheckKeyAsync(OnlineSource.Rawg));
        Assert.Equal(KeyState.Missing, await _library.CheckKeyAsync(OnlineSource.SteamStore)); // it has no key

        Assert.Empty(_web.Sent);
        Assert.Contains("Setting: the RAWG key was not checked: Missing; nothing was sent.", Log());
    }

    // --- Key generations (R10): what was sent under a key that has since been saved again sets nothing.

    [Fact]
    public async Task A_check_answered_after_the_key_was_saved_again_is_not_kept_and_the_new_key_stays_unchecked()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        var held = _web.Hold("www.steamgriddb.com", SgdbCheck);
        var check = _library.CheckKeyAsync(OnlineSource.SteamGridDb);
        await held.Arrived;

        _library.SetKey(OnlineKey.SteamGridDb, $"new{Guid.NewGuid():N}");
        held.Release(new(HttpStatusCode.Unauthorized));

        Assert.Equal(KeyState.Unchecked, await check);
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Empty(_failures);
        Assert.Contains(
            "Setting: the check of the SteamGridDB key is not kept: a key was saved while it waited " +
            $"(401 from www.steamgriddb.com {_web.Sent[0].Uri.AbsolutePath}).", Log());
    }

    [Fact]
    public async Task A_401_to_a_request_sent_under_the_old_SteamGridDB_key_leaves_the_new_key_unchecked_and_tells_no_one()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        var held = _web.Hold("www.steamgriddb.com", "/api/v2/grids/");
        var asked = AskSteamGridDb();
        await held.Arrived;

        _library.SetKey(OnlineKey.SteamGridDb, $"new{Guid.NewGuid():N}");
        held.Release(new(HttpStatusCode.Unauthorized));

        Assert.Equal(401, (await asked).Status);
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.False(_library.Online.IsStopped(OnlineSource.SteamGridDb));
        Assert.Empty(_failures);

        // The new key's own 401 is a refusal: kept, told once, and nothing more is sent.
        _web.On("www.steamgriddb.com", "/api/v2/grids/", FakeWeb.Status(HttpStatusCode.Unauthorized));
        Assert.Equal(401, (await _time.RunWithClock(AskSteamGridDb())).Status);
        Assert.Equal(WebResult.NotSent, (await AskSteamGridDb()).Result);
        Assert.Equal(2, _web.Sent.Count);
        Assert.Equal(KeyState.Refused, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Equal([(OnlineSource.SteamGridDb, OnlineFailure.KeyRefused)], _failures);
        Assert.Contains(
            "Online: SteamGridDB stopped for this run: the key was refused (401 from www.steamgriddb.com " +
            "/api/v2/grids/steam/570).", Log());
    }

    [Fact]
    public async Task A_401_to_a_request_sent_under_the_old_RAWG_key_leaves_the_new_key_unchecked_and_tells_no_one()
    {
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        var held = _web.Hold("api.rawg.io", "/api/games");
        var asked = AskRawg();
        await held.Arrived;

        _library.SetKey(OnlineKey.Rawg, $"new{Guid.NewGuid():N}");
        held.Release(FakeWeb.Rawg.Error(HttpStatusCode.Unauthorized, "The API key is not found"));

        Assert.Equal(401, (await asked).Status);
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Rawg));
        Assert.False(_library.Online.IsStopped(OnlineSource.Rawg));
        Assert.Empty(_failures);
    }

    // --- C10: a refused or unreadable key is sent nothing until a key is saved again.

    [Theory]
    [InlineData(OnlineSource.SteamGridDb, KeyState.Refused)]
    [InlineData(OnlineSource.SteamGridDb, KeyState.Unreadable)]
    [InlineData(OnlineSource.Rawg, KeyState.Refused)]
    [InlineData(OnlineSource.Rawg, KeyState.Unreadable)]
    public async Task A_refused_or_unreadable_source_is_sent_nothing_at_the_next_start(OnlineSource source, KeyState state)
    {
        SaveBothKeys();
        _library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");
        var row = source == OnlineSource.Rawg ? "rawg_key" : "sgdb_key";
        Sql(state == KeyState.Refused
            ? $"UPDATE settings SET value = 'Refused' WHERE key = '{row}_state'"
            : $"UPDATE settings SET value = 'AAAA' WHERE key = '{row}'");
        Reopen();
        _web.Forbid(source);

        _library.StartOnlineSources();
        await _time.RunWithClock(_library.Online.Pass); // the other source may be asked

        Assert.Equal(state, _library.GetKeyState(source));
        Assert.False(_library.IsUsable(source));
        Assert.Equal(0, _library.CountPending(source));
        Assert.Equal(state, await _library.CheckKeyAsync(source));
        Assert.Equal(WebResult.NotSent, (await (source == OnlineSource.Rawg ? AskRawg() : AskSteamGridDb())).Result);
        Assert.Empty(_web.SentTo(source));
        Assert.Empty(_failures);
        // The other source is not held back by it.
        Assert.True(_library.IsUsable(source == OnlineSource.Rawg ? OnlineSource.SteamGridDb : OnlineSource.Rawg));
    }

    // --- AC 3: neither key in the log, or anywhere else in the data folder.

    [Fact]
    public async Task Neither_key_is_in_any_file_of_the_data_folder_the_logs_included_after_checks_a_pass_and_every_failure()
    {
        // A key that is one text as it is typed and another in an address; what is between its signs is in both.
        var middle = Guid.NewGuid().ToString("N");
        var rawgKey = $"rawg+{middle}&ключ=";
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _library.SetKey(OnlineKey.Rawg, rawgKey);
        _web.On("www.steamgriddb.com", SgdbCheck, () => FakeWeb.Sgdb.Search());
        _web.AnswerRawg(new Dictionary<string, FakeWeb.Rawg.Record[]> { ["Doom"] = [new(2454, "DOOM (2016)", Description: "Hell.")] });
        Assert.Equal(KeyState.Working, await _library.CheckKeyAsync(OnlineSource.SteamGridDb));
        Assert.Equal(KeyState.Working, await _library.CheckKeyAsync(OnlineSource.Rawg));

        // A pass: a game linked, one whose answer is cut short behind the link to its next page, and one answered with
        // a 400 that repeats what was asked.
        _web.On("api.rawg.io", "/api/games", (request, _) => Task.FromResult(
            FakeWeb.Rawg.SearchTerm(request.RequestUri!) switch
            {
                "Doom" => FakeWeb.Rawg.Search(request.RequestUri!, new FakeWeb.Rawg.Record(2454, "DOOM (2016)")),
                "Quake" => FakeWeb.Text($$"""{"count":9,"next":"{{request.RequestUri!.AbsoluteUri}}&page=2","results":[{"id":"""),
                "Portal" => FakeWeb.Rawg.Error(HttpStatusCode.BadRequest, $"Bad request: {rawgKey} {request.RequestUri}"),
                _ => FakeWeb.Rawg.Game(new(2454, "DOOM (2016)", Description: "Hell.")),
            }));
        Add("Doom", "Quake", "Portal");
        _library.StartOnlineSources();
        await _time.RunWithClock(_library.Online.Pass);
        // Then each failure that stops RAWG, a new start each time: the next search is answered with it.
        await Start(FakeWeb.TimesOut);
        await Start((request, _) => throw new HttpRequestException($"No connection to {request.RequestUri}"));
        await Start((request, _) => Task.FromResult(FakeWeb.Rawg.Error(HttpStatusCode.Unauthorized, $"Not now: {request.RequestUri}")));
        await Start((_, _) => Task.FromResult(FakeWeb.Rawg.Error(HttpStatusCode.Unauthorized, "The API key is not found")));
        _web.On("www.steamgriddb.com", "/api/v2/grids/", FakeWeb.Status(HttpStatusCode.Unauthorized));
        await _time.RunWithClock(AskSteamGridDb());
        Reopen();
        _library.Dispose();

        // All of it happened, and the log says so.
        var log = Log();
        Assert.Contains("the SteamGridDB key was saved; check: Working", log);
        Assert.Contains("the RAWG key was saved; check: Working (19 genres", log);
        Assert.Contains("\"Doom\" linked to RAWG 2454", log);
        Assert.Contains("a RAWG answer about \"Quake\" could not be read (200 from api.rawg.io /api/games)", log);
        Assert.Contains("a RAWG answer about \"Portal\" could not be read (400 from api.rawg.io /api/games)", log);
        Assert.Contains("RAWG stopped for this run: it did not answer in time (no answer in time from api.rawg.io /api/games).", log);
        Assert.Contains("RAWG stopped for this run: it could not be reached (no connection to api.rawg.io /api/games).", log);
        Assert.Contains("RAWG stopped for this run: it asked for fewer requests (401 from api.rawg.io /api/games, which", log);
        Assert.Contains("RAWG stopped for this run: the key was refused (401 from api.rawg.io /api/games).", log);
        Assert.Contains("SteamGridDB stopped for this run: the key was refused", log);
        // And neither key is anywhere: as it was typed, as an address has it, or in part.
        Assert.Equal(KeyState.Refused.ToString(), Sql("SELECT value FROM settings WHERE key = 'rawg_key_state'"));
        Assert.All(
            [_sgdbKey, rawgKey, Uri.EscapeDataString(rawgKey), middle, "api.rawg.io/api/games?"],
            text => Assert.Empty(FilesContaining(_dataFolder, text)));

        void Add(params string[] names)
        {
            foreach (var name in names) _library.AddManualGame($@"C:\Games\{name}\game.exe", name);
        }

        async Task Start(FakeWeb.Answer answer)
        {
            Reopen();
            _web.On("api.rawg.io", "/api/games", answer);
            _library.StartOnlineSources();
            await _time.RunWithClock(_library.Online.Pass);
        }
    }

    // A request of SteamGridDB's, as the pass sends one.
    Task<WebAnswer> AskSteamGridDb() => _library.AskAsync(
        OnlineSource.SteamGridDb, key => SteamGridDb.Request(key, "/grids/steam/570"), interactive: false);

    // A request of RAWG's, as the pass sends one.
    Task<WebAnswer> AskRawg() =>
        _library.AskAsync(OnlineSource.Rawg, key => Rawg.SearchRequest(key, "Doom"), interactive: false);

    // Every log so far. The library may be writing a line at this very moment.
    string Log() => string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(file =>
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }));

    object? Sql(string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = LibraryFile, Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    /// <summary>
    /// The files under <paramref name="folder"/> whose bytes hold <paramref name="text"/> in UTF-8 or in UTF-16LE, by
    /// their paths relative to it. A file the library has open is read all the same.
    /// </summary>
    internal static List<string> FilesContaining(string folder, string text)
    {
        byte[][] forms = [Encoding.UTF8.GetBytes(text), Encoding.Unicode.GetBytes(text)];
        return
        [
            .. Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Where(file =>
                {
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var bytes = new MemoryStream();
                    stream.CopyTo(bytes);
                    return forms.Any(form => bytes.GetBuffer().AsSpan(0, (int)bytes.Length).IndexOf(form) >= 0);
                })
                .Select(file => Path.GetRelativePath(folder, file)),
        ];
    }
}
