using System.Net;
using System.Web;
using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// The online sources through the life of one library, all of them together: a first start without keys, one with them,
// the player's commands, and a later start with nothing left to ask. The database is a real one, Steam is a made-up
// folder of 30 games, 10 more are added by hand, and the network is FakeWeb. What each source does by itself, and what
// each failure costs, is in its own tests.
public sealed class OnlineFlowTests : IDisposable
{
    const int FirstApp = 990000000; // "Steam 1" is the app after it
    const string Valve = "shared.steamstatic.com", Store = "store.steampowered.com";

    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly List<Uri> _valves = []; // the pictures Valve's CDN was asked for
    Library _library;

    // RAWG and SteamGridDB, made up: the games a search for each name finds, and SteamGridDB's pictures at each path.
    readonly Dictionary<string, FakeWeb.Rawg.Record[]> _searches = [];
    readonly Dictionary<string, (long Id, string Name)[]> _found = [];
    readonly Dictionary<string, FakeWeb.Sgdb.Picture[]> _pictures = [];

    // Made up, and different in every run.
    readonly string _sgdbKey = $"sgdb{Guid.NewGuid():N}", _rawgKey = $"rawg{Guid.NewGuid():N}";

    public OnlineFlowTests()
    {
        // "Steam 1" to "Steam 30": by turns an adventure and an action game. What Valve's CDN lacks of them, the covers
        // of the last three and the hero art of every tenth (FromValve), SteamGridDB has.
        SteamTests.WriteLibraryFoldersOf(Steam, Steam);
        foreach (var at in Enumerable.Range(1, 30)) SteamTests.WriteManifest(Steam, FirstApp + at, $"Steam {at}");
        SteamTests.WriteAppCacheOf(Steam, [.. Enumerable.Range(1, 30).Select(at =>
            SteamTests.App(FirstApp + at, "Game", [SteamTests.Block("genres", ("0", at % 2 == 0 ? 1 : 25))]))]);
        foreach (var at in new[] { 28, 29, 30 }) _pictures[$"/grids/steam/{FirstApp + at}"] = [LinkTests.Grid(at)];
        foreach (var at in new[] { 10, 20, 30 }) _pictures[$"/heroes/steam/{FirstApp + at}"] = [LinkTests.Hero(at)];

        // "Hand 1" to "Hand 10", added by hand: RAWG has the first eight under a longer name, which SteamGridDB knows them
        // by too. The ninth only SteamGridDB knows. For the tenth RAWG finds another game.
        foreach (var at in Enumerable.Range(1, 8))
        {
            _searches[$"Hand {at}"] =
                [new(at, $"Hand {at}: Gold Edition (2001)", "2001-02-03", 5, $"<p>About Hand {at}.</p>", ["A Studio"], [(4, "Action"), (5, "RPG")])];
            Knows($"Hand {at}: Gold Edition", at);
        }
        Knows("Hand 9", 9);
        _searches["Hand 10"] = [new(50, "Something Else")];
        // What "Hand 1" is in truth.
        _searches["The Real One"] = [new(100, "The Real One", "1999-09-09", 7, "<p>About the real one.</p>", ["B Studio"], [(3, "Adventure")])];
        Knows("The Real One", 100);

        _web = new(_time);
        _web.On(Store, "/api/appdetails", (request, _) =>
        {
            var asked = HttpUtility.ParseQueryString(request.RequestUri!.Query);
            return Task.FromResult(FakeWeb.Store.AppDetails(asked["appids"]!, $"About {asked["appids"]} in {asked["l"]}."));
        });
        _library = Open();
    }

    string Steam => Path.Combine(_root, "Steam");
    string Data => Path.Combine(_root, "data");

    // Whatever a test did, no file of the launcher's holds a key (AC 3).
    public void Dispose()
    {
        _library.Dispose();
        var holding = KeyTests.FilesContaining(Data, _sgdbKey).Concat(KeyTests.FilesContaining(Data, _rawgKey)).ToList();
        Directory.Delete(_root, recursive: true);
        Assert.Empty(holding);
    }

    Library Open() => Library.Open(Data, time: _time, steamFolder: Steam, fetchCover: FromValve, web: _web);

    Task<byte[]> FromValve(Uri address)
    {
        lock (_valves) _valves.Add(address);
        var at = int.Parse(address.Segments[^2].TrimEnd('/')) - FirstApp;
        var hero = address.AbsolutePath.EndsWith("/library_hero.jpg");
        return (hero ? at % 10 == 0 : at > 27)
            ? Task.FromException<byte[]>(new HttpRequestException("Not found.", null, HttpStatusCode.NotFound))
            : Task.FromResult(Valves(at, hero));
    }

    // Valve's picture of "Steam {at}".
    static byte[] Valves(int at, bool hero) => CoverTests.Png(hero ? 96 : 60, hero ? 31 : 90, blue: (byte)at);

