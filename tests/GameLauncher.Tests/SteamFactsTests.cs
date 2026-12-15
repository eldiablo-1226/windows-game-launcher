using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;
using Pair = (string Key, object Value);

namespace GameLauncher.Tests;

// What Steam's own files say of its games, which every refresh takes over: their genres, developers and days of
// release (C14, D8). Steam is a made-up folder tree, as in SteamTests, and its app cache is written by
// SteamTests.WriteAppCacheOf. There is no key, and no cover ever arrives.
public sealed class SteamFactsTests : IDisposable
{
    const int Portal = 620, HalfLife = 220, Dota = 570;

    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<Uri> _coversAsked = [];
    readonly List<string> _events = []; // every Changed and OnlineDataChanged, in their order
    readonly List<IReadOnlyCollection<long>> _written = []; // the ids of every OnlineDataChanged
    readonly Library _library;

    public SteamFactsTests()
    {
        _web = new(_time);
        SteamTests.WriteLibraryFoldersOf(Steam, Steam);
        _library = Library.Open(DataFolder, time: _time, steamFolder: Steam, web: _web, fetchCover: address =>
        {
            lock (_coversAsked) _coversAsked.Add(address);
            return new TaskCompletionSource<byte[]>().Task;
        });
        _library.Changed += () =>
        {
            lock (_events) _events.Add("Changed");
        };
        _library.OnlineDataChanged += ids =>
        {
            lock (_events) _events.Add("OnlineDataChanged");
            lock (_written) _written.Add(ids);
        };
    }

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    string Steam => Path.Combine(_root, "Steam");

    string DataFolder => Path.Combine(_root, "data");

    // --- AC 18: with no key, no request and no link.

    [Fact]
    public async Task With_no_key_and_every_host_failing_a_refresh_gives_Steam_games_their_genres_developer_and_day_of_release()
    {
        foreach (var source in Enum.GetValues<OnlineSource>()) _web.Forbid(source);
        Install((Portal, "Portal 2"), (HalfLife, "Half-Life 2"), (Dota, "Dota 2"));
        AppCache(
            App(Portal, Genres(1, 25), Companies(("developer", "Valve"), ("publisher", "Valve"))),
            App(HalfLife, Genres(1), Companies(("developer", "Valve")), At("steam_release_date", "2004-11-16T08:00:00Z")),
            App(Dota)); // of which the file says nothing

        _library.StartOnlineSources(); // as the launcher does
        await Refresh();

        // All there once the refresh says it is done.
        Assert.Equal(("Valve", null, "3 4"), Known("Portal 2"));
        Assert.Equal(("Valve", new DateOnly(2004, 11, 16), "4"), Known("Half-Life 2"));
        Assert.Equal((null, null, ""), Known("Dota 2"));
        Assert.Equal([new Genre(3, "Adventure"), new Genre(4, "Action")], _library.GetGenres());
        Assert.Equal(["Half-Life 2", "Portal 2"], _library.GetGames(genre: 4).Select(game => game.Name));
        Assert.Empty(_web.Sent);
        // First the games show. What no tile shows comes after, and is no reason for another look at the library.
        Assert.Equal(["Changed", "OnlineDataChanged"], _events);
        Assert.Equal(new[] { Id("Portal 2"), Id("Half-Life 2") }.Order(), Assert.Single(_written).Order());
    }

    // --- The map (C16): Steam's genres as RAWG has them, and nothing else that Steam calls a genre.

    [Theory]
    [InlineData(1, 4, "Action")]
    [InlineData(2, 10, "Strategy")]
    [InlineData(3, 5, "RPG")]
    [InlineData(4, 40, "Casual")]
    [InlineData(9, 1, "Racing")]
    [InlineData(18, 15, "Sports")]
    [InlineData(23, 51, "Indie")]
    [InlineData(25, 3, "Adventure")]
    [InlineData(28, 14, "Simulation")]
    [InlineData(29, 59, "Massively Multiplayer")]
    public async Task A_genre_of_Steams_is_kept_as_RAWG_has_it(int steam, long id, string name)
    {
        Install((Portal, "Portal 2"));
        AppCache(App(Portal, Genres(steam)));

        await Refresh();

        Assert.Equal([new Genre(id, name)], _library.GetInfo(The("Portal 2")).Genres);
    }

