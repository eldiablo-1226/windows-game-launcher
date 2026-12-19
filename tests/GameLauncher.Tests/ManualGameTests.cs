using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// Games added by hand: their launch arguments and working folder, editing them and removing them. Executables,
// folders and pictures are files the tests write outside the data folder, where the player keeps theirs.
public sealed class ManualGameTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly SessionTests.FakeProcesses _processes = new();
    readonly FakeTimeProvider _time = new();
    readonly List<Library> _opened = [];
    Library _library;

    public ManualGameTests()
    {
        Directory.CreateDirectory(Elsewhere);
        _library = Open();
    }

    string Steam => Path.Combine(_root, "Steam");

    // The player's own files.
    string Elsewhere => Path.Combine(_root, "games");

    public void Dispose()
    {
        foreach (var library in _opened) library.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    // The network never answers: no test here is about Steam's covers.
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

    string Write(string name, byte[]? content = null)
    {
        var path = Path.Combine(Elsewhere, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content ?? "not a real executable"u8.ToArray());
        return path;
    }

    string Folder(string name) => Directory.CreateDirectory(Path.Combine(Elsewhere, name)).FullName;

    // Every game of the library, hidden or not, installed or not.
    List<Game> All() =>
        [.. _library.GetGames(includeNotInstalled: true), .. _library.GetGames(includeNotInstalled: true, view: View.Hidden)];

    // The library's current record of the game.
    Game Now(Game game) => All().Single(now => now.Id == game.Id);

    // Time passes in small steps, as it does for real.
    void Pass(int minutes)
    {
        for (var step = 0; step < minutes * 2; step++) _time.Advance(TimeSpan.FromSeconds(30));
    }

    void Play(Game game, int minutes)
    {
        Assert.Null(_library.Launch(game));
        Pass(minutes);
        _processes.End(_processes.Started[^1].Executable);
    }

    [Fact]
    public void A_game_is_started_with_its_arguments_in_its_working_folder_or_else_in_the_folder_of_its_executable()
    {
        var hollowExecutable = Write(@"Hollow\bin\hollow.exe");
        var saves = Folder("Hollow saves");
        var celesteExecutable = Write(@"Celeste\celeste.exe");
        // Handed to the game as the player typed them: nothing is split, quoted, unquoted or expanded.
        const string arguments = """-windowed --profile "Two words" %TEMP% a\b""";
        var hollow = _library.AddManualGame(hollowExecutable, "Hollow", arguments: arguments, workingFolder: saves).Game!;
        var celeste = _library.AddManualGame(celesteExecutable, "Celeste", workingFolder: "").Game!;

        Assert.Null(_library.Launch(hollow));
        Assert.Null(_library.Launch(celeste));

        Assert.Equal(
            [(hollowExecutable, arguments, saves), (celesteExecutable, "", Path.Combine(Elsewhere, "Celeste"))],
            _processes.Started);
        Reopen();
        Assert.Equal(new ManualDetails(hollowExecutable, arguments, saves), Now(hollow).Manual);
        Assert.Equal(new ManualDetails(celesteExecutable, "", null), Now(celeste).Manual);
    }

    [Theory]
    [InlineData("name")]
    [InlineData("executable")]
    [InlineData("arguments")]
    [InlineData("working folder")]
    [InlineData("cover")]
    public void Editing_a_field_shows_in_queries_and_at_launch_and_keeps_the_time_played(string field)
    {
        var picture = Write("hollow.png", CoverTests.Png(60, 90, red: 200));
        var game = _library.AddManualGame(Write(@"Hollow\hollow.exe"), "Hollow", picture, "-windowed", Folder("Saves")).Game!;
        Play(game, 30);
        var before = Now(game);
        var (name, executable, arguments, folder, cover) =
            (before.Name, before.Manual!.Executable, before.Manual.Arguments, before.Manual.WorkingFolder, before.Cover);
        switch (field)
        {
            case "name": name = "Hollow Knight"; break;
            case "executable": executable = Write(@"Hollow v2\hollow.exe"); break;
            case "arguments": arguments = "-fullscreen -novid"; break;
            case "working folder": folder = Folder("Other saves"); break;
            case "cover": cover = Write("other.png", CoverTests.Png(60, 90, green: 200)); break;
        }

        var edited = _library.EditManualGame(before, executable, name, cover, arguments, folder);

        Assert.Null(edited.Failure);
        Reopen();
        var after = Now(game);
        Assert.Equal(edited.Game, after);
        Assert.Equal(name, after.Name);
        Assert.Equal(new ManualDetails(executable, arguments, folder), after.Manual);
        Assert.Equal(File.ReadAllBytes(field == "cover" ? cover! : picture), File.ReadAllBytes(after.Cover!));
        Assert.Equal(TimeSpan.FromMinutes(30), after.TimePlayed);
        Assert.Equal(before.LastPlayed, after.LastPlayed);
        Assert.Null(_library.Launch(after));
        Assert.Equal((executable, arguments, folder), _processes.Started[^1]);
    }

    [Fact]
    public void Removing_a_game_takes_it_its_sessions_and_its_cover_out_of_the_library_and_leaves_the_players_files_alone()
    {
        var executable = Write(@"Hollow\hollow.exe");
        var picture = Write("hollow.png", CoverTests.Png(60, 90));
        var game = _library.AddManualGame(executable, "Hollow", picture, "-windowed", Folder(@"Hollow\saves")).Game!;
        Play(game, 30);
        _library.SetFavorite(game, true);
        var cover = Now(game).Cover!;
        File.WriteAllText(cover + ".tint", "C83232"); // the colour the interface keeps beside a cover (CoverTint)
        var playersFiles = Snapshot(Elsewhere);

        Assert.True(_library.RemoveManualGame(game));

        Assert.Empty(All());
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(cover)!));
        Assert.Equal(playersFiles, Snapshot(Elsewhere)); // the executable, the picture, the folders: all as they were
        Reopen();
        Assert.Empty(All());
        // Added again, it is a new game with nothing played. SQLite gives it the number the removed one had, so a
        // session left behind would count for it.
        var again = _library.AddManualGame(executable, "Hollow").Game!;
        Assert.Equal(game.Id, again.Id);
        Assert.Equal(TimeSpan.Zero, again.TimePlayed);
        Assert.Null(again.LastPlayed);
        Assert.False(again.Favorite);
    }

    [Fact]
    public async Task Steam_games_cannot_be_edited_or_removed_this_way()
    {
        SteamTests.WriteLibraryFoldersOf(Steam, Steam);
        SteamTests.WriteManifest(Steam, 990000010, "Made-up Steam Game");
        Assert.Null(Assert.Single(await _library.Refresh()).Failure);
        var steam = All().Single();
        Assert.Null(steam.Manual);

        Assert.Throws<InvalidOperationException>(() => _library.EditManualGame(steam, Write("game.exe"), "Renamed", null));
        Assert.Throws<InvalidOperationException>(() => _library.RemoveManualGame(steam));

        Assert.Equal([steam], All());
    }

    [Fact]
    public void A_running_game_can_be_edited_and_its_session_goes_on_and_counts()
    {
        var executable = Write(@"Hollow\hollow.exe");
        var game = _library.AddManualGame(executable, "Hollow").Game!;
        Assert.Null(_library.Launch(game));
        Pass(10);

        var moved = Write(@"Hollow v2\hollow.exe");
        var edited = _library.EditManualGame(game, moved, "Hollow Knight", null, "-windowed").Game!;
        Assert.Equal(LaunchFailure.AlreadyRunning, _library.Launch(edited)); // the process started before is still the game
        Pass(20);
        _processes.End(executable);

        Assert.Equal(TimeSpan.FromMinutes(30), Now(game).TimePlayed);
        Assert.Null(_library.Launch(edited)); // the next launch is the edited game's
        Assert.Equal((moved, "-windowed", Path.Combine(Elsewhere, "Hollow v2")), _processes.Started[^1]);
    }

    [Fact]
    public void A_running_game_is_not_removed_and_its_session_goes_on()
    {
        var executable = Write(@"Hollow\hollow.exe");
        var game = _library.AddManualGame(executable, "Hollow").Game!;
        Assert.Null(_library.Launch(game));
        Pass(10);

        Assert.False(_library.RemoveManualGame(game));
        Pass(20);
        _processes.End(executable);

        Assert.Equal(TimeSpan.FromMinutes(30), Now(game).TimePlayed);
        Assert.True(_library.RemoveManualGame(game)); // once it has exited
        Assert.Empty(All());
    }

    [Fact]
    public void Changing_the_executable_to_one_another_game_has_is_refused_and_changes_nothing()
    {
        _library.AddManualGame(Write(@"Hollow\hollow.exe"), "Hollow");
        var celeste = _library.AddManualGame(Write(@"Celeste\celeste.exe"), "Celeste").Game!;
        var library = All();

        // The same file spelled differently is the same file.
        var result = _library.EditManualGame(celeste, Path.Combine(Elsewhere, "HOLLOW", "Hollow.EXE"), "Renamed", null, "-x");

        Assert.Equal(ManualGameFailure.AlreadyInLibrary, result.Failure);
        Assert.Null(result.Game);
        Assert.Equal(library, All());
    }

    [Fact]
    public void Changing_the_executable_keeps_the_game_its_time_its_flags_and_the_cover_the_player_chose()
    {
        var old = Write(@"Hollow\hollow.exe");
        var picture = Write("hollow.png", CoverTests.Png(60, 90));
        var game = _library.AddManualGame(old, "Hollow", picture).Game!;
        Play(game, 30);
        _library.SetFavorite(game, true);
        _library.SetHidden(game, true);
        var before = Now(game);

        var moved = Write(@"Moved\Hollow\hollow.exe");
        var after = _library.EditManualGame(before, moved, "Hollow", before.Cover).Game!;

        Assert.Equal(before with { Manual = new ManualDetails(moved, "", null) }, after);
        Assert.Equal(File.ReadAllBytes(picture), File.ReadAllBytes(after.Cover!));
        // What makes a game a duplicate follows the executable: the new one is taken, the old one is free.
        Assert.Equal(ManualGameFailure.AlreadyInLibrary, _library.AddManualGame(moved, "Again").Failure);
        Assert.NotNull(_library.AddManualGame(old, "Old Hollow").Game);
    }

    [Fact]
    public void A_cover_that_was_the_icon_follows_the_executable_to_its_new_icon()
    {
        byte[] first = CoverTests.Png(256, 256, red: 200), second = CoverTests.Png(256, 256, green: 200);
        var game = _library.AddManualGame(CoverTests.WriteExecutableWithIcon(Path.Combine(Elsewhere, "old.exe"), first), "Hollow").Game!;
        Assert.True(game.CoverIsIcon);

        var moved = CoverTests.WriteExecutableWithIcon(Path.Combine(Elsewhere, "new.exe"), second);
        var after = _library.EditManualGame(game, moved, "Hollow", null).Game!;

        Assert.True(after.CoverIsIcon);
        Assert.Equal(second, File.ReadAllBytes(after.Cover!)[^second.Length..]);
        Assert.Equal([after.Cover!], Directory.GetFiles(Path.GetDirectoryName(after.Cover)!));
    }

    [Fact]
    public void The_cover_can_be_kept_replaced_by_another_picture_or_given_back_to_the_icon()
    {
        var icon = CoverTests.Png(256, 256, blue: 200);
        var executable = CoverTests.WriteExecutableWithIcon(Path.Combine(Elsewhere, "hollow.exe"), icon);
        var first = Write("first.png", CoverTests.Png(60, 90, red: 200));
        var second = Write("second.png", CoverTests.Png(60, 90, green: 200));
        var game = _library.AddManualGame(executable, "Hollow", first).Game!;

        // Kept: the game is given the picture it shows.
        var kept = _library.EditManualGame(game, executable, "Hollow", game.Cover).Game!;
        Assert.Equal(game.Cover, kept.Cover);
        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(kept.Cover!));

        // Another picture lands in a file of a new name: the interface goes on showing what it once read from a file.
        // The colour the interface kept beside the old one (CoverTint) goes with it.
        File.WriteAllText(kept.Cover + ".tint", "C83232");
        var replaced = _library.EditManualGame(kept, executable, "Hollow", second).Game!;
        Assert.False(replaced.CoverIsIcon);
        Assert.NotEqual(kept.Cover, replaced.Cover);
        Assert.Equal(File.ReadAllBytes(second), File.ReadAllBytes(replaced.Cover!));

        var iconed = _library.EditManualGame(replaced, executable, "Hollow", null).Game!;
        Assert.True(iconed.CoverIsIcon);
        Assert.Equal(icon, File.ReadAllBytes(iconed.Cover!)[^icon.Length..]);
        Assert.Equal(iconed.Cover, _library.EditManualGame(iconed, executable, "Hollow", null).Game!.Cover);

        // Only the cover in use is in the data folder; the player's pictures are where they were.
        Assert.Equal([iconed.Cover!], Directory.GetFiles(Path.GetDirectoryName(iconed.Cover)!));
        Assert.True(File.Exists(first) && File.Exists(second));
    }

    [Fact]
    public void Launching_a_game_whose_working_folder_is_gone_is_refused_with_a_reason_and_records_nothing()
    {
        var saves = Folder("Saves");
        var game = _library.AddManualGame(Write(@"Hollow\hollow.exe"), "Hollow", workingFolder: saves).Game!;
        Directory.Delete(saves);

        Assert.Equal(LaunchFailure.WorkingFolderMissing, _library.Launch(game));

        Assert.Empty(_processes.Started);
        Pass(10);
        Assert.Equal(TimeSpan.Zero, Now(game).TimePlayed);
        Assert.Null(Now(game).LastPlayed);
        Directory.CreateDirectory(saves);
        Assert.Null(_library.Launch(game));
    }

    [Fact]
    public async Task A_game_whose_executable_is_gone_says_so_from_the_next_refresh_or_launch_until_it_has_one_again()
    {
        var hollow = _library.AddManualGame(Write(@"Hollow\hollow.exe"), "Hollow").Game!;
        var ember = _library.AddManualGame(Write(@"Ember\ember.exe"), "Ember").Game!;
        var changes = 0;
        _library.Changed += () => changes++;
        await _library.Refresh();
        Assert.Equal((false, false, 0), (Now(hollow).FileMissing, Now(ember).FileMissing, changes));

        // Its folder was moved to another drive: the refresh sees that, and says it once.
        File.Delete(hollow.Manual!.Executable);
        await _library.Refresh();
        await _library.Refresh();
        Assert.Equal((true, false, 1), (Now(hollow).FileMissing, Now(ember).FileMissing, changes));
        Assert.True(Now(hollow).Installed); // shown among the others, to be put right

        // Another file is chosen for it.
        hollow = _library.EditManualGame(hollow, Write(@"Moved\hollow.exe"), "Hollow", null, "", null).Game!;
        Assert.False(hollow.FileMissing);

        // Gone between two refreshes: the launch finds that out, and the next one that it is back.
        File.Delete(hollow.Manual!.Executable);
        Assert.Equal(LaunchFailure.ExecutableMissing, _library.Launch(hollow));
        Assert.True(Now(hollow).FileMissing);
        Write(@"Moved\hollow.exe");
        Assert.Null(_library.Launch(hollow));
        Assert.False(Now(hollow).FileMissing);

        // And a refresh finds that as well.
        File.Delete(ember.Manual!.Executable);
        await _library.Refresh();
        Assert.True(Now(ember).FileMissing);
        Write(@"Ember\ember.exe");
        await _library.Refresh();
        Assert.False(Now(ember).FileMissing);

        // So does the player who puts it back and chooses it again, for the game or for one added anew.
        File.Delete(ember.Manual!.Executable);
        await _library.Refresh();
        Game Chosen() => _library.EditManualGame(ember, ember.Manual!.Executable, "Ember", null, "", null).Game!;
        Assert.True(Chosen().FileMissing);
        Write(@"Ember\ember.exe");
        Assert.False(Chosen().FileMissing);
        File.Delete(ember.Manual!.Executable);
        await _library.Refresh();
        _library.RemoveManualGame(ember);
        Assert.False(_library.AddManualGame(Write(@"Ember\ember.exe"), "Ember").Game!.FileMissing);
    }

    [Fact]
    public void A_working_folder_gone_since_it_was_saved_does_not_stop_the_other_details_being_changed()
    {
        var saves = Folder("Saves");
        var game = _library.AddManualGame(Write(@"Hollow\hollow.exe"), "Hollow", workingFolder: saves).Game!;
        Directory.Delete(saves);

        var renamed = _library.EditManualGame(game, game.Manual!.Executable, "Hollow Knight", null, "", saves);

        Assert.Null(renamed.Failure);
        Assert.Equal(("Hollow Knight", saves), (Now(game).Name, Now(game).Manual!.WorkingFolder));
        Assert.Equal(LaunchFailure.WorkingFolderMissing, _library.Launch(game));
        // Another folder that is not there is still refused.
        Assert.Equal(ManualGameFailure.WorkingFolderNotFound,
            _library.EditManualGame(game, game.Manual.Executable, "Hollow", null, "", Path.Combine(Elsewhere, "Nowhere")).Failure);
    }

    [Theory]
    [InlineData("a blank name")]
    [InlineData("a working folder given as a relative path")]
    [InlineData("a working folder that is not there")]
    public void Details_that_cannot_be_used_are_refused_when_adding_and_when_editing_and_change_nothing(string what)
    {
        // A folder that is there, named relative to where the launcher happens to run.
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, Folder("Saves"));
        var (name, folder, failure) = what switch
        {
            "a blank name" => (" ", null, ManualGameFailure.NameMissing),
            "a working folder given as a relative path" => ("Hollow", relative, ManualGameFailure.WorkingFolderNotFound),
            _ => ("Hollow", Path.Combine(Elsewhere, "Nowhere"), ManualGameFailure.WorkingFolderNotFound),
        };
        var celeste = _library.AddManualGame(Write(@"Celeste\celeste.exe"), "Celeste").Game!;
        var library = All();

        var added = _library.AddManualGame(Write(@"Hollow\hollow.exe"), name, workingFolder: folder);
        var edited = _library.EditManualGame(celeste, celeste.Manual!.Executable, name, null, "", folder);

        Assert.Equal((failure, failure), (added.Failure, edited.Failure));
        Assert.Equal(library, All());
    }

    // Every file and folder under a folder: its path, when it last changed and what is in it.
    static List<string> Snapshot(string folder) =>
    [
        .. Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order().Select(path =>
            $"{path} {File.GetLastWriteTimeUtc(path):O} {(File.Exists(path) ? Convert.ToBase64String(File.ReadAllBytes(path)) : "folder")}"),
    ];
}
