using System.Runtime.InteropServices;
using GameLauncher.Core;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace GameLauncher.App;

/// <summary>The page of one game, shown in the content area in place of the grid.</summary>
public sealed partial class GamePage : UserControl
{
    static readonly ResourceLoader Strings = new();
    static readonly AccessibilitySettings Contrast = new();
    static readonly double TintDark = (double)Application.Current.Resources["CoverTintDark"],
        TintLight = (double)Application.Current.Resources["CoverTintLight"];
    // The glow's middle, behind the cover's (the page's padding and half the cover), and how far it reaches from there.
    const double MiddleX = 124, MiddleY = 166, ReachX = 640, ReachY = 220;

    (string? File, bool IsIcon)? _cover; // what the card shows: a game that changes otherwise keeps its picture
    PointerPoint? _opening; // the press that opened the page: the first of a double-click, until the next press
    string? _pickedCover; // a picture picked as the cover, in the preview until it shows or fails to
    string? _tinted; // the cover the header's glow is of, or waits for the colour of
    Color? _tint; // its colour, once known

    public GamePage()
    {
        InitializeComponent();
        Say(RemoveButton, RemoveIcon, RemoveText, ("RemoveMenuItem", "\uE74D"));
        // A refusal is read with the field it is about.
        foreach (var box in Fields)
            if (ErrorOf(box) is { } error) AutomationProperties.GetDescribedBy(box).Add(error);
        // Heard on the whole page, handled or not: the second press of a double-click lands wherever the tile was.
        AddHandler(PointerPressedEvent, new PointerEventHandler(Page_PointerPressed), handledEventsToo: true);
        // As large as the glow reaches: the parallax view gives its child the size the child asks for.
        (Glow.Width, Glow.Height) = (MiddleX + ReachX, MiddleY + ReachY);
        ActualThemeChanged += (_, _) =>
        {
            Paint();
            Motion.Raise(CoverShadow, this, opening: false);
        };
    }

    /// <summary>The game is to be started: Play, or the second press of a double-click on its tile.</summary>
    public event Action<Game>? Play;

    /// <summary>The game shown.</summary>
    public Game? Game { get; private set; }

    /// <summary>
    /// Saves a detail of a game added by hand: given the game as it is saved and as it is to be, returns the library's
    /// refusal, if it refuses. The page then shows the game the library returned.
    /// </summary>
    public Func<Game, Game, ManualGameFailure?>? SaveDetails { get; set; }

    /// <summary>
    /// Shows a game's page, after the press on its tile that opened it, if a press did: a second press near it soon
    /// after, within the system's double-click time and rectangle, starts the game.
    /// </summary>
    public void Open(Game game, PointerPoint? press)
    {
        _opening = press;
        LaunchFailedBar.IsOpen = RemoveFailedBar.IsOpen = CoverUnreadableBar.IsOpen = false; // another game, or an earlier try
        Tint(game.Cover); // anew, even for the game shown last
        Show(game);
        Motion.Raise(CoverShadow, this, opening: true);
        Details.Visibility = game.Manual is null ? Visibility.Collapsed : Visibility.Visible;
        if (game.Manual is null) return;
        foreach (var box in Fields) Restore(box);
        ShowCoverChoice(game);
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

        // A game that is not installed cannot be started, and the page says why. Favorite and Hide say what they will
        // do, as a tile's menu does.
        PlayButton.IsEnabled = game.Installed;
        NotInstalledBlock.Visibility = game.Installed ? Visibility.Collapsed : Visibility.Visible;
        Say(FavoriteButton, FavoriteIcon, FavoriteText,
            game.Favorite ? ("RemoveFavoriteMenuItem", "\uE8D9") : ("AddFavoriteMenuItem", "\uE734"));
        Say(HideButton, HideIcon, HideText, game.Hidden ? ("UnhideMenuItem", "\uE7B3") : ("HideMenuItem", "\uED1A"));
        RemoveButton.Visibility = game.Manual is null ? Visibility.Collapsed : Visibility.Visible;

        if (_tinted != game.Cover) Tint(game.Cover);
        if (_cover == (game.Cover, game.CoverIsIcon)) return;
        _cover = (game.Cover, game.CoverIsIcon);
        Put(CoverImage, game.Cover is null || game.CoverIsIcon ? null : LibraryViewModel.Picture(game.Cover, 300));
        Put(IconImage, LibraryViewModel.IconPicture(game.Cover, game.CoverIsIcon));
        NameOnCard.Visibility = LibraryViewModel.NameInPlaceOfCover(game.Cover);
        if (game.Manual is not null) ShowCoverChoice(game);
    }

