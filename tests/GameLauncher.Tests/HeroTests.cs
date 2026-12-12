using System.Diagnostics;
using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// The hero art of Steam games: the wide picture across the top of a game's page. Steam is a made-up folder tree, as
// in SteamTests, with Steam's cache of library pictures in it where a test puts one there.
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

    public HeroTests()
    {
        SteamTests.WriteLibraryFoldersOf(Steam, Steam);
        _library = Open();
    }

    string Steam => Path.Combine(_root, "Steam");
    string Data => Path.Combine(_root, "data");
    string Heroes => Path.Combine(Data, "heroes");

    public void Dispose()
    {
        foreach (var library in _opened) library.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    Library Open()
    {
        var library = Library.Open(Data, _processes, _time, Steam, address =>
        {
            if (!address.AbsoluteUri.EndsWith("/library_hero.jpg", StringComparison.Ordinal))
                return new TaskCompletionSource<byte[]>().Task;
            lock (_asked) _asked.Add(address.AbsoluteUri);
            return _heroArt(address);
        });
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
    public async Task A_game_added_by_hand_has_no_hero_art()
    {
        var game = _library.AddManualGame(Path.Combine(_root, "Hollow", "hollow.exe"), "Hollow").Game!;

        Assert.Null(await _library.GetHeroAsync(game));
        Assert.Empty(Asked());
        Assert.False(Directory.Exists(Heroes));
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

    // The lines of the log so far that are about hero art. The library may be writing one at this very moment.
    List<string> HeroLines()
    {
        var file = Assert.Single(Directory.GetFiles(_library.LogFolder));
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return [.. reader.ReadToEnd().Split(Environment.NewLine).Where(line => line.Contains("hero art"))];
    }

    // Waits, in real time, for something that is on its way.
    static async Task Eventually(Func<bool> there)
    {
        for (var waited = Stopwatch.StartNew(); !there(); await Task.Delay(10))
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(15), "What the test waited for never came.");
    }
}
