using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GameLauncher.Core;
using Microsoft.Windows.ApplicationModel.Resources;

namespace GameLauncher.App;

public sealed partial class LibraryViewModel : ObservableObject
{
    static readonly ResourceLoader Strings = new();

    readonly Library _library;
    readonly SynchronizationContext _interfaceThread = SynchronizationContext.Current!;
    bool _closed;

    public LibraryViewModel(Library library)
    {
        _library = library;
        Games = new(library.GetGames());
        library.Changed += () => _interfaceThread.Post(_ => Refresh(), null); // a session ends on a background thread
    }

    public ObservableCollection<Game> Games { get; }

    [ObservableProperty]
    public partial Game? Selected { get; set; }

    /// <summary>Set when the last add was refused because the executable is already in the library.</summary>
    [ObservableProperty]
    public partial bool AlreadyInLibrary { get; set; }

    /// <summary>True when the launcher crashed since it last started properly.</summary>
    public bool PreviousRunCrashed => _library.PreviousRunCrashed;

    public string LogFolder => _library.LogFolder;

    /// <summary>The line under a tile's name.</summary>
    public static string TimePlayedText(TimeSpan time) =>
        time == TimeSpan.Zero ? Strings.GetString("TimePlayed_Never")
        : time < TimeSpan.FromMinutes(1) ? Strings.GetString("TimePlayed_UnderAMinute")
        : time < TimeSpan.FromHours(1) ? string.Format(Strings.GetString("TimePlayed_Minutes"), time.Minutes)
        : string.Format(Strings.GetString("TimePlayed_Hours"), (int)time.TotalHours, time.Minutes);

    public void AddGame(string executablePath, string name)
    {
        var result = _library.AddManualGame(executablePath, name);
        if (result.Game is { } game) Games.Add(game);
        AlreadyInLibrary = result.Failure == AddGameFailure.AlreadyInLibrary;
    }

    public LaunchFailure? Launch(Game game) => _library.Launch(game);

    /// <summary>Closes the library when the window closes.</summary>
    public void Close()
    {
        _closed = true;
        _library.Dispose();
    }

    // Brings the tiles up to date in place, so the grid keeps its scroll position and its selection.
    void Refresh()
    {
        if (_closed) return; // queued before the window closed
        var selected = Selected?.Id;
        var games = _library.GetGames();
        for (var i = 0; i < games.Count; i++)
        {
            if (i == Games.Count) Games.Add(games[i]);
            else if (Games[i] != games[i]) Games[i] = games[i];
        }
        Selected = Games.FirstOrDefault(game => game.Id == selected);
    }
}
