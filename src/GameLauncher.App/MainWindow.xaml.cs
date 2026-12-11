using System.Diagnostics;
using GameLauncher.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;
using Windows.System;

namespace GameLauncher.App;

public sealed partial class MainWindow : Window
{
    readonly ResourceLoader _strings = new();
    bool _playWhenMenuCloses;

    public LibraryViewModel ViewModel { get; }

    public MainWindow(LibraryViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Title = _strings.GetString("AppTitle/Text");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarArea);
        // The settings take the place of the library while their item in the navigation pane is the selected one.
        Navigation.SelectionChanged += (_, e) =>
        {
            if (e.IsSettingsSelected) ViewModel.ShowSteamFolder();
            SettingsView.Visibility = e.IsSettingsSelected ? Visibility.Visible : Visibility.Collapsed;
            LibraryView.Visibility = e.IsSettingsSelected ? Visibility.Collapsed : Visibility.Visible;
        };
        // What a search finds is shown from its start, wherever the grid was scrolled to before: at once, in the
        // same frame as the tiles. And it is shown: a search typed over the settings leads back to the library.
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ViewModel.Search)) return;
            Navigation.SelectedItem = LibraryItem;
            ScrollerOf(GamesGrid)?.ChangeView(null, 0, null, disableAnimation: true);
        };
    }

    async void ChooseSteamFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await new FolderPicker(AppWindow.Id).PickSingleFolderAsync() is { } folder)
            await ViewModel.SetSteamFolder(folder.Path);
    }

    async void ResetSteamFolder_Click(object sender, RoutedEventArgs e) => await ViewModel.SetSteamFolder(null);

    async void AddGame_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(AppWindow.Id);
        picker.FileTypeFilter.Add(".exe");
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;

        var dialog = new AddGameDialog(AppWindow.Id, file.Path, Library.SuggestName(file.Path)) { XamlRoot = Content.XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            ViewModel.AddGame(file.Path, dialog.GameName, dialog.CoverImage);
    }

    // Ctrl+F, from anywhere in the window.
    void SearchShortcut_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
    {
        SearchBox.Focus(FocusState.Keyboard);
        e.Handled = true;
    }

    void Sort_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.Sort = (SortOrder)((ComboBox)sender).SelectedIndex;

    void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(ViewModel.LogFolder); // the player may have deleted it
        Process.Start(new ProcessStartInfo(ViewModel.LogFolder) { UseShellExecute = true })?.Dispose();
    }

    void Games_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (TileAt(e.OriginalSource)?.Content is Game game) Launch(game);
    }

    // Enter launches the selection. The preview event, so that the grid sees the key whatever the focused tile
    // does with it; a key held down launches once.
    void Games_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || e.KeyStatus.WasKeyDown || ViewModel.Selected is not { } game) return;
        e.Handled = true;
        Launch(game);
    }

    // The menu opens only over a tile and selects it first, as Explorer does: its commands act on the selection.
    void Games_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (TileAt(e.OriginalSource) is not { } tile) return;
        e.Handled = true;
        ViewModel.Selected = (Game)tile.Content;
        var options = new FlyoutShowOptions();
        if (e.TryGetPosition(tile, out var point)) options.Position = point;
        FlyoutBase.GetAttachedFlyout(GamesGrid).ShowAt(tile, options);
    }

    void Play_Click(object sender, RoutedEventArgs e) => _playWhenMenuCloses = true;

    // Play launches once its menu has closed. Launching minimizes the window, and a window minimized under a
    // flyout that is still open keeps the flyout's popup: invisible, but swallowing clicks where the menu was.
    void TileMenu_Closed(object? sender, object e)
    {
        if (!_playWhenMenuCloses) return;
        _playWhenMenuCloses = false;
        if (ViewModel.Selected is { } game) Launch(game);
    }

    void Launch(Game game)
    {
        if (ViewModel.Launch(game) is { } failure)
        {
            LaunchFailedBar.Message = string.Format(_strings.GetString($"LaunchFailed_{failure}"), game.Name);
            LaunchFailedBar.IsOpen = true;
        }
        else
        {
            LaunchFailedBar.IsOpen = false;
            (AppWindow.Presenter as OverlappedPresenter)?.Minimize();
        }
    }

    // A cover whose file is gone, or is no picture any more, would leave its card empty. The name of the game takes
    // its place, as on a tile that has no cover: it is the first thing on the card. The tile's own bindings hide
    // the name again when the tile is given another game.
    void Cover_ImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        for (var element = sender as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is Grid card && card.Children[0] is TextBlock name)
            {
                name.Visibility = Visibility.Visible;
                return;
            }
        }
    }

    // The scroller inside a list's template; null until the template has been applied.
    static ScrollViewer? ScrollerOf(DependencyObject element)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            var child = VisualTreeHelper.GetChild(element, i);
            if ((child as ScrollViewer ?? ScrollerOf(child)) is { } scroller) return scroller;
        }
        return null;
    }

    static GridViewItem? TileAt(object source)
    {
        for (var element = source as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
            if (element is GridViewItem tile) return tile;
        return null;
    }
}
