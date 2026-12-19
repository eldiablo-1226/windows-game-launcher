using System.Numerics;
using System.Runtime.InteropServices;
using GameLauncher.Core;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace GameLauncher.App;

/// <summary>The page of one game, shown in the content area in place of the grid.</summary>
public sealed partial class GamePage : UserControl
{
    static readonly ResourceLoader Strings = new();
    static readonly AccessibilitySettings Contrast = new();
    static readonly UISettings Settings = new(); // the accent's shades, for Play when the cover gives no colour, and animations
    static readonly float UnderTextDark = Token("HeroUnderTextDark"), UnderTextLight = Token("HeroUnderTextLight");
    // The page behind Play at its nearest to a button's colour: the window's own grey, as Mica mostly makes it, with the art
    // at its strongest there, white in the dark theme and black in the light one.
    static readonly (byte, byte, byte) DarkPage = Behind(40, 255, UnderTextDark), LightPage = Behind(248, 0, UnderTextLight);
    // How far past the text a hero takes to rise from its faint part to its full strength.
    const float Rise = 240;

    (string? File, bool IsIcon)? _cover; // what the card shows: a game that changes otherwise keeps its picture
    PointerPoint? _opening; // the press that opened the page: the first of a double-click, until the next press
    string? _pickedCover; // a picture picked as the cover, in the preview until it shows or fails to
    // The art's two layers, the fallback and the hero, and what each shows; each is let go when it changes. A new ask
    // for either counts on, so that an answer that comes late, for a game or a cover shown before, is dropped.
    LoadedImageSurface? _fallback, _hero;
    int _fallbackAsked, _heroAsked;
    string? _heroFile; // the hero that shows, or is on its way; none when the game has none
    bool _heroShown;
    bool _plain; // the art was last asked for with high contrast on: none
    string? _coloured; // the cover the fallback and Play's colours are of, or wait for
    int _aboutAsked; // as _heroAsked, for what is known of the game
    readonly HashSet<long> _commanded = []; // the games with a command on their link or data on its way
    // The masks that fade the art into the page: down the page for both layers, and for the hero across it as well.
    // A mask brush takes no mask brush, so the hero's is the two gradients drawn together on a visual of the art's size
    // (_shape), taken as a surface.
    CompositionLinearGradientBrush? _down, _across;
    SpriteVisual? _shape;
    CompositionSurfaceBrush? _heroMask;

    /// <param name="viewModel">Has the notice of the online sources, which the page shows as the library does.</param>
    public GamePage(LibraryViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Say(RemoveButton, RemoveIcon, ("RemoveMenuItem", "\uE74D"));
        MainWindow.SpaceBars(Bars);
        // A refusal is read with the field it is about.
        foreach (var box in Fields)
            if (ErrorOf(box) is { } error) AutomationProperties.GetDescribedBy(box).Add(error);
        // Heard on the whole page, handled or not: the second press of a double-click lands wherever the tile was.
        AddHandler(PointerPressedEvent, new PointerEventHandler(Page_PointerPressed), handledEventsToo: true);
        // As wide as the page: the parallax view gives its child the size the child asks for.
        SizeChanged += (_, e) =>
        {
            Art.Width = e.NewSize.Width;
            // As wide as there is room beside the cover, up to 400.
            Weeks.Width = Math.Clamp(e.NewSize.Width - CoverCard.Width - Header.ColumnSpacing - Header.Padding.Left - Header.Padding.Right, 0, 400);
            Shape();
            PlaceBars();
        };
        TextColumn.SizeChanged += (_, _) =>
        {
            Across();
            PlaceBars();
        };
        ShowPlayColour(null);
        ActualThemeChanged += (_, _) =>
        {
            Fade();
            Motion.Raise(CoverShadow, this, opening: false);
            // High contrast, turned on or off, takes the art and Play's colours away or gives them back.
            if (Game is { } game && _plain != Contrast.HighContrast)
            {
                ShowHero(game);
                ShowCoverColour(game);
            }
        };
    }

    public LibraryViewModel ViewModel { get; }

    /// <summary>The game is to be started: Play, or the second press of a double-click on its tile.</summary>
    public event Action<Game>? Play;

    /// <summary>The game shown.</summary>
    public Game? Game { get; private set; }

    /// <summary>
    /// Saves a detail of a game added by hand: given the game as it is saved and as it is to be, returns the library's
    /// refusal, if it refuses. The page then shows the game the library returned.
    /// </summary>
    public Func<Game, Game, ManualGameFailure?>? SaveDetails { get; set; }

    // What the page asks each time it opens a game, and again when the answer may have changed (AskAgain). It shows an
    // answer if it still shows that game and has not asked since.

    /// <summary>Finds a game's hero art: given the game, returns a picture file, or null when it has none.</summary>
    public Func<Game, Task<string?>>? Hero { get; set; }

    /// <summary>Returns what is known of a game, and whether a key of RAWG's and one of SteamGridDB's are saved.</summary>
    public Func<Game, Task<(GameInfo Known, bool RawgKey, bool SteamGridDbKey)>>? Info { get; set; }

    /// <summary>Returns the Steam store's description of a Steam game; null or empty when there is none to show.</summary>
    public Func<Game, Task<string?>>? Description { get; set; }

    /// <summary>Searches RAWG for games by name: returns what it found, or null and why it could not be asked.</summary>
    public Func<string, Task<(IReadOnlyList<RawgEntry>? Found, string? Failure)>>? SearchRawg { get; set; }

