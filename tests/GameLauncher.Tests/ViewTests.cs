using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// Favorites, hidden games and the views of the library. Steam is a made-up folder tree, as in SteamTests; the manual
// games have executables on disk, as launching requires.
public sealed class ViewTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly SessionTests.FakeProcesses _processes = new();
    readonly FakeTimeProvider _time = new();
    readonly List<Library> _opened = [];
    Library _library;

    public ViewTests()
    {
        SteamTests.WriteLibraryFoldersOf(Steam, Steam);
        _library = Open();
    }

    string Steam => Path.Combine(_root, "Steam");

    public void Dispose()
    {
        foreach (var library in _opened) library.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    // The network never answers: no test here is about covers.
    Library Open()
    {
        var library = Library.Open(Path.Combine(_root, "data"), _processes, _time, Steam,
            _ => new TaskCompletionSource<byte[]>().Task);
        _opened.Add(library);
        return library;
    }

    void Reopen()
    {
        _library.Dispose();
        _library = Open();
    }

    void AddManual(params string[] names)
    {
        foreach (var name in names)
        {
            var executable = Path.Combine(_root, "manual", name, "game.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
            File.WriteAllText(executable, "not a real executable");
            Assert.NotNull(_library.AddManualGame(executable, name).Game);
        }
    }

    async Task AddSteam(params (int Id, string Name)[] games)
    {
        foreach (var (id, name) in games) SteamTests.WriteManifest(Steam, id, name);
        Assert.Null(Assert.Single(await _library.Refresh()).Failure);
    }

    // The library's current record of a game, whatever its flags and state.
    Game The(string name) => Enum.GetValues<View>()
        .SelectMany(view => _library.GetGames(view: view, includeNotInstalled: true))
        .First(game => game.Name == name);

    // One session of the game, from launch to exit. Time passes in small steps, as it does for real.
    void Play(string name, int minutes)
    {
        Assert.Null(_library.Launch(The(name)));
        for (var step = 0; step < minutes * 2; step++) _time.Advance(TimeSpan.FromSeconds(30));
        _processes.End(_processes.Started[^1].Executable);
    }

    IEnumerable<string> Names(
        View view, string search = "", SortOrder sort = SortOrder.Name, bool includeNotInstalled = false) =>
        _library.GetGames(search, sort, includeNotInstalled, view).Select(game => game.Name);

    [Fact]
    public void A_favorite_appears_in_the_favorites_view_and_stays_in_the_all_view()
    {
        AddManual("Alpha", "Bravo", "Charlie", "Delta");
        Assert.Empty(Names(View.Favorites));

        _library.SetFavorite(The("Charlie"), true);
        _library.SetFavorite(The("Alpha"), true);

        Assert.Equal(["Alpha", "Charlie"], Names(View.Favorites));
        Assert.Equal(["Alpha", "Bravo", "Charlie", "Delta"], Names(View.All));
        Assert.True(The("Charlie").Favorite);
        Assert.False(The("Bravo").Favorite);

        // Search and sort work inside the view.
        Play("Charlie", minutes: 30);
        Play("Alpha", minutes: 10);
        Assert.Equal(["Charlie", "Alpha"], Names(View.Favorites, sort: SortOrder.TimePlayed));
        Assert.Equal(["Charlie"], Names(View.Favorites, search: "CHAR"));

        // Asking twice changes nothing; clearing takes it out of the view and nothing else.
        _library.SetFavorite(The("Charlie"), true);
        _library.SetFavorite(The("Charlie"), false);
        Assert.Equal(["Alpha"], Names(View.Favorites));
        Assert.Equal(["Alpha", "Bravo", "Charlie", "Delta"], Names(View.All));
        Assert.Equal(TimeSpan.FromMinutes(30), The("Charlie").TimePlayed);
    }

    [Fact]
    public void Several_games_are_hidden_or_made_favorites_at_once_and_the_others_are_left_as_they_are()
    {
        AddManual("Alpha", "Bravo", "Charlie", "Delta");

        _library.SetHidden([The("Alpha"), The("Charlie")], true);
        _library.SetFavorite([The("Bravo"), The("Charlie")], true);

        Assert.Equal(["Bravo", "Delta"], Names(View.All));
        Assert.Equal(["Alpha", "Charlie"], Names(View.Hidden));
        Assert.Equal(["Bravo"], Names(View.Favorites));

        // Taken back, as one change is.
        Reopen();
        _library.SetHidden([The("Alpha"), The("Charlie")], false);
        Assert.Equal(["Alpha", "Bravo", "Charlie", "Delta"], Names(View.All));
        Assert.Equal(["Bravo", "Charlie"], Names(View.Favorites));
    }

    [Fact]
    public async Task A_hidden_game_disappears_from_every_view_except_hidden_and_returns_when_unhidden()
    {
        AddManual("Hollow", "Ember");
        await AddSteam((990000010, "Lantern Tides"), (990000020, "Paper Comet"));
        _library.SetFavorite(The("Hollow"), true);
        Play("Hollow", minutes: 5);
        var everyView = Enum.GetValues<View>();
        var shownBefore = everyView.ToDictionary(view => view, view => Names(view).ToList());
        Assert.Empty(shownBefore[View.Hidden]);

        _library.SetHidden(The("Hollow"), true); // a played favorite: in All, Favorites, Recent and Added manually
        _library.SetHidden(The("Lantern Tides"), true);

        foreach (var view in everyView.Where(view => view != View.Hidden))
        {
            Assert.DoesNotContain("Hollow", Names(view, includeNotInstalled: true));
            Assert.DoesNotContain("Lantern Tides", Names(view, includeNotInstalled: true));
        }
        Assert.Equal(["Ember", "Paper Comet"], Names(View.All));
        Assert.Equal(["Hollow", "Lantern Tides"], Names(View.Hidden)); // and nothing that is not hidden
        Assert.Equal(["Lantern Tides"], Names(View.Hidden, search: "lantern"));
        Assert.True(The("Hollow").Hidden);
        Assert.True(The("Hollow").Favorite); // hiding is not unfavoriting

        // A hidden game that is no longer installed is in the hidden view under the same rule as everywhere: with
        // the games that are not installed.
        SteamTests.Uninstall(Steam, 990000010);
        await _library.Refresh();
        Assert.Equal(["Hollow"], Names(View.Hidden));
        Assert.Equal(["Hollow", "Lantern Tides"], Names(View.Hidden, includeNotInstalled: true));
        SteamTests.WriteManifest(Steam, 990000010, "Lantern Tides");
        await _library.Refresh();

        _library.SetHidden(The("Hollow"), false);
        _library.SetHidden(The("Lantern Tides"), false);

        Assert.Empty(Names(View.Hidden));
        foreach (var view in everyView) Assert.Equal(shownBefore[view], Names(view));
    }

    [Fact]
    public async Task The_library_is_empty_only_while_it_has_no_game_not_a_hidden_or_an_uninstalled_one_either()
    {
        Assert.True(_library.IsEmpty);

        await AddSteam((990000010, "Lantern Tides"));
        SteamTests.Uninstall(Steam, 990000010);
        await _library.Refresh();
        _library.SetHidden(The("Lantern Tides"), true);

        Assert.All(Enum.GetValues<View>(), view => Assert.Empty(Names(view)));
        Assert.False(_library.IsEmpty);
    }

    [Fact]
    public void The_recent_view_lists_only_played_games_newest_first()
    {
        AddManual("Zeta", "alpha", "Bravo", "Delta", "Ёрш");
        Play("Bravo", minutes: 5);
        Play("Delta", minutes: 1);
        Play("Ёрш", minutes: 20);
        Play("Bravo", minutes: 1); // played again: newest now

        Assert.Equal(["Bravo", "Ёрш", "Delta"], Names(View.Recent));
        // Newest first is what the view is: the order asked for does not change it.
        Assert.Equal(["Bravo", "Ёрш", "Delta"], Names(View.Recent, sort: SortOrder.TimePlayed));
        Assert.Equal(["Bravo", "Ёрш", "Delta"], Names(View.Recent, sort: SortOrder.Name));
        Assert.Equal(["Bravo", "Delta"], Names(View.Recent, search: "a"));
    }

    [Fact]
    public async Task Each_source_view_lists_only_that_sources_games()
    {
        AddManual("Hollow", "Ember");
        await AddSteam((990000010, "Lantern Tides"), (990000020, "Paper Comet"), (990000030, "Quiet Meridian"));

        Assert.Equal(["Lantern Tides", "Paper Comet", "Quiet Meridian"], Names(View.Steam));
        Assert.Equal(["Ember", "Hollow"], Names(View.Manual));
        Assert.Equal(["Ember", "Hollow", "Lantern Tides", "Paper Comet", "Quiet Meridian"], Names(View.All));

        // Search, sort and the games that are not installed work inside a source as everywhere.
        SteamTests.Uninstall(Steam, 990000030);
        await _library.Refresh();
        Play("Hollow", minutes: 3);
        Assert.Equal(["Lantern Tides", "Paper Comet"], Names(View.Steam));
        Assert.Equal(["Lantern Tides", "Paper Comet", "Quiet Meridian"], Names(View.Steam, includeNotInstalled: true));
        Assert.Equal(["Paper Comet"], Names(View.Steam, search: "PAPER"));
        Assert.Equal(["Hollow", "Ember"], Names(View.Manual, sort: SortOrder.TimePlayed));
    }

    [Fact]
    public async Task A_look_says_how_many_games_its_view_has_and_how_many_more_it_would_find_not_installed()
    {
        AddManual("Hollow", "Ember");
        await AddSteam((990000010, "Lantern Tides"), (990000020, "Paper Comet"), (990000030, "Paper Meridian"));
        _library.SetFavorite(The("Ember"), true);
        _library.SetFavorite(The("Paper Meridian"), true);
        SteamTests.Uninstall(Steam, 990000030);
        await _library.Refresh();

        Looks("", View.All, found: 4, inView: 4, notInstalled: 1);
        Looks("paper", View.All, found: 1, inView: 4, notInstalled: 1);
        Looks("ember", View.All, found: 1, inView: 4, notInstalled: 0);
        Looks("paper", View.Manual, found: 0, inView: 2, notInstalled: 0);
        Looks("", View.Favorites, found: 1, inView: 1, notInstalled: 1); // a favorite that was uninstalled is not lost
        // Asked for, they are among the others.
        Looks("", View.All, found: 5, inView: 5, notInstalled: 0, all: true);
        Looks("paper", View.All, found: 2, inView: 5, notInstalled: 0, all: true);

        void Looks(string search, View view, int found, int inView, int notInstalled, bool all = false)
        {
            var look = _library.GetLook(search, SortOrder.Name, all, view);
            Assert.Equal((found, inView, notInstalled), (look.Games.Count, look.InView, look.NotInstalled));
            Assert.Equal(_library.GetGames(search, SortOrder.Name, all, view), look.Games);
        }
    }

    [Fact]
    public async Task The_flags_survive_reopening_the_library_and_a_Steam_refresh()
    {
        AddManual("Hollow");
        await AddSteam((990000010, "Lantern Tides (Early Access)"), (990000020, "Paper Comet"));
        _library.SetFavorite(The("Lantern Tides (Early Access)"), true);
        _library.SetHidden(The("Paper Comet"), true);
        _library.SetFavorite(The("Hollow"), true);
        _library.SetHidden(The("Hollow"), true);

        // Found again, and renamed by Steam.
        SteamTests.WriteManifest(Steam, 990000010, "Lantern Tides");
        await _library.Refresh();
        Assert.Equal(["Lantern Tides"], Names(View.Favorites));
        Assert.Equal(["Hollow", "Paper Comet"], Names(View.Hidden));

        // Uninstalled: still a favorite, and still hidden.
        SteamTests.Uninstall(Steam, 990000010);
        SteamTests.Uninstall(Steam, 990000020);
        await _library.Refresh();
        Assert.Empty(Names(View.Favorites));
        Assert.Equal(["Lantern Tides"], Names(View.Favorites, includeNotInstalled: true));
        Assert.Equal(["Hollow", "Paper Comet"], Names(View.Hidden, includeNotInstalled: true));
        Assert.Equal(["Hollow"], Names(View.Hidden));

        // Back again, after a reopen in between.
        Reopen();
        SteamTests.WriteManifest(Steam, 990000010, "Lantern Tides");
        SteamTests.WriteManifest(Steam, 990000020, "Paper Comet");
        await _library.Refresh();
        Reopen();

        Assert.Equal(["Lantern Tides"], Names(View.Favorites));
        Assert.Equal(["Hollow", "Paper Comet"], Names(View.Hidden));
        Assert.Equal(["Lantern Tides"], Names(View.All));
        Assert.Equal(
            [("Hollow", true, true), ("Lantern Tides", true, false), ("Paper Comet", false, true)],
            new[] { "Hollow", "Lantern Tides", "Paper Comet" }.Select(name => The(name)).Select(game =>
                (game.Name, game.Favorite, game.Hidden)));
    }
}
