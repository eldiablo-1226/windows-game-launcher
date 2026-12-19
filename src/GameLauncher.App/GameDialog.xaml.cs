using GameLauncher.Core;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;
using Windows.System;

namespace GameLauncher.App;

/// <summary>
/// The details of a game to add by hand. The dialog closes only once the library has taken what it holds; a refusal
/// is shown at the field it is about, and the dialog stays open. A game in the library is changed on its page.
/// </summary>
public sealed partial class GameDialog : ContentDialog
{
    readonly WindowId _window; // the window the pickers open over
    readonly Func<GameDialog, ManualGameFailure?> _save;
    string? _shownCover; // the last picture the preview could show; null for none

    /// <param name="save">Hands the dialog's details to the library, and returns its refusal if it refuses.</param>
    public GameDialog(WindowId window, GameFile file, Func<GameDialog, ManualGameFailure?> save)
    {
        _window = window;
        _save = save;
        InitializeComponent();
        (ExecutableBox.Text, NameBox.Text) = (file.Executable, file.Name);
        (ArgumentsBox.Text, WorkingFolderBox.Text) = (file.Arguments, file.WorkingFolder);
        LaunchOptions.IsExpanded = file.Arguments != "" || file.WorkingFolder != "";
        // The name is a guess: the first key typed takes its place.
        Opened += (_, _) =>
        {
            NameBox.Focus(FocusState.Programmatic);
            NameBox.SelectAll();
        };
        // What unfolds, and what is said under a field there, comes below the edge of a small window: scrolled to once it has
        // its size, which is not yet when it is asked for. The size it opens with is no reason to.
        LaunchOptions.SizeChanged += (_, e) =>
        {
            if (e.PreviousSize.Height > 0 && e.NewSize.Height > e.PreviousSize.Height)
                LaunchOptions.StartBringIntoView(new() { VerticalAlignmentRatio = 1 });
        };
        _ = ShowIcon(file.Executable);
        // Enter held down counts once, as in LinkDialog: held on Cancel, it would add the game.
        PreviewKeyDown += (_, e) => e.Handled |= e.Key == VirtualKey.Enter && e.KeyStatus.WasKeyDown;
    }

    // What the tile will have for a cover until a picture is chosen. A program without an icon has none.
    async Task ShowIcon(string executable)
    {
        if (await Task.Run(() => Library.IconOf(executable)) is not { } icon) return;
        var picture = new BitmapImage();
        await picture.SetSourceAsync(new MemoryStream(icon).AsRandomAccessStream());
        IconPreview.Source = picture;
        ShowPlaceholder();
    }

    // In place of a picture: the icon, with the line that says so, or else a sign that there is nothing.
    void ShowPlaceholder()
    {
        var icon = CoverImage is null && IconPreview.Source is not null;
        IconPreview.Visibility = IconHint.Visibility = icon ? Visibility.Visible : Visibility.Collapsed;
        NoCoverIcon.Visibility = CoverImage is null && !icon ? Visibility.Visible : Visibility.Collapsed;
    }

    public string Executable => ExecutableBox.Text;

    public string GameName => NameBox.Text;

    public string Arguments => ArgumentsBox.Text;

    /// <summary>The folder the player typed or chose; empty for the folder of the executable.</summary>
    public string WorkingFolder => WorkingFolderBox.Text;

    /// <summary>The picture chosen as the cover; null when none is, and the icon of the game is to stand in.</summary>
    public string? CoverImage { get; private set; }

    void Dialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        foreach (var shown in (TextBlock[])[NameError, ExecutableError, WorkingFolderError])
            shown.Visibility = Visibility.Collapsed;
        if (_save(this) is not { } failure) return;

        args.Cancel = true;
        var (field, error) = failure switch
        {
            ManualGameFailure.NameMissing => (NameBox, NameError),
            ManualGameFailure.WorkingFolderNotFound => (WorkingFolderBox, WorkingFolderError),
            _ => (ExecutableBox, ExecutableError),
        };
        error.Text = new ResourceLoader().GetString($"GameFailure_{failure}");
        error.Visibility = Visibility.Visible;
        if (field == WorkingFolderBox && !LaunchOptions.IsExpanded)
        {
            LaunchOptions.IsExpanded = true;
            UpdateLayout(); // it takes no keyboard until it is there
        }
        FrameworkElementAutomationPeer.FromElement(error)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        field.Focus(FocusState.Programmatic);
    }

    async void ChooseWorkingFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await new FolderPicker(_window).PickSingleFolderAsync() is not { } folder) return;
        WorkingFolderBox.Text = folder.Path;
        WorkingFolderError.Visibility = Visibility.Collapsed;
    }

    /// <summary>The kinds of picture offered as a cover, here and on a game's page.</summary>
    internal static readonly string[] CoverTypes = [".png", ".jpg", ".jpeg", ".bmp", ".webp"];

    async void ChooseCover_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(_window);
        foreach (var type in CoverTypes) picker.FileTypeFilter.Add(type);
        if (await picker.PickSingleFileAsync() is { } file) ShowCover(file.Path);
    }

    void RemoveCover_Click(object sender, RoutedEventArgs e)
    {
        ChooseCoverButton.Focus(FocusState.Programmatic); // this button goes with the picture
        ShowCover(null);
    }

    void CoverPreview_ImageOpened(object sender, RoutedEventArgs e) => _shownCover = CoverImage;

    // A file that turns out not to be a picture is not kept as the choice, and the dialog says so. The choice goes
    // back to the picture shown before it.
    void CoverPreview_ImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        var before = _shownCover;
        _shownCover = null;
        ShowCover(before);
        CoverUnreadableBar.IsOpen = true;
    }

    void ShowCover(string? image)
    {
        CoverImage = image;
        CoverPreview.Source = image is null ? null : LibraryViewModel.Picture(image, 150);
        RemoveCoverButton.Visibility = image is null ? Visibility.Collapsed : Visibility.Visible;
        CoverUnreadableBar.IsOpen = false;
        ShowPlaceholder();
    }
}