    /// <summary>
    /// Links a game added by hand to the one of RAWG's that the player chose for it. Returns null when that is done,
    /// otherwise what the page is to say.
    /// </summary>
    public Func<Game, RawgEntry, Task<string?>>? Link { get; set; }

    /// <summary>Takes the link to RAWG of a game added by hand away, with what came with it.</summary>
    public Func<Game, Task>? Unlink { get; set; }

    /// <summary>
    /// Has a game's data asked for again. Returns null when all of it was answered, otherwise what the page is to say.
    /// </summary>
    public Func<Game, Task<string?>>? RefreshData { get; set; }

    /// <summary>
    /// Shows a game's page, after the press on its tile that opened it, if a press did: a second press near it soon
    /// after, within the system's double-click time and rectangle, starts the game.
    /// </summary>
    public void Open(Game game, PointerPoint? press)
    {
        _opening = press;
        Scroller.ChangeView(null, 0, null, disableAnimation: true); // it was left where the last page was scrolled to
        Depth.VerticalShift = Depth.VerticalSourceEndOffset / (Settings.AnimationsEnabled ? 2 : 1);
        // Another game, or an earlier try.
        LaunchFailedBar.IsOpen = RemoveFailedBar.IsOpen = DataFailedBar.IsOpen = CoverUnreadableBar.IsOpen = false;
        ShowHero(game); // anew, even for the game shown last
        ShowCoverColour(game);
        ShowAbout(game);
        Show(game);
        Motion.Raise(CoverShadow, this, opening: true);
        (About.IsExpanded, Details.IsExpanded) = (game.LastPlayed is null, false);
        Details.Visibility = game.Manual is null ? Visibility.Collapsed : Visibility.Visible;
        if (game.Manual is null) return;
        foreach (var box in Fields) Restore(box);
        ShowCoverChoice(game);
    }

    /// <summary>
    /// Asks again for what is known of the game shown and for its hero art: some of it may have come, changed or gone.
    /// What the page shows stays until an answer differs from it.
    /// </summary>
    public void AskAgain()
    {
        if (Game is not { } game) return;
        ShowHero(game, again: true);
        ShowAbout(game, again: true);
    }

    /// <summary>Shows the game as it is now: the page follows every change to it.</summary>
    public void Show(Game game)
    {
        // The cover of another game is not to be seen here, not for a frame (PutCover).
        if (Game?.Id != game.Id) CoverImage.Source = CoverPreview.Source = null;
        Game = game;
        NameBlock.Text = game.Name;
        AutomationProperties.SetName(Scroller, game.Name);
        AutomationProperties.SetName(CoverImage, game.Name);
        AutomationProperties.SetName(IconImage, game.Name);
        // ponytail: v1 has two sources, and a game added by hand is the one with launch details. A third store needs
        // the source on Game.
        // The time played is on Play, and here only where Play has none: under "Install" it would be the time that takes.
        var time = LibraryViewModel.TimePlayedText(game.TimePlayed, game.LastPlayed);
        var history = ViewModel.HistoryOf(game);
        ShowWeeks(history);
        PlayedBlock.Text = string.Join(" · ", new[]
        {
            Strings.GetString(game.Manual is null ? "GameSource_Steam" : "GameSource_Manual"),
            game.Installed ? null : LibraryViewModel.NotInstalledText,
            game.FileMissing ? LibraryViewModel.FileMissingText : null,
            game.Installed ? null : time,
            game.LastPlayed is { } last
                ? string.Format(Strings.GetString("GameLastPlayed"), last.LocalDateTime)
                    + (history.LastSession is { } length ? $", {Played(length)}" : "")
                : null,
        }.OfType<string>());

        // A game that is not installed is Steam's to install, as a tile's menu has it. Play of one that is starting or
        // running says that, with its tile's sign. Favorite and Hide say what they will do, as the menu does; Favorite's star
        // is the one a favorite has on its tile.
        var (starting, running) = (game.RunState == RunState.Starting, game.RunState == RunState.Running);
        (PlayIcon.Glyph, PlayIcon.FontSize) = !game.Installed ? ("\uE896", 16) : running ? ("\uEA3B", 10) : ("\uE768", 16);
        PlayIcon.Visibility = starting ? Visibility.Collapsed : Visibility.Visible;
        (StartingRing.IsActive, StartingRing.Visibility) = (starting, starting ? Visibility.Visible : Visibility.Collapsed);
        PlayText.Text = Strings.GetString(game.Installed ? $"Play_{game.RunState}" : "InstallMenuItem/Text");
        PlayTimeText.Text = game.Installed ? time : "";
        PlayTimeText.Visibility = game.Installed ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(PlayButton, game.Installed ? $"{PlayText.Text}, {time}" : PlayText.Text);
        Say(FavoriteButton, FavoriteIcon,
            game.Favorite ? ("RemoveFavoriteMenuItem", "\uE735") : ("AddFavoriteMenuItem", "\uE734"));
        Say(HideButton, HideIcon, game.Hidden ? ("UnhideMenuItem", "\uE7B3") : ("HideMenuItem", "\uED1A"));
        RemoveButton.Visibility = game.Manual is null ? Visibility.Collapsed : Visibility.Visible;

        if (_coloured != game.Cover) ShowCoverColour(game, again: true);
        if (_cover == (game.Cover, game.CoverIsIcon)) return;
        _cover = (game.Cover, game.CoverIsIcon);
        PutCover(CoverImage, game.CoverIsIcon ? null : game.Cover, 300);
        Put(IconImage, LibraryViewModel.IconPicture(game.Cover, game.CoverIsIcon));
        PlainCard.Visibility = LibraryViewModel.PlainShown(game.Cover, game.CoverIsIcon);
        NoCoverSign.Visibility = LibraryViewModel.SignShown(game.Cover);
        if (game.Manual is not null) ShowCoverChoice(game);
    }

