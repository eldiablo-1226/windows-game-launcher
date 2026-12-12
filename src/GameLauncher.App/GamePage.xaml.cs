using System.Runtime.InteropServices;
using GameLauncher.Core;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.ApplicationModel.Resources;

namespace GameLauncher.App;

/// <summary>The page of one game, shown in the content area in place of the grid.</summary>
public sealed partial class GamePage : UserControl
{
    static readonly ResourceLoader Strings = new();

    (string? File, bool IsIcon)? _cover; // what the card shows: a game that changes otherwise keeps its picture
    PointerPoint? _opening; // the press that opened the page: the first of a double-click, until the next press

    public GamePage()
    {
        InitializeComponent();
        // Heard on the whole page, handled or not: the second press of a double-click lands wherever the tile was.
        AddHandler(PointerPressedEvent, new PointerEventHandler(Page_PointerPressed), handledEventsToo: true);
    }

    /// <summary>The game is to be started: Play, or the second press of a double-click on its tile.</summary>
    public event Action<Game>? Play;

    /// <summary>The game shown.</summary>
    public Game? Game { get; private set; }

    /// <summary>
    /// Shows a game's page, after the press on its tile that opened it, if a press did: a second press near it soon
    /// after, within the system's double-click time and rectangle, starts the game.
    /// </summary>
    public void Open(Game game, PointerPoint? press)
    {
        _opening = press;
        LaunchFailedBar.IsOpen = false; // about another game, or an earlier try
        Show(game);
    }

    /// <summary>Shows the game as it is now: the page follows every change to it.</summary>
    public void Show(Game game)
    {
        Game = game;
        NameBlock.Text = NameOnCard.Text = game.Name;
        AutomationProperties.SetName(Scroller, game.Name);
        AutomationProperties.SetName(CoverImage, game.Name);
        AutomationProperties.SetName(IconImage, game.Name);
        // ponytail: v1 has two sources, and a game added by hand is the one with launch details. A third store needs
        // the source on Game.
        PlayedBlock.Text = string.Join(" · ", new[]
        {
            Strings.GetString(game.Manual is null ? "GameSource_Steam" : "GameSource_Manual"),
            LibraryViewModel.TimePlayedText(game.TimePlayed, game.LastPlayed),
            game.LastPlayed is { } last ? string.Format(Strings.GetString("GameLastPlayed"), last.LocalDateTime) : null,
        }.OfType<string>());

        if (_cover == (game.Cover, game.CoverIsIcon)) return;
        _cover = (game.Cover, game.CoverIsIcon);
        Put(CoverImage, game.Cover is null || game.CoverIsIcon ? null : LibraryViewModel.Picture(game.Cover, 300));
        Put(IconImage, LibraryViewModel.IconPicture(game.Cover, game.CoverIsIcon));
        NameOnCard.Visibility = LibraryViewModel.NameInPlaceOfCover(game.Cover);
    }

    // A picture the card does not use is folded away, so that a screen reader does not find an empty one.
    static void Put(Image image, ImageSource? picture)
    {
        image.Source = picture;
        image.Visibility = picture is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Puts the keyboard on Play.</summary>
    public bool FocusPlay()
    {
        UpdateLayout(); // the page may have been shown just now
        return PlayButton.Focus(FocusState.Programmatic);
    }

    void Play_Click(object sender, RoutedEventArgs e)
    {
        if (Game is { } game) Play?.Invoke(game);
    }

    // The second press of a double-click on a tile, the first having opened the page, starts the game as Play would.
    // On Play itself, Play's own click does. Any other press only ends the wait for it.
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
            Play?.Invoke(game);
        }
    }

    // A cover whose file is gone, or is no picture any more, would leave the card empty: the name takes its place.
    void Cover_ImageFailed(object sender, ExceptionRoutedEventArgs e) => NameOnCard.Visibility = Visibility.Visible;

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
