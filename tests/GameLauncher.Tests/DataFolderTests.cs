using GameLauncher.Core;

namespace GameLauncher.Tests;

// The launcher's own data folder is only ever named here, as text: no test reads it, writes it or creates it.
public sealed class DataFolderTests : IDisposable
{
    static readonly string Own = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameLauncher");

    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData()]
    [InlineData("--crash")]
    [InlineData(@"C:\Program Files\GameLauncher\GameLauncher.exe")]
    public void Without_the_switch_the_data_folder_is_the_launchers_own(params string[] arguments) =>
        Assert.Equal(new DataFolderChoice(Own, null), Library.ChooseDataFolder(arguments));

    [Fact]
    public void A_folder_named_by_the_switch_is_created_and_holds_the_library_the_logs_the_covers_and_the_crash_marker()
    {
        var asked = Path.Combine(_root, "not there yet", "check");
        var picture = Path.Combine(_root, "picture.png");
        File.WriteAllBytes(picture, CoverTests.Png(60, 90));

        var choice = Library.ChooseDataFolder(["GameLauncher.exe", "--data-folder", asked, "--crash"]);

        Assert.Equal(new DataFolderChoice(asked, null), choice);
        Assert.False(Directory.Exists(asked)); // choosing touches nothing

        using (var library = Library.Open(choice.Folder!))
        {
            var game = library.AddManualGame(Path.Combine(_root, "game.exe"), "Lantern Tides", picture).Game!;
            Assert.StartsWith(asked + Path.DirectorySeparatorChar, game.Cover);
            Assert.StartsWith(asked + Path.DirectorySeparatorChar, library.LogFolder);
            Assert.NotEmpty(Directory.GetFiles(library.LogFolder));
        }
        Assert.True(File.Exists(Path.Combine(asked, "library.db")));

        // A crash recorded for that folder is reported by that folder's library, and by no other.
        Library.RecordCrash(choice.Folder!, new InvalidOperationException("the tile fell off"));
        using (var elsewhere = Library.Open(Path.Combine(_root, "elsewhere"))) Assert.False(elsewhere.PreviousRunCrashed);
        using (var reopened = Library.Open(choice.Folder!)) Assert.True(reopened.PreviousRunCrashed);
    }

    [Theory]
    [InlineData(@"C:\Checks\GameLauncher\", @"C:\Checks\GameLauncher")]
    [InlineData(@"C:/Checks/GameLauncher", @"C:\Checks\GameLauncher")]
    [InlineData(@"C:\Checks\Other\..\GameLauncher", @"C:\Checks\GameLauncher")]
    public void The_folder_is_the_same_however_its_path_is_spelled(string asked, string folder) =>
        Assert.Equal(new DataFolderChoice(folder, null), Library.ChooseDataFolder(["--data-folder", asked]));

    [Theory]
    [InlineData("check")]
    [InlineData(@".\check")]
    [InlineData(@"..\check")]
    [InlineData(@"\check")] // on whichever drive is the current one
    [InlineData(@"C:check")] // in whichever folder is the current one on C:
    [InlineData("")]
    [InlineData("--crash")] // the switch that follows is not a path
    [InlineData(@"\\server\share\check")] // a network path, a device path: either may be the own folder by another name
    [InlineData(@"\\?\C:\check")]
    public void A_path_that_is_not_a_full_path_on_a_drive_is_refused(string asked) =>
        Assert.Equal(
            new DataFolderChoice(null, DataFolderRefusal.NotAFullPath),
            Library.ChooseDataFolder(["--data-folder", asked]));

    [Theory]
    [InlineData("")]
    [InlineData(@"\")]
    [InlineData(@"\covers")]
    [InlineData(@"\deep\inside\")]
    [InlineData(@"\..\GAMELAUNCHER")] // out and back in, in another case
    [InlineData(@"\.\logs\..")]
    [InlineData(".")] // Windows drops a trailing dot
    public void The_launchers_own_data_folder_and_any_folder_inside_it_are_refused(string inside)
    {
        foreach (var asked in (string[])[Own + inside, (Own + inside).ToUpperInvariant(), (Own + inside).Replace('\\', '/')])
        {
            Assert.Equal(
                new DataFolderChoice(null, DataFolderRefusal.InsideOwnFolder),
                Library.ChooseDataFolder(["--data-folder", asked]));
        }
    }

    [Theory]
    [InlineData(" check")] // a sibling whose name only starts the same way
    [InlineData(@"\..\GameLauncher check")]
    public void A_folder_next_to_the_launchers_own_is_not_inside_it(string beside)
    {
        var choice = Library.ChooseDataFolder(["--data-folder", Own + beside]);

        Assert.Equal(new DataFolderChoice(Own + " check", null), choice);
    }

    // The benchmark generates a library of made-up games and measures the launcher on it: whatever the command line
    // also says, that never happens in the player's folder or in one the command line names.
    [Theory]
    [InlineData("benchmark", "--benchmark")]
    [InlineData("benchmark-steam", "--benchmark-steam")]
    [InlineData("benchmark", "--benchmark", "--data-folder", "OWN")]
    [InlineData("benchmark", "--data-folder", "OWN", "--benchmark")]
    [InlineData("benchmark-steam", "--data-folder", @"OWN\logs", "--benchmark-steam", "--crash")]
    [InlineData("benchmark", "--data-folder", @"C:\Checks\GameLauncher", "--benchmark")]
    [InlineData("benchmark", "--benchmark", "--data-folder")]
    [InlineData("benchmark", "--benchmark", "--benchmark-steam")]
    public void The_benchmark_runs_in_a_folder_of_its_own_whatever_else_the_command_line_says(
        string folder, params string[] arguments)
    {
        var choice = Library.ChooseDataFolder([.. arguments.Select(argument => argument.Replace("OWN", Own))]);

        Assert.Equal(new DataFolderChoice(Path.Combine(Path.GetTempPath(), "GameLauncher.Benchmark", folder), null), choice);
        Assert.Equal(Path.Combine(Path.GetTempPath(), "GameLauncher.Benchmark"), Library.BenchmarkFolder);
        Assert.False(choice.Folder!.StartsWith(Own, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_switch_without_a_path_is_refused() =>
        Assert.Equal(
            new DataFolderChoice(null, DataFolderRefusal.NoPath),
            Library.ChooseDataFolder(["GameLauncher.exe", "--data-folder"]));
}
