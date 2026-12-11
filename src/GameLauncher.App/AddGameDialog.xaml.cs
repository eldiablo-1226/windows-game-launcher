using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace GameLauncher.App;

public sealed partial class AddGameDialog : ContentDialog
{
    readonly WindowId _window; // the window the file picker opens over

    public AddGameDialog(WindowId window, string executablePath, string suggestedName)
    {
        _window = window;
        InitializeComponent();
        PathText.Text = executablePath;
        NameBox.Text = suggestedName;
        IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(suggestedName); // TextChanged has not fired yet
    }

    public string GameName => NameBox.Text.Trim();

    /// <summary>The picture chosen as the cover; null when none is, and the icon of the game is to stand in.</summary>
    public string? CoverImage { get; private set; }

    void NameBox_TextChanged(object sender, TextChangedEventArgs e) =>
        IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(NameBox.Text);

    async void ChooseCover_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(_window);
        foreach (var type in (string[])[".png", ".jpg", ".jpeg", ".bmp", ".webp"]) picker.FileTypeFilter.Add(type);
        if (await picker.PickSingleFileAsync() is { } file) ShowCover(file.Path);
    }

    void RemoveCover_Click(object sender, RoutedEventArgs e) => ShowCover(null);

    // A file that turns out not to be a picture is not kept as the choice, and the dialog says so.
    void CoverPreview_ImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        ShowCover(null);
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
