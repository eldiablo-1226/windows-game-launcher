using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GameLauncher.Core;

namespace GameLauncher.App;

public sealed partial class LibraryViewModel(Library library) : ObservableObject
{
    public ObservableCollection<Game> Games { get; } = new(library.GetGames());

    /// <summary>Set when the last add was refused because the executable is already in the library.</summary>
    [ObservableProperty]
    public partial bool AlreadyInLibrary { get; set; }

    public void AddGame(string executablePath, string name)
    {
        var result = library.AddManualGame(executablePath, name);
        if (result.Game is { } game) Games.Add(game);
        AlreadyInLibrary = result.Failure == AddGameFailure.AlreadyInLibrary;
    }
}
