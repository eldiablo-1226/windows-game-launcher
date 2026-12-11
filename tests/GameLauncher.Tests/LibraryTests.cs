using GameLauncher.Core;

namespace GameLauncher.Tests;

public sealed class LibraryTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;

    public void Dispose() => Directory.Delete(_dataFolder, recursive: true);

    [Fact]
    public void A_manual_game_that_was_added_is_returned_by_a_query()
    {
        using var library = Library.Open(_dataFolder);

        library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");

        Assert.Equal(["Hollow"], library.GetGames().Select(g => g.Name));
    }

    [Fact]
    public void After_closing_and_reopening_from_the_same_folder_the_game_is_still_returned()
    {
        using (var library = Library.Open(_dataFolder))
            library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");

        using var reopened = Library.Open(_dataFolder);

        Assert.Equal(["Hollow"], reopened.GetGames().Select(g => g.Name));
    }

    [Fact]
    public void Adding_an_executable_that_is_already_in_the_library_is_refused_with_a_reason_and_creates_no_duplicate()
    {
        using var library = Library.Open(_dataFolder);
        library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");

        var result = library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow again");

        Assert.Equal(AddGameFailure.AlreadyInLibrary, result.Failure);
        Assert.Null(result.Game);
        Assert.Equal(["Hollow"], library.GetGames().Select(g => g.Name));
    }

    [Theory]
    [InlineData(@"C:\Games\Hollow\hollow.exe", @"c:\games\hollow\HOLLOW.EXE")]
    [InlineData(@"C:\Games\Hollow\hollow.exe", @"C:\Games\Other\..\Hollow\hollow.exe")]
    [InlineData(@"C:\Games\Hollow\hollow.exe", @"C:/Games/Hollow/hollow.exe")]
    [InlineData(@"D:\Игры\Сталкер\stalker.exe", @"d:\игры\сталкер\STALKER.EXE")]
    public void The_same_executable_spelled_differently_is_still_a_duplicate(string first, string second)
    {
        using var library = Library.Open(_dataFolder);
        library.AddManualGame(first, "First");

        var result = library.AddManualGame(second, "Second");

        Assert.Equal(AddGameFailure.AlreadyInLibrary, result.Failure);
        Assert.Equal(["First"], library.GetGames().Select(g => g.Name));
    }

    [Fact]
    public void The_suggested_name_of_an_executable_without_a_product_name_is_its_file_name_without_the_extension()
    {
        var executable = Path.Combine(_dataFolder, "Hollow Knight.exe");
        File.WriteAllText(executable, "not a real executable");

        Assert.Equal("Hollow Knight", Library.SuggestName(executable));
    }

    [Fact]
    public void The_suggested_name_of_an_executable_with_a_product_name_is_that_product_name()
    {
        // The product name of this test assembly is set in its project file.
        var fileWithProductName = typeof(LibraryTests).Assembly.Location;

        Assert.Equal("Hollow Knight: Test Edition", Library.SuggestName(fileWithProductName));
    }
}
