using System.Diagnostics;
using System.Text;
using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;
using Pair = (string Key, object Value);

namespace GameLauncher.Tests;

// Steam here is a folder tree that the tests write themselves, laid out the way a real installation is. Every id
// and name in it is made up, except the one entry the launcher knows by its id.
public sealed class SteamTests : IDisposable
{
    const int CommonRedistributables = 228980;

    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly SessionTests.FakeProcesses _processes = new();
    readonly FakeTimeProvider _time = new();
    readonly List<Library> _opened = [];

    // The network, as far as the launcher uses one: the bytes of a cover for its address. No test reaches a real
    // one. Unless a test says otherwise it never answers, so a test that is not about covers sees none arrive.
    readonly List<Uri> _asked = [];
    Func<Uri, Task<byte[]>> _network = _ => new TaskCompletionSource<byte[]>().Task;

    string Steam => Path.Combine(_root, "Steam");
    string OtherDrive => Path.Combine(_root, "Other drive", "SteamLibrary");

    public void Dispose()
    {
        foreach (var library in _opened) library.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    Library Open()
    {
        var library = Library.Open(Path.Combine(_root, "data"), _processes, _time, Steam, address =>
        {
            lock (_asked) _asked.Add(address);
            return _network(address);
        });
        _opened.Add(library);
        return library;
    }

    static void AssertRefreshed(IReadOnlyList<RefreshResult> results) =>
        Assert.Equal([("Steam", null)], results.Select(result => (result.Source, result.Failure)));

    static IEnumerable<string> Names(Library library) => library.GetGames().Select(game => game.Name);

    // Every game of the library, the ones that are not installed too.
    static IEnumerable<string> AllNames(Library library) =>
        library.GetGames(includeNotInstalled: true).Select(game => game.Name);

    [Fact]
    public async Task Games_in_two_library_folders_under_different_roots_are_both_found()
    {
        WriteLibraryFolders(Steam, OtherDrive);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(OtherDrive, 990000020, "Сад \"Полдень\": Remastered");
        var library = Open();

        var results = await library.Refresh();

        AssertRefreshed(results);
        Assert.Equal(["Lantern Tides", "Сад \"Полдень\": Remastered"], Names(library));

        // They are part of the library from then on: there when it is opened again, before any refresh.
        library.Dispose();
        Assert.Equal(["Lantern Tides", "Сад \"Полдень\": Remastered"], Names(Open()));
    }

    [Fact]
    public async Task A_game_seen_again_is_brought_up_to_date_and_not_added_twice()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides (Early Access)");
        var library = Open();
        await library.Refresh();
        var first = library.GetGames().Single();

        WriteManifest(Steam, 990000010, "Lantern Tides");
        await library.Refresh();

        var again = library.GetGames().Single();
        Assert.Equal("Lantern Tides", again.Name);
        Assert.Equal(first.Id, again.Id);
    }

    [Fact]
    public async Task The_library_reports_a_change_when_a_refresh_finds_something_new_and_not_when_it_finds_the_same()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        var library = Open();
        var changes = 0;
        library.Changed += () => Interlocked.Increment(ref changes);

        await library.Refresh();
        Assert.Equal(1, changes);

        await library.Refresh();
        Assert.Equal(1, changes);

        WriteManifest(Steam, 990000020, "Paper Comet");
        await library.Refresh();
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task A_partially_installed_app_is_not_returned()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides", stateFlags: 4); // fully installed
        WriteManifest(Steam, 990000020, "Paper Comet", stateFlags: 4 | 2); // fully installed, an update is waiting
        WriteManifest(Steam, 990000030, "Quiet Meridian", stateFlags: 2); // queued: nothing usable on disk yet
        WriteManifest(Steam, 990000040, "Moss and Gears", stateFlags: 1024 | 2); // being downloaded
        WriteManifest(Steam, 990000050, "Salt Atlas", stateFlags: 512 | 2); // download paused
        var library = Open();

        await library.Refresh();

