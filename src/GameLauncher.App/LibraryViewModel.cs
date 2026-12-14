using System.Collections.ObjectModel;
using System.Reflection;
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
    bool _looked; // the first refresh has finished: what it found, and what it did not, is known
    int _changesQueued; // 1 while a look at the changed library is waiting for the interface thread

    public LibraryViewModel(Library library)
    {
        _library = library;
        // The library as it was last saved is on screen at once...
        Games = new(library.GetGames());
        CountText = Count();
        ShowEmptyState();
        ShowSteamFolder();
        // ...and is brought up to date when something changes it. That comes from a background thread: a session
        // ending, a refresh finding games, a cover arriving. Covers arrive in bursts, and one look at the library
        // shows all that has changed: while a look is waiting for the interface thread, no second one is queued.
        library.Changed += () =>
        {
            if (Interlocked.Exchange(ref _changesQueued, 1) == 0) _interfaceThread.Post(_ => LookAtLibrary(), null);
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
    /// Runs each update of the grid that the library itself asked for, the player having done nothing: the window
    /// keeps the keyboard on the tile it was on, which the update may have made anew.
    /// </summary>
    public Action<Action> AroundLibraryChange { get; set; } = show => show();

    /// <summary>
    /// The games of the current view: the ones the search finds, in the order chosen; the ones that are not
    /// installed only when asked for.
    /// </summary>
    [ObservableProperty]
    public partial ObservableCollection<Game> Games { get; private set; }

    /// <summary>How many games the current view has, as the line next to its title.</summary>
    [ObservableProperty]
    public partial string CountText { get; private set; }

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

    /// <summary>Whether the empty view offers the way to the settings: Steam was not found where the launcher looked.</summary>
    [ObservableProperty]
    public partial bool OffersSettings { get; private set; }

    [ObservableProperty]
    public partial Game? Selected { get; set; }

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

    /// <summary>The view the grid shows. The search, the order and the not-installed switch work inside it.</summary>
    [ObservableProperty]
    public partial View View { get; set; }

    /// <summary>What the player typed into the search box. The view follows every keystroke.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = "";

    // ponytail: the order is not remembered between runs; the spec keeps two settings and this is neither.
    [ObservableProperty]
    public partial SortOrder Sort { get; set; }

    /// <summary>
    /// Whether the view has the games that are not installed too. Off at every start: the spec keeps two settings
    /// and this is neither.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowNotInstalled { get; set; }

    /// <summary>What the last refresh could not do, one line per source; empty when it all went well.</summary>
    [ObservableProperty]
    public partial string RefreshFailures { get; set; } = "";

    /// <summary>Whether <see cref="RefreshFailures"/> is on screen. The player can close it.</summary>
    [ObservableProperty]
    public partial bool RefreshFailed { get; set; }

    /// <summary>
    /// Which online sources stopped for this run, and why, one line per source: the ones that stopped since the
    /// player last closed the notice.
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

    /// <summary>What the settings page says of the SteamGridDB key, beside its field.</summary>
    [ObservableProperty]
    public partial string SteamGridDbKeyText { get; private set; } = "";

    /// <summary>What the settings page says of the Twitch keys, which IGDB takes, beside their fields.</summary>
    [ObservableProperty]
    public partial string IgdbKeyText { get; private set; } = "";

    // What each key's field says while it is empty: that a key is saved, or nothing. A saved key is never shown.

    [ObservableProperty]
    public partial string SteamGridDbKeyPlaceholder { get; private set; } = "";

    [ObservableProperty]
    public partial string TwitchClientIdPlaceholder { get; private set; } = "";

    [ObservableProperty]
    public partial string TwitchClientSecretPlaceholder { get; private set; } = "";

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
        : string.Format(Strings.GetString("TimePlayed_Hours"), (int)time.TotalHours, time.Minutes);

    /// <summary>What a tile's hover strip says: the time played, and when the game was last played, as its page says it.</summary>
    public static string HoverText(TimeSpan time, DateTimeOffset? lastPlayed) =>
        lastPlayed is { } last
            ? TimePlayedText(time, lastPlayed) + "\n" + string.Format(Strings.GetString("GameLastPlayed"), last.LocalDateTime)
            : TimePlayedText(time, lastPlayed);

    /// <summary>The name of a tile's Play for a screen reader: Play, and the game.</summary>
    public static string PlayName(string name) => string.Format(Strings.GetString("TilePlay"), name);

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

    // A game that is not installed is told by two things, so that neither colour nor dimness alone has to carry it:
    // its card is dimmed, and a label on it says so. A screen reader hears it with the name.

    /// <summary>
    /// How much of a tile's card shows: all of it, or a dimmed card for a game that is not installed. Not dimmed in
    /// high contrast, whose colours must show as the player set them: the label says it alone there.
    /// </summary>
    public static double CardOpacity(bool installed) => installed || Contrast.HighContrast ? 1 : 0.4;

    static readonly Windows.UI.ViewManagement.AccessibilitySettings Contrast = new();

    /// <summary>Whether a tile carries the "Not installed" label.</summary>
    public static Visibility NotInstalledMark(bool installed) => installed ? Visibility.Collapsed : Visibility.Visible;

    public static string NotInstalledText { get; } = Strings.GetString("NotInstalled");

    /// <summary>The name of a tile for a screen reader: what the tile shows, and what its marks say.</summary>
    public static string TileName(string name, TimeSpan time, DateTimeOffset? lastPlayed, bool installed, bool favorite)
    {
        name = string.Format(Strings.GetString("TileName_TimePlayed"), name, TimePlayedText(time, lastPlayed));
        if (favorite) name = string.Format(Strings.GetString("TileName_Favorite"), name);
        return installed ? name : string.Format(Strings.GetString("TileName_NotInstalled"), name);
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

    public ManualGameFailure? AddGame(string executablePath, string name, string? coverImage, string arguments, string workingFolder)
    {
        var result = _library.AddManualGame(executablePath, name, coverImage, arguments, workingFolder);
        if (result.Game is { } added)
        {
            ShowChanges(); // at its place in the order, if the search finds it, and selected there
            Selected = Games.FirstOrDefault(game => game.Id == added.Id) ?? Selected;
        }
        return result.Failure;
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
        ShowChangesAfter(game);
        return true;
    }

    public LaunchFailure? Launch(Game game) => _library.Launch(game);

    /// <summary>
    /// A game's hero art, for its page: a picture file, or null when it has none (Library.GetHeroAsync). Asked away
    /// from the interface thread: the library's own look, before any download, waits for its lock, behind a refresh
    /// that is saving, and reads the disk.
    /// </summary>
    public Task<string?> HeroOf(Game game) => Task.Run(() => _library.GetHeroAsync(game));

    public void SetFavorite(Game game, bool favorite)
    {
        _library.SetFavorite(game, favorite);
        ShowChangesAfter(game);
    }

    public void SetHidden(Game game, bool hidden)
    {
        _library.SetHidden(game, hidden);
        ShowChangesAfter(game);
    }

    // A game the player's change takes out of the view hands the selection to the tile that takes its place, or to
    // the one before it when it was the last: the keyboard keeps its place in the grid.
    void ShowChangesAfter(Game game)
    {
        var at = Games.Select(shown => shown.Id).ToList().IndexOf(game.Id);
        ShowChanges();
        if (Selected is null && at >= 0 && Games.Count > 0) Selected = Games[Math.Min(at, Games.Count - 1)];
    }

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
        _looked = true;
        ShowEmptyState(); // what was found reached the grid through Changed; what was not is said now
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
        OnlineFailures = string.Join(Environment.NewLine,
            from each in _onlineFailures
            select string.Format(Strings.GetString($"OnlineFailed_{each.Failure}"), SourceName(each.Source)));
        OnlineFailed = true;
    }

    partial void OnOnlineFailedChanged(bool value)
    {
        if (!value) _onlineFailures.Clear();
    }

    // The services by their own names, which are the same in every language. The Steam store never stops a run.
    static string SourceName(OnlineSource source) => source switch
    {
        OnlineSource.SteamGridDb => "SteamGridDB",
        OnlineSource.Igdb => "IGDB",
        _ => "Steam",
    };

    /// <summary>
    /// Reads again what is known of the keys, for the settings page: which are saved, and what each source's last
    /// check found. Away from the interface thread: a key's state is found by decrypting it, behind the library's lock.
    /// </summary>
    public async Task ShowKeys() => ShowKeys(await Task.Run(ReadKeys));

    /// <summary>
    /// Saves the keys the player typed for <paramref name="source"/>, in the order of its fields (SteamGridDB: the key;
    /// IGDB: the Twitch Client ID, then the Client Secret), and checks them with one request to the service. A field left
    /// empty keeps the key saved before it; all of them empty removes the source's keys, and nothing is checked. Away
    /// from the interface thread, as everything the keys take is.
    /// </summary>
    public async Task SaveKeysAsync(OnlineSource source, params string[] typed)
    {
        var keys = KeysOf(source);
        var given = typed.Any(value => !string.IsNullOrWhiteSpace(value));
        if (given) SetKeyText(source, Strings.GetString("KeyState_Checking"));
        var read = await Task.Run(async () =>
        {
            for (var i = 0; i < keys.Length; i++)
            {
                if (!given) _library.SetKey(keys[i], null);
                else if (!string.IsNullOrWhiteSpace(typed[i])) _library.SetKey(keys[i], typed[i]);
            }
            if (given) await _library.CheckKeyAsync(source);
            return ReadKeys();
        });
        if (!_closed) ShowKeys(read);
    }

    /// <summary>Removes the keys of <paramref name="source"/>. Away from the interface thread.</summary>
    public async Task RemoveKeys(OnlineSource source)
    {
        var read = await Task.Run(() =>
        {
            foreach (var key in KeysOf(source)) _library.SetKey(key, null);
            return ReadKeys();
        });
        if (!_closed) ShowKeys(read);
    }

    static OnlineKey[] KeysOf(OnlineSource source) => source == OnlineSource.SteamGridDb
        ? [OnlineKey.SteamGridDb]
        : [OnlineKey.TwitchClientId, OnlineKey.TwitchClientSecret];

    // What the settings page shows of the keys, read together.
    sealed record KeysRead(KeyState SteamGridDb, KeyState Igdb, bool SteamGridDbSaved, bool ClientIdSaved, bool SecretSaved);

    KeysRead ReadKeys() => new(
        _library.GetKeyState(OnlineSource.SteamGridDb), _library.GetKeyState(OnlineSource.Igdb),
        _library.HasKey(OnlineKey.SteamGridDb), _library.HasKey(OnlineKey.TwitchClientId),
        _library.HasKey(OnlineKey.TwitchClientSecret));

    void ShowKeys(KeysRead keys)
    {
        SteamGridDbKeyText = Strings.GetString($"KeyState_{keys.SteamGridDb}");
        // IGDB takes two keys: one of them alone is said apart from none.
        IgdbKeyText = Strings.GetString(keys.Igdb == KeyState.Missing && keys.ClientIdSaved != keys.SecretSaved
            ? "KeyState_MissingOne" : $"KeyState_{keys.Igdb}");
        SteamGridDbKeyPlaceholder = Saved(keys.SteamGridDbSaved);
        TwitchClientIdPlaceholder = Saved(keys.ClientIdSaved);
        TwitchClientSecretPlaceholder = Saved(keys.SecretSaved);

        static string Saved(bool saved) => saved ? Strings.GetString("KeySaved") : "";
    }

    void SetKeyText(OnlineSource source, string text)
    {
        if (source == OnlineSource.SteamGridDb) SteamGridDbKeyText = text;
        else IgdbKeyText = text;
    }

    /// <summary>Closes the library when the window closes.</summary>
    public void CloseLibrary()
    {
        _closed = true;
        _library.Dispose();
    }

    partial void OnSearchChanged(string value) => ShowChanges();

    partial void OnShowNotInstalledChanged(bool value) => ShowChanges();

    partial void OnSortChanged(SortOrder value) => ShowAnew();

    partial void OnViewChanged(View value) => ShowAnew();

    // A new order or another view moves or replaces most tiles, so the grid is given a new list and starts from its
    // top. The selected game stays selected while it is there.
    void ShowAnew()
    {
        var selected = Selected?.Id;
        Games = new(_library.GetGames(Search, Sort, ShowNotInstalled, View));
        Selected = Games.FirstOrDefault(game => game.Id == selected);
        CountText = Count();
        ShowEmptyState();
    }

    // ponytail: two reads of the whole library, only while the open game is out of the view. A Library.GetGame(id)
    // in Core when that is ever felt.
    Game? Find(long id) => _library.GetGames(includeNotInstalled: true)
        .Concat(_library.GetGames(includeNotInstalled: true, view: View.Hidden))
        .FirstOrDefault(game => game.Id == id);

    string Count() => string.Format(Strings.GetString("GameCount"), Games.Count);

    // An empty view says why, in one line: nothing matches the search, the games it has are not installed, or the view
    // itself has none. A library with no game at all says how to add one and what is known of Steam. The library is
    // asked again only while the view is empty.
    void ShowEmptyState()
    {
        Empty = Games.Count == 0;
        LibraryEmpty = OffersSettings = false;
        EmptyText = "";
        if (!Empty) return;

        var search = Search.Trim();
        if (_library.GetGames("", Sort, true, View).Count > 0)
        {
            EmptyText = search != "" && _library.GetGames(search, Sort, true, View).Count == 0
                ? string.Format(Strings.GetString("Empty_NoMatch"), search)
                : Strings.GetString("Empty_NotInstalled");
            return;
        }
        var libraryEmpty = _library.GetGames(includeNotInstalled: true).Count == 0
            && _library.GetGames(includeNotInstalled: true, view: View.Hidden).Count == 0;
        if (!libraryEmpty && View != View.Steam)
        {
            EmptyText = Strings.GetString($"Empty_{View}");
            return;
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
    }

    // Brings the tiles up to date in place: the grid is told of each game that went, came or changed, and of
    // nothing else. A game that stays keeps its tile, its picture and its selection, and the grid its scroll
    // position. A game that may have moved in the order (its name or times changed) is taken out and put back where
    // it belongs: two steps, and the games it passes keep their tiles. Everything else keeps its order, which is
    // decided by those fields alone.
    void ShowChanges()
    {
        Volatile.Write(ref _changesQueued, 0); // before the look: a change that comes during it queues the next
        if (_closed) return; // queued before the window closed
        var selected = Selected?.Id;
        var games = _library.GetGames(Search, Sort, ShowNotInstalled, View);

        var latest = games.ToDictionary(game => game.Id);
        for (var i = Games.Count - 1; i >= 0; i--)
        {
            if (!latest.TryGetValue(Games[i].Id, out var now) || Moves(Games[i], now)) Games.RemoveAt(i);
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
        if (Opened is { } opened) Opened = latest.GetValueOrDefault(opened.Id) ?? Find(opened.Id);
        CountText = Count();
        ShowEmptyState();

        static bool Moves(Game was, Game now) =>
            was.Name != now.Name || was.TimePlayed != now.TimePlayed || was.LastPlayed != now.LastPlayed;
    }
}
