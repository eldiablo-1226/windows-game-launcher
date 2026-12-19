using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameLauncher.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.ApplicationModel.Resources;

namespace GameLauncher.App;

/// <summary>
/// A link out of an empty view: what it says, and the look at the library it leads to, or null for the one that clears the
/// search.
/// </summary>
public sealed record WayOut(string Text, WiderLook? Look);

public sealed partial class LibraryViewModel : ObservableObject
{
    static readonly ResourceLoader Strings = new();
    // The language the Steam store is asked for its descriptions in: the one the interface is shown in, as the strings of
    // each language say.
    static readonly StoreLanguage StoreLanguage = Enum.Parse<StoreLanguage>(Strings.GetString("StoreLanguage"), ignoreCase: true);
    /// <summary>The language the interface is shown in, which Windows may not write its dates and numbers by.</summary>
    internal static readonly CultureInfo Language = new(Strings.GetString("Root/Language"));
    // The order of the genres' names, by the rules of the language they are in: in Uzbek, for one, "Shooter" comes after
    // "Strategy".
    static readonly StringComparer ByGenreName = StringComparer.Create(Language, false);

    readonly Library _library;
    readonly SynchronizationContext _interfaceThread = SynchronizationContext.Current!;
    bool _closed;
    bool _looked; // the first refresh has finished: what it found, and what it did not, is known
    int _changesQueued; // 1 while a look at the changed library is waiting for the interface thread
    readonly HashSet<long> _onlineChanged = []; // the games OnlineDataChanged is to name, while it waits for that thread
    int _genresAsked; // how many times the genres were read: only the last answer counts

    public LibraryViewModel(Library library)
    {
        _library = library;
        // The library as it was last saved is on screen at once, in the order and with the games it was last left with...
        (Sort, ShowNotInstalled) = (library.Sort, library.ShowNotInstalled);
        _order = Sort;
        Games = new(TakeLook());
        CountText = Count();
        ShowEmptyState();
        ShowSteamFolder();
        ShowGenres(library.GetGenres());
        // ...and is brought up to date when something changes it. That comes from a background thread: a session
        // ending, a refresh finding games, a cover arriving. Covers arrive in bursts, and one look at the library
        // shows all that has changed: while a look is waiting for the interface thread, no second one is queued.
        void QueueLook()
        {
            if (Interlocked.Exchange(ref _changesQueued, 1) == 0) _interfaceThread.Post(_ => LookAtLibrary(), null);
        }
        library.Changed += QueueLook;
        // What is known of the games beside their records comes in bursts too, a first refresh naming a hundred games at a
        // time: the word that is waiting for the interface thread takes the games of all that come before it. Their genres
        // are among it, so a grid that is filtered by one is looked at again, with the same look as for a change.
        library.OnlineDataChanged += games =>
        {
            if (Genre is not null) QueueLook();
            lock (_onlineChanged)
            {
                var waiting = _onlineChanged.Count > 0;
                _onlineChanged.UnionWith(games);
                if (waiting) return;
            }
            _interfaceThread.Post(_ => TellOnlineDataChanged(), null);
        };
        // An online source that stops for the run says so once, from whatever thread it stopped on.
        library.OnlineFailed += (source, failure) => _interfaceThread.Post(_ => ShowOnlineFailure(source, failure), null);
        RefreshCommand.Execute(null);
    }

    /// <summary>
    /// Brings the grid up to date with the library, as every change the library announces does. The benchmark calls
    /// it to measure what that costs while the grid scrolls.
    /// </summary>
    internal void LookAtLibrary() => AroundLibraryChange(ShowChanges);

    /// <summary>
    /// Runs an update of the grid that may make anew, or take away, the tile the keyboard is on, whether the library asked
    /// for it or the player did with the mouse: the window keeps the keyboard on that tile, or on one in its place.
    /// </summary>
    public Action<Action> AroundLibraryChange { get; set; } = show => show();

    /// <summary>
    /// Names the games whose description, genres, developer, release date, link or hero art may have changed, on the
    /// interface thread (<see cref="Library.OnlineDataChanged"/>). Their records do not say so: what shows any of it asks
    /// for it again.
    /// </summary>
    public event Action<IReadOnlyCollection<long>>? OnlineDataChanged;

    void TellOnlineDataChanged()
    {
        long[] games;
        lock (_onlineChanged)
        {
            games = [.. _onlineChanged];
            _onlineChanged.Clear(); // what comes from now on queues the next word
        }
        if (_closed) return; // queued before the window closed
        OnlineDataChanged?.Invoke(games);
        ReadGenres();
    }

    // Away from the interface thread: it waits for the library's lock, behind a refresh that is saving. An answer that
    // another was asked for after is let go: that one has seen all this one has.
    async void ReadGenres()
    {
        var asked = ++_genresAsked;
        var genres = await Task.Run(_library.GetGenres);
        if (asked == _genresAsked && !_closed) ShowGenres(genres);
    }

    // A genre that no game has any more is no filter: the next look at the library sees to that (ShowChanges), and this to
    // one chosen from the list as it was, after which no look may come.
    void ShowGenres(IReadOnlyList<Genre> genres)
    {
        Genres = [.. genres.Select(genre => genre with { Name = GenreName(genre) }).OrderBy(genre => genre.Name, ByGenreName)];
        if (Genre is not null && ChosenGenre is null) AroundLibraryChange(() => Genre = null);
    }

    /// <summary>
    /// The games of the current view: the ones the search finds, of the genre chosen, in the order chosen; the ones that
    /// are not installed only when asked for.
    /// </summary>
    [ObservableProperty]
    public partial ObservableCollection<Game> Games { get; private set; }

    /// <summary>How many games the current view shows, and how many it leaves out, as the line next to its title.</summary>
    [ObservableProperty]
    public partial string CountText { get; private set; }

