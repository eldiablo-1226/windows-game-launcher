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
    readonly string _clientId = $"client{Guid.NewGuid():N}";
    readonly string _secret = $"secret{Guid.NewGuid():N}";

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

    void SaveAllKeys()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _library.SetKey(OnlineKey.TwitchClientId, _clientId);
        _library.SetKey(OnlineKey.TwitchClientSecret, _secret);
    }

    // --- At rest.

    [Fact]
    public void Saved_keys_are_in_no_file_of_the_data_folder_in_UTF8_or_UTF16_while_the_library_is_open_or_after()
    {
        // What the library writes is found where it is: a name, in the database's own files. So the scan reads them.
        var marker = $"Marker {Guid.NewGuid():N}";
        _library.AddManualGame(@"C:\Games\Hollow\hollow.exe", marker);

        SaveAllKeys();

        Assert.Contains(FilesContaining(_dataFolder, marker), file => file.StartsWith("library.db", StringComparison.Ordinal));
        AssertNowhere();
        Reopen(); // the write-ahead log is folded into the database by then
        _library.Dispose();
        Assert.Contains(FilesContaining(_dataFolder, marker), file => file == "library.db");
        AssertNowhere();
        // What the log says instead.
        var log = string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(File.ReadAllText));
        Assert.Contains("Setting: the SteamGridDB key was saved.", log);
        Assert.Contains("Setting: the Twitch Client ID was saved.", log);
        Assert.Contains("Setting: the Twitch Client Secret was saved.", log);

        void AssertNowhere()
        {
            Assert.Empty(FilesContaining(_dataFolder, _sgdbKey));
            Assert.Empty(FilesContaining(_dataFolder, _clientId));
            Assert.Empty(FilesContaining(_dataFolder, _secret));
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
        SaveAllKeys();
        var stored = (string)Sql("SELECT value FROM settings WHERE key = 'twitch_secret'")!;
        var blob = Convert.FromBase64String(stored);
        blob[^5] ^= 0x5A;
        var damaged = damage switch
        {
            "flipped" => Convert.ToBase64String(blob),
            "not base64" => "%% not a blob %%",
            "empty" => "",
            _ => stored[..(stored.Length / 2)],
        };
        Sql($"UPDATE settings SET value = '{damaged}' WHERE key = 'twitch_secret'");

        Assert.Equal(KeyState.Unreadable, _library.GetKeyState(OnlineSource.Igdb));
        Assert.True(_library.HasKey(OnlineKey.TwitchClientSecret)); // saved still, only not readable
        Assert.Null(_library.ReadKey(OnlineKey.TwitchClientSecret));
        // The other source, and the other half of IGDB's keys, are not touched by it.
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Equal(_clientId, _library.ReadKey(OnlineKey.TwitchClientId));

        _library.SetKey(OnlineKey.TwitchClientSecret, _secret);

        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
        Assert.Equal(_secret, _library.ReadKey(OnlineKey.TwitchClientSecret));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_value_removes_the_key(string? value)
    {
        SaveAllKeys();

        _library.SetKey(OnlineKey.SteamGridDb, value);

        Assert.False(_library.HasKey(OnlineKey.SteamGridDb));
        Assert.Null(_library.ReadKey(OnlineKey.SteamGridDb));
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM settings WHERE key = 'sgdb_key'"));
        Assert.Equal("Missing", Sql("SELECT value FROM settings WHERE key = 'sgdb_key_state'"));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
    }

    [Fact]
    public void IGDB_is_missing_its_key_until_both_Twitch_keys_are_saved_and_again_once_either_is_removed()
    {
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.Igdb));

        _library.SetKey(OnlineKey.TwitchClientId, _clientId);
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.Igdb));
        _library.SetKey(OnlineKey.TwitchClientSecret, _secret);
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.SteamGridDb)); // each source on its own key

        _library.SetKey(OnlineKey.TwitchClientId, null);
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.Igdb));
        Assert.True(_library.HasKey(OnlineKey.TwitchClientSecret));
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

    // --- The IGDB token (R10).

    [Theory]
    [InlineData(OnlineKey.TwitchClientId, true)]
    [InlineData(OnlineKey.TwitchClientId, false)]
    [InlineData(OnlineKey.TwitchClientSecret, true)]
    [InlineData(OnlineKey.TwitchClientSecret, false)]
    public void Setting_or_removing_either_Twitch_key_drops_the_IGDB_token_and_its_expiry(OnlineKey key, bool set)
    {
        SaveAllKeys();
        var token = $"token{Guid.NewGuid():N}";
        StoreToken(token);

        _library.SetKey(key, set ? $"other{Guid.NewGuid():N}" : null);

        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM settings WHERE key IN ('igdb_token', 'igdb_token_expires')"));
        var log = string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(File.ReadAllText));
        Assert.Contains("; the IGDB token was dropped.", log);
        Assert.Empty(FilesContaining(_dataFolder, token));
    }

    [Fact]
    public void The_SteamGridDB_key_leaves_the_IGDB_token_alone()
    {
        SaveAllKeys();
        StoreToken($"token{Guid.NewGuid():N}");

        _library.SetKey(OnlineKey.SteamGridDb, $"other{Guid.NewGuid():N}");
        _library.SetKey(OnlineKey.SteamGridDb, null);

        Assert.Equal(2L, Sql("SELECT COUNT(*) FROM settings WHERE key IN ('igdb_token', 'igdb_token_expires')"));
    }

    // --- Checks (AC 2): one request each, and the state it found kept beside the key.

    const string HeroCheck = "/api/v2/heroes/steam/220";

    [Fact]
    public async Task A_SteamGridDB_key_is_checked_with_one_request_for_hero_art_with_the_filters_and_the_key_alone()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _web.On("www.steamgriddb.com", HeroCheck, () => FakeWeb.Sgdb.Heroes(
            new("https://cdn2.steamgriddb.com/hero/a.png", 1920, 620),
            new("https://cdn2.steamgriddb.com/hero/b.png", 3840, 1240),
            new("https://cdn2.steamgriddb.com/hero/c.jpg", 1920, 620, Mime: "image/jpeg")));

        Assert.Equal(KeyState.Working, await _library.CheckKeyAsync(OnlineSource.SteamGridDb));

        var sent = Assert.Single(_web.Sent);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal(
            "https://www.steamgriddb.com/api/v2/heroes/steam/220?dimensions=1920x620,3840x1240&types=static&nsfw=false" +
            "&humor=false&epilepsy=false&mimes=image/png,image/jpeg", sent.Uri.AbsoluteUri);
        Assert.Equal(["Authorization"], sent.Headers.Keys);
        Assert.Equal($"Bearer {_sgdbKey}", sent.Headers["Authorization"]);
        Assert.Null(sent.Body);
        Assert.Equal(KeyState.Working, _library.GetKeyState(OnlineSource.SteamGridDb));
        Reopen();
        Assert.Equal(KeyState.Working, _library.GetKeyState(OnlineSource.SteamGridDb));
        // What the answer named, counted; its addresses are not given (N18).
        Assert.Contains(
            "Setting: the SteamGridDB key was saved; check: Working (heroes of 220 on cdn2.steamgriddb.com: 1920x620 ×2, " +
            "3840x1240 ×1).", Log());
        Assert.DoesNotContain("hero/a.png", Log());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, KeyState.Refused)]
    [InlineData(HttpStatusCode.Forbidden, KeyState.Refused)]
    [InlineData(HttpStatusCode.InternalServerError, KeyState.CouldNotCheck)]
    [InlineData(HttpStatusCode.NotFound, KeyState.CouldNotCheck)]
    public async Task A_SteamGridDB_key_answered_otherwise_is_refused_or_could_not_be_checked_and_the_log_says_by_what(
        HttpStatusCode status, KeyState state)
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _web.On("www.steamgriddb.com", HeroCheck, FakeWeb.Status(status));

        Assert.Equal(state, await _library.CheckKeyAsync(OnlineSource.SteamGridDb));

        Assert.Single(_web.Sent);
        Assert.Equal(state, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Contains(
            $"Setting: the SteamGridDB key was saved; check: {state} ({(int)status} from www.steamgriddb.com {HeroCheck}).", Log());
        Assert.Empty(_failures); // Settings shows a check's outcome; it is no notice
    }

    [Fact]
    public async Task A_SteamGridDB_key_with_no_answer_within_20_s_could_not_be_checked()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        var held = _web.Hold("www.steamgriddb.com", HeroCheck); // never answered
        var check = _library.CheckKeyAsync(OnlineSource.SteamGridDb);
        await held.Arrived;

        _time.Advance(TimeSpan.FromSeconds(20) - TimeSpan.FromMilliseconds(1));
        await Task.Delay(50);
        Assert.False(check.IsCompleted);
        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(KeyState.CouldNotCheck, await check.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(KeyState.CouldNotCheck, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Contains(
            $"Setting: the SteamGridDB key was saved; check: CouldNotCheck (no answer in time from www.steamgriddb.com {HeroCheck}).",
            Log());
    }

    [Fact]
    public async Task The_Twitch_keys_are_checked_with_one_form_POST_for_a_token_which_is_kept_encrypted()
    {
        SaveTwitchKeys();
        var token = $"token{Guid.NewGuid():N}";
        _web.On("id.twitch.tv", "/oauth2/token", () => FakeWeb.Twitch.Token(token, expiresIn: 5_184_000));

        Assert.Equal(KeyState.Working, await _library.CheckKeyAsync(OnlineSource.Igdb));

        var sent = Assert.Single(_web.Sent);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://id.twitch.tv/oauth2/token", sent.Uri.AbsoluteUri); // the secret is not in the address
        Assert.Empty(sent.Headers);
        Assert.Equal("application/x-www-form-urlencoded", sent.ContentType);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["client_id"] = _clientId,
                ["client_secret"] = _secret,
                ["grant_type"] = "client_credentials",
            },
            Form(sent.Body));
        Assert.Equal(KeyState.Working, _library.GetKeyState(OnlineSource.Igdb));
        // Kept as the keys are, with when it lapses.
        Assert.Equal(token, Secrets.Unprotect((string)Sql("SELECT value FROM settings WHERE key = 'igdb_token'")!));
        Assert.Equal(
            $"{(_time.GetUtcNow() + TimeSpan.FromDays(60)).ToUnixTimeSeconds()}",
            Sql("SELECT value FROM settings WHERE key = 'igdb_token_expires'"));
        Assert.Empty(FilesContaining(_dataFolder, token));
        Assert.Contains(
            "Setting: the Twitch keys were saved; check: Working (200 from id.twitch.tv /oauth2/token; the token lives 60 day(s)).",
            Log());
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, KeyState.Refused)] // a Client ID Twitch does not know
    [InlineData(HttpStatusCode.Forbidden, KeyState.Refused)] // a secret that does not go with it
    [InlineData(HttpStatusCode.InternalServerError, KeyState.CouldNotCheck)]
    [InlineData(HttpStatusCode.ServiceUnavailable, KeyState.CouldNotCheck)]
    public async Task The_Twitch_keys_answered_otherwise_are_refused_or_could_not_be_checked_and_the_log_says_by_what(
        HttpStatusCode status, KeyState state)
    {
        SaveTwitchKeys();
        _web.On("id.twitch.tv", "/oauth2/token", FakeWeb.Status(status));

        Assert.Equal(state, await _library.CheckKeyAsync(OnlineSource.Igdb));

        Assert.Single(_web.Sent);
        Assert.Equal(state, _library.GetKeyState(OnlineSource.Igdb));
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM settings WHERE key = 'igdb_token'"));
        Assert.Contains($"Setting: the Twitch keys were saved; check: {state} ({(int)status} from id.twitch.tv /oauth2/token).", Log());
        Assert.Empty(_failures);
    }

    [Fact]
    public async Task A_key_that_is_missing_is_not_checked_and_nothing_is_sent()
    {
        _web.Forbid(OnlineSource.SteamGridDb);
        _web.Forbid(OnlineSource.Igdb);
        _web.Forbid(OnlineSource.SteamStore);
        _library.SetKey(OnlineKey.TwitchClientId, _clientId); // half of what IGDB needs

        Assert.Equal(KeyState.Missing, await _library.CheckKeyAsync(OnlineSource.SteamGridDb));
        Assert.Equal(KeyState.Missing, await _library.CheckKeyAsync(OnlineSource.Igdb));
        Assert.Equal(KeyState.Missing, await _library.CheckKeyAsync(OnlineSource.SteamStore)); // it has no key

        Assert.Empty(_web.Sent);
        Assert.Contains("Setting: the Twitch keys were not checked: Missing; nothing was sent.", Log());
    }

    // --- Key generations (R10): what was sent under a key that has since been saved again sets nothing.

    [Fact]
    public async Task A_check_answered_after_the_key_was_saved_again_is_not_kept_and_the_new_key_stays_unchecked()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        var held = _web.Hold("www.steamgriddb.com", HeroCheck);
        var check = _library.CheckKeyAsync(OnlineSource.SteamGridDb);
        await held.Arrived;

        _library.SetKey(OnlineKey.SteamGridDb, $"new{Guid.NewGuid():N}");
        held.Release(new(HttpStatusCode.Unauthorized));

        Assert.Equal(KeyState.Unchecked, await check);
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Empty(_failures);
        Assert.Contains(
            "Setting: the check of the SteamGridDB key is not kept: a key was saved while it waited " +
            $"(401 from www.steamgriddb.com {HeroCheck}).", Log());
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
    public async Task A_refusal_of_a_token_asked_for_under_the_old_Twitch_secret_leaves_the_new_one_unchecked_and_tells_no_one()
    {
        SaveTwitchKeys();
        var held = _web.Hold("id.twitch.tv", "/oauth2/token");
        var asked = AskIgdb();
        await held.Arrived;

        _library.SetKey(OnlineKey.TwitchClientSecret, $"new{Guid.NewGuid():N}");
        held.Release(new(HttpStatusCode.Forbidden));

        Assert.Equal(403, (await asked).Status);
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
        Assert.False(_library.Online.IsStopped(OnlineSource.Igdb));
        Assert.Empty(_failures);
        Assert.DoesNotContain("api.igdb.com", _web.Sent.Select(sent => sent.Uri.Host));
    }

    // --- C10: a refused or unreadable key is sent nothing until a key is saved again.

    [Theory]
    [InlineData(OnlineSource.SteamGridDb, KeyState.Refused)]
    [InlineData(OnlineSource.SteamGridDb, KeyState.Unreadable)]
    [InlineData(OnlineSource.Igdb, KeyState.Refused)]
    [InlineData(OnlineSource.Igdb, KeyState.Unreadable)]
    public async Task A_refused_or_unreadable_source_is_sent_nothing_at_the_next_start(OnlineSource source, KeyState state)
    {
        SaveAllKeys();
        _library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");
        if (state == KeyState.Refused) Sql($"UPDATE settings SET value = 'Refused' WHERE key = '{StateRow(source)}'");
        else Sql($"UPDATE settings SET value = 'AAAA' WHERE key = '{(source == OnlineSource.Igdb ? "twitch_secret" : "sgdb_key")}'");
        Reopen();
        _web.Forbid(source);

        _library.StartOnlineSources();
        await _library.Online.Pass;

        Assert.Equal(state, _library.GetKeyState(source));
        Assert.False(_library.IsUsable(source));
        Assert.Equal(0, _library.CountPending(source));
        Assert.Equal(state, await _library.CheckKeyAsync(source));
        Assert.Equal(WebResult.NotSent, (await (source == OnlineSource.Igdb ? AskIgdb() : AskSteamGridDb())).Result);
        Assert.Empty(_web.SentTo(source));
        Assert.Empty(_failures);
        // The other source is not held back by it.
        Assert.True(_library.IsUsable(source == OnlineSource.Igdb ? OnlineSource.SteamGridDb : OnlineSource.Igdb));
    }

    // --- The Twitch token, which IGDB's requests carry.

    [Fact]
    public async Task IGDB_asks_Twitch_for_a_token_once_and_reuses_it_also_after_a_reopen_until_a_day_before_it_lapses()
    {
        SaveTwitchKeys();
        var tokens = 0;
        _web.On("id.twitch.tv", "/oauth2/token", () => FakeWeb.Twitch.Token($"token{++tokens}", expiresIn: 10 * 86_400));
        _web.On("api.igdb.com", "/v4/", () => FakeWeb.Json(Array.Empty<object>()));

        await _time.RunWithClock(AskIgdb());
        await _time.RunWithClock(AskIgdb());
        Reopen();
        await _time.RunWithClock(AskIgdb());
        _time.Advance(TimeSpan.FromDays(9) + TimeSpan.FromSeconds(1)); // less than a day left
        await _time.RunWithClock(AskIgdb());

        Assert.Equal(
            ["id.twitch.tv", "api.igdb.com", "api.igdb.com", "api.igdb.com", "id.twitch.tv", "api.igdb.com"],
            _web.Sent.Select(sent => sent.Uri.Host));
        var games = _web.Sent.Where(sent => sent.Uri.Host == "api.igdb.com").ToList();
        Assert.All(games, sent =>
        {
            Assert.Equal(HttpMethod.Post, sent.Method);
            Assert.Equal("https://api.igdb.com/v4/games", sent.Uri.AbsoluteUri);
            Assert.Equal(["Authorization", "Client-ID"], sent.Headers.Keys.Order());
            Assert.Equal(_clientId, sent.Headers["Client-ID"]);
            Assert.Equal("fields name; where id = 7351;", sent.Body);
        });
        Assert.Equal(["Bearer token1", "Bearer token1", "Bearer token1", "Bearer token2"], games.Select(sent => sent.Headers["Authorization"]));
    }

    [Fact]
    public async Task A_401_from_IGDB_gets_one_new_token_and_one_more_try()
    {
        SaveTwitchKeys();
        var tokens = 0;
        _web.On("id.twitch.tv", "/oauth2/token", () => FakeWeb.Twitch.Token($"token{++tokens}"));
        var tries = 0;
        _web.On("api.igdb.com", "/v4/", () => ++tries == 1 ? new(HttpStatusCode.Unauthorized) : FakeWeb.Json(Array.Empty<object>()));

        Assert.Equal(WebResult.Ok, (await _time.RunWithClock(AskIgdb())).Result);

        Assert.Equal(["id.twitch.tv", "api.igdb.com", "id.twitch.tv", "api.igdb.com"], _web.Sent.Select(sent => sent.Uri.Host));
        Assert.Equal("Bearer token2", _web.Sent[3].Headers["Authorization"]);
        Assert.Equal("token2", Secrets.Unprotect((string)Sql("SELECT value FROM settings WHERE key = 'igdb_token'")!));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
        Assert.Empty(_failures);
    }

    [Fact]
    public async Task A_second_401_from_IGDB_with_a_new_token_refuses_the_keys()
    {
        SaveTwitchKeys();
        _web.On("id.twitch.tv", "/oauth2/token", () => FakeWeb.Twitch.Token($"token{Guid.NewGuid():N}"));
        _web.On("api.igdb.com", "/v4/", FakeWeb.Status(HttpStatusCode.Unauthorized));

        Assert.Equal(401, (await _time.RunWithClock(AskIgdb())).Status);

        Assert.Equal(4, _web.Sent.Count);
        Assert.Equal(KeyState.Refused, _library.GetKeyState(OnlineSource.Igdb));
        Assert.Equal([(OnlineSource.Igdb, OnlineFailure.KeyRefused)], _failures);
        Assert.Contains("Online: IGDB stopped for this run: the key was refused (401 from api.igdb.com /v4/games).", Log());
        Assert.Equal(WebResult.NotSent, (await AskIgdb()).Result);
        Assert.Equal(4, _web.Sent.Count);
    }

    // --- AC 3: nothing secret in the log, or anywhere else in the data folder.

    [Fact]
    public async Task No_key_secret_or_token_is_in_any_file_of_the_data_folder_the_logs_included_after_checks_and_failures()
    {
        SaveAllKeys();
        var token = $"token{Guid.NewGuid():N}";
        _web.On("id.twitch.tv", "/oauth2/token", () => FakeWeb.Twitch.Token(token));
        _web.On("www.steamgriddb.com", HeroCheck, () => FakeWeb.Sgdb.Heroes(
            new FakeWeb.Sgdb.Picture("https://cdn2.steamgriddb.com/hero/a.png", 1920, 620)));
        await _library.CheckKeyAsync(OnlineSource.SteamGridDb);
        await _library.CheckKeyAsync(OnlineSource.Igdb);
        _web.On("api.igdb.com", "/v4/", FakeWeb.Status(HttpStatusCode.Unauthorized)); // a new token, then refused
        await _time.RunWithClock(AskIgdb());
        _web.On("www.steamgriddb.com", "/api/v2/grids/", FakeWeb.TimesOut);
        await _time.RunWithClock(AskSteamGridDb());
        Reopen();
        _library.Dispose();

        var log = Log();
        Assert.Contains("the SteamGridDB key was saved; check: Working", log);
        Assert.Contains("the Twitch keys were saved; check: Working", log);
        Assert.Contains("IGDB stopped for this run", log);
        Assert.Contains("SteamGridDB stopped for this run: it did not answer in time", log);
        Assert.Empty(FilesContaining(_dataFolder, _sgdbKey));
        Assert.Empty(FilesContaining(_dataFolder, _clientId));
        Assert.Empty(FilesContaining(_dataFolder, _secret));
        Assert.Empty(FilesContaining(_dataFolder, token));
    }

    // A request of SteamGridDB's, as the pass sends one.
    Task<WebAnswer> AskSteamGridDb() => _library.AskAsync(
        OnlineSource.SteamGridDb, keys => Library.SteamGridDbRequest(keys[0], "/grids/steam/570"), interactive: false);

    // A request of IGDB's, as the pass sends one.
    Task<WebAnswer> AskIgdb() => _library.AskIgdbAsync("games", "fields name; where id = 7351;", interactive: false);

    void SaveTwitchKeys()
    {
        _library.SetKey(OnlineKey.TwitchClientId, _clientId);
        _library.SetKey(OnlineKey.TwitchClientSecret, _secret);
    }

    static string StateRow(OnlineSource source) => source == OnlineSource.Igdb ? "igdb_key_state" : "sgdb_key_state";

    // A form body, by name.
    static Dictionary<string, string> Form(string? body) => body!.Split('&')
        .Select(pair => pair.Split('='))
        .ToDictionary(pair => WebUtility.UrlDecode(pair[0]), pair => WebUtility.UrlDecode(pair[1]));

    // Every log so far. The library may be writing a line at this very moment.
    string Log() => string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(file =>
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }));

    // As the token is kept once the launcher asks Twitch for one: encrypted as the keys are, its expiry plain.
    void StoreToken(string token) => Sql(
        $"""
        INSERT INTO settings (key, value) VALUES ('igdb_token', '{Secrets.Protect(token)}'), ('igdb_token_expires', '4102444800')
        """);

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
