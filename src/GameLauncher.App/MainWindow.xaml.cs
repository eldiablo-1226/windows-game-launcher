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
    Action<Game>? _afterMenu; // what the item chosen in a tile's menu does, once the menu has closed

    public LibraryViewModel ViewModel { get; }

    public MainWindow(LibraryViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Title = _strings.GetString("AppTitle/Text");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarArea);
        ViewTitle.Text = (string)LibraryItem.Content;
        // The settings take the place of the library while their item in the navigation pane is the selected one.
        // Any other item is a view of the library.
        Navigation.SelectionChanged += (_, e) =>
        {
            if (e.IsSettingsSelected) ViewModel.ShowSteamFolder();
            else if (e.SelectedItemContainer is { Tag: string view } item)
            {
                ViewModel.View = Enum.Parse<View>(view);
                ViewTitle.Text = (string)item.Content;
                SortBox.Visibility = ViewModel.View == View.Recent ? Visibility.Collapsed : Visibility.Visible;
            }
            SettingsView.Visibility = e.IsSettingsSelected ? Visibility.Visible : Visibility.Collapsed;
            LibraryView.Visibility = e.IsSettingsSelected ? Visibility.Collapsed : Visibility.Visible;
        };
        // What a search finds is shown from its start, wherever the grid was scrolled to before: at once, in the
        // same frame as the tiles. And it is shown: a search typed over the settings leads back to the view that
        // was shown before them.
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ViewModel.Search)) return;
            if (Navigation.SelectedItem == Navigation.SettingsItem)
            {
                Navigation.SelectedItem = Navigation.MenuItems.OfType<NavigationViewItem>()
                    .First(item => item.Tag as string == ViewModel.View.ToString());
            }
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

        await new GameDialog(AppWindow.Id, file.Path, Library.SuggestName(file.Path), null, dialog =>
            ViewModel.AddGame(dialog.Executable, dialog.GameName, dialog.CoverImage, dialog.Arguments, dialog.WorkingFolder))
        { XamlRoot = Content.XamlRoot }.ShowAsync();
    }

    async void Edit(Game game)
    {
        await new GameDialog(AppWindow.Id, game.Manual!.Executable, game.Name, game, dialog =>
            ViewModel.EditGame(game, dialog.Executable, dialog.GameName, dialog.CoverImage, dialog.Arguments, dialog.WorkingFolder))
        { XamlRoot = Content.XamlRoot }.ShowAsync();
        FocusSelected(); // its tile was made anew when it changed
    }

    // Removing loses the hours for good, so the question says so, and the safe answer is the one Enter and Escape give.
    async void Remove(Game game)
    {
        var question = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = string.Format(_strings.GetString("RemoveGame_Title"), game.Name),
            Content = new TextBlock { Text = _strings.GetString("RemoveGame_Message"), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = _strings.GetString("RemoveGame_Remove"),
            CloseButtonText = _strings.GetString("Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        if (await question.ShowAsync() != ContentDialogResult.Primary) return;

        if (ViewModel.RemoveGame(game)) RemoveFailedBar.IsOpen = false;
        else
        {
            RemoveFailedBar.Message = string.Format(_strings.GetString("RemoveFailed_Running"), game.Name);
            RemoveFailedBar.IsOpen = true;
        }
        FocusSelected();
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
    // The keyboard opens it too (the menu key, Shift+F10), over the focused tile.
    void Games_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (TileAt(e.OriginalSource) is not { } tile) return;
        e.Handled = true;
        var game = (Game)tile.Content;
        ViewModel.Selected = game;
        PlayItem.IsEnabled = game.Installed;
        AddFavoriteItem.Visibility = game.Favorite ? Visibility.Collapsed : Visibility.Visible;
        RemoveFavoriteItem.Visibility = game.Favorite ? Visibility.Visible : Visibility.Collapsed;
        HideItem.Visibility = game.Hidden ? Visibility.Collapsed : Visibility.Visible;
        UnhideItem.Visibility = game.Hidden ? Visibility.Visible : Visibility.Collapsed;
        ManualSeparator.Visibility = EditItem.Visibility = RemoveItem.Visibility =
            game.Manual is null ? Visibility.Collapsed : Visibility.Visible;
        var options = new FlyoutShowOptions();
        if (e.TryGetPosition(tile, out var point)) options.Position = point;
        FlyoutBase.GetAttachedFlyout(GamesGrid).ShowAt(tile, options);
    }

    void Play_Click(object sender, RoutedEventArgs e) => _afterMenu = Launch;

    void AddFavorite_Click(object sender, RoutedEventArgs e) => _afterMenu = game => Organize(() => ViewModel.SetFavorite(game, true));

    void RemoveFavorite_Click(object sender, RoutedEventArgs e) => _afterMenu = game => Organize(() => ViewModel.SetFavorite(game, false));

    void Hide_Click(object sender, RoutedEventArgs e) => _afterMenu = game => Organize(() => ViewModel.SetHidden(game, true));

    void Unhide_Click(object sender, RoutedEventArgs e) => _afterMenu = game => Organize(() => ViewModel.SetHidden(game, false));

    void Edit_Click(object sender, RoutedEventArgs e) => _afterMenu = Edit;

    void Remove_Click(object sender, RoutedEventArgs e) => _afterMenu = Remove;

    // A chosen item acts once its menu has closed, and after the menu is done giving the focus back to the tile it
    // was opened on: the focus a change sets is the last word. Launching minimizes the window, and a window
    // minimized under a flyout that is still open keeps the flyout's popup: invisible, but swallowing clicks where
    // the menu was.
    void TileMenu_Closed(object? sender, object e)
    {
        var action = _afterMenu;
        _afterMenu = null;
        if (action is not null && ViewModel.Selected is { } game) DispatcherQueue.TryEnqueue(() => action(game));
    }

    // After a change from a tile's menu the keyboard goes on from the selected tile: the game's own, made anew
    // because its record changed, or the neighbour that took its place when it left the view.
    void Organize(Action change)
    {
        change();
        FocusSelected();
    }

    void FocusSelected()
    {
        GamesGrid.UpdateLayout();
        if (ViewModel.Selected is { } game && GamesGrid.ContainerFromItem(game) is GridViewItem tile)
            tile.Focus(FocusState.Programmatic);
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