    // The header's glow, of the cover's own colour: none at first, nor for a cover with no colour of its own. It fades
    // in once the colour is known, which is worked out away from the interface thread; a cover shown meanwhile takes
    // its place.
    async void Tint(string? cover)
    {
        (_tinted, _tint) = (cover, null);
        Paint();
        if (cover is null || await CoverTint.Of(cover) is not { } colour || _tinted != cover) return;
        _tint = colour;
        Paint();
        Motion.Appear(Glow);
    }

    // The glow at the theme's strength in its middle, behind the cover, and none by the bottom of the header and far
    // into the page beside it. It falls off as (1 − d²)², flat at both ends, so that no ring shows where it ends. With
    // high contrast the brush is not set at all.
    void Paint()
    {
        if (_tint is not { } colour || Contrast.HighContrast)
        {
            Glow.Fill = null;
            return;
        }
        var strength = ActualTheme == ElementTheme.Light ? TintLight : TintDark;
        var glow = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new(MiddleX, MiddleY),
            GradientOrigin = new(MiddleX, MiddleY),
            RadiusX = ReachX,
            RadiusY = ReachY,
            FallbackColor = Colors.Transparent,
        };
        for (var step = 0; step <= 8; step++)
        {
            var d = step / 8.0;
            var alpha = (byte)Math.Round(255 * strength * Math.Pow(1 - d * d, 2));
            glow.GradientStops.Add(new() { Offset = d, Color = colour with { A = alpha } });
        }
        Glow.Fill = glow;
    }

    // A picture the card does not use is folded away, so that a screen reader does not find an empty one.
    static void Put(Image image, ImageSource? picture)
    {
        image.Source = picture;
        image.Visibility = picture is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // A button's words and icon, those of a tile's menu item; its name for a screen reader is its words.
    static void Say(Button button, FontIcon icon, TextBlock text, (string Item, string Glyph) what)
    {
        text.Text = Strings.GetString($"{what.Item}/Text");
        AutomationProperties.SetName(button, text.Text);
        icon.Glyph = what.Glyph;
    }

    /// <summary>Puts the keyboard on Play, or on the first action when Play is disabled.</summary>
    public bool FocusFirstAction()
    {
        UpdateLayout(); // the page may have been shown just now
        return (PlayButton.IsEnabled ? PlayButton : FavoriteButton).Focus(FocusState.Programmatic);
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

    // Enter saves the field at once; Esc puts back what is saved and takes away what was said about it. A row's tag is
    // its field.
    void Row_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var box = (TextBox)((FrameworkElement)sender).Tag;
        if (e.Key == VirtualKey.Enter && ReferenceEquals(e.OriginalSource, box)) Commit(box);
        else if (e.Key == VirtualKey.Escape) Restore(box);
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
        FrameworkElementAutomationPeer.CreatePeerForElement(error).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        return false;
    }

    // A path picked for a field is saved at once, even one tried before.
    void Pick(TextBox box, string path)
    {
        box.Text = path;
        box.Tag = null;
        Commit(box);
    }

    async void ChooseExecutable_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId);
        picker.FileTypeFilter.Add(".exe");
        if (await picker.PickSingleFileAsync() is { } file) Pick(ExecutableBox, file.Path);
    }

    async void ChooseWorkingFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await new FolderPicker(XamlRoot.ContentIslandEnvironment.AppWindowId).PickSingleFolderAsync() is { } folder)
            Pick(WorkingFolderBox, folder.Path);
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
        Put(CoverPreview, picture is null ? null : LibraryViewModel.Picture(picture, 72));
        NoCoverIcon.Visibility = picture is null ? Visibility.Visible : Visibility.Collapsed;
    }

    async void ChooseCover_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId);
        foreach (var type in GameDialog.CoverTypes) picker.FileTypeFilter.Add(type);
        if (await picker.PickSingleFileAsync() is not { } file) return;
        _pickedCover = file.Path;
        Preview(file.Path);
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
    // saved cover that cannot be shown any more leaves the preview empty, as its card shows the name.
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
    // On Play itself, Play's own click does; on another button or in a field the press is the double-click's: the
    // button lets it go unclicked, and a field that took the keyboard gives it back. Any other press only ends the wait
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
                if (element is ButtonBase or TextBox) ((UIElement)element).ReleasePointerCaptures();
            Play?.Invoke(game);
            if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) FocusFirstAction();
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