    // The bars of the weeks, as high beside the highest as their hours are many, and what they say. The columns are made
    // the first time there are any.
    void ShowWeeks(PlayHistory history)
    {
        var most = history.Weeks.Max();
        Weeks.Visibility = LibraryViewModel.Shown(most == TimeSpan.Zero);
        if (most == TimeSpan.Zero) return;
        var all = new List<string>();
        for (var week = 0; week < history.Weeks.Count; week++)
        {
            var (time, from) = (history.Weeks[week], history.Since.AddDays(7 * week));
            if (WeekBars.Children.Count == week)
            {
                WeekBars.ColumnDefinitions.Add(new());
                // All of the column is there for the pointer, however low its bar is.
                var made = new Border { Background = new SolidColorBrush(Colors.Transparent), Child = new Border { Style = (Style)Resources["WeekBar"] } };
                Grid.SetColumn(made, week);
                WeekBars.Children.Add(made);
            }
            var column = (Border)WeekBars.Children[week];
            ((Border)column.Child).Height = time == TimeSpan.Zero ? 0 : Math.Max(3, 56 * (time / most));
            var says = string.Format(LibraryViewModel.Language, Strings.GetString("GameWeek"), from, from.AddDays(6), Played(time));
            ToolTipService.SetToolTip(column, says);
            if (time > TimeSpan.Zero) all.Add(says);
        }
        WeeksSince.Text = string.Format(LibraryViewModel.Language, Strings.GetString("GameWeeksSince"), history.Since);
        ThisWeek.Text = string.Format(Strings.GetString("GameThisWeek"), Played(history.Weeks[^1]));
        AllWeeks.Content = string.Join("\n", all);
        AutomationProperties.SetName(Weeks, $"{WeeksHeader.Text}. {string.Join("; ", all)}");
    }

    // WinUI opens a tooltip for the pointer, but none for the Tab key.
    void Weeks_FocusChanged(object sender, RoutedEventArgs e) => AllWeeks.IsOpen = Weeks.FocusState == FocusState.Keyboard;

    void WeeksSince_IsTextTrimmedChanged(TextBlock sender, IsTextTrimmedChangedEventArgs e) =>
        sender.Opacity = sender.IsTextTrimmed ? 0 : 1;

    // A time inside a sentence.
    static string Played(TimeSpan time) => time == TimeSpan.Zero
        ? Strings.GetString("GameWeek_NotPlayed")
        : LibraryViewModel.TimePlayedText(time, DateTimeOffset.MinValue).ToLower(LibraryViewModel.Language);

    // The art's fallback and Play's colour, from the cover, painted as soon as the page shows a game and again when its
    // cover changes, or its hero goes: the cover blurred and faded into the page; an icon, its colour alone; a cover
    // with no colour of its own, or no cover, nothing. Once a hero shows, the fallback is not wanted, and only Play
    // changes. For the same game again, what shows stays until what takes its place is ready.
    async void ShowCoverColour(Game game, bool again = false)
    {
        var asked = ++_fallbackAsked;
        _coloured = game.Cover;
        if (!again)
        {
            ShowPlayColour(null);
            Let(FallbackHost, ref _fallback);
        }
        try
        {
            var tint = Contrast.HighContrast || game.Cover is null ? null : await CoverTint.Of(game.Cover);
            if (asked != _fallbackAsked) return;
            ShowPlayColour(tint);
            if (_heroShown) return;
            if (tint is not { } colour)
            {
                Let(FallbackHost, ref _fallback);
                return;
            }
            using var picture = game.CoverIsIcon ? null : await Blurred(game.Cover!);
            var surface = picture is null ? null : LoadedImageSurface.StartLoadFromStream(picture);
            var decoded = surface is not null && await Decoded(surface);
            if (asked != _fallbackAsked || _heroShown)
            {
                surface?.Dispose();
                return;
            }
            Motion.GiveWay(FallbackHost, away: false);
            Paint(FallbackHost, decoded ? Picture(surface!) : Compositor.CreateColorBrush(colour));
            _fallback?.Dispose();
            _fallback = surface;
        }
        catch (Exception e) when (Gone(e)) { }
    }

    // Once a picture has been decoded, whether it could be. Nothing promises that the surface says so only once. Until then
    // it is held here: nothing else leads to it or to who waits for it, and a collection meanwhile took both, so that the
    // page was left without its art.
    static Task<bool> Decoded(LoadedImageSurface surface)
    {
        var decoded = new TaskCompletionSource<bool>();
        Decoding.Add(surface);
        surface.LoadCompleted += (_, e) =>
        {
            Decoding.Remove(surface);
            decoded.TrySetResult(e.Status == LoadedImageSourceLoadStatus.Success);
        };
        return decoded.Task;
    }

    static readonly HashSet<LoadedImageSurface> Decoding = [];

    // What an answer that comes once the window has closed throws when it touches the page: there is nothing left to
    // show it on.
    internal static bool Gone(Exception e) => e is COMException or ObjectDisposedException;