    [Theory]
    [InlineData(37)] // free to play
    [InlineData(70)] // early access
    [InlineData(59)] // web publishing, where RAWG has massively multiplayer
    [InlineData(51)] // animation and modelling, where RAWG has indie
    [InlineData(5)] // none of Steam's that is known, where RAWG has RPG
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Anything_else_among_Steams_genres_leaves_nothing(int steam)
    {
        Install((Portal, "Portal 2"), (HalfLife, "Half-Life 2"));
        AppCache(App(Portal, Genres(steam, 1)), App(HalfLife, Genres(steam)));

        await Refresh();

        Assert.Equal((null, null, "4"), Known("Portal 2"));
        Assert.Equal((null, null, ""), Known("Half-Life 2"));
        Assert.Equal([new Genre(4, "Action")], _library.GetGenres());
    }

    // --- The developer, the day, and what stands between them in the file.

    [Fact]
    public async Task The_developers_are_the_companies_associated_as_such_in_their_order_else_the_extended_one_else_none()
    {
        (string Name, Pair[] Common, Pair[] Extended, string? Developer)[] cases =
        [
            ("Several", [Companies(("publisher", "Aspyr"), ("developer", "Valve"), ("franchise", "Portal"), ("developer", "Hidden Path"))],
                [("developer", "Someone else")], "Valve, Hidden Path"),
            ("The same twice", [Companies(("developer", "Valve"), ("developer", " Valve "))], [], "Valve"),
            ("The name first", [Block("associations", Block("0", ("name", "Valve"), ("type", "developer")))], [], "Valve"),
            ("No name, and a name for nothing", [Block("associations", Block("0", ("type", "developer")), Block("1", ("name", "Aspyr")))], [], null),
            ("A publisher alone", [Companies(("publisher", "Aspyr"))], [("developer", "Valve")], "Valve"),
            ("A blank name", [Companies(("developer", " "))], [("developer", " Valve ")], "Valve"),
            ("Nothing associated", [], [("developer", "Valve")], "Valve"),
            ("Blank in both", [Companies(("developer", ""))], [("developer", "")], null),
            ("A number for a name", [Block("associations", Block("0", ("type", "developer"), ("name", 7)))], [("developer", 7)], null),
            ("Nothing at all", [], [], null),
        ];
        Install([.. cases.Select((each, at) => (990000100 + at, each.Name))]);
        AppCache([.. cases.Select((each, at) => SteamTests.App(990000100 + at, "Game", each.Common, each.Extended))]);

        await Refresh();

        Assert.All(cases, each => Assert.Equal(each.Developer, Known(each.Name).Developer));
    }

    [Fact]
    public async Task The_day_is_the_one_in_Pacific_time_of_the_first_release_anywhere_else_of_Steams_else_none()
    {
        (string Name, Pair[] Dates, DateOnly? Released)[] cases =
        [
            ("An evening in winter", [("steam_release_date", 1636433880)], new(2021, 11, 8)), // 2021-11-09 04:58 in UTC
            ("Past midnight in summer", [At("steam_release_date", "2021-07-01T07:30:00Z")], new(2021, 7, 1)), // 00:30, seven hours behind
            ("Just before it", [At("steam_release_date", "2021-07-01T06:59:59Z")], new(2021, 6, 30)),
            ("First released elsewhere", [At("steam_release_date", "2010-05-12T17:00:00Z"), At("original_release_date", "1998-11-19T20:00:00Z")], new(1998, 11, 19)),
            ("Elsewhere, and no date there", [("original_release_date", 0), At("steam_release_date", "2010-05-12T17:00:00Z")], new(2010, 5, 12)),
            ("No dates", [("original_release_date", 0), ("steam_release_date", -1)], null),
            ("A text for a date", [("steam_release_date", "1636433880")], null),
            ("Nothing at all", [], null),
        ];
        Install([.. cases.Select((each, at) => (990000100 + at, each.Name))]);
        AppCache([.. cases.Select((each, at) => App(990000100 + at, each.Dates))]);

        await Refresh();

        Assert.All(cases, each => Assert.Equal(each.Released, Known(each.Name).Released));
        // Kept as that day's midnight in UTC, which no time zone moves (N10).
        Assert.Equal(["1636329600"], Rows($"SELECT released FROM online WHERE game_id = {Id("An evening in winter")}"));
    }