    /// <summary>
    /// Whether a search or a genre leaves out games of the view: the line next to its title offers to clear both. Not while
    /// several games are being chosen: beside how many are, "Clear" would be taken to mean them.
    /// </summary>
    public bool Narrowed => !Choosing && (Search.Trim() != "" || Genre is not null);

    /// <summary>Set while the view has no game to show: the grid gives its place to what is said about it.</summary>
    [ObservableProperty]
    public partial bool Empty { get; private set; }

    /// <summary>
    /// Set while the library has no game at all, once the first refresh is done: the content area says how to add
    /// one. Until then a new library shows nothing, rather than guidance the refresh may prove wrong a moment later.
    /// </summary>
    [ObservableProperty]
    public partial bool LibraryEmpty { get; private set; }

    /// <summary>
    /// Why the view is empty, in one line; under the guidance of an empty library, what is known of Steam. Empty
    /// when there is nothing true to say.
    /// </summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = "";

    /// <summary>
    /// The links under <see cref="EmptyText"/> that lead from the empty view to games, each saying how many: past the
    /// genre, past the view, or to the games that are not installed. With a search, the last one clears it.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<WayOut> WaysOut { get; private set; } = [];

    /// <summary>Whether the empty view offers the way to the settings: Steam was not found where the launcher looked.</summary>
    [ObservableProperty]
    public partial bool OffersSettings { get; private set; }

    [ObservableProperty]
    public partial Game? Selected { get; set; }

    /// <summary>
    /// Set while the player chooses several games: the line next to the view's title counts them, and which tile is the
    /// selected one is the grid's alone.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Narrowed))]
    public partial bool Choosing { get; set; }

    /// <summary>How many games are chosen, those that a search has left out of the view since among them.</summary>
    [ObservableProperty]
    public partial int Chosen { get; set; }

    partial void OnChoosingChanged(bool value) => CountText = Count();

    partial void OnChosenChanged(int value) => CountText = Count();

    /// <summary>
    /// Set while the grid is given its games anew, or what has changed of them: what its selection loses then, the player
    /// has not taken out of it.
    /// </summary>
    public bool Relisting { get; private set; }

    /// <summary>The grid has its games: raised before <see cref="Relisting"/> is over.</summary>
    public event Action? Relisted;

    void Relist(Action show)
    {
        var within = Relisting; // a genre that has gone lists the games anew while they are being brought up to date
        Relisting = true;
        show();
        Relisted?.Invoke();
        Relisting = within;
    }

    /// <summary>
    /// The game whose page is shown in place of the grid; null while the grid is shown. It follows every change to
    /// the game, out of the view too, and is null once the game has left the library.
    /// </summary>
    [ObservableProperty]
    public partial Game? Opened { get; private set; }

    /// <summary>Shows a game's page. The game becomes the selected one, whose tile the way back leads to.</summary>
    public void Open(Game game) => (Selected, Opened) = (game, game);

    /// <summary>Goes back from a game's page to the grid.</summary>
    public void Close() => Opened = null;

    /// <summary>The view the grid shows. The search, the order, the genre and the not-installed switch work inside it.</summary>
    [ObservableProperty]
    public partial View View { get; set; }

    /// <summary>What the player typed into the search box. The view follows every keystroke.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Narrowed))]
    public partial string Search { get; set; } = "";

    /// <summary>The order of the games, in every view but the recent one, which has its own. Remembered between runs.</summary>
    [ObservableProperty]
    public partial SortOrder Sort { get; set; }

    /// <summary>
    /// The genre whose games alone the view has, by its id; null for the games of every genre. Not remembered between
    /// runs, as the search is not.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Narrowed))]
    public partial long? Genre { get; set; }

    /// <summary>The name of <see cref="Genre"/>; null while there is none, and for one that no game has.</summary>
    public string? ChosenGenre => Genres.FirstOrDefault(genre => genre.Id == Genre)?.Name;

    /// <summary>
    /// The genres some game of the library has, whatever its view, by their names in the language of the interface and in
    /// the order of those. Kept here for the menu, which asks the library nothing as it opens.
    /// </summary>
    public IReadOnlyList<Genre> Genres { get; private set; } = [];

    /// <summary>
    /// Whether the view has the games that are not installed too. Set by a link that leads to some of them, it holds for
    /// this run; what the player chooses is remembered (<see cref="KeepShowNotInstalled"/>).
    /// </summary>
    [ObservableProperty]
    public partial bool ShowNotInstalled { get; set; }

    /// <summary>Sets <see cref="ShowNotInstalled"/> for the runs to come too.</summary>
    public void KeepShowNotInstalled(bool shown) => ShowNotInstalled = _library.ShowNotInstalled = shown;

    /// <summary>What the last refresh could not do, one line per source; empty when it all went well.</summary>
    [ObservableProperty]
    public partial string RefreshFailures { get; set; } = "";

    /// <summary>Whether <see cref="RefreshFailures"/> is on screen. The player can close it.</summary>
    [ObservableProperty]
    public partial bool RefreshFailed { get; set; }

    /// <summary>
    /// What the last refresh changed, a line for the games that are installed now and one for those that are no longer;
    /// empty when it changed neither.
    /// </summary>
    [ObservableProperty]
    public partial string RefreshNews { get; private set; } = "";

    /// <summary>Whether <see cref="RefreshNews"/> is on screen. The player can close it.</summary>
    [ObservableProperty]
    public partial bool HasRefreshNews { get; set; }

    /// <summary>Whether <see cref="RefreshNews"/> has games that are no longer installed, to be shown on request.</summary>
    [ObservableProperty]
    public partial bool SomeGone { get; private set; }

