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
        CountText = Count();
        // ...and is brought up to date when something changes it. That comes from a background thread: a session
        // ending, a refresh finding games, a cover arriving. Covers arrive in bursts, and one look at the library
        // shows all that has changed: while a look is waiting for the interface thread, no second one is queued.
        library.Changed += () =>
        {
            if (Interlocked.Exchange(ref _changesQueued, 1) == 0) _interfaceThread.Post(_ => ShowChanges(), null);
        };
        RefreshCommand.Execute(null);
    }

    /// <summary>The games of the current view: the ones the search finds, in the order chosen.</summary>
    [ObservableProperty]
    public partial ObservableCollection<Game> Games { get; private set; }

    /// <summary>How many games the current view has, as the line next to its title.</summary>
    [ObservableProperty]
    public partial string CountText { get; private set; }

    [ObservableProperty]
    public partial Game? Selected { get; set; }

    /// <summary>What the player typed into the search box. The view follows every keystroke.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = "";

    // ponytail: the order is not remembered between runs; the spec keeps two settings and this is neither.
    [ObservableProperty]
    public partial SortOrder Sort { get; set; }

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
        if (result.Game is not null) ShowChanges(); // at its place in the order, if the search finds it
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

    partial void OnSearchChanged(string value) => ShowChanges();

    // A new order moves every tile, so the grid is given a new list and starts from its top. The selected game
    // stays selected.
    partial void OnSortChanged(SortOrder value)
    {
        var selected = Selected?.Id;
        Games = new(_library.GetGames(Search, Sort));
        Selected = Games.FirstOrDefault(game => game.Id == selected);
    }

    string Count() => string.Format(Strings.GetString("GameCount"), Games.Count);

    // Brings the tiles up to date in place: the grid is told of each game that went, came or changed, and of
    // nothing else. A game that stays keeps its tile, its picture and its selection, and the grid its scroll
    // position.
    // ponytail: a game that moves up the order (it was just played) costs two steps; one that moves down it (a
    // game Steam renamed) costs two for every game it passes. Find the longest run that kept its order first, if
    // that ever shows.
    void ShowChanges()
    {
        Volatile.Write(ref _changesQueued, 0); // before the look: a change that comes during it queues the next
        if (_closed) return; // queued before the window closed
        var selected = Selected?.Id;
        var games = _library.GetGames(Search, Sort);

        var stay = games.Select(game => game.Id).ToHashSet();
        for (var i = Games.Count - 1; i >= 0; i--)
        {
            if (!stay.Contains(Games[i].Id)) Games.RemoveAt(i);
        }
        var shown = Games.Select(game => game.Id).ToHashSet();
        for (var i = 0; i < games.Count; i++)
        {
            var game = games[i];
            if (i < Games.Count && Games[i].Id == game.Id)
            {
                if (Games[i] != game) Games[i] = game;
                continue;
            }
            // Shown further down: taken out there and put in here. Not Move, which the grid answers by making
            // every tile anew.
            if (shown.Contains(game.Id))
            {
                var from = i + 1;
                while (Games[from].Id != game.Id) from++;
                Games.RemoveAt(from);
            }
            Games.Insert(i, game);
        }
        Selected = Games.FirstOrDefault(game => game.Id == selected);
        CountText = Count();
    }
}