    [Fact]
    public async Task Values_of_other_kinds_are_passed_over_wherever_they_stand()
    {
        Pair[] others =
        [
            ("a fraction", new byte[] { 3, 8, 8, 8, 8 }), ("a pointer", new byte[] { 4, 8, 8, 8, 8 }),
            ("a colour", new byte[] { 6, 8, 8, 8, 8 }), ("without a sign", 0x0808080808080808UL),
            ("with a sign", new byte[] { 10, 8, 8, 8, 8, 8, 8, 8, 8 }),
            Block("a block", Block("genres", ("0", 3)), ("type", "Tool"), ("developer", "Nobody")),
        ];
        Install((Portal, "Portal 2"));
        AppCache(SteamTests.App(
            Portal, "Game", [.. others, Genres(1), Block("genres", [.. others, ("0", "3"), ("1", 25)])], [.. others, ("developer", "Valve")]));

        await Refresh();

        Assert.Equal(("Valve", null, "3 4"), Known("Portal 2"));
    }

    // --- Every app of the file, and what stays when the file does not say.

    [Fact]
    public async Task A_game_that_is_no_longer_installed_has_its_facts_too()
    {
        Install((Portal, "Portal 2"), (HalfLife, "Half-Life 2"));
        await Refresh(); // there is no app cache yet
        SteamTests.Uninstall(Steam, Portal);
        AppCache(App(Portal, Genres(1), Companies(("developer", "Valve"))), App(HalfLife, Genres(25)));

        await Refresh();

        Assert.False(The("Portal 2").Installed);
        Assert.Equal(("Valve", null, "4"), Known("Portal 2"));
        Assert.Equal((null, null, "3"), Known("Half-Life 2"));
    }

    [Theory]
    [InlineData("the file is missing", null)]
    [InlineData("Steam is nowhere", null)]
    [InlineData("the file is empty", "")]
    [InlineData("another layout", "a layout this launcher does not know.")]
    [InlineData("cut short among the apps", "")]
    [InlineData("cut short in the table of strings", "a table of strings that is cut short.")]
    [InlineData("an entry too small", "an app entry of an impossible size.")]
    [InlineData("an entry too large", "an app entry of an impossible size.")]
    public async Task A_file_that_is_missing_or_cannot_be_read_changes_nothing_stored_and_costs_no_game(string how, string? reason)
    {
        Install((Portal, "Portal 2"), (HalfLife, "Half-Life 2"));
        AppCache(App(Portal, Genres(1), Companies(("developer", "Valve"))), App(HalfLife, Genres(1)));
        await Refresh();
        var stored = Stored();
        _events.Clear();

        // It has something new for both games, the first of which comes before the damage.
        AppCache(App(Portal, Genres(2)), App(HalfLife, Genres(3)));
        var file = SteamTests.AppCacheOf(Steam);
        var bytes = File.ReadAllBytes(file);
        var second = 16 + 8 + BitConverter.ToInt32(bytes, 16 + 4); // where the second app's entry starts
        switch (how)
        {
            case "the file is missing": File.Delete(file); break;
            case "Steam is nowhere": Directory.Move(Steam, Steam + " moved"); break;
            case "the file is empty": bytes = []; break;
            case "another layout": bytes[0]++; break;
            case "cut short among the apps": bytes = bytes[..(second + 40)]; break;
            case "cut short in the table of strings": bytes = bytes[..^3]; break;
            case "an entry too small": BitConverter.GetBytes(59).CopyTo(bytes, second + 4); break;
            case "an entry too large": BitConverter.GetBytes(bytes.Length).CopyTo(bytes, second + 4); break;
        }
        if (File.Exists(file)) File.WriteAllBytes(file, bytes);

        await Refresh();

        Assert.Equal(stored, Stored());
        Assert.Empty(_events);
        Assert.Equal(["Half-Life 2", "Portal 2"], _library.GetGames().Select(game => game.Name));
        if (reason is null) Assert.DoesNotContain("app cache", Log());
        else Assert.Contains($"Steam's app cache could not be read, so tools may be listed as games: {reason}", Log());
    }