    // The cover at 32 by 48 pixels (CoverTint.Small), blurred, as a PNG in memory; none when it cannot be read.
    static Task<IRandomAccessStream?> Blurred(string cover) => Task.Run(async () =>
    {
        if (await CoverTint.Small(cover) is not { } pixels) return null;
        var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, 32, 48, 96, 96, CoverTint.Blur(pixels, 32, 48));
        await encoder.FlushAsync();
        stream.Seek(0);
        return (IRandomAccessStream?)stream;
    });

    // The game's hero art, over the fallback: asked for each time the page opens a game, and shown if the page still
    // shows that game once it is found and decoded, at the page's width, fading in as the fallback fades out. Asked for
    // again, the one that shows stays until another has been decoded, which takes its place at once; when there is none
    // any more it fades out, and the fallback is back. With high contrast none is asked for.
    async void ShowHero(Game game, bool again = false)
    {
        var asked = ++_heroAsked;
        if (!again)
        {
            _plain = Contrast.HighContrast;
            (_heroFile, _heroShown) = (null, false);
            Let(HeroHost, ref _hero);
        }
        try
        {
            var file = Hero is null || Contrast.HighContrast ? null : await Hero(game);
            if (asked != _heroAsked || file == _heroFile || XamlRoot is not { } root) return;
            _heroFile = file;
            if (file is null)
            {
                if (!_heroShown) return;
                _heroShown = false;
                Motion.GiveWay(HeroHost, away: true);
                ShowCoverColour(Game!, again: true);
            }
            else
            {
                // ponytail: decoded at the page's width when it shows; a window made wider afterwards stretches it.
                var width = Math.Max(ActualWidth, 1) * root.RasterizationScale;
                var surface = LoadedImageSurface.StartLoadFromUri(new Uri(file), new Size(width, width));
                if (!await Decoded(surface) || file != _heroFile)
                {
                    surface.Dispose(); // what shows stays, the fallback or the hero before
                    return;
                }
                Paint(HeroHost, Picture(surface), across: true);
                _hero?.Dispose();
                _hero = surface;
                if (!_heroShown)
                {
                    _heroShown = true;
                    Motion.Appear(HeroHost);
                    Motion.GiveWay(FallbackHost, away: true);
                }
            }
            // ponytail: what gave way is let go once the fade is surely over, rather than on its end.
            var hero = _hero;
            await Task.Delay(1000);
            if (hero != _hero) return; // another has come since, or another page
            if (_heroShown) Let(FallbackHost, ref _fallback);
            else Let(HeroHost, ref _hero);
        }
        catch (Exception e) when (Gone(e)) { }
    }

    // What is known of the game, and the commands on where that comes from: asked for each time the page opens a game,
    // and again as the hero art is. Nothing stands for what is not known. A game added by hand has its description from
    // RAWG, with all the rest; a Steam game's is the store's, which comes when it comes: it is asked for first, so that
    // one that is kept is there with the rest, rather than push it down a moment later.
    async void ShowAbout(Game game, bool again = false)
    {
        var asked = ++_aboutAsked;
        if (!again)
        {
            About.Visibility = Visibility.Collapsed;
            Describe(null);
        }
        try
        {
            if (Info is null || Description is null) return;
            var store = game.Manual is null ? Description(game) : null;
            var (known, rawgKey, steamGridDbKey) = await Info(game);
            if (asked != _aboutAsked) return;
            Put(GenresLine, GenresText, string.Join(", ", known.Genres.Select(LibraryViewModel.GenreName)));
            Put(DeveloperLine, DeveloperText, known.Developer);
            Put(ReleasedLine, ReleasedText, known.Released?.ToString("d")); // the day itself, in no time zone
            AboutLine.Text = string.Join(" · ", new[] { GenresText.Text, DeveloperText.Text, ReleasedText.Text }.Where(text => text != ""));
            EntryLink.Visibility = known.Entry is null ? Visibility.Collapsed : Visibility.Visible;
            if (known.Entry is { } entry) (EntryText.Text, EntryLink.NavigateUri) = ($"RAWG: {entry.Title}", entry.Page);
            ShowCommands(game, known.Link, rawgKey, steamGridDbKey);
            if (store is null) Describe(known.Summary, english: true);
            About.Visibility = new UIElement[] { DescriptionBlock, GenresLine, DeveloperLine, ReleasedLine, EntryLink, DataCommands }
                .Any(line => line.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
            if (store is null) return;
            var text = await store;
            if (asked == _aboutAsked) Describe(text);
        }
        catch (Exception e) when (Gone(e)) { }
    }

    // A line of what is known, folded away while there is nothing to put in it.
    static void Put(TextBlock line, Run value, string? text)
    {
        value.Text = text ?? "";
        line.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    // RAWG's text is in English whatever the interface is in, and says so, for a screen reader to read it as such. The
    // same text is not put in again: the player may have marked a part of it.
    void Describe(string? text, bool english = false)
    {
        if (english) DescriptionBlock.Language = "en-US";
        else DescriptionBlock.ClearValue(LanguageProperty);
        if (DescriptionBlock.Text != (text ?? "")) DescriptionBlock.Text = text ?? "";
        DescriptionBlock.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    // The commands on the game's link, for a game added by hand, whenever a key of RAWG's is saved: with one that is
    // refused, searching says so. And the one that asks for its data again: not once the player took its link away, for
    // the same name would find the same wrong game.
    void ShowCommands(Game game, LinkState link, bool rawgKey, bool steamGridDbKey)
    {
        var links = rawgKey && game.Manual is not null;
        var linked = links && link is LinkState.Linked or LinkState.LinkedByPlayer;
        var refreshes = game.Manual is null || (rawgKey || steamGridDbKey) && link != LinkState.UnlinkedByPlayer;
        LinkButton.Content = Strings.GetString(linked ? "NotThisGame" : "FindThisGame");
        LinkButton.Visibility = links ? Visibility.Visible : Visibility.Collapsed;
        // A button that goes while the keyboard is on it hands the keyboard to its neighbour.
        if (!linked && UnlinkButton.FocusState != FocusState.Unfocused
            || !refreshes && RefreshDataButton.FocusState != FocusState.Unfocused) LinkButton.Focus(FocusState.Programmatic);
        UnlinkButton.Visibility = linked ? Visibility.Visible : Visibility.Collapsed;
        RefreshDataButton.Visibility = refreshes ? Visibility.Visible : Visibility.Collapsed;
        DataCommands.Visibility = links || refreshes ? Visibility.Visible : Visibility.Collapsed;
        EnableCommands(game);
    }

    void EnableCommands(Game game) =>
        LinkButton.IsEnabled = UnlinkButton.IsEnabled = RefreshDataButton.IsEnabled = !_commanded.Contains(game.Id);

    // "Not this game" and "Find this game": the player chooses a game of RAWG's in the dialog, and once that has closed,
    // the game it was opened for is linked to it. A second press while a dialog opens throws, and comes to nothing.
    async void Link_Click(object sender, RoutedEventArgs e)
    {
        if (Game is not { } opened) return;
        try
        {
            var dialog = new LinkDialog(opened.Name, SearchRawg!) { XamlRoot = XamlRoot };
            if (await MainWindow.Ask(dialog) == ContentDialogResult.Primary && dialog.Chosen is { } entry)
                Command(opened, game => Link!(game, entry));
        }
        catch (Exception gone) when (Gone(gone)) { }
    }

    void Unlink_Click(object sender, RoutedEventArgs e) => Command(Game, async game =>
    {
        await Unlink!(game);
        return null;
    });

    void RefreshData_Click(object sender, RoutedEventArgs e) => Command(Game, RefreshData!);

    // A command on a game's link or data, one at a time for each game: of two that overlap, one comes to nothing. It
    // may take some seconds, and its buttons are disabled meanwhile. Then the page asks again, also after a command that
    // did not get all it was to, for it may have got some; and says what the command returned, if anything. A page that
    // shows another game by then, or none, says nothing.
    async void Command(Game? of, Func<Game, Task<string?>> command)
    {
        if (of is not { } game || !_commanded.Add(game.Id)) return;
        EnableCommands(Game!); // the buttons are those of the game shown, whichever the command is on
        DataFailedBar.IsOpen = false;
        try
        {
            var failure = await command(game);
            _commanded.Remove(game.Id);
            if (Visibility != Visibility.Visible || Game!.Id != game.Id) return;
            AskAgain();
            if (failure is null) return;
            DataFailedBar.Message = failure;
            DataLogLink.Visibility = failure == Strings.GetString("GameDataFailed") ? Visibility.Visible : Visibility.Collapsed;
            DataFailedBar.IsOpen = true;
            DataFailedBar.StartBringIntoView(); // the page may be scrolled down to the command
        }
        catch (Exception e) when (Gone(e)) { }
    }

    // Play in the cover's colour, or in the shade of the accent that the accent style has, made to stand out from the page
    // (CoverTint.ForButton): on the brushes of its dark (Default) and light theme dictionaries. With high contrast it takes
    // the system's own, which its HighContrast dictionary leaves alone.
    void ShowPlayColour(Color? colour)
    {
        foreach (var (theme, accent, page) in new[]
            { ("Default", UIColorType.AccentLight2, DarkPage), ("Light", UIColorType.AccentDark1, LightPage) })
        {
            var brushes = (ResourceDictionary)PlayButton.Resources.ThemeDictionaries[theme];
            var fill = colour ?? Settings.GetColorValue(accent);
            var (rest, over, pressed, text) = CoverTint.ForButton((fill.R, fill.G, fill.B), page);
            foreach (var (key, (r, g, b)) in new[]
            {
                ("AccentButtonBackground", rest), ("AccentButtonBackgroundPointerOver", over), ("AccentButtonBackgroundPressed", pressed),
                ("AccentButtonForeground", text), ("AccentButtonForegroundPointerOver", text), ("AccentButtonForegroundPressed", text),
            })
                ((SolidColorBrush)brushes[key]).Color = Color.FromArgb(255, r, g, b);
        }
    }

    static (byte, byte, byte) Behind(int page, int art, float strength)
    {
        var grey = (byte)Math.Round(page + (art - page) * strength);
        return (grey, grey, grey);
    }

    static Compositor Compositor => CompositionTarget.GetCompositorForCurrentThread();

    // A picture that fills its layer from the middle, cropped where its shape differs.
    static CompositionSurfaceBrush Picture(ICompositionSurface surface)
    {
        var brush = Compositor.CreateSurfaceBrush(surface);
        brush.Stretch = CompositionStretch.UniformToFill;
        (brush.HorizontalAlignmentRatio, brush.VerticalAlignmentRatio) = (0.5f, 0.5f);
        return brush;
    }

    // A layer shows a picture or a colour, as large as its host, faded into the page: down the page, at the theme's
    // opacity under the text, and for a hero, rising past the text to its full strength.
    void Paint(UIElement host, CompositionBrush source, bool across = false)
    {
        Fade();
        if (ElementCompositionPreview.GetElementChildVisual(host) is not SpriteVisual layer)
        {
            layer = Compositor.CreateSpriteVisual();
            layer.RelativeSizeAdjustment = Vector2.One;
            ElementCompositionPreview.SetElementChildVisual(host, layer);
        }
        var faded = Compositor.CreateMaskBrush();
        (faded.Source, faded.Mask) = (source, across ? _heroMask : _down);
        layer.Brush = faded;
        layer.Opacity = across ? 1 : UnderText;
    }

    // A layer shows nothing, and its picture is let go.
    static void Let(UIElement host, ref LoadedImageSurface? surface)
    {
        if (ElementCompositionPreview.GetElementChildVisual(host) is SpriteVisual layer) layer.Brush = null;
        surface?.Dispose();
        surface = null;
    }

    float UnderText => ActualTheme == ElementTheme.Light ? UnderTextLight : UnderTextDark;

    // The masks, made once and set for the theme. Down the page the art is whole to a third of its height, then fades
    // out softly by its bottom. Across, a hero is at the theme's opacity under the text, and rises to its full strength
    // past it (Across); the fallback is at that opacity everywhere (Paint).
    void Fade()
    {
        if (_down is null)
        {
            _down = Compositor.CreateLinearGradientBrush();
            (_down.StartPoint, _down.EndPoint) = (Vector2.Zero, Vector2.UnitY);
            for (var step = 0; step <= 8; step++)
            {
                var s = step / 8f;
                var alpha = (byte)Math.Round(255 * (1 - s * s * (3 - 2 * s)));
                _down.ColorStops.Add(Compositor.CreateColorGradientStop(0.35f + 0.65f * s, Color.FromArgb(alpha, 255, 255, 255)));
            }
            _across = Compositor.CreateLinearGradientBrush();
            _across.MappingMode = CompositionMappingMode.Absolute;
            Across();
            _across.ColorStops.Add(Compositor.CreateColorGradientStop(0, Colors.White));
            _across.ColorStops.Add(Compositor.CreateColorGradientStop(1, Colors.White));
            var both = Compositor.CreateMaskBrush();
            (both.Source, both.Mask) = (_across, _down);
            _shape = Compositor.CreateSpriteVisual();
            _shape.Brush = both;
            var surface = Compositor.CreateVisualSurface();
            surface.SourceVisual = _shape;
            _heroMask = Compositor.CreateSurfaceBrush(surface);
            Shape();
        }
        _across!.ColorStops[0].Color = Color.FromArgb((byte)Math.Round(255 * UnderText), 255, 255, 255);
        if (ElementCompositionPreview.GetElementChildVisual(FallbackHost) is SpriteVisual fallback) fallback.Opacity = UnderText;
    }

    // Across the page, the hero rises from where the text ends: as far as the widest of the name, the played line, the
    // actions and the weeks reach.
    void Across()
    {
        if (_across is null) return;
        var end = (float)TextColumn.TransformToVisual(this).TransformPoint(new(TextColumn.ActualWidth, 0)).X;
        (_across.StartPoint, _across.EndPoint) = (new(end, 0), new(end + Rise, 0));
    }

    // The bars are beside the cover, under the actions. Where the page is too narrow for a line of text there, they are
    // under the cover, from one edge of the page to the other.
    void PlaceBars() => Bars.Margin = ActualWidth < 640
        ? new(-CoverCard.Width - Header.ColumnSpacing, Math.Max(8, CoverCard.Height + 4 - TextColumn.ActualHeight), 0, 0)
        : new(0, 8, 0, 0);

    // The whole of a path that its field may be too narrow for, as the field's tooltip; none for an empty one.
    static string? Whole(string path) => path == "" ? null : path;

    // The hero's mask as large as the art.
    void Shape()
    {
        if (_shape is null) return;
        _shape.Size = ((CompositionVisualSurface)_heroMask!.Surface).SourceSize = new((float)ActualWidth, (float)Art.Height);
    }

    static float Token(string key) => (float)(double)Application.Current.Resources[key];

    // A picture the card does not use is folded away, so that a screen reader does not find an empty one.
    static void Put(Image image, ImageSource? picture)
    {
        image.Source = picture;
        image.Visibility = picture is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // A cover from its file, or none. One that takes the place of another does so in the bitmap that shows, which keeps
    // its picture until the new one is decoded: a bitmap made anew is empty until then, and the card with it.
    static void PutCover(Image image, string? file, int height)
    {
        if (file is not null && image.Source is BitmapImage shown) shown.UriSource = new Uri(file);
        else Put(image, file is null ? null : LibraryViewModel.Picture(file, height));
    }

    // A button's icon and words, those of a tile's menu item: the words are its tooltip and its name for a screen
    // reader. Given again only when they change.
    static void Say(Button button, FontIcon icon, (string Item, string Glyph) what)
    {
        var words = Strings.GetString($"{what.Item}/Text");
        if (AutomationProperties.GetName(button) == words) return;
        AutomationProperties.SetName(button, words);
        ToolTipService.SetToolTip(button, words);
        icon.Glyph = what.Glyph;
    }

    /// <summary>Puts the keyboard on Play.</summary>
    public bool FocusPlay()
    {
        UpdateLayout(); // the page may have been shown just now
        return PlayButton.Focus(FocusState.Programmatic);
    }

    /// <summary>Puts the keyboard in the name of a game added by hand, all of it selected.</summary>
    public async void Rename()
    {
        Details.IsExpanded = true;
        try
        {
            // What an expander holds is there some frames after it was told to open.
            for (var frame = 0; frame < 60 && !NameBox.Focus(FocusState.Keyboard); frame++) await Task.Delay(16);
            NameBox.SelectAll();
        }
        catch (Exception gone) when (Gone(gone)) { }
    }

    /// <summary>Saves a text field still being typed in, as leaving it would: the page is about to go.</summary>
    public void SaveFields()
    {
        if (Game?.Manual is not null) foreach (var box in Fields) Commit(box);
    }

    TextBox[] Fields => [NameBox, ExecutableBox, ArgumentsBox, WorkingFolderBox];

    TextBlock? ErrorOf(TextBox box) =>
        box == NameBox ? NameError : box == ExecutableBox ? ExecutableError : box == WorkingFolderBox ? WorkingFolderError : null;

    // A field's value as the game has it saved, and the game as it would be with another value in its place.
    string Saved(TextBox box) =>
        box == NameBox ? Game!.Name
        : box == ExecutableBox ? Game!.Manual!.Executable
        : box == ArgumentsBox ? Game!.Manual!.Arguments
        : Game!.Manual!.WorkingFolder ?? "";

    Game With(TextBox box, string text) => box == NameBox ? Game! with { Name = text } : Game! with
    {
        Manual = box == ExecutableBox ? Game.Manual! with { Executable = text }
            : box == ArgumentsBox ? Game.Manual! with { Arguments = text }
            : Game.Manual! with { WorkingFolder = text },
    };

    void Field_LostFocus(object sender, RoutedEventArgs e) => Commit((TextBox)sender);

    // Enter saves the field at once; Esc puts back what is saved and takes away what was said about it. With nothing to put
    // back, Esc is not the field's, and leads back to the grid (MainWindow.Page). A row's tag is its field.
    void Row_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var box = (TextBox)((FrameworkElement)sender).Tag;
        if (e.Key == VirtualKey.Enter && ReferenceEquals(e.OriginalSource, box)) Commit(box);
        else if (e.Key == VirtualKey.Escape && (box.Text != Saved(box) || ErrorOf(box)?.Visibility == Visibility.Visible)) Restore(box);
        else return;
        e.Handled = true;
    }

    // A field is saved when it holds what has not been tried yet: text that was refused is not tried again, nor said
    // again, until it changes. Its tag is the text last saved or tried.
    void Commit(TextBox box)
    {
        if (box.Text == box.Tag as string) return;
        box.Tag = box.Text;
        Save(With(box, box.Text), box);
    }

    void Restore(TextBox box)
    {
        var saved = Saved(box);
        if (box.Text != saved) box.Text = saved; // not over itself, which would put the caret back at the start
        box.Tag = saved;
        if (ErrorOf(box) is { } error) error.Visibility = Visibility.Collapsed;
    }

    // One detail is saved, every other as it is saved. Its field then shows it as the library keeps it (a name without
    // spaces around it). A refusal is shown under the field it is about and said at once; the library is unchanged.
    bool Save(Game wanted, TextBox? field)
    {
        if (SaveDetails?.Invoke(Game!, wanted) is not { } failure)
        {
            if (field is not null) Restore(field);
            return true;
        }
        var error = ErrorOf(failure switch
        {
            ManualGameFailure.NameMissing => NameBox,
            ManualGameFailure.WorkingFolderNotFound => WorkingFolderBox,
            _ => ExecutableBox,
        })!;
        error.Text = Strings.GetString($"GameFailure_{failure}");
        error.Visibility = Visibility.Visible;
        UpdateLayout();
        error.StartBringIntoView(); // the field may be far below what was pressed (PutRight)
        FrameworkElementAutomationPeer.CreatePeerForElement(error).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        return false;
    }

    async void ChooseExecutable_Click(object sender, RoutedEventArgs e) => await Pick(ExecutableBox);

    async void ChooseWorkingFolder_Click(object sender, RoutedEventArgs e) => await Pick(WorkingFolderBox);

    /// <summary>
    /// Has the player pick what the game cannot start without: its executable, or its working folder. Once it is saved the
    /// keyboard is on Play.
    /// </summary>
    public async void PutRight(bool folder)
    {
        Details.IsExpanded = true; // a refusal is said under the field
        if (await Pick(folder ? WorkingFolderBox : ExecutableBox)) FocusPlay();
    }

    // The player picks the path of a field, which is saved at once, even one tried before. Returns whether one was saved.
    async Task<bool> Pick(TextBox box)
    {
        var window = XamlRoot.ContentIslandEnvironment.AppWindowId;
        try
        {
            string? path;
            if (box == WorkingFolderBox) path = (await new FolderPicker(window).PickSingleFolderAsync())?.Path;
            else
            {
                var picker = new FileOpenPicker(window);
                picker.FileTypeFilter.Add(".exe");
                path = (await picker.PickSingleFileAsync())?.Path;
            }
            if (path is null) return false;
            box.Text = path;
            box.Tag = path;
            return Save(With(box, path), box);
        }
        catch (Exception gone) when (Gone(gone))
        {
            return false;
        }
    }

    // The cover row: the saved cover in the preview, and "Use the icon" while the cover is something else.
    void ShowCoverChoice(Game game)
    {
        _pickedCover = null;
        Preview(game.Cover is null || game.CoverIsIcon ? null : game.Cover);
        UseIconButton.IsEnabled = !game.CoverIsIcon;
    }

    void Preview(string? picture)
    {
        PutCover(CoverPreview, picture, 72);
        NoCoverIcon.Visibility = picture is null ? Visibility.Visible : Visibility.Collapsed;
    }

    async void ChooseCover_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId);
        foreach (var type in GameDialog.CoverTypes) picker.FileTypeFilter.Add(type);
        try
        {
            if (await picker.PickSingleFileAsync() is not { } file) return;
            _pickedCover = file.Path;
            Preview(file.Path);
        }
        catch (Exception gone) when (Gone(gone)) { }
    }

    // The keyboard was on the button, which the icon now disables: it goes on from its neighbour.
    void UseIcon_Click(object sender, RoutedEventArgs e)
    {
        SaveCover(null);
        if (!UseIconButton.IsEnabled) ChooseCoverButton.Focus(FocusState.Programmatic);
    }

    void CoverPreview_ImageOpened(object sender, RoutedEventArgs e)
    {
        if (_pickedCover is not { } picture) return;
        _pickedCover = null;
        SaveCover(picture);
    }

    // A picked file that is no picture is not saved: the preview goes back to the saved cover, and the page says so. A
    // saved cover that cannot be shown any more leaves the preview empty, as it does its card.
    void CoverPreview_ImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (_pickedCover is null)
        {
            Preview(null);
            return;
        }
        ShowCoverChoice(Game!);
        ShowCoverUnreadable(true);
    }

    // The cover is saved with the game's other details as they are; null makes it the executable's icon. The library
    // reads a picture again, by stricter rules (its size), and puts the icon in place of one it will not take: the page
    // says so too.
    void SaveCover(string? picture)
    {
        var saved = Save(Game! with { Cover = picture, CoverIsIcon = picture is null }, null);
        if (!saved) ShowCoverChoice(Game!);
        ShowCoverUnreadable(saved && picture is not null && (Game!.Cover is null || Game.CoverIsIcon));
    }

    // Opened anew each time, even over itself, so that a screen reader says it again.
    void ShowCoverUnreadable(bool show)
    {
        CoverUnreadableBar.IsOpen = false;
        CoverUnreadableBar.IsOpen = show;
    }

    void Play_Click(object sender, RoutedEventArgs e)
    {
        if (Game is { } game) Play?.Invoke(game);
    }

    // The second press of a double-click on a tile, the first having opened the page, starts the game as Play would.
    // On Play itself, Play's own click does; on another button or in a text the press is the double-click's: the
    // button lets it go unclicked, and a text that took the keyboard gives it back. Any other press only ends the wait
    // for it.
    void Page_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var (first, second) = (_opening, e.GetCurrentPoint(null));
        _opening = null;
        if (first is null || Game is not { } game || !second.Properties.IsLeftButtonPressed
            || second.PointerDeviceType != first.PointerDeviceType || Within(e.OriginalSource, PlayButton)) return;
        // Positions are in the layout's units, from the same corner of the window; the system's rectangle is in
        // pixels, centred on the first press.
        var scale = XamlRoot.RasterizationScale;
        var dpi = (uint)Math.Round(96 * scale);
        if (second.Timestamp - first.Timestamp <= GetDoubleClickTime() * 1000UL // microseconds
            && Math.Abs(second.Position.X - first.Position.X) * scale <= GetSystemMetricsForDpi(SM_CXDOUBLECLK, dpi) / 2.0
            && Math.Abs(second.Position.Y - first.Position.Y) * scale <= GetSystemMetricsForDpi(SM_CYDOUBLECLK, dpi) / 2.0)
        {
            for (var element = e.OriginalSource as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
                if (element is ButtonBase or TextBox or TextBlock) ((UIElement)element).ReleasePointerCaptures();
            Play?.Invoke(game);
            if (FocusManager.GetFocusedElement(XamlRoot) is TextBox or TextBlock) FocusPlay();
        }
    }

    // A cover whose file is gone, or is no picture any more, would leave the card empty: it is as for a game without one.
    void Cover_ImageFailed(object sender, ExceptionRoutedEventArgs e) =>
        PlainCard.Visibility = NoCoverSign.Visibility = Visibility.Visible;

    static bool Within(object source, DependencyObject ancestor)
    {
        for (var element = source as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
            if (element == ancestor) return true;
        return false;
    }

    const int SM_CXDOUBLECLK = 36, SM_CYDOUBLECLK = 37;

    [DllImport("user32.dll")]
    static extern uint GetDoubleClickTime();

    [DllImport("user32.dll")]
    static extern int GetSystemMetricsForDpi(int index, uint dpi);
}

/// <summary>
/// Lays its children out left to right, 8 epx apart, and goes on in a new row where the next does not fit: the page's
/// actions in a narrow window.
/// </summary>
public sealed partial class WrapPanel : Panel
{
    const double Spacing = 8;

    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in Children) child.Measure(available);
        return Lay(available.Width, arrange: false);
    }

    // All of the room given, or the framework would centre the rows in it.
    protected override Size ArrangeOverride(Size final)
    {
        Lay(final.Width, arrange: true);
        return final;
    }

    Size Lay(double width, bool arrange)
    {
        double x = 0, y = 0, row = 0, widest = 0;
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            if (size.Width == 0) continue; // folded away
            if (x > 0 && x + size.Width > width) (x, y, row) = (0, y + row + Spacing, 0);
            if (arrange) child.Arrange(new Rect(x, y, size.Width, size.Height));
            x += size.Width + Spacing;
            row = Math.Max(row, size.Height);
            widest = Math.Max(widest, x - Spacing);
        }
        return new(widest, y + row);
    }
}