    [Fact]
    public async Task A_library_gets_all_there_is_from_the_first_start_with_keys_on_and_a_later_start_asks_for_nothing()
    {
        // 1. No keys (AC 4, C1, N4): Valve alone is asked, and what its files say is known.
        _web.Forbid(OnlineSource.Rawg);
        _web.Forbid(OnlineSource.SteamGridDb);
        await Start();
        foreach (var at in Enumerable.Range(1, 10)) AddByHand($"Hand {at}");

        Assert.Equal([new Genre(4, "Action")], Info("Steam 2").Genres);
        Assert.Equal(Valves(2, hero: true), await Hero("Steam 2"));
        Assert.Equal("About 990000002 in english.", await Text("Steam 2"));
        Assert.Equal((LinkState.NotAsked, null, 0), (Info("Hand 1").Link, Info("Hand 1").Entry, Info("Hand 1").Genres.Count));
        Assert.Null(await Hero("Hand 1"));
        Assert.Null(await Text("Hand 1"));
        Assert.Equal([Store], _web.Sent.Select(request => request.Uri.Host));
        Assert.Equal([Valve], _valves.Select(address => address.Host).Distinct());

        // 2. The player saves their keys, and the next start asks. The genres of all the games are in one list.
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _web.AnswerRawg(_searches);
        _web.AnswerSteamGridDb(_found, _pictures);
        _web.On("cdn2.steamgriddb.com", "/",
            (request, _) => Task.FromResult(FakeWeb.Bytes(LinkTests.PictureAt(request.RequestUri!.AbsolutePath))));
        await StartAgain();

        Assert.Equal(["Action", "Adventure", "RPG"], _library.GetGenres().Select(genre => genre.Name).Order());
        Assert.Equal(15, _library.GetGames(genre: 3).Count);
        Assert.Equal(15 + 8, _library.GetGames(genre: 4).Count);
        Assert.Equal(Enumerable.Range(1, 8).Select(at => $"Hand {at}"), _library.GetGames(genre: 5).Select(game => game.Name));

        // 3. A game has the art of what it is linked to, or of what its own name finds; a Steam game what Steam lacks.
        Assert.Equal((LinkState.Linked, "Hand 1: Gold Edition (2001)"), (Info("Hand 1").Link, Info("Hand 1").Entry!.Name));
        Assert.Equal(LinkTests.PictureAt("/grid/1.png"), Cover("Hand 1"));
        Assert.Equal(LinkTests.PictureAt("/hero/1.png"), await Hero("Hand 1"));
        Assert.Equal(LinkState.NoMatch, Info("Hand 9").Link);
        Assert.Equal(LinkTests.PictureAt("/grid/9.png"), Cover("Hand 9"));
        Assert.True(The("Hand 10").CoverIsIcon);
        Assert.Equal(Valves(1, hero: false), Cover("Steam 1"));
        Assert.Equal(LinkTests.PictureAt("/grid/30.png"), Cover("Steam 30"));
        Assert.Equal(LinkTests.PictureAt("/hero/30.png"), await Hero("Steam 30"));

        // 4. The player corrects a link, takes another away, and asks for the data of two games anew.
        var chosen = Assert.Single((await Run(_library.SearchRawgAsync("The Real One")))!);
        Assert.True(await Run(_library.LinkAsync(The("Hand 1"), chosen.Id)));
        Assert.Equal((LinkState.LinkedByPlayer, chosen, "About the real one."), (Info("Hand 1").Link, Info("Hand 1").Entry, Info("Hand 1").Summary));
        Assert.Equal(LinkTests.PictureAt("/grid/100.png"), Cover("Hand 1"));
        Assert.Equal(LinkTests.PictureAt("/hero/100.png"), await Hero("Hand 1"));
        Assert.True(_library.Unlink(The("Hand 2")));
        Assert.Equal((LinkState.UnlinkedByPlayer, null, true), (Info("Hand 2").Link, Info("Hand 2").Entry, The("Hand 2").CoverIsIcon));
        Assert.Null(await Hero("Hand 2"));
        _searches["Hand 3"] = [_searches["Hand 3"][0] with { Description = "Said anew." }];
        Assert.True(await Run(_library.RefreshDataAsync(The("Hand 3"), StoreLanguage.English)));
        Assert.Equal((LinkState.Linked, "Said anew."), (Info("Hand 3").Link, Info("Hand 3").Summary));
        Assert.True(await Run(_library.RefreshDataAsync(The("Steam 30"), StoreLanguage.English)));
        Assert.Equal("About 990000030 in english.", await Text("Steam 30"));

        // 5. Once every page has been opened, all of it is the launcher's own, and a later start asks for none of it (AC 16).
        var pages = await Pages();
        var (sent, valves) = (_web.Sent.Count, _valves.Count);
        await StartAgain();

        Assert.Equal(pages, await Pages());
        Assert.Equal(sent, _web.Sent.Count);
        // Steam may have a cover by now where SteamGridDB stands in, and is asked at every refresh, as it always was.
        Assert.Equal([28, 29, 30],
            _valves.Skip(valves).Where(address => address.AbsolutePath.EndsWith("/library_600x900.jpg"))
                .Select(address => int.Parse(address.Segments[^2].TrimEnd('/')) - FirstApp).Order());
        Assert.Equal(valves + 3, _valves.Count);
    }