    [Fact]
    public async Task An_app_the_file_does_not_have_keeps_what_was_stored_and_a_value_its_entry_no_longer_has_goes()
    {
        Install((Portal, "Portal 2"), (HalfLife, "Half-Life 2"));
        Pair[] all = [Genres(1, 25), Companies(("developer", "Valve")), At("steam_release_date", "2011-04-18T17:00:00Z")];
        AppCache(App(Portal, all), App(HalfLife, all));
        await Refresh();
        Assert.Equal(("Valve", new DateOnly(2011, 4, 18), "3 4"), Known("Portal 2"));

        AppCache(App(HalfLife, Genres(1)));
        await Refresh();

        Assert.Equal(("Valve", new DateOnly(2011, 4, 18), "3 4"), Known("Portal 2"));
        Assert.Equal((null, null, "4"), Known("Half-Life 2"));

        AppCache(App(Portal), App(HalfLife));
        await Refresh();

        Assert.Equal((null, null, ""), Known("Portal 2"));
        Assert.Equal((null, null, ""), Known("Half-Life 2"));
        Assert.Empty(_library.GetGenres());
    }

    // --- An entry with a surprise inside costs that app alone.

    public static TheoryData<string> Surprises =>
    [
        "a value of an unknown kind", "a key the table does not have", "a text that never ends", "a block that is never closed",
        "the zeros a power loss leaves",
    ];

    // A value there is no way past. As the last of an entry, where no zero byte follows it: the next one is in the
    // entry after it, which is not its own.
    static Pair Surprise(string what) => (what, what switch
    {
        "a value of an unknown kind" => new byte[] { 9 },
        "a key the table does not have" => [0, 2, 0xFF, 0xFF, 0, 0, 1, 0, 0, 0, 8], // of a number, in a block of its own
        "a text that never ends" => "\u0001Valve"u8.ToArray(),
        "a block that is never closed" => [0],
        "the zeros a power loss leaves" => new byte[1_000_001], // a block inside a block, 200,000 times
        _ => throw new ArgumentOutOfRangeException(nameof(what)),
    });

    [Theory]
    [MemberData(nameof(Surprises))]
    public async Task An_app_nobody_has_installed_with_a_surprise_in_its_entry_costs_no_other_app_anything(string what)
    {
        const string cover = "0123456789abcdef0123456789abcdef01234567/library_capsule.jpg";
        Install((Portal, "Portal 2"), (990000030, "Tin Runtime 3.0"));
        AppCache(
            SteamTests.App(990000090, "Game", [Genres(1)], Surprise(what)),
            App(Portal, Genres(1), Companies(("developer", "Valve")), SteamTests.CoverAt(cover)),
            SteamTests.App(990000030, "Tool", []));

        await Refresh();

        Assert.Equal(["Portal 2"], _library.GetGames().Select(game => game.Name)); // and not the tool
        Assert.Equal(("Valve", null, "4"), Known("Portal 2"));
        await SteamTests.Eventually(() =>
        {
            lock (_coversAsked) return _coversAsked.Any(address => address.AbsolutePath.EndsWith($"/{Portal}/{cover}"));
        });
        Assert.DoesNotContain("app cache", Log());
    }

    [Theory]
    [MemberData(nameof(Surprises))]
    public async Task An_installed_app_with_a_surprise_in_its_entry_keeps_what_was_stored_and_the_log_says_so(string what)
    {
        Install((Portal, "Portal 2"), (HalfLife, "Half-Life 2"));
        AppCache(App(Portal, Genres(1), Companies(("developer", "Valve"))), App(HalfLife, Genres(1)));
        await Refresh();

        // What its entry says before the surprise does not count either. Nor does what comes after the entry: that is an
        // app whose id begins, in the file, with the byte that ends a block.
        AppCache(SteamTests.App(Portal, "Tool", [Genres(2)], Surprise(what)), App(990000136), App(HalfLife, Genres(3)));
        await Refresh();

        Assert.Equal(["Half-Life 2", "Portal 2"], _library.GetGames().Select(game => game.Name));
        Assert.Equal(("Valve", null, "4"), Known("Portal 2"));
        Assert.Equal((null, null, "5"), Known("Half-Life 2"));
        Assert.Contains("Steam's app cache could not be read for app 620, which may be a tool listed as a game: ", Log());
        Assert.DoesNotContain("so tools may be listed", Log());
    }