        Assert.Equal(["Lantern Tides", "Paper Comet"], Names(library).Order());
    }

    [Fact]
    public async Task A_redistributable_or_runtime_entry_is_not_returned()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, CommonRedistributables, "Steamworks Common Redistributables");
        WriteManifest(Steam, 990000030, "Tin Runtime 3.0");
        WriteManifest(Steam, 990000040, "Lantern Tides Soundtrack");
        WriteManifest(Steam, 990000050, "Pixel Easel");
        // Only Steam's app cache knows what kind of thing an app is; a manifest does not say.
        WriteAppCache(
            (990000010, "Game"),
            (CommonRedistributables, "Tool"),
            (990000030, "Tool"),
            (990000040, "Music"),
            (990000050, "Application"), // software is listed, as Steam's own library lists it
            (990000090, "Tool")); // known to Steam, not installed
        var library = Open();

        AssertRefreshed(await library.Refresh());

        Assert.Equal(["Lantern Tides", "Pixel Easel"], Names(library).Order());
    }

    [Fact]
    public async Task Without_a_readable_app_cache_the_common_redistributables_are_still_not_returned()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, CommonRedistributables, "Steamworks Common Redistributables");
        WriteManifest(Steam, 990000030, "Tin Runtime 3.0");
        Directory.CreateDirectory(Path.Combine(Steam, "appcache"));
        File.WriteAllText(Path.Combine(Steam, "appcache", "appinfo.vdf"), "A layout no launcher has seen yet.");
        var library = Open();

        AssertRefreshed(await library.Refresh());

        // What nothing says is a tool is listed rather than lost; the log says why.
        Assert.Equal(["Lantern Tides", "Tin Runtime 3.0"], Names(library).Order());
        Assert.Contains("app cache", File.ReadAllText(Assert.Single(Directory.GetFiles(library.LogFolder))));
    }

    [Theory]
    [InlineData("\"AppState\"\n{\n\t\"appid\"\t\t\"990000020\"\n\t\"name\"\t\t\"Paper Co")] // cut off mid-write
    [InlineData("\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0")] // the zeros a power loss leaves behind
    [InlineData("")]
    // An id that is no number: it would end up in a link for Steam, in a file's path and in a network address.
    [InlineData("\"AppState\"\n{\n\t\"appid\"\t\t\"99/../20\"\n\t\"name\"\t\t\"Paper Comet\"\n\t\"StateFlags\"\t\t\"4\"\n\t\"installdir\"\t\t\"app990000020\"\n}")]
    public async Task One_corrupt_app_manifest_skips_only_that_game(string corrupt)
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        WriteManifest(Steam, 990000030, "Quiet Meridian");
        File.WriteAllText(Path.Combine(Steam, "steamapps", "appmanifest_990000020.acf"), corrupt);
        var library = Open();

        AssertRefreshed(await library.Refresh());

        Assert.Equal(["Lantern Tides", "Quiet Meridian"], Names(library).Order());
        Assert.Contains("appmanifest_990000020.acf", File.ReadAllText(Assert.Single(Directory.GetFiles(library.LogFolder))));
    }

    [Fact]
    public async Task A_corrupt_library_folders_file_fails_the_Steam_integration_with_a_reason_while_manual_games_still_query_add_and_launch()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        var library = Open();
        await library.Refresh();

        File.WriteAllText(Path.Combine(Steam, "steamapps", "libraryfolders.vdf"), "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Prog");
        var results = await library.Refresh();

        Assert.Equal([new RefreshResult("Steam", RefreshFailure.FilesUnreadable)], results);
        Assert.Equal(["Lantern Tides"], Names(library)); // what was in the library is as it was
        AssertManualGamesWork(library);
    }

    [Fact]
    public async Task An_integration_that_exceeds_the_timeout_is_reported_as_failed_and_the_refresh_still_returns()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        var library = Open();
        using var stuck = new Stuck();
        library.Integrations.Add(stuck);
        var steamAnswered = new TaskCompletionSource();
        library.Changed += () => steamAnswered.TrySetResult();

        var refresh = library.Refresh();
        await steamAnswered.Task.WaitAsync(TimeSpan.FromSeconds(30)); // only the stuck one is still out
        Assert.False(refresh.IsCompleted);
        _time.Advance(Library.IntegrationTimeout);
        var results = await refresh;

        Assert.Equal([("Steam", null), ("Stuck", RefreshFailure.TimedOut)], results.Select(result => (result.Source, result.Failure)));
        Assert.Equal(["Lantern Tides"], Names(library));
    }

    [Fact]
    public async Task With_no_Steam_folder_at_all_the_refresh_succeeds_and_the_library_works()
    {
        var library = Open(); // nothing was written: the Steam folder does not exist

        AssertRefreshed(await library.Refresh());

        Assert.Empty(library.GetGames());
        AssertManualGamesWork(library);
    }

    // --- Settings. The Steam the tests hand to Open is the one detection finds; the player may point the launcher
    // at another.

    // A second Steam, installed where detection does not look. It has one game.
    string Unusual
    {
        get
        {
            var steam = Path.Combine(_root, "Unusual place", "Steam");
            WriteLibraryFoldersOf(steam, steam);
            WriteManifest(steam, 990000020, "Paper Comet");
            return steam;
        }
    }

    [Fact]
    public async Task With_an_override_set_Steam_games_are_discovered_from_that_folder_instead_of_the_detected_one()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        var library = Open();
        Assert.Null(library.SteamFolderOverride);

        library.SteamFolderOverride = Unusual;

        AssertRefreshed(await library.Refresh());
        Assert.Equal(["Paper Comet"], Names(library));
        // Detection goes on finding what it finds; it is just not asked.
        Assert.Equal(Unusual, library.SteamFolderOverride);
        Assert.Equal(Steam, library.DetectedSteamFolder);
        Assert.True(library.SteamFound);
    }

    [Fact]
    public async Task Clearing_the_override_returns_to_detection()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        var library = Open();
        library.SteamFolderOverride = Unusual;
        await library.Refresh();

        library.SteamFolderOverride = null;

        Assert.Null(library.SteamFolderOverride);
        AssertRefreshed(await library.Refresh());
        // The game of the folder that is no longer asked stays in the library: a refresh removes nothing. The Steam
        // asked now does not have it, so it is not installed as far as the launcher can tell.
        Assert.Equal(["Lantern Tides"], Names(library));
        Assert.Equal(["Lantern Tides", "Paper Comet"], AllNames(library));
    }

    [Fact]
    public async Task Settings_survive_reopening_the_library()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        var library = Open();
        Assert.Equal(InterfaceLanguage.System, library.InterfaceLanguage);
        library.SteamFolderOverride = Unusual;
        library.InterfaceLanguage = InterfaceLanguage.Russian;
        library.Dispose();

        library = Open();

        Assert.Equal(Unusual, library.SteamFolderOverride);
        Assert.Equal(InterfaceLanguage.Russian, library.InterfaceLanguage);
        // Not only remembered: the folder is the one a refresh asks.
        await library.Refresh();
        Assert.Equal(["Paper Comet"], Names(library));

        // A setting that was cleared stays cleared.
        library.SteamFolderOverride = null;
        library.InterfaceLanguage = InterfaceLanguage.System;
        library.Dispose();
        library = Open();
        Assert.Null(library.SteamFolderOverride);
        Assert.Equal(InterfaceLanguage.System, library.InterfaceLanguage);
    }

    [Theory]
    [InlineData(InterfaceLanguage.English)]
    [InlineData(InterfaceLanguage.Russian)]
    [InlineData(InterfaceLanguage.System)]
    public void The_interface_language_is_the_one_last_chosen(InterfaceLanguage chosen)
    {
        var library = Open();
        library.InterfaceLanguage = InterfaceLanguage.English;
        library.InterfaceLanguage = InterfaceLanguage.Russian;

        library.InterfaceLanguage = chosen;

        Assert.Equal(chosen, library.InterfaceLanguage);
    }

    [Fact]
    public async Task An_override_with_no_Steam_in_it_is_told_apart_and_its_refresh_finds_nothing()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        var library = Open();
        Assert.True(library.SteamFound);

        // A folder that is there and is not Steam's: one of its library folders, say.
        library.SteamFolderOverride = Directory.CreateDirectory(Path.Combine(_root, "SteamLibrary", "steamapps")).Parent!.FullName;

        Assert.False(library.SteamFound);
        AssertRefreshed(await library.Refresh());
        Assert.Empty(library.GetGames());

        // And one that is not there at all.
        library.SteamFolderOverride = Path.Combine(_root, "Drive that is not connected", "Steam");
        Assert.False(library.SteamFound);
        AssertRefreshed(await library.Refresh());

        library.SteamFolderOverride = null;
        Assert.True(library.SteamFound);
    }

    [Fact]
    public void With_no_Steam_detected_and_no_override_Steam_is_not_found()
    {
        var library = Open(); // nothing was written: the Steam folder does not exist

        Assert.False(library.SteamFound);
    }

    // What an empty library can truthfully say about Steam: whether it is there, and where the launcher looked. The
    // three cases differ in what the player should do next, so the library tells them apart.

    [Fact]
    public async Task Steam_that_is_found_with_no_games_is_reported_with_the_folder_it_is_in()
    {
        WriteLibraryFolders(Steam); // Steam, with no game installed
        var library = Open();

        AssertRefreshed(await library.Refresh());

        Assert.True(library.SteamFound);
        Assert.Equal(Steam, library.SteamFolder);
        Assert.Null(library.SteamFolderOverride);
        Assert.Empty(library.GetGames(includeNotInstalled: true, view: View.Steam));
    }

    [Fact]
    public async Task Steam_that_is_not_found_is_reported_with_the_folder_that_was_looked_in()
    {
        var library = Open(); // detection names a folder that has no Steam in it

        AssertRefreshed(await library.Refresh());

        Assert.False(library.SteamFound);
        Assert.Equal(Steam, library.SteamFolder);
        Assert.Null(library.SteamFolderOverride);
    }

    [Fact]
    public async Task A_chosen_folder_without_Steam_is_reported_as_the_folder_looked_in_and_the_detected_one_is_not()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        var library = Open();
        var chosen = Directory.CreateDirectory(Path.Combine(_root, "Not Steam")).FullName;

        library.SteamFolderOverride = chosen;

        AssertRefreshed(await library.Refresh());
        Assert.False(library.SteamFound);
        Assert.Equal(chosen, library.SteamFolder);
        Assert.Equal(chosen, library.SteamFolderOverride);
        Assert.Equal(Steam, library.DetectedSteamFolder);

        // Back to detection: Steam is found where it was detected.
        library.SteamFolderOverride = null;
        Assert.True(library.SteamFound);
        Assert.Equal(Steam, library.SteamFolder);
    }

    // --- Covers. They are looked for once the games are in the library: in Steam's own cache of library pictures
    // first, and on the network when the cache does not have one.

    // Where the app cache says an app's cover is: a plain name for older apps, and for newer ones a name inside a
    // folder that is named by a hash.
    const string PlainCover = "library_600x900.jpg";
    const string HashedCover = "0123456789abcdef0123456789abcdef01234567/library_capsule.jpg";

    const string CoverAddresses = "https://shared.steamstatic.com/store_item_assets/steam/apps/";

    [Fact]
    public async Task A_discovered_game_whose_cover_is_in_the_local_cache_gets_a_cover_file_inside_the_data_folder()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        WriteAppCache((990000010, "Game", PlainCover), (990000020, "Game", HashedCover));
        var lanternTides = WriteCachedCover(990000010, PlainCover, CoverTests.Png(30, 45, red: 200));
        var paperComet = WriteCachedCover(990000020, HashedCover, CoverTests.Png(30, 45, green: 200));
        var library = Open();
        var changes = 0;
        library.Changed += () => Interlocked.Increment(ref changes);

        AssertRefreshed(await library.Refresh());
        var games = await WithCovers(library);

        Assert.All(games, game =>
        {
            Assert.False(game.CoverIsIcon);
            Assert.StartsWith(Path.Combine(_root, "data") + Path.DirectorySeparatorChar, game.Cover);
        });
        Assert.Equal(lanternTides, File.ReadAllBytes(games[0].Cover!));
        Assert.Equal(paperComet, File.ReadAllBytes(games[1].Cover!));
        Assert.Empty(_asked); // what the cache has is not asked of the network
        // The interface is told of the games, and then of each cover as it arrives.
        await Eventually(() => Volatile.Read(ref changes) == 3);

        // The covers are the launcher's own copies: they are there without Steam's, and before any refresh.
        library.Dispose();
        Directory.Delete(Path.Combine(Steam, "appcache"), recursive: true);
        Assert.Equal(games, Open().GetGames());
        Assert.Equal(lanternTides, File.ReadAllBytes(games[0].Cover!));
    }

    [Fact]
    public async Task With_the_cache_file_missing_the_cover_is_fetched_from_the_network_source()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        // Paper Comet is not in the app cache at all: its cover is asked for by the name covers have always had.
        WriteAppCache((990000010, "Game", HashedCover));
        var pictures = new Dictionary<string, byte[]>
        {
            [CoverAddresses + "990000010/" + HashedCover] = CoverTests.Png(30, 45, red: 200),
            [CoverAddresses + "990000020/" + PlainCover] = CoverTests.Png(30, 45, green: 200),
        };
        var answers = new TaskCompletionSource(); // the network is slow: it answers when the test lets it
        _network = async address =>
        {
            await answers.Task;
            return pictures[address.AbsoluteUri];
        };
        var library = Open();

        // Finding the games does not wait for their covers.
        AssertRefreshed(await library.Refresh().WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.Equal(["Lantern Tides", "Paper Comet"], Names(library));
        Assert.All(library.GetGames(), game => Assert.Null(game.Cover));

        answers.SetResult();
        var games = await WithCovers(library);

        Assert.Equal(pictures.Values, games.Select(game => File.ReadAllBytes(game.Cover!)));
        Assert.All(games, game => Assert.StartsWith(Path.Combine(_root, "data") + Path.DirectorySeparatorChar, game.Cover));
        Assert.Equal(pictures.Keys.Order(), Asked().Order());

        // A game that has its cover is not asked about again.
        await library.Refresh();
        await Task.Delay(200);
        Assert.Equal(2, Asked().Count);
    }

    [Theory]
    [InlineData("the network fails")]
    [InlineData("what arrives is not a picture")]
    public async Task With_the_cache_file_missing_and_the_network_failing_discovery_still_succeeds_the_game_has_no_cover_and_the_next_refresh_tries_again(string what)
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        _network = what == "the network fails"
            ? _ => Task.FromException<byte[]>(new HttpRequestException("Response status code does not indicate success: 404 (Not Found)."))
            : _ => Task.FromResult("<html><head><title>404 Not Found</title></head></html>"u8.ToArray());
        var library = Open();
        var changes = 0;
        library.Changed += () => Interlocked.Increment(ref changes);

        AssertRefreshed(await library.Refresh());
        await Eventually(() => LogOf(library).Contains("\"Lantern Tides\" has no cover")); // tried, and given up

        var game = Assert.Single(library.GetGames());
        Assert.Equal("Lantern Tides", game.Name);
        Assert.Null(game.Cover);
        Assert.False(Directory.Exists(Path.Combine(_root, "data", "covers"))); // nothing of what arrived was kept
        Assert.Equal(1, Volatile.Read(ref changes)); // the game was announced; no cover was

        // The next refresh tries again, and this time the network has it.
        var picture = CoverTests.Png(30, 45);
        _network = _ => Task.FromResult(picture);
        AssertRefreshed(await library.Refresh());

        Assert.Equal(picture, File.ReadAllBytes((await WithCovers(library)).Single().Cover!));
        Assert.Equal(2, Asked().Count);
    }

    [Fact]
    public async Task A_cached_cover_that_cannot_be_shown_is_fetched_from_the_network_instead()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteAppCache((990000010, "Game", PlainCover));
        WriteCachedCover(990000010, PlainCover, "Steam was still writing this."u8.ToArray());
        var picture = CoverTests.Png(30, 45);
        _network = _ => Task.FromResult(picture);
        var library = Open();

        await library.Refresh();

        Assert.Equal(picture, File.ReadAllBytes((await WithCovers(library)).Single().Cover!));
        Assert.Equal([CoverAddresses + "990000010/" + PlainCover], Asked());
    }

    [Theory]
    [InlineData("../../../../outside.jpg")]
    [InlineData(@"..\..\outside.jpg")]
    [InlineData("0123456789abcdef0123456789abcdef01234567/../../990000020/library_600x900.jpg")]
    [InlineData("//elsewhere.example/library_600x900.jpg")]
    [InlineData("library_600x900.jpg?size=2")]
    [InlineData("library_600x900.exe")]
    [InlineData("")]
    public async Task A_cover_path_of_no_known_shape_in_the_app_cache_is_not_followed(string path)
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteAppCache((990000010, "Game", path));
        // A file where the path would lead from the cache folder, when it leads anywhere on this disk: it must not
        // be picked up. (A path that starts with two slashes names another computer, and is left alone here too.)
        try
        {
            if (!Path.IsPathRooted(path)) WriteCachedCover(990000010, path, CoverTests.Png(30, 45, red: 200));
        }
        catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
        {
        }
        var picture = CoverTests.Png(30, 45);
        _network = _ => Task.FromResult(picture);
        var library = Open();

        await library.Refresh();

        // The cover goes by the plain name instead, in the cache and on the network.
        Assert.Equal(picture, File.ReadAllBytes((await WithCovers(library)).Single().Cover!));
        Assert.Equal([CoverAddresses + "990000010/" + PlainCover], Asked());
    }

    [Fact]
    public async Task Covers_are_fetched_a_few_at_a_time()
    {
        WriteLibraryFolders(Steam);
        for (var id = 990000010; id <= 990000160; id += 10) WriteManifest(Steam, id, $"Game {id}");
        var picture = CoverTests.Png(30, 45);
        int atOnce = 0, most = 0;
        _network = async _ =>
        {
            var now = Interlocked.Increment(ref atOnce);
            int seen;
            while ((seen = Volatile.Read(ref most)) < now) Interlocked.CompareExchange(ref most, now, seen);
            await Task.Delay(50);
            Interlocked.Decrement(ref atOnce);
            return picture;
        };
        var library = Open();

        await library.Refresh();
        Assert.Equal(16, (await WithCovers(library)).Count);

        Assert.InRange(most, 2, 4); // more than one at a time, and never a crowd
        Assert.Equal(16, Asked().Distinct().Count());
    }

    [Fact]
    public async Task A_cover_in_the_cache_does_not_wait_behind_covers_from_the_network()
    {
        WriteLibraryFolders(Steam);
        for (var id = 990000010; id <= 990000080; id += 10) WriteManifest(Steam, id, $"Game {id}");
        WriteManifest(Steam, 990000090, "Lantern Tides"); // the last one found, and the only one Steam has a picture of
        WriteAppCache((990000090, "Game", PlainCover));
        var picture = WriteCachedCover(990000090, PlainCover, CoverTests.Png(30, 45));
        var library = Open(); // the network of this test never answers

        await library.Refresh();

        Game LanternTides() => library.GetGames().Single(game => game.Name == "Lantern Tides");
        await Eventually(() => LanternTides().Cover is not null);
        Assert.Equal(picture, File.ReadAllBytes(LanternTides().Cover!));
    }

    // The addresses the network was asked for so far.
    List<string> Asked()
    {
        lock (_asked) return [.. _asked.Select(address => address.AbsoluteUri)];
    }

    // Covers arrive after the refresh that found their games has returned. Waits, in real time, for something
    // that is on its way.
    internal static async Task Eventually(Func<bool> there)
    {
        for (var waited = Stopwatch.StartNew(); !there(); await Task.Delay(10))
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(15), "What the test waited for never came.");
    }

    // The games of the library, once every one of them has its cover.
    static async Task<IReadOnlyList<Game>> WithCovers(Library library)
    {
        await Eventually(() => library.GetGames().All(game => game.Cover is not null));
        return library.GetGames();
    }

    // The log so far. The library may be writing a line at this very moment.
    static string LogOf(Library library)
    {
        var file = Assert.Single(Directory.GetFiles(library.LogFolder));
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }

    // A picture in Steam's own cache of library pictures, at the path the app cache gives for the app.
    byte[] WriteCachedCover(int id, string path, byte[] picture)
    {
        var file = Path.Combine(Steam, "appcache", "librarycache", id.ToString(), path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, picture);
        return picture;
    }

    // --- Launching. Steam starts the game, so all the launcher sees of it is processes coming and going in the
    // game's install folder.

    [Fact]
    public async Task Launching_a_Steam_game_asks_Steam_to_run_its_app_id()
    {
        var (library, game) = await OpenWithLanternTides();

        Assert.Null(library.Launch(game));

        Assert.Equal(["steam://rungameid/990000010"], _processes.Opened);
        Assert.Empty(_processes.Started); // nothing is started directly: that is Steam's part
    }

    [Fact]
    public async Task A_Steam_game_whose_process_appears_after_20_seconds_and_runs_45_minutes_has_a_45_minute_session()
    {
        var (library, game) = await OpenWithLanternTides();
        var changes = 0;
        library.Changed += () => changes++;

        library.Launch(game);
        Pass(TimeSpan.FromSeconds(20));
        Assert.Null(library.GetGames().Single().LastPlayed); // waiting for Steam is not playing
        var appeared = _time.GetUtcNow();
        _processes.Running.Add(InLanternTides(@"bin\lantern.exe"));
        Pass(TimeSpan.FromMinutes(45));
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));

        var played = library.GetGames().Single();
        Assert.Equal(TimeSpan.FromMinutes(45), played.TimePlayed);
        // The session starts when the process is noticed, a few seconds after it appeared, not when Steam was asked.
        Assert.InRange(played.LastPlayed!.Value, appeared, appeared + TimeSpan.FromSeconds(5));
        Assert.Equal(2, changes); // it opened, and it exited

        library.Dispose();
        Assert.Equal(TimeSpan.FromMinutes(45), Open().GetGames().Single().TimePlayed);
    }

    [Fact]
    public async Task A_Steam_game_is_starting_until_its_process_appears_and_running_until_it_has_exited()
    {
        var (library, game) = await OpenWithLanternTides();
        var announced = new List<RunState>(); // what the game was each time the library announced a change
        library.Changed += () => announced.Add(library.GetGames().Single().RunState);
        Assert.Equal(RunState.NotRunning, game.RunState);

        library.Launch(game);
        Assert.Equal(RunState.Starting, library.GetGames().Single().RunState);
        Pass(TimeSpan.FromSeconds(20));
        Assert.Equal(RunState.Starting, library.GetGames().Single().RunState);
        _processes.Running.Add(InLanternTides("lantern.exe"));
        Pass(TimeSpan.FromMinutes(5));
        Assert.Equal([RunState.Running], announced);
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));

        Assert.Equal([RunState.Running, RunState.NotRunning], announced);
    }

    [Fact]
    public async Task A_process_that_exits_and_is_replaced_by_another_from_the_same_folder_within_the_grace_period_stays_one_session()
    {
        var (library, game) = await OpenWithLanternTides();
        var gap = Library.SteamGrace - TimeSpan.FromSeconds(3);
        library.Launch(game);
        Pass(TimeSpan.FromSeconds(10));
        var appeared = _time.GetUtcNow();

        // The game's own launcher runs for half a minute; the game it starts shows up a little after it has left.
        _processes.Running.Add(InLanternTides("launcher.exe"));
        Pass(TimeSpan.FromSeconds(30));
        _processes.Running.Clear();
        Pass(gap);
        _processes.Running.Add(InLanternTides(@"bin\lantern.exe"));
        Pass(TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(30) - gap);
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));

        // One session, from the launcher's start to the game's end. Two sessions would leave the gap out of the
        // time played and move "last played" to the second one.
        var played = library.GetGames().Single();
        Assert.Equal(TimeSpan.FromMinutes(30), played.TimePlayed);
        Assert.InRange(played.LastPlayed!.Value, appeared, appeared + TimeSpan.FromSeconds(5));
    }

    // Steam updates a game before it starts it, however long that takes; or it waits for an answer, or was told no. The
    // launcher cannot tell which: it says that the game has not opened, and goes on looking for it.
    [Fact]
    public async Task A_Steam_game_that_has_not_opened_within_the_wait_is_named_as_late_and_is_recorded_once_it_opens()
    {
        var (library, game) = await OpenWithLanternTides();
        var changes = 0;
        library.Changed += () => changes++;

        Assert.Null(library.Launch(game));
        Pass(Library.SteamWait - TimeSpan.FromSeconds(10));
        Assert.Empty(library.LateGames);
        Assert.Equal(0, changes);

        Pass(TimeSpan.FromSeconds(20));
        Assert.Equal(["Lantern Tides"], library.LateGames);
        Assert.Equal(1, changes);
        var late = library.GetGames().Single();
        Assert.Equal(RunState.NotRunning, late.RunState);
        Assert.Equal(TimeSpan.Zero, late.TimePlayed);
        Assert.Null(late.LastPlayed);

        Pass(TimeSpan.FromMinutes(40));
        Assert.Equal(["Lantern Tides"], library.LateGames);
        Assert.Equal(1, changes); // said once
        var appeared = _time.GetUtcNow();
        _processes.Running.Add(InLanternTides("lantern.exe"));
        Pass(TimeSpan.FromMinutes(45));
        Assert.Empty(library.LateGames);
        Assert.Equal(2, changes);
        Assert.Equal(RunState.Running, library.GetGames().Single().RunState);
        var ended = _time.GetUtcNow();
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));

        // Looked for less often by then, it is noticed up to half a minute late; its end, as soon as any game's.
        var played = library.GetGames().Single();
        Assert.InRange(played.LastPlayed!.Value, appeared, appeared + TimeSpan.FromSeconds(30));
        Assert.InRange(played.LastPlayed!.Value + played.TimePlayed, ended, ended + TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_late_Steam_game_can_be_launched_again_and_is_recorded_once()
    {
        var (library, game) = await OpenWithLanternTides();
        library.Launch(game);
        Pass(Library.SteamWait + TimeSpan.FromMinutes(1));

        Assert.Null(library.Launch(game));

        Assert.Equal(2, _processes.Opened.Count); // Steam is asked again
        Assert.Empty(library.LateGames);
        Assert.Equal(RunState.Starting, library.GetGames().Single().RunState);
        _processes.Running.Add(InLanternTides("lantern.exe"));
        Pass(TimeSpan.FromMinutes(30));
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));

        // Still looked for by both launches, it would have two sessions, and an hour.
        Assert.Equal(TimeSpan.FromMinutes(30), library.GetGames().Single().TimePlayed);
    }

    [Fact]
    public async Task Only_a_process_inside_the_install_folder_is_the_game_however_its_path_is_cased()
    {
        var (library, game) = await OpenWithLanternTides();
        var common = Path.Combine(Steam, "steamapps", "common");
        _processes.Running.Add(Path.Combine(Steam, "steam.exe"));
        _processes.Running.Add(Path.Combine(common, "app990000010 2", "lantern.exe")); // "Game 2" is not inside "Game"
        _processes.Running.Add(Path.Combine(common, "app990000010.exe"));

        library.Launch(game);
        Pass(Library.SteamWait + TimeSpan.FromSeconds(30));
        Assert.Null(library.GetGames().Single().LastPlayed);

        // Windows does not care how a path is cased, and Steam and a process need not spell it the same way.
        _processes.Running.Add(InLanternTides("lantern.exe").ToUpperInvariant());
        library.Launch(game);
        Pass(TimeSpan.FromMinutes(10));
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));

        Assert.Equal(TimeSpan.FromMinutes(10), library.GetGames().Single().TimePlayed);
    }

    [Fact]
    public async Task Launching_a_Steam_game_again_while_it_is_awaited_or_running_is_refused_and_records_one_session()
    {
        var (library, game) = await OpenWithLanternTides();

        Assert.Null(library.Launch(game));
        Pass(TimeSpan.FromSeconds(10));
        Assert.Equal(LaunchFailure.AlreadyStarting, library.Launch(game));
        _processes.Running.Add(InLanternTides("lantern.exe"));
        Pass(TimeSpan.FromMinutes(10));
        var startedAt = library.GetGames().Single().LastPlayed;
        Assert.NotNull(startedAt);
        Assert.Equal(LaunchFailure.AlreadyRunning, library.Launch(game)); // its session is on
        Pass(TimeSpan.FromMinutes(20));
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));

        Assert.Single(_processes.Opened);
        var played = library.GetGames().Single();
        Assert.Equal(TimeSpan.FromMinutes(30), played.TimePlayed);
        Assert.Equal(startedAt, played.LastPlayed); // a second session would have started later

        // Once its session has ended, it can be launched again.
        Assert.Null(library.Launch(game));
        Assert.Equal(2, _processes.Opened.Count);
    }

    [Fact]
    public async Task A_Steam_session_cut_short_by_a_crash_is_closed_at_its_last_recorded_minute_on_the_next_open()
    {
        var (crashed, game) = await OpenWithLanternTides();
        _processes.Running.Add(InLanternTides("lantern.exe"));
        crashed.Launch(game);
        Pass(TimeSpan.FromSeconds(10)); // by now the process has been noticed
        Pass(new TimeSpan(0, 5, 30));

        var reopened = Open(); // the first library was never closed, as after a crash

        Assert.Equal(TimeSpan.FromMinutes(5), reopened.GetGames().Single().TimePlayed);

        // Closed for good: the crashed library is still watching in this test, and no longer moves the session.
        Pass(TimeSpan.FromMinutes(3));
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));
        Assert.Equal(TimeSpan.FromMinutes(5), reopened.GetGames().Single().TimePlayed);
    }

    [Fact]
    public async Task A_Steam_game_that_Windows_cannot_hand_to_Steam_returns_a_failure_reason_and_records_nothing()
    {
        var (library, game) = await OpenWithLanternTides();
        _processes.RefuseToStart = true; // Steam was removed after the game was found

        Assert.Equal(LaunchFailure.CouldNotOpenSteam, library.Launch(game));

        _processes.Running.Add(InLanternTides("lantern.exe"));
        Pass(TimeSpan.FromMinutes(5));
        Assert.Null(library.GetGames().Single().LastPlayed);

        // The failed launch does not stand in the way of the next one.
        _processes.RefuseToStart = false;
        Assert.Null(library.Launch(game));
    }

    // --- Uninstalled games. Steam takes an app's manifest away when it uninstalls the app; the launcher keeps the
    // game, marked not installed.

    [Fact]
    public async Task A_game_present_in_one_refresh_and_absent_in_the_next_is_still_in_the_library_marked_not_installed_with_its_time_played_intact()
    {
        var (library, played) = await OpenWithPlayedLanternTides();
        var changes = 0;
        library.Changed += () => Interlocked.Increment(ref changes);

        Uninstall(Steam, 990000010);
        AssertRefreshed(await library.Refresh());

        // The same game, with its time, its last session and its cover: only no longer installed.
        var kept = library.GetGames(includeNotInstalled: true).Single();
        Assert.Equal(played with { Installed = false }, kept);
        Assert.Equal(TimeSpan.FromMinutes(45), kept.TimePlayed);
        Assert.True(File.Exists(kept.Cover));
        Assert.Equal(1, changes);

        library.Dispose();
        Assert.Equal(kept, Open().GetGames(includeNotInstalled: true).Single());
    }

    // A game that is gone leaves the default view, and the player is told which: nothing else would say so.
    [Fact]
    public async Task A_refresh_names_the_games_that_came_and_the_ones_that_are_no_longer_installed()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Paper Comet 10");
        WriteManifest(Steam, 990000020, "Lantern Tides");
        WriteManifest(Steam, 990000030, "Paper Comet 2");
        var library = Open();
        await Refreshed(came: ["Lantern Tides", "Paper Comet 2", "Paper Comet 10"], gone: []); // in the library's order

        // The same games, one of them by another name.
        WriteManifest(Steam, 990000020, "Lantern Tides: Remastered");
        await Refreshed(came: [], gone: []);

        foreach (var id in new[] { 990000010, 990000020, 990000030 }) Uninstall(Steam, id);
        await Refreshed(came: [], gone: ["Lantern Tides: Remastered", "Paper Comet 2", "Paper Comet 10"]);

        // One is installed again; the others were gone already, and are not named a second time.
        WriteManifest(Steam, 990000010, "Paper Comet 10");
        await Refreshed(came: ["Paper Comet 10"], gone: []);

        async Task Refreshed(string[] came, string[] gone)
        {
            var result = Assert.Single(await library.Refresh());
            Assert.Null(result.Failure);
            Assert.Equal(came, result.Came);
            Assert.Equal(gone, result.Gone);
        }
    }

    // A bar over the library is no place for the name of a game the player put out of sight.
    [Fact]
    public async Task A_refresh_does_not_name_a_hidden_game()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        var library = Open();
        await library.Refresh();
        library.SetHidden(library.GetGames().Single(game => game.Name == "Lantern Tides"), true);

        Uninstall(Steam, 990000010);
        Uninstall(Steam, 990000020);
        Assert.Equal(["Paper Comet"], Assert.Single(await library.Refresh()).Gone);
        Assert.False(library.GetGames(includeNotInstalled: true, view: View.Hidden).Single().Installed);

        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        Assert.Equal(["Paper Comet"], Assert.Single(await library.Refresh()).Came);
        Assert.True(library.GetGames(view: View.Hidden).Single().Installed);
    }

    [Fact]
    public async Task The_default_query_omits_a_game_that_is_not_installed_and_the_query_that_includes_them_returns_it()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        WriteManifest(Steam, 990000030, "Lantern Moths");
        var library = Open();
        library.AddManualGame(Path.Combine(_root, "Hollow", "hollow.exe"), "Hollow"); // always installed
        await library.Refresh();

        Uninstall(Steam, 990000010);
        await library.Refresh();

        Assert.Equal(["Hollow", "Lantern Moths", "Paper Comet"], Names(library));
        Assert.Equal(["Hollow", "Lantern Moths", "Lantern Tides", "Paper Comet"], AllNames(library));
        Assert.Equal(
            ["Lantern Tides"],
            library.GetGames(includeNotInstalled: true).Where(game => !game.Installed).Select(game => game.Name));
        // Searched and sorted the same way.
        Assert.Equal(["Lantern Moths"], library.GetGames("lantern", SortOrder.TimePlayed).Select(game => game.Name));
        Assert.Equal(
            ["Lantern Moths", "Lantern Tides"],
            library.GetGames("LANTERN", SortOrder.Name, includeNotInstalled: true).Select(game => game.Name));
    }

    [Fact]
    public async Task A_game_that_reappears_is_installed_again_and_its_history_is_unchanged()
    {
        var (library, played) = await OpenWithPlayedLanternTides();
        var cover = File.ReadAllBytes(played.Cover!);
        Uninstall(Steam, 990000010);
        await library.Refresh();

        WriteManifest(Steam, 990000010, "Lantern Tides");
        AssertRefreshed(await library.Refresh());

        Assert.Equal(played, library.GetGames().Single()); // the same id, time, last session and cover
        Assert.Equal(cover, File.ReadAllBytes(played.Cover!));
        Assert.Empty(_asked);

        // And it plays on from where it was.
        Assert.Equal(TimeSpan.FromMinutes(55), PlayLanternTides(library, minutes: 10).TimePlayed);
    }

    [Fact]
    public async Task Launching_a_game_while_it_is_not_installed_fails_with_a_reason_and_records_nothing()
    {
        var (library, played) = await OpenWithPlayedLanternTides();
        Uninstall(Steam, 990000010);
        await library.Refresh();
        var asked = _processes.Opened.Count;
        var changes = 0;
        library.Changed += () => Interlocked.Increment(ref changes);

        // The tile may still be the one from before the refresh: it is the library that knows.
        Assert.Equal(LaunchFailure.NotInstalled, library.Launch(played));
        Assert.Equal(LaunchFailure.NotInstalled, library.Launch(played with { Installed = false }));

        // Steam was not asked, and a process in the old install folder is not taken for the game.
        _processes.Running.Add(InLanternTides("lantern.exe"));
        Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(asked, _processes.Opened.Count);
        Assert.Empty(_processes.Started);
        Assert.Equal(played with { Installed = false }, library.GetGames(includeNotInstalled: true).Single());
        Assert.Equal(0, changes);
        Assert.Contains("Could not launch \"Lantern Tides\": NotInstalled.", LogOf(library));
    }

    [Fact]
    public async Task A_game_that_is_not_installed_is_handed_to_Steam_to_install_and_is_installed_once_a_refresh_finds_it()
    {
        var (library, played) = await OpenWithPlayedLanternTides();
        Uninstall(Steam, 990000010);
        await library.Refresh();

        Assert.True(library.Install(played with { Installed = false }));

        // What becomes of it is between the player and Steam: to the launcher the game is neither starting nor late.
        Assert.Equal("steam://install/990000010", _processes.Opened.Last());
        Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(played with { Installed = false }, library.GetGames(includeNotInstalled: true).Single());
        Assert.Empty(library.LateGames);
        Assert.Contains("Asked Steam to install \"Lantern Tides\".", LogOf(library));

        WriteManifest(Steam, 990000010, "Lantern Tides");
        Assert.Equal(["Lantern Tides"], (await library.Refresh()).Single().Came);
        Assert.Equal(played, library.GetGames().Single());
    }

    [Fact]
    public async Task An_install_that_Windows_cannot_hand_to_Steam_says_so()
    {
        var (library, played) = await OpenWithPlayedLanternTides();
        Uninstall(Steam, 990000010);
        await library.Refresh();
        _processes.RefuseToStart = true; // Steam itself is gone, too

        Assert.False(library.Install(played));

        Assert.Contains("Could not open Steam to install \"Lantern Tides\".", LogOf(library));
    }

    [Fact]
    public async Task Steam_is_brought_up_for_the_player_to_see_what_keeps_a_game_from_opening()
    {
        var (library, _) = await OpenWithPlayedLanternTides();

        Assert.True(library.OpenSteam());
        Assert.Equal("steam://open/main", _processes.Opened.Last());

        _processes.RefuseToStart = true; // Steam is gone
        Assert.False(library.OpenSteam());
    }

    // The main risk of keeping uninstalled games: taking the whole library for uninstalled when Steam's answer
    // was no answer. Here every game really is gone, and still none is marked.
    [Theory]
    [InlineData("the files of Steam cannot be read")]
    [InlineData("the integration throws")]
    [InlineData("the integration takes too long")]
    public async Task A_refresh_in_which_the_Steam_integration_fails_changes_no_game(string how)
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        var library = Open();
        await library.Refresh();
        Uninstall(Steam, 990000010);
        Uninstall(Steam, 990000020);
        using var stuck = new Stuck("Steam");

        RefreshFailure failure;
        Task<IReadOnlyList<RefreshResult>> refresh;
        switch (how)
        {
            case "the files of Steam cannot be read":
                File.WriteAllText(Path.Combine(Steam, "steamapps", "libraryfolders.vdf"), "\"libraryfolders\"\n{\n\t\"0\"\n\t{");
                (failure, refresh) = (RefreshFailure.FilesUnreadable, library.Refresh());
                break;
            case "the integration throws":
                library.Integrations[0] = new Throwing();
                (failure, refresh) = (RefreshFailure.Error, library.Refresh());
                break;
            default:
                library.Integrations[0] = stuck;
                (failure, refresh) = (RefreshFailure.TimedOut, library.Refresh());
                _time.Advance(Library.IntegrationTimeout);
                break;
        }

        Assert.Equal([new("Steam", failure)], await refresh);
        Assert.Equal(["Lantern Tides", "Paper Comet"], Names(library));
        Assert.All(library.GetGames(includeNotInstalled: true), game => Assert.True(game.Installed));
    }

    // (1) Steam is not found at all. It may have been uninstalled; it may as well be on a drive that is not
    // connected, or the folder may have been chosen by mistake. Nothing says the games went, so none changes.
    [Theory]
    [InlineData("Steam's folder is gone")]
    [InlineData("the folder chosen has no Steam in it")]
    public async Task With_no_Steam_found_at_all_the_Steam_games_already_in_the_library_keep_their_state(string how)
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        var library = Open();
        await library.Refresh();
        Uninstall(Steam, 990000020);
        await library.Refresh(); // Paper Comet is not installed from here on

        if (how == "Steam's folder is gone") Directory.Delete(Steam, recursive: true);
        else library.SteamFolderOverride = Directory.CreateDirectory(Path.Combine(_root, "Not Steam")).FullName;

        AssertRefreshed(await library.Refresh());
        Assert.False(library.SteamFound);
        Assert.Equal(["Lantern Tides"], Names(library));
        Assert.Equal(["Lantern Tides", "Paper Comet"], AllNames(library));
    }

    // (2) One library folder is not there: a drive that is not connected. Its games keep their state until it is
    // back; the folders that are there are judged as always.
    [Fact]
    public async Task The_games_of_a_Steam_library_folder_that_is_not_there_keep_their_state_while_the_other_folders_are_judged()
    {
        WriteLibraryFolders(Steam, OtherDrive);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        WriteManifest(OtherDrive, 990000030, "Quiet Meridian");
        WriteManifest(OtherDrive, 990000040, "Salt Atlas");
        var library = Open();
        await library.Refresh();
        Uninstall(OtherDrive, 990000040);
        await library.Refresh(); // Salt Atlas is not installed from here on

        var unplugged = OtherDrive + " (unplugged)";
        Directory.Move(OtherDrive, unplugged);
        Uninstall(Steam, 990000020); // meanwhile, on the drive that is there

        AssertRefreshed(await library.Refresh());
        Assert.Equal(["Lantern Tides", "Quiet Meridian"], Names(library));
        Assert.Equal(["Lantern Tides", "Paper Comet", "Quiet Meridian", "Salt Atlas"], AllNames(library));
        Assert.Contains("its games keep their state", LogOf(library));

        // Back, without Quiet Meridian.
        Directory.Move(unplugged, OtherDrive);
        Uninstall(OtherDrive, 990000030);
        await library.Refresh();
        Assert.Equal(["Lantern Tides"], Names(library));
    }

    // (3) While Steam downloads or updates a game, the game is not fully installed. Its manifest stays, which is
    // what tells this from uninstalling: a game in the library keeps its state until Steam is done.
    [Fact]
    public async Task A_game_that_Steam_is_updating_or_downloading_keeps_its_state_until_Steam_is_done()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        var library = Open();
        await library.Refresh();
        Uninstall(Steam, 990000020);
        await library.Refresh(); // Paper Comet is not installed from here on

        // Lantern Tides is updated and Paper Comet installed again; then both are paused halfway.
        foreach (var state in new[] { 1024 | 2, 512 | 2 })
        {
            WriteManifest(Steam, 990000010, "Lantern Tides", stateFlags: state);
            WriteManifest(Steam, 990000020, "Paper Comet", stateFlags: state);
            AssertRefreshed(await library.Refresh());

            Assert.Equal(["Lantern Tides"], Names(library)); // played yesterday, and still on the grid
            Assert.Equal(["Lantern Tides", "Paper Comet"], AllNames(library));
        }

        // Done.
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        await library.Refresh();
        Assert.Equal(["Lantern Tides", "Paper Comet"], Names(library));

        // An update the player gives up by uninstalling: the manifest goes, and so does the game from the grid.
        WriteManifest(Steam, 990000010, "Lantern Tides", stateFlags: 1024 | 2);
        await library.Refresh();
        Uninstall(Steam, 990000010);
        await library.Refresh();
        Assert.Equal(["Paper Comet"], Names(library));
    }

    // Steam may be writing a manifest at the moment it is read. Which game it was is not known, so no game of
    // that library folder is taken for uninstalled.
    [Fact]
    public async Task A_manifest_that_cannot_be_read_marks_no_game_of_its_library_folder_not_installed()
    {
        WriteLibraryFolders(Steam, OtherDrive);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000020, "Paper Comet");
        WriteManifest(OtherDrive, 990000030, "Quiet Meridian");
        var library = Open();
        await library.Refresh();

        File.WriteAllText(Path.Combine(Steam, "steamapps", "appmanifest_990000020.acf"),
            "\"AppState\"\n{\n\t\"appid\"\t\t\"990000020\"\n\t\"name\"\t\t\"Paper Co");
        Uninstall(OtherDrive, 990000030); // the other folder was read in full
        AssertRefreshed(await library.Refresh());

        Assert.Equal(["Lantern Tides", "Paper Comet"], Names(library));
    }

    // A tool got into the library during a refresh in which Steam's app cache could not be read. Once it can be,
    // the tool is no longer listed: it is marked not installed, out of sight, and nothing of it is deleted.
    [Fact]
    public async Task A_tool_listed_while_the_app_cache_could_not_be_read_is_marked_not_installed_once_it_can_be_read()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteManifest(Steam, 990000030, "Tin Runtime 3.0");
        Directory.CreateDirectory(Path.Combine(Steam, "appcache"));
        File.WriteAllText(Path.Combine(Steam, "appcache", "appinfo.vdf"), "A layout no launcher has seen yet.");
        var library = Open();
        await library.Refresh();
        var tool = library.GetGames().Single(game => game.Name == "Tin Runtime 3.0");

        WriteAppCache((990000010, "Game"), (990000030, "Tool"));
        AssertRefreshed(await library.Refresh());

        Assert.Equal(["Lantern Tides"], Names(library));
        Assert.Equal(tool with { Installed = false }, library.GetGames(includeNotInstalled: true).Single(game => game.Id == tool.Id));
    }

    // Lantern Tides, found by a refresh with its cover from Steam's cache, and played for 45 minutes.
    async Task<(Library Library, Game Played)> OpenWithPlayedLanternTides()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        WriteAppCache((990000010, "Game", PlainCover));
        WriteCachedCover(990000010, PlainCover, CoverTests.Png(30, 45));
        var library = Open();
        await library.Refresh();
        await WithCovers(library);
        return (library, PlayLanternTides(library, minutes: 45));
    }

    // Lantern Tides, launched through Steam and played for so many minutes; the game as the library has it then.
    Game PlayLanternTides(Library library, int minutes)
    {
        Assert.Null(library.Launch(library.GetGames().Single(game => game.Name == "Lantern Tides")));
        _processes.Running.Add(InLanternTides("lantern.exe"));
        Pass(TimeSpan.FromMinutes(minutes));
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));
        return library.GetGames().Single(game => game.Name == "Lantern Tides");
    }

    // What Steam leaves of an app it uninstalled: neither its manifest nor its folder.
    internal static void Uninstall(string library, int id)
    {
        File.Delete(Path.Combine(library, "steamapps", $"appmanifest_{id}.acf"));
        Directory.Delete(Path.Combine(library, "steamapps", "common", $"app{id}"), recursive: true);
    }

    // A library whose one game is the Steam game Lantern Tides, found by a refresh as it is for real.
    async Task<(Library Library, Game Game)> OpenWithLanternTides()
    {
        WriteLibraryFolders(Steam);
        WriteManifest(Steam, 990000010, "Lantern Tides");
        var library = Open();
        await library.Refresh();
        return (library, library.GetGames().Single());
    }

    // The path of an executable inside the folder Lantern Tides is installed in.
    string InLanternTides(string file) => Path.Combine(Steam, "steamapps", "common", "app990000010", file);

    // Time passes second by second, as it does for real. The launcher looks at the running processes every few
    // seconds, and one jump of the fake clock would run all those looks with the clock already at the end of it.
    void Pass(TimeSpan time)
    {
        for (var second = 0; second < time.TotalSeconds; second++) _time.Advance(TimeSpan.FromSeconds(1));
    }

    // A manual game can be added, is returned by a query, and launches with its time recorded.
    void AssertManualGamesWork(Library library)
    {
        var before = Names(library).ToList();
        var executable = Path.Combine(_root, "Hollow", "hollow.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "not a real executable");

        var hollow = library.AddManualGame(executable, "Hollow").Game!;
        Assert.Equal(before.Append("Hollow").Order(), Names(library).Order());

        Assert.Null(library.Launch(hollow));
        for (var minute = 0; minute < 10; minute++) _time.Advance(TimeSpan.FromMinutes(1));
        _processes.End(executable);
        Assert.Equal(TimeSpan.FromMinutes(10), library.GetGames().Single(game => game.Id == hollow.Id).TimePlayed);
    }

    // An integration that never answers: the one thing no folder tree can stand in for. Released at the end of the
    // test, it answers what would take every game of its source for uninstalled, which by then must be dropped.
    sealed class Stuck(string source = "Stuck") : IIntegration, IDisposable
    {
        readonly ManualResetEventSlim _released = new();

        public string Source => source;

        public Findings FindGames(Action<string> note)
        {
            _released.Wait();
            return new([], []);
        }

        public void Dispose() => _released.Set();
    }

    // An integration that fails in a way nobody foresaw.
    sealed class Throwing : IIntegration
    {
        public string Source => "Steam";

        public Findings FindGames(Action<string> note) => throw new InvalidOperationException("Something nobody foresaw.");
    }

    // Steam's list of its library folders. The Steam folder itself is the first entry, as Steam has it.
    void WriteLibraryFolders(params string[] libraries) => WriteLibraryFoldersOf(Steam, libraries);

    internal static void WriteLibraryFoldersOf(string steam, params string[] libraries)
    {
        var entries = libraries.Select((library, number) => $$"""
            	"{{number}}"
            	{
            		"path"		"{{Escaped(library)}}"
            		"label"		""
            		"contentid"		"1234567890123456789"
            		"apps"
            		{
            			"990000010"		"1024"
            		}
            	}
            """);
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), $$"""
            "libraryfolders"
            {
            {{string.Join(Environment.NewLine, entries)}}
            }
            """);
    }

    // The manifest Steam keeps for an app in one of its library folders. State 4 is "fully installed".
    internal static void WriteManifest(string library, int id, string name, int stateFlags = 4)
    {
        Directory.CreateDirectory(Path.Combine(library, "steamapps", "common", $"app{id}"));
        File.WriteAllText(Path.Combine(library, "steamapps", $"appmanifest_{id}.acf"), $$"""
            "AppState"
            {
            	"appid"		"{{id}}"
            	"Universe"		"1"
            	"LauncherPath"		"{{Escaped(@"C:\Program Files (x86)\Steam\steam.exe")}}"
            	"name"		"{{Escaped(name)}}"
            	"StateFlags"		"{{stateFlags}}"
            	"installdir"		"app{{id}}"
            	"SizeOnDisk"		"1024"
            	"buildid"		"1"
            	"InstalledDepots"
            	{
            		"{{id + 1}}"
            		{
            			"manifest"		"1234567890123456789"
            			"size"		"1024"
            		}
            	}
            	"UserConfig"
            	{
            		"language"		"english"
            	}
            }
            """);
    }

    static string Escaped(string text) => text.Replace(@"\", @"\\").Replace("\"", "\\\"");

    void WriteAppCache(params (int Id, string Type)[] apps) =>
        WriteAppCache([.. apps.Select(app => (app.Id, app.Type, (string?)null))]);

    // An app that has a vertical cover has the path of its picture there, per language.
    void WriteAppCache(params (int Id, string Type, string? Cover)[] apps) => WriteAppCacheOf(Steam,
        [.. apps.Select(app => App(app.Id, app.Type, app.Cover is null ? [] : [CoverAt(app.Cover)]))]);

    internal static Pair CoverAt(string path) => Block("library_assets_full",
        Block("library_hero", Block("image", ("english", "library_hero.jpg"))),
        Block("library_capsule", Block("image", ("english", path)), Block("image2x", ("english", "twice_the_size.jpg"))));

    // An app as the app cache has it, with what the test gives of its "common" block and of its "extended" one.
    internal static (int Id, Pair[] Data) App(int id, string type, Pair[] common, params Pair[] extended) => (id,
    [
        Block("appinfo",
            ("appid", id),
            Block("common", [("name", "What the store calls it"), ("type", type), ("gameid", (ulong)id), .. common]),
            Block("extended", extended)),
    ]);

    internal static Pair Block(string key, params Pair[] values) => (key, values);

    internal static string AppCacheOf(string steam) => Path.Combine(steam, "appcache", "appinfo.vdf");

    // Steam's app cache, a binary file: per app an id, the size of the rest, 60 bytes of bookkeeping and then
    // key-value data whose keys are numbers into one table of strings at the end of the file. A value is a block of
    // more values, a text, a 32-bit or a 64-bit number, or bytes: those are its kind and what follows its key, just as
    // the file is to have them.
    internal static void WriteAppCacheOf(string steam, params (int Id, Pair[] Data)[] apps)
    {
        var keys = new List<string>();
        var entries = new MemoryStream();
        using (var writer = new BinaryWriter(entries, Encoding.UTF8, leaveOpen: true))
        {
            foreach (var (id, data) in apps)
            {
                byte[] entry = [.. new byte[60], .. Values(data)];
                writer.Write(id);
                writer.Write(entry.Length);
                writer.Write(entry);
            }
            writer.Write(0); // no more apps
        }

        Directory.CreateDirectory(Path.Combine(steam, "appcache"));
        using var file = new BinaryWriter(File.Create(AppCacheOf(steam)));
        file.Write(0x07564429); // the layout Steam has written since 2024
        file.Write(1); // universe: public
        file.Write(16L + entries.Length); // where the table of strings starts
        file.Write(entries.ToArray());
        file.Write(keys.Count);
        foreach (var key in keys) file.Write(Text(key));

        // The values of a block, or of an app, and the byte that ends them.
        byte[] Values(Pair[] values)
        {
            var bytes = new MemoryStream();
            foreach (var (key, value) in values)
            {
                if (!keys.Contains(key)) keys.Add(key);
                byte[] kindAndRest = value switch
                {
                    Pair[] block => [0, .. Values(block)],
                    string text => [1, .. Text(text)],
                    int number => [2, .. BitConverter.GetBytes(number)],
                    ulong number => [7, .. BitConverter.GetBytes(number)],
                    _ => (byte[])value,
                };
                bytes.WriteByte(kindAndRest[0]);
                bytes.Write(BitConverter.GetBytes(keys.IndexOf(key)));
                bytes.Write(kindAndRest.AsSpan(1));
            }
            bytes.WriteByte(8);
            return bytes.ToArray();
        }

        static byte[] Text(string text) => Encoding.UTF8.GetBytes(text + "\0");
    }
}