    // 6. Each source refuses its key in one start and does not answer in another; what a command of the player's comes
    // to is told in the log too. Dispose looks for the keys.
    [Fact]
    public async Task No_file_holds_a_key_after_refused_keys_timeouts_and_a_crash()
    {
        AddByHand("Hand 1");
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        FakeWeb.Answer refused = (_, _) => Task.FromResult(FakeWeb.Rawg.Error(HttpStatusCode.Unauthorized, "The API key is not found"));
        _web.FailAll(OnlineSource.Rawg, refused);
        _web.FailAll(OnlineSource.SteamGridDb, FakeWeb.TimesOut);
        await Start();
        Assert.Null(await Run(_library.SearchRawgAsync("Hand 1")));
        Assert.Equal((KeyState.Refused, KeyState.Unchecked), (_library.GetKeyState(OnlineSource.Rawg), _library.GetKeyState(OnlineSource.SteamGridDb)));

        _library.SetKey(OnlineKey.Rawg, _rawgKey);
        _web.FailAll(OnlineSource.Rawg, FakeWeb.TimesOut);
        _web.FailAll(OnlineSource.SteamGridDb, FakeWeb.Status(HttpStatusCode.Unauthorized));
        await StartAgain();
        Assert.False(await Run(_library.LinkAsync(The("Hand 1"), 1)));
        Assert.Equal((KeyState.Unchecked, KeyState.Refused), (_library.GetKeyState(OnlineSource.Rawg), _library.GetKeyState(OnlineSource.SteamGridDb)));

        Library.RecordCrash(Data, new InvalidOperationException("Something nobody foresaw."), _time);
        _library.Dispose();

        // The search sees what is there.
        Assert.All(
            [
                "RAWG stopped for this run: the key was refused (401 from api.rawg.io /api/games).",
                "SteamGridDB stopped for this run: the key was refused (401 from www.steamgriddb.com /api/v2/search/autocomplete/hand%201).",
                "\"Hand 1\" could not be linked to RAWG 1, and stays as it is (no answer in time from api.rawg.io /api/games/1).",
                "Something nobody foresaw.",
            ],
            line => Assert.NotEmpty(KeyTests.FilesContaining(Data, line)));
    }

    // --- Helpers.

    // SteamGridDB finds this game by its name, and has a cover and hero art of it.
    void Knows(string name, int id)
    {
        _found[Rawg.Normalise(name)] = [(id, name)];
        (_pictures[$"/grids/game/{id}"], _pictures[$"/heroes/game/{id}"]) = ([LinkTests.Grid(id)], [LinkTests.Hero(id)]);
    }

    // A start of the launcher: the online sources, a refresh, and all that comes of the two.
    async Task Start()
    {
        _library.StartOnlineSources();
        Assert.Equal([new RefreshResult("Steam", null)], await _library.Refresh());
        await SteamTests.Eventually(() => _library.Online.CoversSettled("Steam"));
        _library.AskOnlineAgain();
        await _time.RunWithClock(_library.Online.Pass, step: 250);
    }

    async Task StartAgain()
    {
        _library.Dispose();
        _library = Open();
        await Start();
    }

    // A game added by hand, with its executable's icon for a cover.
    void AddByHand(string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "games", name)).FullName;
        _library.AddManualGame(CoverTests.WriteExecutableWithIcon(Path.Combine(folder, "game.exe"), CoverTests.Png(64, 64)), name);
    }

    Game The(string name) => _library.GetGames().Single(game => game.Name == name);

    GameInfo Info(string name) => _library.GetInfo(The(name));

    byte[] Cover(string name) => File.ReadAllBytes(The(name).Cover!);

    async Task<byte[]?> Hero(string name) =>
        await Run(_library.GetHeroAsync(The(name))) is { } file ? File.ReadAllBytes(file) : null;

    Task<string?> Text(string name) => Run(_library.GetSteamDescriptionAsync(The(name), StoreLanguage.English));

    // Every page of the library, opened once: each as all it shows, the pictures by their files.
    async Task<List<string>> Pages()
    {
        var pages = new List<string>();
        foreach (var game in _library.GetGames())
        {
            var info = _library.GetInfo(game);
            pages.Add(string.Join("; ",
                game.Name, game.Cover, info.Link, info.Entry, info.Summary, info.Developer, info.Released,
                string.Join(", ", info.Genres.Select(genre => genre.Name)),
                await Run(_library.GetHeroAsync(game)),
                await Run(_library.GetSteamDescriptionAsync(game, StoreLanguage.English))));
        }
        return pages;
    }

    Task<T> Run<T>(Task<T> call) => _time.RunWithClock(call, step: 250);
}