    // --- The writes: what differs, 100 games at a time, and only what Steam's files are to say.

    [Fact]
    public async Task A_second_refresh_writes_nothing_raises_nothing_and_logs_nothing_and_a_changed_genre_is_written_alone()
    {
        Install((Portal, "Portal 2"), (HalfLife, "Half-Life 2"));
        // As RAWG has them, 4, 3 and 4: in no order, and one of them twice.
        AppCache(App(Portal, Genres(1, 25, 1), Companies(("developer", "Valve"))), App(HalfLife, Genres(1), At("steam_release_date", "2004-11-16T08:00:00Z")));
        await Refresh();
        Assert.Contains("Refresh: Steam's files gave the genres, developer or release date of 2 game(s) anew.", Log());
        var log = Log();
        _events.Clear();
        _written.Clear();

        using var db = Connection();
        var version = Scalar(db, "PRAGMA data_version"); // another once any other connection has written anything
        await Refresh();

        Assert.Equal(version, Scalar(db, "PRAGMA data_version"));
        Assert.Empty(_events);
        Assert.DoesNotContain("Steam's files", Log()[log.Length..]);

        AppCache(App(Portal, Genres(25), Companies(("developer", "Valve"))), App(HalfLife, Genres(1), At("steam_release_date", "2004-11-16T08:00:00Z")));
        await Refresh();

        Assert.NotEqual(version, Scalar(db, "PRAGMA data_version"));
        Assert.Equal(["OnlineDataChanged"], _events);
        Assert.Equal([Id("Portal 2")], Assert.Single(_written));
        Assert.Equal(("Valve", null, "3"), Known("Portal 2"));
        Assert.Contains("Refresh: Steam's files gave the genres, developer or release date of 1 game(s) anew.", Log()[log.Length..]);
        // Counts, and no names.
        Assert.DoesNotContain("Portal", Log());
        Assert.DoesNotContain("Half-Life", Log());
    }

    [Fact]
    public async Task Two_hundred_and_fifty_games_are_written_in_three_goes_each_told_once_it_is_stored_and_the_lock_is_free()
    {
        (int Id, string Name)[] games = [.. Enumerable.Range(1, 250).Select(number => (990001000 + number, $"Game {number}"))];
        Install(games);
        AppCache([.. games.Select(game => App(game.Id, Genres(1)))]);
        var seen = new List<(object? Stored, bool Held)>();
        _library.OnlineDataChanged += _ => seen.Add((Sql("SELECT COUNT(*) FROM online"), _library._gate.IsHeldByCurrentThread));

        await Refresh();

        Assert.Equal([100, 100, 50], _written.Select(ids => ids.Count));
        Assert.Equal([(100L, false), (200L, false), (250L, false)], seen); // as another connection sees it
        Assert.Equal(_library.GetGames().Select(game => game.Id).Order(), _written.SelectMany(ids => ids).Order());
        Assert.Equal(["Changed", "OnlineDataChanged", "OnlineDataChanged", "OnlineDataChanged"], _events);
        Assert.Equal(250, _library.GetGames(genre: 4).Count);
        Assert.Contains("Refresh: Steam's files gave the genres, developer or release date of 250 game(s) anew.", Log());
    }

    [Fact]
    public async Task Everything_else_in_a_games_online_row_stays_as_it_is()
    {
        Install((Portal, "Portal 2"));
        await Refresh();
        Sql("""
            INSERT INTO online (game_id, generation, failed_runs, link_rule, rawg_id, rawg_name, summary, developer, released,
                sgdb_id, sgdb_cover_asked, sgdb_hero)
            SELECT id, 3, 2, 'player', 4200, 'Portal 2 (2011)', 'Portals.', 'Someone', 86400, 7, 1, 'hero.png' FROM games
            """);
        var others = string.Join(", ", Rows("SELECT name FROM pragma_table_info('online') WHERE name NOT IN ('developer', 'released')"));
        var before = Rows($"SELECT {others} FROM online");
        Assert.Contains("|3|2|player|4200|Portal 2 (2011)|Portals.|7|1|hero.png", before.Single());
        AppCache(App(Portal, Genres(1), Companies(("developer", "Valve")), At("steam_release_date", "2011-04-18T17:00:00Z")));

        await Refresh();

        Assert.Equal(before, Rows($"SELECT {others} FROM online"));
        Assert.Equal(["Valve|1303084800"], Rows("SELECT developer, released FROM online"));
        Assert.Equal(["4"], Rows("SELECT genre_id FROM game_genres"));
    }