    /// <summary>The games that were launched and have not opened in the time they have for that, one line per game.</summary>
    [ObservableProperty]
    public partial string LateGames { get; private set; } = "";

    /// <summary>
    /// Whether <see cref="LateGames"/> is on screen: in the library's notice and the game page's, as
    /// <see cref="OnlineFailed"/> is. It goes by itself once they have opened.
    /// </summary>
    [ObservableProperty]
    public partial bool GamesLate { get; set; }

    /// <summary>
    /// Which online sources stopped for this run, and why, one line per source: the ones that stopped since the
    /// player last closed the notice, or saved or removed the key of theirs.
    /// </summary>
    [ObservableProperty]
    public partial string OnlineFailures { get; private set; } = "";

    /// <summary>
    /// Whether <see cref="OnlineFailures"/> is on screen. Every notice that shows it is bound to this both ways (the
    /// library's, and the game page's), so that the player closing one closes them all. A source that stops later
    /// opens them again, with its own line.
    /// </summary>
    [ObservableProperty]
    public partial bool OnlineFailed { get; set; }

    /// <summary>Whether <see cref="OnlineFailures"/> names one whose details are in the log.</summary>
    [ObservableProperty]
    public partial bool OnlineLogged { get; private set; }

    /// <summary>What the settings page says of the SteamGridDB key, beside its field.</summary>
    [ObservableProperty]
    public partial string SteamGridDbKeyText { get; private set; } = "";

    /// <summary>What the settings page says of the RAWG key, beside its field.</summary>
    [ObservableProperty]
    public partial string RawgKeyText { get; private set; } = "";

    // What each key's field says while it is empty: that a key is saved, or nothing. A saved key is never shown.

    [ObservableProperty]
    public partial string SteamGridDbKeyPlaceholder { get; private set; } = "";

    [ObservableProperty]
    public partial string RawgKeyPlaceholder { get; private set; } = "";

    // Whether each has a key saved, readable or not, that could be removed.

    [ObservableProperty]
    public partial bool SteamGridDbKeySaved { get; private set; }

    [ObservableProperty]
    public partial bool RawgKeySaved { get; private set; }

    /// <summary>
    /// Where Steam is, for the settings page: the folder that was detected, or that there is none, and under it
    /// the folder the player chose in its place.
    /// </summary>
    [ObservableProperty]
    public partial string SteamFolderText { get; private set; } = "";

    /// <summary>Whether the player chose the Steam folder, and so can go back to the detected one.</summary>
    [ObservableProperty]
    public partial bool SteamFolderChosen { get; private set; }

    /// <summary>Set while the folder the player chose has no Steam in it: nothing is refreshed from it.</summary>
    [ObservableProperty]
    public partial bool SteamFolderLacksSteam { get; private set; }

    /// <summary>
    /// The language of the interface as the settings page offers it, in the order of Core's
    /// <see cref="InterfaceLanguage"/>. It is read when the launcher starts: a new choice shows after a restart.
    /// </summary>
    public int LanguageChoice
    {
        get => (int)_library.InterfaceLanguage;
        set => _library.InterfaceLanguage = (InterfaceLanguage)value;
    }

    /// <summary>Where the window was when it was last closed (<see cref="Library.WindowPlace"/>).</summary>
    public WindowPlace? WindowPlace
    {
        get => _library.WindowPlace;
        set => _library.WindowPlace = value;
    }

