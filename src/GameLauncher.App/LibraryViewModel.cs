using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameLauncher.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.ApplicationModel.Resources;

namespace GameLauncher.App;

public sealed partial class LibraryViewModel : ObservableObject
{
    static readonly ResourceLoader Strings = new();

    readonly Library _library;
    readonly SynchronizationContext _interfaceThread = SynchronizationContext.Current!;
    bool _closed;
    int _changesQueued; // 1 while a look at the changed library is waiting for the interface thread

    public LibraryViewModel(Library library)
    {
        _library = library;
        // The library as it was last saved is on screen at once...
        Games = new(library.GetGames());
        // ...and is brought up to date when something changes it. That comes from a background thread: a session
        // ending, a refresh finding games, a cover arriving. Covers arrive in bursts, and one look at the library
        // shows all that has changed: while a look is waiting for the interface thread, no second one is queued.
        library.Changed += () =>
        {
            if (Interlocked.Exchange(ref _changesQueued, 1) == 0) _interfaceThread.Post(_ => ShowChanges(), null);
        };
        RefreshCommand.Execute(null);
    }

    public ObservableCollection<Game> Games { get; }

    [ObservableProperty]
    public partial Game? Selected { get; set; }

    /// <summary>Set when the last add was refused because the executable is already in the library.</summary>
    [ObservableProperty]
    public partial bool AlreadyInLibrary { get; set; }

    /// <summary>What the last refresh could not do, one line per source; empty when it all went well.</summary>
    [ObservableProperty]
    public partial string RefreshFailures { get; set; } = "";

    /// <summary>Whether <see cref="RefreshFailures"/> is on screen. The player can close it.</summary>
    [ObservableProperty]
    public partial bool RefreshFailed { get; set; }

    /// <summary>True when the launcher crashed since it last started properly.</summary>
    public bool PreviousRunCrashed => _library.PreviousRunCrashed;

    public string LogFolder => _library.LogFolder;

    /// <summary>The line under a tile's name.</summary>
    public static string TimePlayedText(TimeSpan time) =>
        time == TimeSpan.Zero ? Strings.GetString("TimePlayed_Never")
        : time < TimeSpan.FromMinutes(1) ? Strings.GetString("TimePlayed_UnderAMinute")
        : time < TimeSpan.FromHours(1) ? string.Format(Strings.GetString("TimePlayed_Minutes"), time.Minutes)
        : string.Format(Strings.GetString("TimePlayed_Hours"), (int)time.TotalHours, time.Minutes);

    // What a tile shows on its card is one of three: a cover that fills it, an icon in its middle, or the name
    // of a game that has neither. The grid asks for the pictures each time a tile comes into view, which makes
    // one bitmap per tile on screen and none for the rest of the library.

    /// <summary>The picture of a tile that its cover fills; null when the cover is an icon, or there is none.</summary>
    public static ImageSource? CoverPicture(string? cover, bool isIcon) =>
        cover is null || isIcon ? null : Picture(cover, 225);

    /// <summary>
    /// The picture of a tile whose cover is the icon of the game; null for any other tile. An icon is 256 pixels
    /// at most and is decoded as it is: the tile shows it at its own size, and scales it down only.
    /// </summary>
    public static ImageSource? IconPicture(string? cover, bool isIcon) =>
        cover is not null && isIcon ? new BitmapImage(new Uri(cover)) : null;

    /// <summary>Whether a tile shows the name of its game where a cover would be.</summary>
    public static Visibility NameInPlaceOfCover(string? cover) =>
        cover is null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// A picture file as a bitmap that is decoded at the size it is shown at, not the size of the file: a picture
    /// that fills a frame of this height, in the units of the layout. The width follows from the picture's shape.
    /// </summary>
    public static ImageSource Picture(string file, int height)
    {
        var picture = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelHeight = height };
        picture.UriSource = new Uri(file); // the size has to be set before the source
        return picture;
    }

    public void AddGame(string executablePath, string name, string? coverImage)
    {
        var result = _library.AddManualGame(executablePath, name, coverImage);
        if (result.Game is { } game) Games.Add(game);
        AlreadyInLibrary = result.Failure == AddGameFailure.AlreadyInLibrary;
    }

    public LaunchFailure? Launch(Game game) => _library.Launch(game);

    /// <summary>
    /// Looks in the background for the games that are installed now: at start, and when the player asks. New games
    /// reach the grid through the library's change notification. The command cannot run twice at once, which is
    /// what disables its button meanwhile.
    /// </summary>
    [RelayCommand]
    async Task Refresh()
    {
        var results = await _library.Refresh();
        if (_closed) return;
        RefreshFailures = string.Join(Environment.NewLine,
            from result in results
            where result.Failure is not null
            select string.Format(Strings.GetString($"RefreshFailed_{result.Failure}"), result.Source));
        RefreshFailed = RefreshFailures != "";
    }

    /// <summary>Closes the library when the window closes.</summary>
    public void Close()
    {
        _closed = true;
        _library.Dispose();
    }

    // Brings the tiles up to date in place, so the grid keeps its scroll position and its selection.
    void ShowChanges()
    {
        Volatile.Write(ref _changesQueued, 0); // before the look: a change that comes during it queues the next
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