    [Fact]
    public async Task A_game_that_leaves_the_library_meanwhile_gets_no_row_and_costs_no_other_its_facts()
    {
        (int Id, string Name)[] games = [.. Enumerable.Range(1, 150).Select(number => (990001000 + number, $"Game {number}"))];
        Install(games);
        AppCache([.. games.Select(game => App(game.Id, Genres(1)))]);
        long gone = 0;
        _library.OnlineDataChanged += ids =>
        {
            if (gone != 0) return;
            gone = (long)Sql($"SELECT id FROM games WHERE id NOT IN ({string.Join(", ", ids)})")!; // one of those still to come
            Sql($"DELETE FROM games WHERE id = {gone}");
        };

        await Refresh();

        Assert.Equal([100, 49], _written.Select(ids => ids.Count));
        Assert.DoesNotContain(gone, _written.SelectMany(ids => ids));
        Assert.Equal(149L, Sql("SELECT COUNT(*) FROM online"));
        Assert.Equal(149L, Sql("SELECT COUNT(*) FROM game_genres"));
        Assert.DoesNotContain("could not all be kept", Log());
    }

    // --- What goes wrong costs the facts alone.

    [Fact]
    public async Task Facts_that_cannot_be_written_cost_nothing_else_and_the_next_refresh_brings_them()
    {
        Install((Portal, "Portal 2"));
        AppCache(App(Portal, Genres(1), Companies(("developer", "Valve"))));
        Sql("CREATE TRIGGER full BEFORE INSERT ON game_genres BEGIN SELECT RAISE(ABORT, 'the disk is full'); END");

        await Refresh(); // which says that it went well

        Assert.Equal(["Portal 2"], _library.GetGames().Select(game => game.Name));
        Assert.Equal((null, null, ""), Known("Portal 2")); // all of a game's facts, or none
        Assert.Equal(["Changed"], _events);
        Assert.Contains("Refresh: what Steam's files say of its games could not all be kept; the next refresh tries again: ", Log());
        Assert.Contains("the disk is full", Log());
        Assert.DoesNotContain("anew", Log());

        Sql("DROP TRIGGER full");
        await Refresh();

        Assert.Equal(("Valve", null, "4"), Known("Portal 2"));
    }

    [Theory]
    [InlineData("Changed", 0)] // before the first of them is written
    [InlineData("OnlineDataChanged", 100)] // between one transaction and the next
    public async Task Closing_the_library_while_facts_are_written_throws_nothing_and_writes_and_logs_nothing_after(string when, long written)
    {
        (int Id, string Name)[] games = [.. Enumerable.Range(1, 150).Select(number => (990001000 + number, $"Game {number}"))];
        Install(games);
        AppCache([.. games.Select(game => App(game.Id, Genres(1)))]);
        var logAtClose = "";
        void Close()
        {
            _library.Dispose();
            logAtClose = Log();
        }
        if (when == "Changed") _library.Changed += Close;
        else _library.OnlineDataChanged += _ => Close();

        await Refresh();

        Assert.NotEmpty(logAtClose);
        Assert.Equal(logAtClose, Log());
        Assert.Equal(written, Sql("SELECT COUNT(*) FROM online"));
        Assert.Equal(written / 100, _written.Count);
        Assert.False(File.Exists(Path.Combine(DataFolder, "crashed")));
    }

    // --- Beside RAWG (ticket 16), which knows games added by hand.