    /// <summary>The version this build was given, without the commit it was built from.</summary>
    public string VersionText { get; } = string.Format(
        Strings.GetString("Version"),
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0]);

    /// <summary>True when the launcher crashed since it last started properly.</summary>
    public bool PreviousRunCrashed => _library.PreviousRunCrashed;

    public string LogFolder => _library.LogFolder;

    /// <summary>
    /// The line under a tile's name. A game played for less than a minute, here or in its store, says so rather than
    /// that it was never played: it is in the recent view.
    /// </summary>
    public static string TimePlayedText(TimeSpan time, DateTimeOffset? lastPlayed) =>
        time == TimeSpan.Zero && lastPlayed is null ? Strings.GetString("TimePlayed_Never")
        : time < TimeSpan.FromMinutes(1) ? Strings.GetString("TimePlayed_UnderAMinute")
        : time < TimeSpan.FromHours(1) ? string.Format(Strings.GetString("TimePlayed_Minutes"), time.Minutes)
        : time.Minutes == 0 ? string.Format(Strings.GetString("TimePlayed_WholeHours"), (int)time.TotalHours)
        : string.Format(Strings.GetString("TimePlayed_Hours"), (int)time.TotalHours, time.Minutes);

    // What the grid is in the order of, which its tiles say under their names. Set before the grid is given its list.
    // Static, for a tile's bindings see its game and nothing else.
    static SortOrder _order;

    /// <summary>
    /// What a tile says under its name while it is at rest: the time played, or the day the game was last played, by
    /// which the grid is in order.
    /// </summary>
    public static string OrderText(TimeSpan time, DateTimeOffset? lastPlayed) =>
        _order == SortOrder.LastPlayed && lastPlayed is { } last ? last.LocalDateTime.ToString("d") : TimePlayedText(time, lastPlayed);

    /// <summary>Whether a tile says it: the names themselves say that the grid is in the order of them.</summary>
    public static Visibility OrderShown() => _order == SortOrder.Name ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>What a tile's hover strip says: the time played, and when the game was last played, as its page says it.</summary>
    public static string HoverText(TimeSpan time, DateTimeOffset? lastPlayed) =>
        lastPlayed is { } last
            ? TimePlayedText(time, lastPlayed) + "\n" + string.Format(Strings.GetString("GameLastPlayed"), last.LocalDateTime)
            : TimePlayedText(time, lastPlayed);

    /// <summary>The name of a tile's Play for a screen reader: Play, and the game.</summary>
    public static string PlayName(string name) => string.Format(Strings.GetString("TilePlay"), name);

    /// <summary>
    /// How high the covers of the grid are, in the units of the layout: as high as the tiles that fill its rows
    /// (MainWindow's FitTiles). A cover already on its tile keeps the size it was decoded at until the tile is used again.
    /// </summary>
    internal static int CoverHeight { get; set; } = 225;

    // What a tile shows on its card is one of three: a cover that fills it, an icon in its middle, or a sign for a game
    // that has neither, whose name is on the tile's strip as every other's is. The grid asks for the pictures each time a
    // tile comes into view, which makes one bitmap per tile on screen and none for the rest of the library.

    /// <summary>The picture of a tile that its cover fills; null when the cover is an icon, or there is none.</summary>
    public static ImageSource? CoverPicture(string? cover, bool isIcon) =>
        cover is null || isIcon ? null : Picture(cover, CoverHeight);

    /// <summary>
    /// The picture of a tile whose cover is the icon of the game; null for any other tile. An icon is 256 pixels
    /// at most and is decoded as it is: the tile shows it at its own size, and scales it down only.
    /// </summary>
    public static ImageSource? IconPicture(string? cover, bool isIcon) =>
        cover is not null && isIcon ? new BitmapImage(new Uri(cover)) : null;

    /// <summary>Whether a card is seen itself, with a colour of its own: no cover fills it.</summary>
    public static Visibility PlainShown(string? cover, bool isIcon) =>
        cover is null || isIcon ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Whether a card has the sign that stands where a cover would be.</summary>
    public static Visibility SignShown(string? cover) => cover is null ? Visibility.Visible : Visibility.Collapsed;

    // A game that is not installed is told by two things, so that neither colour nor dimness alone has to carry it:
    // its card is dimmed, and a label on it says so. A screen reader hears it with the name.

    /// <summary>
    /// How much of a tile's card shows: all of it, or a dimmed card for a game that is not installed. Not dimmed in
    /// high contrast, whose colours must show as the player set them: the label says it alone there.
    /// </summary>
    public static double CardOpacity(bool installed) => installed || Contrast.HighContrast ? 1 : 0.4;

    static readonly Windows.UI.ViewManagement.AccessibilitySettings Contrast = new();

    // The same label says that a game is starting, or running, or that its file is missing, each with a sign of its own. A
    // tile has either a label or Play, but for a missing file: Play looks for it again.

    /// <summary>Whether a tile carries a label: its game is not installed, was started, or its file is missing.</summary>
    public static Visibility LabelShown(bool installed, RunState state, bool missing) =>
        installed && state == RunState.NotRunning && !missing ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Whether a tile has Play under the pointer: its game can be started.</summary>
    public static Visibility PlayShown(bool installed, RunState state) =>
        installed && state == RunState.NotRunning ? Visibility.Visible : Visibility.Collapsed;

    public static string LabelText(bool installed, RunState state, bool missing) =>
        !installed ? NotInstalledText
        : state != RunState.NotRunning ? Strings.GetString($"Play_{state}")
        : missing ? FileMissingText : "";

    public static bool IsStarting(RunState state) => state == RunState.Starting;

    public static bool IsRunning(RunState state) => state == RunState.Running;

    public static bool IsMissing(RunState state, bool missing) => missing && state == RunState.NotRunning;

    public static string NotInstalledText { get; } = Strings.GetString("NotInstalled");

    public static string FileMissingText { get; } = Strings.GetString("FileMissing");

    /// <summary>The name of a tile for a screen reader: what the tile shows, and what its marks say.</summary>
    public static string TileName(
        string name, TimeSpan time, DateTimeOffset? lastPlayed, bool installed, bool favorite, RunState state, bool missing)
    {
        name = string.Format(Strings.GetString("TileName_TimePlayed"), name, TimePlayedText(time, lastPlayed));
        if (_order == SortOrder.LastPlayed && lastPlayed is { } last)
            name = string.Format(Strings.GetString("TileName_LastPlayed"), name, last.LocalDateTime);
        if (favorite) name = string.Format(Strings.GetString("TileName_Favorite"), name);
        if (state != RunState.NotRunning) name = string.Format(Strings.GetString($"TileName_{state}"), name);
        else if (missing) name = string.Format(Strings.GetString("TileName_FileMissing"), name);
        return installed ? name : string.Format(Strings.GetString("TileName_NotInstalled"), name);
    }

    /// <summary>
    /// A genre by its name in the language of the interface; one the strings do not have, as RAWG may get new ones, by
    /// the English name it came with.
    /// </summary>
    public static string GenreName(Genre genre)
    {
        try
        {
            return Strings.GetString($"Genre_{genre.Id}");
        }
        catch (COMException) // there is no such string
        {
            return genre.Name;
        }
    }

    /// <summary>Whether the grid is shown: not while its view is empty.</summary>
    public static Visibility Shown(bool empty) => empty ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>How many cover pictures tiles have asked for since the start: the benchmark's proof that tiles came.</summary>
    internal static int PicturesMade { get; private set; }

    /// <summary>
    /// A picture file as a bitmap that is decoded at the size it is shown at, not the size of the file: a picture
    /// that fills a frame of this height, in the units of the layout. The width follows from the picture's shape.
    /// </summary>
    public static ImageSource Picture(string file, int height)
    {
        PicturesMade++;
        var picture = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelHeight = height };
        picture.UriSource = new Uri(file); // the size has to be set before the source
        return picture;
    }

    public ManualGameResult AddGame(string executablePath, string name, string? coverImage, string arguments, string workingFolder)
    {
        var result = _library.AddManualGame(executablePath, name, coverImage, arguments, workingFolder);
        if (result.Game is { } added)
        {
            ShowChanges(); // at its place in the order, if the search finds it, and selected there
            Selected = Games.FirstOrDefault(game => game.Id == added.Id) ?? Selected;
        }
        return result;
    }

    public ManualGameFailure? EditGame(
        Game game, string executablePath, string name, string? coverImage, string arguments, string workingFolder)
    {
        var result = _library.EditManualGame(game, executablePath, name, coverImage, arguments, workingFolder);
        if (result.Game is not null) ShowChanges(); // its tile alone, moved if its name moves it
        return result.Failure;
    }

    /// <summary>False when the game is running, and so was not removed.</summary>
    public bool RemoveGame(Game game)
    {
        if (!_library.RemoveManualGame(game)) return false;
        ShowChangesAfter([game]);
        ReadGenres(); // its genres may have gone with it, which the library does not announce
        return true;
    }

    /// <summary>Starts the game. Its tile and its page say from then on that it is starting, or running.</summary>
    public LaunchFailure? Launch(Game game)
    {
        var failure = _library.Launch(game);
        LookAtLibrary(); // the library does not announce what was asked of it
        return failure;
    }

    /// <summary>Brings up Steam's window. Returns false when Windows could not open Steam.</summary>
    public bool OpenSteam() => _library.OpenSteam();

    readonly HashSet<long> _installing = []; // the games Steam was asked to install, until a refresh finds them installed

    /// <summary>
    /// Hands a game that is not installed to Steam, to install. Returns false when Windows could not open Steam.
    /// </summary>
    public bool Install(Game game)
    {
        if (!_library.Install(game)) return false;
        _installing.Add(game.Id);
        return true;
    }

    /// <summary>
    /// Refreshes the library if Steam is installing a game that was handed to it here: the player has come back to the
    /// window, and the game may be there by now.
    /// </summary>
    public void LookForInstalled()
    {
        if (_installing.Count > 0 && !RefreshCommand.IsRunning) RefreshCommand.Execute(null);
    }

    // The notice opens for a game that has become late, and goes with the last one. Closed by the player, it stays closed
    // while the same games are late.
    void ShowLateGames()
    {
        var late = string.Join(Environment.NewLine,
            _library.LateGames.Select(name => string.Format(Strings.GetString("LaunchLate"), name)));
        if (late == LateGames) return;
        LateGames = late;
        GamesLate = late != "";
    }

    /// <summary>
    /// A game's hero art, for its page: a picture file, or null when it has none (Library.GetHeroAsync). Asked away
    /// from the interface thread: the library's own look, before any download, waits for its lock, behind a refresh
    /// that is saving, and reads the disk.
    /// </summary>
    public Task<string?> HeroOf(Game game) => Task.Run(() => _library.GetHeroAsync(game));

    /// <summary>
    /// What is known of a game, for its page (Library.GetInfo), and which keys are saved, whether or not they work: the
    /// page's commands go by that. Asked away from the interface thread, as the hero art is.
    /// </summary>
    public Task<(GameInfo Known, bool RawgKey, bool SteamGridDbKey)> InfoOf(Game game) => Task.Run(() =>
        (_library.GetInfo(game), _library.HasKey(OnlineKey.Rawg), _library.HasKey(OnlineKey.SteamGridDb)));

    /// <summary>
    /// When a game was played from here, for its page (Library.GetHistory). Asked at once, not as the rest is: the line
    /// under the game's name is whole from the first frame, and the look is as short as the grid's own.
    /// </summary>
    public PlayHistory HistoryOf(Game game) =>
        _library.GetHistory(game, CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek);

    /// <summary>
    /// The Steam store's description of a Steam game in the language of the interface, for its page; empty when the store
    /// has none, null when it could not be had (Library.GetSteamDescriptionAsync).
    /// </summary>
    public Task<string?> DescriptionOf(Game game) => Task.Run(() => _library.GetSteamDescriptionAsync(game, StoreLanguage));

    /// <summary>
    /// Searches RAWG for games by name (Library.SearchRawgAsync): what it found, which may be nothing; or null, and what
    /// is to be said: that RAWG's key is refused or cannot be read, or, with neither, that RAWG could not be reached.
    /// </summary>
    public async Task<(IReadOnlyList<RawgEntry>? Found, string? Failure)> SearchRawg(string name)
    {
        var (found, key) = await Task.Run(async () =>
            (await _library.SearchRawgAsync(name), _library.GetKeyState(OnlineSource.Rawg)));
        return (found, found is null ? KeyFailure(OnlineSource.Rawg, key) ?? Strings.GetString("LinkSearch_Unreachable") : null);
    }

    /// <summary>
    /// Links a game to the one of RAWG's that the player chose for it (Library.LinkAsync). Null when that is done;
    /// otherwise what its page is to say, as after <see cref="RefreshData"/>, but of RAWG's key alone: a cover that
    /// SteamGridDB did not give does not undo a link.
    /// </summary>
    public async Task<string?> Link(Game game, RawgEntry entry)
    {
        var (linked, key) = await Task.Run(async () =>
            (await _library.LinkAsync(game, entry.Id), _library.GetKeyState(OnlineSource.Rawg)));
        return linked ? null : KeyFailure(OnlineSource.Rawg, key) ?? Strings.GetString("GameDataFailed");
    }

    /// <summary>
    /// Takes a game's link to RAWG away (Library.Unlink): away from the interface thread, for that reads the icon of the
    /// game's executable. A link that could not be taken away stays, and the log says why.
    /// </summary>
    public Task Unlink(Game game) => Task.Run(() => _library.Unlink(game));

    /// <summary>
    /// Has a game's data asked for again (Library.RefreshDataAsync). Null when all of it was answered; otherwise what its
    /// page is to say: which of the keys its sources need is refused or cannot be read, a line for each, or, with no such
    /// key, that the log says what went wrong.
    /// </summary>
    public async Task<string?> RefreshData(Game game)
    {
        var (all, keys) = await Task.Run(async () => (await _library.RefreshDataAsync(game, StoreLanguage), ReadKeys()));
        if (all) return null;
        string?[] lines =
        [
            game.Manual is null ? null : KeyFailure(OnlineSource.Rawg, keys.Rawg), // never asked about a store's game
            KeyFailure(OnlineSource.SteamGridDb, keys.SteamGridDb),
        ];
        var failures = string.Join(Environment.NewLine, lines.Where(line => line is not null));
        return failures == "" ? Strings.GetString("GameDataFailed") : failures;
    }

    // What is wrong with the key of a source, if it is refused or cannot be read.
    static string? KeyFailure(OnlineSource source, KeyState state) => state is KeyState.Refused or KeyState.Unreadable
        ? string.Format(Strings.GetString($"KeyFailed_{state}"), SourceName(source))
        : null;

    public void SetFavorite(IReadOnlyList<Game> games, bool favorite)
    {
        _library.SetFavorite(games, favorite);
        ShowChangesAfter(games);
    }

    public void SetHidden(IReadOnlyList<Game> games, bool hidden)
    {
        _library.SetHidden(games, hidden);
        ShowChangesAfter(games);
    }

    // Games the player's change takes out of the view hand the selection to the tile that takes the place of the first of
    // them, or to the last one when there is none: the keyboard keeps its place in the grid.
    void ShowChangesAfter(IReadOnlyList<Game> games)
    {
        var changed = games.Select(game => game.Id).ToHashSet();
        var at = Games.Select(shown => shown.Id).ToList().FindIndex(changed.Contains);
        ShowChanges();
        if (Selected is null && at >= 0 && Games.Count > 0) Selected = Games[Math.Min(at, Games.Count - 1)];
    }

    /// <summary>
    /// Looks in the background for the games that are installed now: at start, when the player asks, and when they come
    /// back to the window while Steam has a game of theirs to install. New games reach the grid through the library's
    /// change notification, and are named then, as are the ones that are gone (<see cref="RefreshNews"/>). The command
    /// cannot run twice at once, which is what disables its button meanwhile.
    /// </summary>
    [RelayCommand]
    async Task Refresh()
    {
        (CountText, HasRefreshNews) = (Count(), false); // what is there was said of the refresh before
        var results = await _library.Refresh();
        if (_closed) return;
        RefreshFailures = string.Join(Environment.NewLine,
            from result in results
            where result.Failure is not null
            select string.Format(Strings.GetString($"RefreshFailed_{result.Failure}"), result.Source));
        RefreshFailed = RefreshFailures != "";
        // The first one, at start, is not asked for by the player: that it finds the whole library, or what was installed
        // since the last run, is no news, and that it finds nothing goes without saying.
        IReadOnlyList<string> came = _looked ? [.. results.SelectMany(result => result.Came)] : [];
        _gone = [.. results.SelectMany(result => result.Gone)];
        SomeGone = _gone.Count > 0;
        RefreshNews = string.Join(Environment.NewLine,
            new[] { News("Refreshed_Came", came), News("Refreshed_Gone", _gone) }.Where(line => line is not null));
        HasRefreshNews = RefreshNews != "";
        if (_looked && !RefreshFailed && !HasRefreshNews) CountText = string.Format(Strings.GetString("Refreshed_NoChanges"), Count());
        _looked = true;
        _installing.RemoveWhere(id => Find(id) is not { Installed: false });
        ShowEmptyState(); // what was found reached the grid through Changed; what was not is said now

        // The games by their names, the first five of them. No line for no games.
        static string? News(string line, IReadOnlyList<string> games)
        {
            if (games.Count == 0) return null;
            var names = string.Join(", ", games.Take(5));
            if (games.Count > 5) names = string.Format(Strings.GetString("Refreshed_AndMore"), names, games.Count - 5);
            return string.Format(Strings.GetString(line), names);
        }
    }

    IReadOnlyList<string> _gone = []; // the names of the games RefreshNews says are no longer installed

    /// <summary>
    /// Shows the games that <see cref="RefreshNews"/> says are gone, among all the others of the view: the first of them is
    /// selected, and the news has been read.
    /// </summary>
    public void ShowGone()
    {
        (Search, Genre, ShowNotInstalled, HasRefreshNews) = ("", null, true, false);
        Selected = Games.FirstOrDefault(game => !game.Installed && _gone.Contains(game.Name));
    }

    /// <summary>
    /// Looks for Steam in the folder the player chose, or with null where it is detected again, and refreshes from
    /// there. The games the folder before had brought stay in the library.
    /// </summary>
    public async Task SetSteamFolder(string? folder)
    {
        _library.SteamFolderOverride = folder;
        ShowSteamFolder();
        // A refresh that is on its way asked the folder of before: this one starts once it is done.
        if (RefreshCommand.ExecutionTask is { } running) await running;
        if (!_closed) await RefreshCommand.ExecuteAsync(null);
    }

    /// <summary>Reads again where Steam is: it may have been installed, or removed, since the last look.</summary>
    public void ShowSteamFolder()
    {
        var (chosen, detected) = (_library.SteamFolderOverride, _library.DetectedSteamFolder);
        string?[] lines =
        [
            detected is not null ? string.Format(Strings.GetString("SteamFolder_Detected"), detected)
                : chosen is null ? Strings.GetString("SteamFolder_NotDetected")
                : null,
            chosen is null ? null : string.Format(Strings.GetString("SteamFolder_Chosen"), chosen),
        ];
        SteamFolderText = string.Join(Environment.NewLine, lines.Where(line => line is not null));
        SteamFolderChosen = chosen is not null;
        SteamFolderLacksSteam = chosen is not null && !_library.SteamFound;
    }

    /// <summary>
    /// Lets the online sources ask about the games they have no answer for. Called once, after the window's first
    /// frame; returns at once, and the asking is done in the background.
    /// </summary>
    public void StartOnline() => _library.StartOnlineSources();

    readonly List<(OnlineSource Source, OnlineFailure Failure)> _onlineFailures = []; // since the notice was closed

    void ShowOnlineFailure(OnlineSource source, OnlineFailure failure)
    {
        if (_closed) return;
        _onlineFailures.RemoveAll(each => each.Source == source);
        _onlineFailures.Add((source, failure));
        ShowOnlineFailures();
    }

    void ShowOnlineFailures()
    {
        OnlineFailures = string.Join(Environment.NewLine,
            from each in _onlineFailures
            select string.Format(Strings.GetString($"OnlineFailed_{each.Failure}"), SourceName(each.Source)));
        OnlineLogged = _onlineFailures.Any(each => each.Failure == OnlineFailure.Error);
        OnlineFailed = _onlineFailures.Count > 0;
    }

    partial void OnOnlineFailedChanged(bool value)
    {
        if (!value) _onlineFailures.Clear();
    }

    // The services by their own names, which are the same in every language. The Steam store never stops a run.
    static string SourceName(OnlineSource source) => source switch
    {
        OnlineSource.SteamGridDb => "SteamGridDB",
        OnlineSource.Rawg => "RAWG",
        _ => "Steam",
    };

    /// <summary>
    /// Reads again what is known of the keys, for the settings page: which are saved, and what each source's last
    /// check found. Away from the interface thread: a key's state is found by decrypting it, behind the library's lock.
    /// </summary>
    public async Task ShowKeys() => ShowKeys(await Task.Run(ReadKeys));

    /// <summary>
    /// Saves the key the player typed for <paramref name="source"/> and checks it with one request to the service. An
    /// empty one removes the key, and nothing is checked. Away from the interface thread, as everything a key takes is.
    /// </summary>
    public async Task SaveKeyAsync(OnlineSource source, string typed)
    {
        var given = Typed(typed);
        if (given) SetKeyText(source, Strings.GetString("KeyState_Checking"));
        // What the notice says of the source holds no longer: with another key it may be asked again in this run.
        _onlineFailures.RemoveAll(each => each.Source == source);
        ShowOnlineFailures();
        var read = await Task.Run(async () =>
        {
            _library.SetKey(source == OnlineSource.SteamGridDb ? OnlineKey.SteamGridDb : OnlineKey.Rawg, typed);
            if (given) await _library.CheckKeyAsync(source);
            return ReadKeys();
        });
        if (!_closed) ShowKeys(read);
    }

    /// <summary>Removes the key of <paramref name="source"/>, as saving an empty one does.</summary>
    public Task RemoveKeyAsync(OnlineSource source) => SaveKeyAsync(source, "");

    /// <summary>Whether there is a key in its field to be saved. A saved one is removed by Remove alone.</summary>
    public static bool Typed(string key) => !string.IsNullOrWhiteSpace(key);

    // What is known of the keys, read together.
    (KeyState SteamGridDb, KeyState Rawg) ReadKeys() =>
        (_library.GetKeyState(OnlineSource.SteamGridDb), _library.GetKeyState(OnlineSource.Rawg));

    void ShowKeys((KeyState SteamGridDb, KeyState Rawg) keys)
    {
        (SteamGridDbKeyText, SteamGridDbKeyPlaceholder) = Shown(keys.SteamGridDb);
        (RawgKeyText, RawgKeyPlaceholder) = Shown(keys.Rawg);
        (SteamGridDbKeySaved, RawgKeySaved) = (keys.SteamGridDb != KeyState.Missing, keys.Rawg != KeyState.Missing);

        // Beside a key's field, and in it.
        static (string Text, string Placeholder) Shown(KeyState state) =>
            (Strings.GetString($"KeyState_{state}"), state == KeyState.Missing ? "" : Strings.GetString("KeySaved"));
    }

    void SetKeyText(OnlineSource source, string text)
    {
        if (source == OnlineSource.SteamGridDb) SteamGridDbKeyText = text;
        else RawgKeyText = text;
    }

    /// <summary>Closes the library when the window closes.</summary>
    public void CloseLibrary()
    {
        _closed = true;
        _library.Dispose();
    }

    // The name nearest to what was typed comes first, and Enter leads to it. A search that is cleared leaves the game it
    // found selected.
    partial void OnSearchChanged(string value)
    {
        ShowChanges();
        if (value.Trim() != "" && !Choosing) Selected = Games.FirstOrDefault();
    }

    // The constructor sets both of these to what was remembered, before there is any list.

    partial void OnShowNotInstalledChanged(bool value)
    {
        if (Games is null) return;
        AroundLibraryChange(ShowChanges); // the switch leaves the keyboard on its tile, which may be one that goes
    }

    partial void OnSortChanged(SortOrder value)
    {
        if (Games is null) return;
        _library.Sort = value;
        ShowAnew();
    }

    partial void OnGenreChanged(long? value) => ShowAnew();

    partial void OnViewChanged(View value) => ShowAnew();

    // A new order, another genre or another view moves or replaces most tiles, so the grid is given a new list and starts
    // from its top. The selected game stays selected while it is there.
    void ShowAnew() => Relist(() =>
    {
        var selected = Selected?.Id;
        _order = View == View.Recent ? SortOrder.LastPlayed : Sort;
        Games = new(TakeLook());
        if (!Choosing) Selected = Games.FirstOrDefault(game => game.Id == selected);
        CountText = Count();
        ShowEmptyState();
    });

    // ponytail: two reads of the whole library, only while the open game is out of the view. A Library.GetGame(id)
    // in Core when that is ever felt.
    Game? Find(long id) => _library.GetGames(includeNotInstalled: true)
        .Concat(_library.GetGames(includeNotInstalled: true, view: View.Hidden))
        .FirstOrDefault(game => game.Id == id);

    Look _look = new([], 0, 0); // the last one at the library: the games in the grid, and how many it left out

    IReadOnlyList<Game> TakeLook() => (_look = _library.GetLook(Search, Sort, ShowNotInstalled, View, Genre)).Games;

    // "Games: 80", or "23 of 80" while a search or a genre narrows the view; and how many more there are that are not
    // installed, while those are left out. While several games are being chosen, how many are.
    string Count()
    {
        if (Choosing) return string.Format(Strings.GetString("GameCount_Chosen"), Chosen);
        var count = string.Format(Strings.GetString(Narrowed ? "GameCount_Of" : "GameCount"), _look.Games.Count, _look.InView);
        return _look.NotInstalled == 0 ? count
            : string.Format(Strings.GetString("GameCount_NotInstalled"), count, _look.NotInstalled);
    }

    void ShowEmptyState()
    {
        Empty = Games.Count == 0;
        LibraryEmpty = OffersSettings = false;
        EmptyText = "";
        List<WayOut> ways = Empty ? SayWhyEmpty() : [];
        // Links that say the same stay, and the keyboard on them: the library is looked at with every cover that arrives.
        if (!ways.SequenceEqual(WaysOut)) WaysOut = ways;
    }

    // An empty view says in one line what was looked for in it, the search and the genre, and has links to the games
    // there are, which this returns. A view with no games of its own says that, unless they are searched for; and a
    // library with no game at all says how to add one and what is known of Steam. The library is asked again only while
    // the view is empty.
    List<WayOut> SayWhyEmpty()
    {
        var ways = new List<WayOut>();
        var libraryEmpty = _library.IsEmpty;
        var search = Search.Trim();
        foreach (var look in _library.GetWiderLooks(search, ShowNotInstalled, View, Genre))
            ways.Add(new(string.Format(Strings.GetString($"Show_{look.By}"), look.Count), look));
        if (search != "" && !libraryEmpty) ways.Add(new(Strings.GetString("ClearSearch"), null));
        if (ways.Count > 0)
        {
            EmptyText = (search, Genre) switch
            {
                ("", null) => Strings.GetString("Empty_NotInstalled"),
                ("", _) => string.Format(Strings.GetString("Empty_NoGenre"), ChosenGenre),
                (_, null) => string.Format(Strings.GetString("Empty_NoMatch"), search),
                _ => string.Format(Strings.GetString("Empty_NoMatchInGenre"), search, ChosenGenre),
            };
            return ways;
        }
        if (!libraryEmpty && View != View.Steam)
        {
            EmptyText = Strings.GetString($"Empty_{View}");
            return ways;
        }

        // About Steam, once a refresh has looked, and unless it failed: its bar says so.
        var found = _library.SteamFound;
        var folder = _library.SteamFolder;
        var steam = !_looked || RefreshFailures != "" ? null
            : found ? (libraryEmpty ? string.Format(Strings.GetString("Steam_FoundNoGames"), folder) : null)
            : _library.SteamFolderOverride is not null ? string.Format(Strings.GetString("Steam_NotInChosenFolder"), folder)
            : folder is null ? Strings.GetString("Steam_NotFound")
            : string.Format(Strings.GetString("Steam_NotFoundIn"), folder);
        LibraryEmpty = libraryEmpty && _looked;
        EmptyText = steam ?? (libraryEmpty ? "" : Strings.GetString("Empty_Steam"));
        OffersSettings = _looked && !found;
        return ways;
    }

    // Brings the tiles up to date in place: the grid is told of each game that went, came or changed, and of
    // nothing else. A game that stays keeps its tile, its picture and its selection, and the grid its scroll
    // position. A game that has moved in the order (its name or times changed) is taken out and put back where it
    // belongs: two steps, and the games it passes keep their tiles. One whose place is still its own is not: taken out,
    // it would be out of sight for a second. Everything else keeps its order, which is decided by those fields alone.
    void ShowChanges() => Relist(() =>
    {
        Volatile.Write(ref _changesQueued, 0); // before the look: a change that comes during it queues the next
        if (_closed) return; // queued before the window closed
        var selected = Selected?.Id;
        var games = TakeLook();
        // A genre that has gone is seen here, and not once the grid has shown that it finds nothing and lost the keyboard.
        // Only a view that finds nothing can have lost its genre: the library is not asked for its genres at every look.
        if (games.Count == 0 && Genre is not null && _library.GetGenres().All(genre => genre.Id != Genre))
        {
            Genre = null;
            games = TakeLook();
        }

        var latest = games.ToDictionary(game => game.Id);
        for (var i = Games.Count - 1; i >= 0; i--)
        {
            if (!latest.TryGetValue(Games[i].Id, out var now)
                || Moves(Games[i], now) && games.ElementAtOrDefault(i)?.Id != now.Id) Games.RemoveAt(i);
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
        if (!Choosing) Selected = Games.FirstOrDefault(game => game.Id == selected);
        if (Opened is { } opened) Opened = latest.GetValueOrDefault(opened.Id) ?? Find(opened.Id);
        CountText = Count();
        ShowLateGames();
        ShowEmptyState();

        static bool Moves(Game was, Game now) =>
            was.Name != now.Name || was.TimePlayed != now.TimePlayed || was.LastPlayed != now.LastPlayed;
    });
}
