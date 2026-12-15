using System.Net;
using System.Text;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// RAWG for games added by hand: what the pass sends, what it keeps of what comes back, and what an answer that cannot
// be used costs. RAWG is FakeWeb, answering from made-up records. Which of the games a search finds a game is linked
// to is in MatchingTests.
public sealed class RawgTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<(OnlineSource, OnlineFailure)> _failures = []; // every OnlineFailed, of every library opened
    readonly List<IReadOnlyCollection<long>> _dataChanged = []; // every OnlineDataChanged, likewise
    int _changed; // how many times Changed was raised
    Library _library;

    // RAWG, made up: the games a search for each name finds, in RAWG's order. A name not in it finds nothing.
    readonly Dictionary<string, FakeWeb.Rawg.Record[]> _searches = [];

    // Made up, and different in every run.
    readonly string _key = $"rawg{Guid.NewGuid():N}";

    public RawgTests()
    {
        _web = new(_time);
        _web.AnswerRawg(_searches);
        _library = Open();
        _library.SetKey(OnlineKey.Rawg, _key); // RAWG's alone: no SteamGridDB key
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
        await _time.RunWithClock(_library.Online.Pass, step: 250);
    }

    // --- The requests.

    [Fact]
    public async Task A_game_added_by_hand_costs_a_search_and_the_details_of_the_game_picked_with_the_key_in_their_addresses_alone()
    {
        var doom = AddByHand("Doom");
        _searches["Doom"] = [new(19, "Doom II", Ratings: 950), new(2454, "DOOM (2016)", Ratings: 900)];

        await Pass();

        Assert.Equal(
            [
                $"https://api.rawg.io/api/games?key={_key}&search=Doom&page_size=40",
                $"https://api.rawg.io/api/games/2454?key={_key}",
            ],
            _web.Sent.Select(request => request.Uri.AbsoluteUri));
        Assert.All(_web.Sent, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Empty(request.Headers);
            Assert.Null(request.Body);
        });
        Assert.Equal(LinkState.Linked, Info(doom).Link);
    }

    [Fact]
    public async Task A_key_and_a_name_arrive_whole_whatever_signs_of_an_address_or_letters_are_in_them()
    {
        const string name = "Tom & Jerry #1 + \"Ведьмак\" = 100%?";
        _library.SetKey(OnlineKey.Rawg, "a&b#c+d/ключ");
        AddByHand(name);
        _searches[name] = [new(7, "Tom & Jerry")];

        await Pass();

        Assert.Equal(
            [
                "https://api.rawg.io/api/games?key=a%26b%23c%2Bd%2F%D0%BA%D0%BB%D1%8E%D1%87&search=Tom%20%26%20Jerry%20%231" +
                "%20%2B%20%22%D0%92%D0%B5%D0%B4%D1%8C%D0%BC%D0%B0%D0%BA%22%20%3D%20100%25%3F&page_size=40",
                "https://api.rawg.io/api/games/7?key=a%26b%23c%2Bd%2F%D0%BA%D0%BB%D1%8E%D1%87",
            ],
            _web.Sent.Select(request => request.Uri.AbsoluteUri));
        Assert.Equal(name, FakeWeb.Rawg.SearchTerm(_web.Sent[0].Uri)); // as a server reads it
    }

    [Fact]
    public async Task RAWGs_requests_start_at_least_250_ms_apart()
    {
        Known(3);

        _library.StartOnlineSources();
        await _time.RunWithClock(_library.Online.Pass);

        var starts = _web.Sent.Select(request => request.At).ToList();
        Assert.Equal(6, starts.Count); // a search and the details for each
        Assert.All(starts.Zip(starts.Skip(1)), pair =>
            Assert.True(pair.Second - pair.First >= TimeSpan.FromMilliseconds(250), $"{(pair.Second - pair.First).TotalMilliseconds} ms apart"));
    }

    // --- Scope: RAWG is asked about games added by hand alone (C14), and works on its own key (AC 4/5).

    [Fact]
    public async Task A_Steam_game_is_never_asked_about_not_even_when_its_page_waits()
    {
        var portal = AddSteamGames(_dataFolder, ("620", "Portal 2"))[0];
        var doom = AddByHand("Doom");
        _searches["Doom"] = [new(2454, "DOOM (2016)")];
        _searches["Portal 2"] = [new(4200, "Portal 2")];
        Assert.Equal(1, _library.CountPending(OnlineSource.Rawg));

        _library.Online.Prioritise(portal);
        await Pass();

        Assert.Equal(["Doom"], Searched());
        Assert.Equal(LinkState.Linked, Info(doom).Link);
        KnownOnly(portal, LinkState.NotAsked);
        Assert.Equal(0L, Sql($"SELECT COUNT(*) FROM online WHERE game_id = {portal}"));
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
    }

    [Fact]
    public async Task RAWG_works_on_its_own_key_and_nothing_is_sent_to_SteamGridDB()
    {
        _web.Forbid(OnlineSource.SteamGridDb);
        var games = Known(3);

        await Pass();

        Assert.All(games, game => Assert.Equal(LinkState.Linked, Info(game).Link));
        Assert.Empty(_web.SentTo(OnlineSource.SteamGridDb));
        Assert.Empty(_failures);
    }

    // --- AC 16: a library that was asked about in full.

    [Fact]
    public async Task A_library_whose_games_were_all_asked_about_sends_nothing_at_the_next_start()
    {
        Known(3);
        AddByHand("Made-up Game"); // RAWG finds nothing for it
        await Pass();
        Assert.NotEmpty(_web.Sent);

        Reopen();
        var sent = _web.Sent.Count;
        await Pass();
        await Pass();

        Assert.Equal(sent, _web.Sent.Count);
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
    }

    // --- AC 11: what is kept.

    [Theory]
    [InlineData("UTC")]
    [InlineData("Line Islands Standard Time")] // UTC+14
    [InlineData("Dateline Standard Time")] // UTC-12
    [InlineData("West Asia Standard Time")] // UTC+5
    public async Task What_RAWG_has_on_a_linked_game_is_kept_and_its_release_is_the_same_day_in_any_time_zone(string zone)
    {
        var game = AddByHand("Portal 2");
        _searches["Portal 2"] =
        [
            new(4200, "Portal 2", Released: "2011-04-18", Ratings: 5000,
                Description: "<p>Chell &amp; Wheatley wake up.<br />Again.</p>\n<p>Español<br />Chell despierta.</p>",
                Developers: ["Valve Software", "Hidden Path", "Valve Software"], Genres: [(7, "Puzzle"), (2, "Shooter")]),
        ];

        await Pass();
        _time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById(zone));
        var info = Info(game);

        Assert.Equal("Chell & Wheatley wake up.\nAgain.", info.Summary);
        Assert.Equal("Valve Software, Hidden Path", info.Developer);
        Assert.Equal(new DateOnly(2011, 4, 18), info.Released);
        Assert.Equal([new Genre(2, "Shooter"), new Genre(7, "Puzzle")], info.Genres);
        Assert.Equal(LinkState.Linked, info.Link);
        Assert.Equal(new RawgEntry(4200, "Portal 2", 2011), info.Entry);
        Assert.Equal("exact|4200|Portal 2|1303084800|0", Sql(
            $"SELECT link_rule || '|' || rawg_id || '|' || rawg_name || '|' || released || '|' || failed_runs FROM online WHERE game_id = {game}"));
        Assert.Equal([new Genre(2, "Shooter"), new Genre(7, "Puzzle")], _library.GetGenres());
        Assert.Contains(
            "Online: \"Portal 2\" linked to RAWG 4200 \"Portal 2\" (2011): exact name, 1 candidate(s); has a description, " +
            "a developer, a release date, 2 genre(s).", Log());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    [InlineData("\"TBA\"")]
    [InlineData("\"2011-04-31\"")] // no such day
    [InlineData("\"2011-4-18\"")]
    [InlineData("\"18.04.2011\"")]
    [InlineData("\"2011-04-18T00:00:00\"")]
    [InlineData("1303084800")]
    public async Task A_release_date_that_is_none_or_is_no_date_is_not_known(string released)
    {
        var game = AddByHand("Portal 2");
        _searches["Portal 2"] = [new(4200, "Portal 2")];
        _web.On("api.rawg.io", "/api/games/", () =>
            FakeWeb.Text($$"""{"id":4200,"name":"Portal 2","description":"Portals.","released":{{released}}}"""));

        await Pass();

        Assert.Null(Info(game).Released);
        Assert.Equal(new RawgEntry(4200, "Portal 2", null), Info(game).Entry);
        Assert.Equal("Portals.", Info(game).Summary);
        Assert.Equal(1L, Sql($"SELECT released IS NULL FROM online WHERE game_id = {game}"));
    }

    [Theory]
    [InlineData("""{"id":7,"name":"Doom"}""")]
    [InlineData("""{"id":7,"name":"Doom","description":null,"released":null,"developers":null,"genres":null}""")]
    [InlineData("""{"id":7,"name":"Doom","description":"","released":"","developers":[],"genres":[]}""")]
    [InlineData("""{"id":7,"name":"Doom","description":5,"released":{},"developers":"id Software","genres":{"id":4,"name":"Action"}}""")]
    [InlineData("""{"id":7,"name":"Doom","description":"<p> </p>","developers":[7,{"name":null},{"name":" "}],"genres":[4,{"id":"4","name":"Action"},{"id":4},{"id":4,"name":""}]}""")]
    public async Task What_RAWG_does_not_say_or_says_as_something_else_is_not_known_and_the_game_is_linked_all_the_same(string details)
    {
        var game = AddByHand("Doom");
        _searches["Doom"] = [new(7, "Doom")];
        _web.On("api.rawg.io", "/api/games/", () => FakeWeb.Text(details));

        await Pass();

        KnownOnly(game, LinkState.Linked, new(7, "Doom", null));
        Assert.Contains("Online: \"Doom\" linked to RAWG 7 \"Doom\": exact name, 1 candidate(s); has nothing more.", Log());
        Assert.Empty(_failures);
    }

    // --- Its texts.

    [Theory]
    // A paragraph is set apart by an empty line; a break, a heading and a list item are lines, however RAWG breaks its own.
    [InlineData("<p>One.</p><p>Two.</p>", "One.\n\nTwo.")]
    [InlineData("<p>One.</p>\n\n<p class=\"x\">Two.</P>\n", "One.\n\nTwo.")]
    [InlineData("One.<p>Two.</p>Three.", "One.\n\nTwo.\n\nThree.")]
    [InlineData("<ul><li>Guns</li></ul><p>And more.</p>", "Guns\n\nAnd more.")]
    [InlineData("One<br>Two<br/>Three<BR />Four", "One\nTwo\nThree\nFour")]
    [InlineData("<h3>Plot</h3>Gordon wakes up.", "Plot\nGordon wakes up.")]
    [InlineData("Features:<ul><li>Guns</li><li>Demons</li></ul>And more.", "Features:\nGuns\nDemons\nAnd more.")]
    [InlineData("one\r\n   two\tthree", "one two three")]
    // Every other tag goes, whatever is in its attributes, and what is no tag stays.
    [InlineData("<b>Half</b>-<i>Life</i>", "Half-Life")]
    [InlineData("The <a title=\"a > b\" href='https://example.com/?a>b'>site</a>.", "The site.")]
    [InlineData("A <span title=it's>game</span>'s <!-- not said --> end", "A game's end")]
    [InlineData("3 < 4, 5 > 2 and <3", "3 < 4, 5 > 2 and <3")]
    [InlineData("Cut short <a href=\"https://example", "Cut short")]
    // Entities are read once, after the tags.
    [InlineData("Tom &amp; Jerry&#39;s &lt;b&gt; &eacute;", "Tom & Jerry's <b> é")]
    [InlineData("&amp;lt;", "&lt;")]
    // No more than one empty line together, and none at the ends.
    [InlineData("<br><p></p>One<br><br><br>&nbsp;<br>Two<br><br>", "One\n\nTwo")]
    // The same text in Spanish is cut off, at a line that says so and at no other.
    [InlineData("<p>In English.</p><p>Español<br />En español.</p>", "In English.")]
    [InlineData("<p>In English.</p><p> Espa&ntilde;ol </p><p>En español.</p>", "In English.")]
    [InlineData("<p>An Español edition.</p><p>Español is spoken.</p>", "An Español edition.\n\nEspañol is spoken.")]
    // Nothing left is nothing known.
    [InlineData("", null)]
    [InlineData("<p> </p><br/>&nbsp;<img src=\"a.png\">", null)]
    [InlineData("<p>Español</p><p>En español.</p>", null)]
    public void A_description_is_kept_as_plain_text(string html, string? text) => Assert.Equal(text, Html.PlainText(html));

    [Theory]
    [InlineData("<")]
    [InlineData("<a")]
    [InlineData("<a b=\"")]
    [InlineData("<a b=\">' c='>\"")]
    [InlineData("<!--")]
    [InlineData("<p>")]
    [InlineData("</p>")]
    [InlineData("<br>&nbsp;")]
    [InlineData("&")]
    [InlineData("&#")]
    [InlineData(" \n")]
    public async Task A_description_of_megabytes_made_to_be_slow_is_read_in_a_moment(string piece)
    {
        var html = string.Concat(Enumerable.Repeat(piece, (WebSource.Cap >> 2) / piece.Length));

        // One walk over it takes a fraction of a second. Anything that looks ahead from each piece again takes hours.
        var read = Task.Run(() => Html.PlainText(html));

        Assert.Same(read, await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(10))));
        await read;
    }

    // --- The entry a game is linked to.

    [Theory]
    [InlineData("Portal 2", 2011, "Portal 2 (2011)")]
    [InlineData("Portal 2", null, "Portal 2")]
    [InlineData("DOOM (2016)", 2016, "DOOM (2016)")]
    [InlineData("DOOM (2016)", null, "DOOM (2016)")]
    [InlineData("Cyberpunk 2077", 2020, "Cyberpunk 2077 (2020)")]
    [InlineData("DOOM (25th anniversary)", 2018, "DOOM (25th anniversary) (2018)")]
    public void An_entrys_title_says_its_year_once(string name, int? year, string title) =>
        Assert.Equal(title, new RawgEntry(4200, name, year).Title);

    [Fact]
    public async Task A_linked_game_has_its_entry_with_the_name_RAWG_gives_it_and_the_page_it_has_there()
    {
        var doom = AddByHand("Doom");
        _searches["Doom"] = [new(2454, "DOOM (2016)", Released: "2016-05-13")];

        await Pass();

        var entry = Info(doom).Entry;
        Assert.Equal(new RawgEntry(2454, "DOOM (2016)", 2016), entry);
        Assert.Equal("DOOM (2016)", entry!.Title);
        Assert.Equal("https://rawg.io/games/2454", entry.Page.AbsoluteUri);
    }

    // --- Writes: only for games still there (R3), only under the stamp they were asked under (R2, item 1).

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // an answer that cannot be read is not counted for it either
    public async Task A_game_removed_while_its_chunk_is_asked_about_gets_no_row_and_the_others_are_written(bool readable)
    {
        var games = Known(3);
        if (!readable) _web.On("api.rawg.io", "/api/games/20", FakeWeb.Status(HttpStatusCode.NotFound));
        var held = _web.Hold("api.rawg.io", "/api/games/10"); // the details of the first: the chunk is read by then
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived);

        Sql($"DELETE FROM games WHERE id = {games[1]}");
        held.Release(FakeWeb.Rawg.Game(_searches["Game 1"][0]));
        await _time.RunWithClock(_library.Online.Pass);

        Assert.Contains("Game 2", Searched()); // asked about all the same
        Assert.Equal(2L, Sql("SELECT COUNT(*) FROM online WHERE link_rule = 'exact'"));
        Assert.Equal(0L, Sql($"SELECT COUNT(*) FROM online WHERE game_id = {games[1]}"));
        Assert.Equal(0L, Sql($"SELECT COUNT(*) FROM game_genres WHERE game_id = {games[1]}"));
        Assert.Equal([games[0], games[2]], Assert.Single(_dataChanged));
        Assert.DoesNotContain("a pass failed", Log());
        Assert.DoesNotContain("\"Game 2\" linked", Log());
    }

    [Theory]
    [InlineData("linked")] // as Link will, by the player
    [InlineData("generation")] // as Refresh data will, of a game not linked yet
    [InlineData("generation of a row")] // likewise, of one whose answer could not be read at an earlier start
    public async Task Details_of_a_game_whose_link_stamp_changed_while_they_were_on_their_way_are_not_written(string how)
    {
        var games = Known(3);
        if (how == "generation of a row") Sql($"INSERT INTO online (game_id, failed_runs) VALUES ({games[1]}, 0)");
        var held = _web.Hold("api.rawg.io", "/api/games/20");
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived);

        // Through the database, as ticket 11's Link and Refresh data will write it, in their own transaction.
        Sql(how switch
        {
            "linked" => $"INSERT INTO online (game_id, generation, link_rule, rawg_id, rawg_name) VALUES ({games[1]}, 1, 'player', 4242, 'Chosen')",
            "generation" => $"INSERT INTO online (game_id, generation) VALUES ({games[1]}, 1)",
            _ => $"UPDATE online SET generation = 1 WHERE game_id = {games[1]}",
        });
        held.Release(FakeWeb.Rawg.Game(_searches["Game 2"][0]));
        await _time.RunWithClock(_library.Online.Pass);

        Assert.Equal(how == "linked" ? "player|4242|Chosen|" : "|||", Sql(
            "SELECT COALESCE(link_rule, '') || '|' || COALESCE(rawg_id, '') || '|' || COALESCE(rawg_name, '') || '|' || COALESCE(summary, '') " +
            $"FROM online WHERE game_id = {games[1]}"));
        Assert.Empty(Info(games[1]).Genres);
        Assert.DoesNotContain("\"Game 2\" linked", Log());
        Assert.Equal("About Game 1", Info(games[0]).Summary);
        Assert.Equal("About Game 3", Info(games[2]).Summary);
        Assert.Equal([games[0], games[2]], Assert.Single(_dataChanged));
        // Not linked by the pass, so still waiting, unless the player linked it; and not asked about again in this pass.
        Assert.Equal(how == "linked" ? 0 : 1, _library.CountPending(OnlineSource.Rawg));
        Assert.Single(Searched(), "Game 2");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_next_game_to_get_the_id_of_one_removed_while_RAWG_was_asked_about_it_gets_neither_its_answer_nor_its_failure(bool readable)
    {
        var doom = AddByHand("Doom");
        _searches["Doom"] = [new(7, "Doom", Description: "About Doom")];
        _searches["Quake"] = [new(9, "Quake", Description: "About Quake")];
        var held = _web.Hold("api.rawg.io", "/api/games/7");
        _library.StartOnlineSources();
        await _time.RunWithClock(held.Arrived);

        _library.RemoveManualGame(_library.GetGames().Single());
        var quake = AddByHand("Quake"); // which asks for one more pass
        Assert.Equal(doom, quake);
        held.Release(readable ? FakeWeb.Rawg.Game(_searches["Doom"][0]) : new(HttpStatusCode.NotFound));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(["Doom", "Quake"], Searched()); // not skipped for the failure of the one before
        Assert.Equal((LinkState.Linked, "About Quake"), (Info(quake).Link, Info(quake).Summary));
        Assert.Equal([quake], Assert.Single(_dataChanged));
        Assert.DoesNotContain("\"Doom\" linked", Log());
    }

    [Theory]
    [InlineData(true)] // Refresh data, which finds the same game as the pass: what RAWG said last stays
    [InlineData(false)] // Link, to another game
    public async Task What_a_command_wrote_of_a_game_while_its_chunk_was_asked_about_stays_when_the_chunk_is_written(bool refresh)
    {
        var games = Known(2);
        _searches["Chosen"] = [new(4242, "Chosen", Description: "About Chosen")];
        var first = _web.Hold("api.rawg.io", "/api/games/10");
        var second = _web.Hold("api.rawg.io", "/api/games/20");
        _library.StartOnlineSources();
        await _time.RunWithClock(first.Arrived);
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online")); // no row yet: the stamp of both is (0, null, null)

        // The command's requests go before the pass's next one. What the pass found is written once it has both games.
        var old = _searches["Game 1"][0];
        _searches["Game 1"] = [old with { Description = "Said anew" }];
        var game = _library.GetGames().Single(game => game.Id == games[0]);
        var command = refresh ? _library.RefreshDataAsync(game, StoreLanguage.English) : _library.LinkAsync(game, 4242);
        first.Release(FakeWeb.Rawg.Game(old));
        Assert.True(await _time.RunWithClock(command));
        await _time.RunWithClock(second.Arrived);
        second.Release(FakeWeb.Rawg.Game(_searches["Game 2"][0]));
        await _time.RunWithClock(_library.Online.Pass, step: 250);

        Assert.Equal(refresh ? "1|exact|10|Said anew" : "1|player|4242|About Chosen", Sql(
            $"SELECT generation || '|' || link_rule || '|' || rawg_id || '|' || summary FROM online WHERE game_id = {games[0]}"));
        Assert.Equal("About Game 2", Info(games[1]).Summary);
        Assert.Equal(refresh ? ["Game 1", "Game 1", "Game 2"] : ["Game 1", "Game 2"], Searched()); // once by the pass
        Assert.Single(Log().Split(Environment.NewLine), line => line.Contains("\"Game 1\" linked to RAWG ")); // by the command
    }

    // --- K5, S3: what the pass wrote is told, and costs no library look.

    [Fact]
    public async Task OnlineDataChanged_names_exactly_the_games_written_after_each_chunk_of_20_and_Changed_is_not_raised()
    {
        var known = Known(2);
        var unknown = Enumerable.Range(1, 22).Select(at => AddByHand($"Made-up {at}")).ToList(); // RAWG finds none of them
        var broken = AddByHand("Broken");
        Broken("Broken", 0, "search", () => new(HttpStatusCode.NotFound));
        _changed = 0; // the games added, so far

        await Pass();

        // Found or not, a game whose answer was written is told of; one whose answer could not be read is not.
        Assert.Equal([20, 4], _dataChanged.Select(ids => ids.Count));
        Assert.Equal([.. known, .. unknown], _dataChanged.SelectMany(ids => ids));
        Assert.DoesNotContain(broken, _dataChanged.SelectMany(ids => ids));
        Assert.Equal(0, _changed);
    }

    // --- A key is refused only when RAWG says so ("Keys").

    [Theory]
    [InlineData("The API key is not found", false)]
    [InlineData("The API key is not found", true)]
    [InlineData("The key parameter is not provided", false)]
    public async Task A_401_that_names_the_key_refuses_it_once_and_nothing_more_is_sent(string error, bool atDetails)
    {
        Known(5);
        _web.On("api.rawg.io", atDetails ? "/api/games/" : "/api/games", () => FakeWeb.Rawg.Error(HttpStatusCode.Unauthorized, error));

        await Pass();

        var sent = atDetails ? 2 : 1;
        Assert.Equal(sent, _web.Sent.Count);
        Assert.Equal(KeyState.Refused, _library.GetKeyState(OnlineSource.Rawg));
        Assert.Equal([(OnlineSource.Rawg, OnlineFailure.KeyRefused)], _failures);
        Assert.Contains(
            $"Online: RAWG stopped for this run: the key was refused (401 from api.rawg.io {(atDetails ? "/api/games/10" : "/api/games")}).",
            Log());
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online"));

        Reopen();
        await Pass();

        Assert.Equal(sent, _web.Sent.Count); // kept as refused, so not asked at the next start either (C10)
        Assert.Single(_failures);
    }

    public static TheoryData<int, string?> NotAboutTheKey => new()
    {
        { 401, """{"error":"The monthly limit is reached"}""" },
        { 401, """{"error":"the api key is not found"}""" }, // not RAWG's text
        { 401, """{"error":["The API key is not found"]}""" },
        { 401, """{"detail":"The API key is not found"}""" },
        { 401, "\"The API key is not found\"" },
        { 401, "<html>The API key is not found</html>" },
        { 401, "" },
        { 401, null }, // a body over the cap
        { 403, """{"error":"The API key is not found"}""" },
        { 403, "" },
    };

    [Theory]
    [MemberData(nameof(NotAboutTheKey))]
    public async Task Any_other_401_and_a_403_stop_RAWG_for_the_run_as_rate_limited_and_leave_the_keys_state_as_it_was(int status, string? body)
    {
        Known(5);
        Assert.Equal(KeyState.Working, await _library.CheckKeyAsync(OnlineSource.Rawg));
        _web.On("api.rawg.io", "/api/games", () =>
        {
            var answer = body is null ? WebTests.Zeros(WebSource.Cap + 1, saysLength: false) : FakeWeb.Text(body);
            answer.StatusCode = (HttpStatusCode)status;
            return answer;
        });

        await Pass();

        Assert.Equal(2, _web.Sent.Count); // the check, and one search
        Assert.Equal(KeyState.Working, _library.GetKeyState(OnlineSource.Rawg));
        Assert.Equal([(OnlineSource.Rawg, OnlineFailure.RateLimited)], _failures);
        Assert.Contains(
            $"Online: RAWG stopped for this run: it asked for fewer requests ({status} from api.rawg.io /api/games, which " +
            "does not say that the key is wrong).", Log());
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online"));
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));

        // Every game waits for the next start, which asks again.
        Reopen();
        Assert.Equal(5, _library.CountPending(OnlineSource.Rawg));
        _web.AnswerRawg(_searches);
        await Pass();
        Assert.Equal(5L, Sql("SELECT COUNT(*) FROM online WHERE link_rule = 'exact'"));
    }

    // --- Fetched once: an answer that cannot be used is never stored as "none" (design, "Fetched-once failure classes").

    [Theory]
    [InlineData("search", "<html>not today</html>")]
    [InlineData("search", "")]
    [InlineData("search", "[]")]
    [InlineData("search", """{"detail":"Not found."}""")]
    [InlineData("search", """{"results":null}""")]
    [InlineData("search", """{"results":{"id":7,"name":"Doom"}}""")]
    [InlineData("search", """{"results":[{"id":7,"name":"Do""")] // cut short
    [InlineData("details", "<html>not today</html>")]
    [InlineData("details", """[{"id":7,"name":"Doom"}]""")]
    [InlineData("details", """{"name":"Doom"}""")]
    [InlineData("details", """{"id":7}""")]
    [InlineData("details", """{"id":7,"name":" "}""")]
    [InlineData("details", """{"id":8,"name":"Doom"}""")] // another game's
    [InlineData("details", """{"id":7,"name":"Doom","description":"\ud83d"}""")] // half of a pair, which is no text
    public async Task An_answer_that_cannot_be_read_stores_nothing_and_costs_its_game_alone(string which, string body)
    {
        var doom = AddByHand("Doom");
        var quake = AddByHand("Quake");
        _searches["Doom"] = [new(7, "Doom")];
        _searches["Quake"] = [new(9, "Quake")];
        Broken("Doom", 7, which, () => FakeWeb.Text(body));

        await Pass();

        KnownOnly(doom, LinkState.NotAsked);
        Assert.Equal("|1", Sql($"SELECT COALESCE(link_rule, '') || '|' || failed_runs FROM online WHERE game_id = {doom}"));
        Assert.Equal(LinkState.Linked, Info(quake).Link);
        Assert.Equal([quake], Assert.Single(_dataChanged));
        Assert.Empty(_failures);
        Assert.Contains(
            $"Online: a RAWG answer about \"Doom\" could not be read (200 from api.rawg.io {(which == "search" ? "/api/games" : "/api/games/7")}); " +
            "asked again at the next start, after the others.", Log());
    }

    [Theory]
    [InlineData("search")]
    [InlineData("details")]
    public async Task An_answer_over_16_MB_leaves_its_game_pending_and_the_others_are_written(string which)
    {
        var games = Known(3);
        Broken("Game 2", 20, which, () => WebTests.Zeros(WebSource.Cap + 1, saysLength: true));

        await Pass();

        Assert.Equal([games[0], games[2]], Assert.Single(_dataChanged));
        Assert.Equal("|1", Sql($"SELECT COALESCE(link_rule, '') || '|' || failed_runs FROM online WHERE game_id = {games[1]}"));
        Assert.Contains(
            $"Online: a RAWG answer about \"Game 2\" could not be read (an answer over 16 MB from api.rawg.io {(which == "search" ? "/api/games" : "/api/games/20")}); " +
            "asked again at the next start, after the others.", Log());
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg)); // skipped for the rest of the run
        Assert.Empty(_failures);
    }

    [Theory]
    [InlineData("search", 400)]
    [InlineData("details", 404)]
    public async Task A_game_whose_answer_cannot_be_used_is_asked_about_once_a_start_last_at_the_next_and_its_failures_are_forgotten_on_a_success(
        string which, int status)
    {
        var failing = Known(3)[0];
        Broken("Game 1", 10, which, () => new((HttpStatusCode)status));

        await Pass();
        await Pass(); // again in the same start: it is skipped

        Assert.Single(Searched(), "Game 1");
        KnownOnly(failing, LinkState.NotAsked);
        Assert.Equal("|1", Sql($"SELECT COALESCE(link_rule, '') || '|' || failed_runs FROM online WHERE game_id = {failing}"));
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
        Assert.Contains(
            $"Online: a RAWG answer about \"Game 1\" could not be read ({status} from api.rawg.io {(which == "search" ? "/api/games" : "/api/games/10")}); " +
            "asked again at the next start, after the others.", Log());
        Assert.Empty(_failures);

        // At the next start, after games that have not failed, though it came into the library before them.
        _web.AnswerRawg(_searches);
        Reopen();
        Known(5);
        Assert.Equal(3, _library.CountPending(OnlineSource.Rawg));
        var before = Searched().Count;
        await Pass();

        Assert.Equal(["Game 4", "Game 5", "Game 1"], Searched().Skip(before));
        Assert.Equal("exact|0|About Game 1", Sql($"SELECT link_rule || '|' || failed_runs || '|' || summary FROM online WHERE game_id = {failing}"));
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
    }

    [Fact]
    public async Task Three_games_in_a_row_whose_details_cannot_be_used_stop_RAWG_though_each_search_was_answered()
    {
        Known(5);
        _web.On("api.rawg.io", "/api/games/", FakeWeb.Status(HttpStatusCode.NotFound));

        await Pass();

        Assert.Equal(["Game 1", "Game 2", "Game 3"], Searched());
        Assert.Equal(6, _web.Sent.Count);
        Assert.Equal([(OnlineSource.Rawg, OnlineFailure.Error)], _failures);
        Assert.Contains("Online: RAWG stopped for this run: 3 games in a row could not be read (404 from api.rawg.io /api/games/30).", Log());
        Assert.Equal(0, _library.CountPending(OnlineSource.Rawg));
        Assert.Equal(3L, Sql("SELECT COUNT(*) FROM online WHERE failed_runs = 1 AND link_rule IS NULL")); // one for each game
        Assert.Equal(3L, Sql("SELECT COUNT(*) FROM online"));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Rawg)); // not refused

        Reopen();
        Assert.Equal(5, _library.CountPending(OnlineSource.Rawg)); // a new start asks again
    }

    [Fact]
    public async Task A_game_with_all_its_answers_between_those_that_fail_keeps_RAWG_going()
    {
        Known(8);
        foreach (var fails in (int[])[1, 2, 4, 5, 7, 8])
            _web.On("api.rawg.io", $"/api/games/{fails}0", FakeWeb.Status(HttpStatusCode.NotFound));

        await Pass();

        Assert.Equal(8, Searched().Count);
        Assert.Empty(_failures);
        Assert.Equal(2L, Sql("SELECT COUNT(*) FROM online WHERE link_rule = 'exact'"));
        Assert.Equal(6L, Sql("SELECT COUNT(*) FROM online WHERE failed_runs = 1"));
    }

    [Theory]
    [InlineData("/api/games", 1)] // every request
    [InlineData("/api/games/", 2)] // the details alone: the searches are answered
    public async Task Requests_refused_with_a_400_across_10_starts_settle_no_game_and_cost_each_start_at_most_3_games(string path, int requests)
    {
        var games = Known(30);
        _web.On("api.rawg.io", path, FakeWeb.Status(HttpStatusCode.BadRequest));

        for (var start = 1; start <= 10; start++)
        {
            var (sent, searched) = (_web.Sent.Count, Searched().Count);
            await Pass();
            Assert.Equal(3, Searched().Count - searched);
            Assert.Equal(3 * requests, _web.Sent.Count - sent);
            Reopen();
        }

        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM online WHERE link_rule IS NOT NULL"));
        Assert.Equal(30, _library.CountPending(OnlineSource.Rawg));
        Assert.All(games, game => Assert.Equal(LinkState.NotAsked, Info(game).Link));
        // Three other games each time, since one that failed is asked about after the others.
        Assert.Equal(30L, Sql("SELECT COUNT(*) FROM online WHERE failed_runs = 1"));
        Assert.Equal(10, _failures.Count);
        Assert.All(_failures, failure => Assert.Equal((OnlineSource.Rawg, OnlineFailure.Error), failure));
    }

    [Fact]
    public async Task Refresh_data_counts_a_games_failed_starts_from_none_again_and_a_later_pass_of_the_run_asks_about_it_too()
    {
        var doom = AddByHand("Doom");
        Sql($"INSERT INTO online (game_id, failed_runs) VALUES ({doom}, 4)");
        Broken("Doom", 7, "search", () => FakeWeb.Text("<html>not today</html>"));
        await Pass();
        Assert.Equal("0|5", Counts());

        // It cannot read the answer either, and that counts for nothing (C21): what is left is what it began with.
        Assert.False(await _time.RunWithClock(_library.RefreshDataAsync(_library.GetGames().Single(), StoreLanguage.English)));
        Assert.Equal("1|0", Counts());

        await Pass();
        Assert.Equal("1|1", Counts());
        Assert.Equal(["Doom", "Doom", "Doom"], Searched());

        object? Counts() => Sql("SELECT generation || '|' || failed_runs FROM online");
    }

    // --- Helpers.

    int _added; // games added by hand so far, each with an executable of its own

    // A game added by hand, with no cover: its executable does not exist. Its id.
    long AddByHand(string name) =>
        _library.AddManualGame($@"C:\Games\Hand {Interlocked.Increment(ref _added)}\game.exe", name).Game!.Id;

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

    // Games added by hand, "Game 1" to "Game {count}", each of which RAWG finds by its name: its id there is ten times
    // its number, with a description and a genre. Those already in the library are not added again. Their ids here.
    List<long> Known(int count)
    {
        for (var game = 1; game <= count; game++)
        {
            if (_searches.TryAdd($"Game {game}", [new(game * 10, $"Game {game}", Description: $"About Game {game}", Genres: [(2, "Shooter")])]))
                AddByHand($"Game {game}");
        }
        return [.. Enumerable.Range(1, count).Select(game => (long)Sql($"SELECT id FROM games WHERE name = 'Game {game}'")!)];
    }

    // Nothing is known of the game but how, and to what, it is linked.
    void KnownOnly(long game, LinkState link, RawgEntry? entry = null)
    {
        var info = Info(game);
        Assert.Equal(new GameInfo(null, null, null, info.Genres, link, entry), info);
        Assert.Empty(info.Genres);
    }

    // RAWG's answer to the search for this name, or to the request for the details of this id, is another one; the
    // rest is answered as before.
    void Broken(string name, long id, string which, Func<HttpResponseMessage> answer)
    {
        if (which == "details")
        {
            _web.On("api.rawg.io", $"/api/games/{id}", answer);
            return;
        }
        _web.On("api.rawg.io", "/api/games", (request, _) => Task.FromResult(
            FakeWeb.Rawg.SearchTerm(request.RequestUri!) is not { } term ? Details(request.RequestUri!)
            : term == name ? answer()
            : FakeWeb.Rawg.Search(request.RequestUri!, _searches.GetValueOrDefault(term) ?? [])));

        HttpResponseMessage Details(Uri address) => FakeWeb.Rawg.Game(
            _searches.Values.SelectMany(found => found).Single(game => address.AbsolutePath == $"/api/games/{game.Id}"));
    }

    // The names RAWG was searched for so far, in order.
    List<string> Searched() => [.. _web.Sent.Select(request => FakeWeb.Rawg.SearchTerm(request.Uri)).OfType<string>()];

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
