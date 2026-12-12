using GameLauncher.Core;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;

namespace GameLauncher.App;

/// <summary>
/// The details of a game added by hand: to add one, or to edit one. The dialog closes only once the library has taken
/// what it holds; a refusal is shown at the field it is about, and the dialog stays open.
/// </summary>
public sealed partial class GameDialog : ContentDialog
{
    readonly WindowId _window; // the window the pickers open over
    readonly Func<GameDialog, ManualGameFailure?> _save;
    string? _shownCover; // the last picture the preview could show; null for none

    /// <param name="editing">The game to edit; null to add one with <paramref name="executable"/>.</param>
    /// <param name="save">Hands the dialog's details to the library, and returns its refusal if it refuses.</param>
    public GameDialog(
        WindowId window, string executable, string name, Game? editing, Func<GameDialog, ManualGameFailure?> save)
    {
        _window = window;
        _save = save;
        InitializeComponent();
        ExecutableBox.Text = executable;
        NameBox.Text = name;
        if (editing?.Manual is { } manual)
        {
            var strings = new ResourceLoader();
            Title = strings.GetString("EditGameDialog_Title");
            PrimaryButtonText = strings.GetString("EditGameDialog_Save");
            ChooseExecutableButton.Visibility = Visibility.Visible;
            ArgumentsBox.Text = manual.Arguments;
            WorkingFolderBox.Text = manual.WorkingFolder ?? "";
            // The cover it has is shown, and kept unless the player changes it. An icon is not previewed.
            ShowCover(editing.CoverIsIcon ? null : editing.Cover);
        }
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
        FrameworkElementAutomationPeer.FromElement(error)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        field.Focus(FocusState.Programmatic);
    }

    async void ChooseExecutable_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(_window);
        picker.FileTypeFilter.Add(".exe");
        if (await picker.PickSingleFileAsync() is not { } file) return;
        ExecutableBox.Text = file.Path;
        ExecutableError.Visibility = Visibility.Collapsed;
    }

    async void ChooseWorkingFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await new FolderPicker(_window).PickSingleFolderAsync() is not { } folder) return;
        WorkingFolderBox.Text = folder.Path;
        WorkingFolderError.Visibility = Visibility.Collapsed;
    }

    async void ChooseCover_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(_window);
        foreach (var type in (string[])[".png", ".jpg", ".jpeg", ".bmp", ".webp"]) picker.FileTypeFilter.Add(type);
        if (await picker.PickSingleFileAsync() is { } file) ShowCover(file.Path);
    }

    void RemoveCover_Click(object sender, RoutedEventArgs e) => ShowCover(null);

    void CoverPreview_ImageOpened(object sender, RoutedEventArgs e) => _shownCover = CoverImage;

    // A file that turns out not to be a picture is not kept as the choice, and the dialog says so. The choice goes
    // back to the picture shown before it, which, when editing, may be the cover the game has; and to none if that
    // one cannot be shown any more either.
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
        NoCoverIcon.Visibility = image is null ? Visibility.Visible : Visibility.Collapsed;
        RemoveCoverButton.IsEnabled = image is not null;
        CoverUnreadableBar.IsOpen = false;
    }
}