    [Fact]
    public async Task With_a_working_RAWG_key_no_Steam_game_is_asked_about_its_facts_stay_and_one_genre_finds_both_kinds_of_game()
    {
        _web.AnswerRawg(new Dictionary<string, FakeWeb.Rawg.Record[]>
        {
            ["DOOM"] = [new(2454, "DOOM (2016)", Developers: ["id Software"], Genres: [(4, "Action"), (2, "Shooter")])],
            ["Portal 2"] = [new(4200, "Portal 2", Developers: ["Someone else"], Genres: [(7, "Puzzle")])],
        });
        Install((Portal, "Portal 2"), (HalfLife, "Half-Life 2"));
        AppCache(App(Portal, Genres(1, 25), Companies(("developer", "Valve"))), App(HalfLife));
        _library.SetKey(OnlineKey.Rawg, $"rawg{Guid.NewGuid():N}");
        Assert.Equal(KeyState.Working, await _time.RunWithClock(_library.CheckKeyAsync(OnlineSource.Rawg)));
        _library.AddManualGame(@"C:\Games\DOOM\doom.exe", "DOOM");

        await Refresh();
        _library.StartOnlineSources();
        await _time.RunWithClock(_library.Online.Pass, step: 250);
        var stored = Stored();
        await Refresh();
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(["DOOM", "Portal 2"], _library.GetGames(genre: 4).Select(game => game.Name));
        Assert.Equal(("Valve", null, "3 4"), Known("Portal 2"));
        Assert.Equal((null, null, ""), Known("Half-Life 2"));
        Assert.Equal(["/api/genres", "/api/games", "/api/games/2454"], _web.Sent.Select(request => request.Uri.AbsolutePath));
        Assert.Equal("DOOM", FakeWeb.Rawg.SearchTerm(_web.Sent[1].Uri));
        // And a refresh leaves what RAWG has on the others as it is.
        Assert.Equal(stored, Stored());
        Assert.Equal((LinkState.Linked, "id Software"), (_library.GetInfo(The("DOOM")).Link, _library.GetInfo(The("DOOM")).Developer));
    }

    // --- Helpers.

    void Install(params (int Id, string Name)[] games)
    {
        foreach (var (id, name) in games) SteamTests.WriteManifest(Steam, id, name);
    }

    void AppCache(params (int, Pair[])[] apps) => SteamTests.WriteAppCacheOf(Steam, apps);

    static (int, Pair[]) App(int id, params Pair[] common) => SteamTests.App(id, "Game", common);

    static Pair Block(string key, params Pair[] values) => SteamTests.Block(key, values);

    static Pair Genres(params int[] ids) => Block("genres", [.. ids.Select((id, at) => ($"{at}", (object)id))]);

    // The companies that have to do with an app, and how: "developer", "publisher", "franchise".
    static Pair Companies(params (string Type, string Name)[] companies) => Block("associations",
        [.. companies.Select((company, at) => Block($"{at}", ("type", company.Type), ("name", company.Name)))]);

    static Pair At(string key, string moment) => (key, (int)DateTimeOffset.Parse(moment).ToUnixTimeSeconds());

    async Task Refresh() => Assert.Equal([new RefreshResult("Steam", null)], await _library.Refresh());

    // A game of the library, installed or not.
    Game The(string name) => _library.GetGames(includeNotInstalled: true).Single(game => game.Name == name);

    long Id(string name) => The(name).Id;

    // What is known of a Steam game: its developers, the day of its release, and its genres by RAWG's ids. Never
    // anything else, and it is linked to nothing.
    (string? Developer, DateOnly? Released, string Genres) Known(string name)
    {
        var info = _library.GetInfo(The(name));
        Assert.Equal((null, LinkState.NotAsked, null), (info.Summary, info.Link, info.Entry));
        return (info.Developer, info.Released, string.Join(' ', info.Genres.Select(genre => genre.Id)));
    }

    // Everything stored of the games that no tile shows.
    List<string> Stored() =>
    [
        .. Rows("SELECT * FROM online ORDER BY game_id"), .. Rows("SELECT * FROM genres ORDER BY id"),
        .. Rows("SELECT * FROM game_genres ORDER BY game_id, genre_id"),
    ];

    SqliteConnection Connection()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(DataFolder, "library.db"),
            Pooling = false,
        }.ToString());
        db.Open();
        return db;
    }

    static object? Scalar(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    object? Sql(string sql)
    {
        using var db = Connection();
        return Scalar(db, sql);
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
    string Log() => string.Concat(Directory.GetFiles(Path.Combine(DataFolder, "logs")).Select(file =>
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }));
}
