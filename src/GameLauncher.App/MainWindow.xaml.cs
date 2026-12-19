using System.Diagnostics;
using System.Runtime.InteropServices;
using GameLauncher.Core;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.System;

namespace GameLauncher.App;

public sealed partial class MainWindow : Window
{
    readonly ResourceLoader _strings = new();
    Action? _afterMenu; // what the item chosen in a menu does, once the menu has closed
    bool _minimizedForGame; // the window went down for a game, and the keyboard is to be back on its tile
    (InfoBar Bar, long Game, Func<Game, bool> Holds)? _answered; // the bar that says what is so of a game for now (Answer)
    PointerPoint? _press; // the latest press on the grid: the first of a double-click, when it opens a page
    bool _dropping; // what was dropped is being added: one dialog at a time
    double _gridOffset; // where the grid was scrolled to when a game's page took its place

    public LibraryViewModel ViewModel { get; }

    public MainWindow(LibraryViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Motion.Watch(Content);
        Title = _strings.GetString("AppTitle/Text");
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "GameLauncher.ico")); // the taskbar's and Alt+Tab's
        ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall; // the window's buttons as high as the bar
        SetTitleBar(TitleBarArea);
        SpaceBars(Bars);
        UndoBar.Translation = new(0, 0, 32); // as high over the tiles as its shadow says
        ShowSort();
        // The settings take the place of the library while their item in the rail is the selected one. Any other
        // item is a view of the library. The one that takes the other's place rises into it. A game's page gives way
        // to either.
        Navigation.SelectionChanged += (_, e) =>
        {
            var settings = ReferenceEquals(e.SelectedItemContainer, SettingsNavItem);
            EndChoosing();
            ViewModel.Close();
            if (settings != (SettingsView.Visibility == Visibility.Visible))
                Motion.Enter(settings ? SettingsView : LibraryView);
            if (settings)
            {
                ViewModel.ShowSteamFolder();
                ShowKeys();
            }
            else if (e.SelectedItemContainer is { Tag: string view })
            {
                ViewModel.View = Enum.Parse<View>(view);
                ViewTitle.Text = _strings.GetString($"ViewTitle_{view}");
                SortButton.Visibility = ViewModel.View == View.Recent ? Visibility.Collapsed : Visibility.Visible;
                AnnounceView();
            }
            SettingsView.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
            LibraryView.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        };
        // What a search finds is shown from its start, wherever the grid was scrolled to before: at once, in the
        // same frame as the tiles. And it is shown: a search typed over the settings or a game's page leads back to
        // the view that was shown before them. The count is said aloud while the keyboard stays in the box, as is the
        // count after the not-installed switch and after a genre is chosen.
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModel.Games)) Motion.ListLoaded();
            if (e.PropertyName == nameof(ViewModel.ShowNotInstalled)) AnnounceView();
            // What a refresh makes of the count, if only that it has not changed.
            if (e.PropertyName == nameof(ViewModel.CountText) && ViewModel.RefreshCommand.IsRunning) AnnounceView();
            if (e.PropertyName == nameof(ViewModel.Sort)) ShowSort();
            if (e.PropertyName == nameof(ViewModel.Genre)) ShowGenre();
            if (e.PropertyName == nameof(ViewModel.Opened)) ShowGame(ViewModel.Opened);
            if (e.PropertyName != nameof(ViewModel.Search)) return;
            ViewModel.Close();
            if (ReferenceEquals(Navigation.SelectedItem, SettingsNavItem))
            {
                Navigation.SelectedItem = Navigation.MenuItems.Concat(Navigation.FooterMenuItems).OfType<NavigationViewItem>()
                    .First(item => item.Tag as string == ViewModel.View.ToString());
            }
            ScrollerOf(GamesGrid)?.ChangeView(null, 0, null, disableAnimation: true);
            AnnounceView();
        };
        // Back from being minimized by a launch, the keyboard goes on from the game's tile, and not from the pane's
        // button, where the framework would put it. So it does when the game ends and its tile is made anew with the
        // new time, and when anything else the library announces remakes the tile the keyboard is on. That a game has not
        // opened was shown while no one was there to hear it: it is said now. Back from Steam, where a game was to be
        // installed, the library looks whether it is.
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) return;
            ViewModel.LookForInstalled();
            if (!_minimizedForGame) return;
            _minimizedForGame = false;
            SynchronizationContext.Current!.Post(_ =>
            {
                FocusSelected();
                if (ViewModel.GamesLate) Announce(ViewModel.LateGames);
            }, null);
        };
        ViewModel.AroundLibraryChange = show =>
        {
            var tile = FocusedTile();
            var at = tile?.Content as Game;
            show();
            if (tile is not null) FocusGame(ViewModel.Choosing ? at : ViewModel.Selected);
            // What is so of a game for now is said for as long as it is.
            if (_answered is var (bar, id, holds)
                && !ViewModel.Games.Append(ViewModel.Opened).Any(game => game?.Id == id && holds(game)))
            {
                bar.IsOpen = false;
                _answered = null;
            }
        };
        ViewModel.Relisted += Rechoose;
        // Escape ends the choosing of several games, from the tiles and from their commands.
        LibraryView.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape || !ViewModel.Choosing) return;
            e.Handled = true;
            EndChoosing();
            FocusSelected();
        };
        // A field still being typed in when the window closes is saved, as Back saves it: before the library closes,
        // whose handler the application adds after this one.
        Closed += (_, _) => GameView?.SaveFields();
        // A press on the grid is heard handled or not: a tile marks it handled, for its selection.
        GamesGrid.AddHandler(UIElement.PointerPressedEvent,
            new PointerEventHandler((_, e) => _press = e.GetCurrentPoint(null)), handledEventsToo: true);
        // Enter still held down in the search box does not press the link it has led to.
        WaysOutList.PreviewKeyDown += (_, e) => e.Handled |= e.Key == VirtualKey.Enter && e.KeyStatus.WasKeyDown;
        // The mouse's back button leads back from a game's page wherever the pointer is in the window: once the press
        // is done, for the pane's scroller takes the keyboard on a press over it.
        Content.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (e.GetCurrentPoint(null).Properties.IsXButton1Pressed && ViewModel.Opened is not null)
            {
                e.Handled = true;
                SynchronizationContext.Current!.Post(_ => GoBack(), null);
            }
        }), handledEventsToo: true);
        // The keyboard starts in the library, where arrows and Enter work, rather than in the title bar.
        ((FrameworkElement)Content).Loaded += (_, _) =>
        {
            KeepMinimumSize();
            Content.XamlRoot.Changed += (_, _) =>
            {
                KeepMinimumSize();
                UpdateTitleBar();
            };
            Navigation.SelectedItem = LibraryItem; // not in markup: see the rail in MainWindow.xaml
            FocusSelected();
            StartOnlineAfterFirstFrame();
        };
        // What is known of a key is said aloud as it changes, the keyboard staying where it is. XAML leaves raising a
        // live region's event to the app.
        foreach (var line in new[] { SteamGridDbKeyState, RawgKeyState })
        {
            line.RegisterPropertyChangedCallback(TextBlock.TextProperty, (element, _) =>
                (FrameworkElementAutomationPeer.FromElement((UIElement)element)
                    ?? FrameworkElementAutomationPeer.CreatePeerForElement((UIElement)element))
                .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
        }
    }

    // The online sources start asking once the window has shown its first frame, and not before (R8): on the second
    // tick of the composition target, the one that hands the first frame over, where the benchmark measures its first
    // frame. Never from the application's start, which runs before the window is even activated.
    void StartOnlineAfterFirstFrame()
    {
        var ticks = 0;
        void Rendering(object? sender, object e)
        {
            if (++ticks < 2) return;
            CompositionTarget.Rendering -= Rendering;
            ViewModel.StartOnline();
        }
        CompositionTarget.Rendering += Rendering;
    }

    // The title bar drags the window everywhere but over what it holds that takes the pointer: Back, the menu button,
    // the search and its button, given to Windows in pixels of the screen. Asked again whenever one of them moves,
    // appears or goes (each appearing one, or the bar's start, changes size) and when the scale changes. The search
    // stays centred on the window, clear of the bar's start on the left and of the window's buttons on the right.
    void UpdateTitleBar()
    {
        if (Content.XamlRoot is not { } root) return;
        var scale = root.RasterizationScale;
        var right = AppWindow.TitleBar.RightInset / scale;
        var side = Math.Max(TitleStart.ActualWidth, right) + 16;
        SearchBox.Margin = new(side, 0, side, 0);
        SearchButton.Margin = new(0, 2, right + 2, 2);
        var regions = new FrameworkElement[] { BackButton, PaneButton, SearchBox, SearchButton }
            .Where(element => element.Visibility == Visibility.Visible)
            .Select(element =>
            {
                var r = element.TransformToVisual(null).TransformBounds(new(0, 0, element.ActualWidth, element.ActualHeight));
                return new Windows.Graphics.RectInt32((int)(r.X * scale), (int)(r.Y * scale),
                    (int)Math.Ceiling(r.Width * scale), (int)Math.Ceiling(r.Height * scale));
            })
            .ToArray();
        InputNonClientPointerSource.GetForWindowId(AppWindow.Id).SetRegionRects(NonClientRegionKind.Passthrough, regions);
    }

    void TitleBar_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateTitleBar();

    // Back, enabled while a game's page is shown. In a wide window it is there only then; in a narrow one always.
    void UpdateBack()
    {
        var shown = ViewModel.Opened is not null;
        BackButton.IsEnabled = shown;
        BackButton.Visibility = shown || Navigation.DisplayMode == NavigationViewDisplayMode.Minimal
            ? Visibility.Visible : Visibility.Collapsed;
    }

    void BackButton_Click(object sender, RoutedEventArgs e) => GoBack();

    void PaneButton_Click(object sender, RoutedEventArgs e) => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    void SearchButton_Click(object sender, RoutedEventArgs e) => FocusSearch();

    // The search, unfolded first in a narrow window, where it is folded behind its button.
    void FocusSearch()
    {
        if (SearchBox.Visibility != Visibility.Visible)
        {
            ShowSearch(unfolded: true);
            SearchBox.UpdateLayout();
        }
        SearchBox.Focus(FocusState.Keyboard);
    }

    // In a narrow window, where the rail folds behind the menu button, the search folds behind its own button. The
    // button, or Ctrl+F, unfolds it until the keyboard leaves it; the name gives it room meanwhile. The rail's display
    // mode says when the window is narrow: an AdaptiveTrigger on the window's root did not apply in a narrow window.
    void ShowSearch(bool unfolded)
    {
        var narrow = Navigation.DisplayMode == NavigationViewDisplayMode.Minimal;
        SearchBox.Visibility = !narrow || unfolded ? Visibility.Visible : Visibility.Collapsed;
        SearchButton.Visibility = narrow && !unfolded ? Visibility.Visible : Visibility.Collapsed;
        AppTitle.Visibility = narrow && unfolded ? Visibility.Collapsed : Visibility.Visible;
    }

    bool SearchHasFocus()
    {
        if (Content.XamlRoot is not { } root) return false;
        for (var element = FocusManager.GetFocusedElement(root) as DependencyObject; element is not null;
             element = VisualTreeHelper.GetParent(element))
            if (ReferenceEquals(element, SearchBox)) return true;
        return false;
    }

    // The search folds again once the keyboard has left it: after the move, for the box hands it between its own parts.
    void SearchBox_LostFocus(object sender, RoutedEventArgs e) =>
        DispatcherQueue.TryEnqueue(() => ShowSearch(SearchHasFocus()));

    // The smallest window that still shows the title with its count, the commands and a row of tiles. The presenter
    // counts in pixels of the screen, so the size follows the scale of the display the window is on.
    void KeepMinimumSize()
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter || Content.XamlRoot is not { } root) return;
        presenter.PreferredMinimumWidth = (int)(500 * root.RasterizationScale);
        presenter.PreferredMinimumHeight = (int)(500 * root.RasterizationScale);
    }

    // In a narrow window the rail folds behind the menu button in the title bar, Back stays beside it, and the search
    // folds behind its button.
    void Navigation_DisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs e)
    {
        var narrow = e.DisplayMode == NavigationViewDisplayMode.Minimal;
        PaneButton.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        Microsoft.UI.Xaml.Controls.Grid.SetRow(CountLine, narrow ? 1 : 0);
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(CountLine, narrow ? 0 : 1);
        CountLine.Margin = new(0, 0, 0, narrow ? 0 : 5);
        UpdateBack();
        ShowSearch(SearchHasFocus());
    }

    // The game's page, in place of the library, made the first time a game is opened (Page): a page in the tree from
    // the start, if only collapsed, made every start's first frame wait for it (about 10 ms with 5,000 games).
    GamePage GameView = null!;

    GamePage Page()
    {
        if (GameView is not null) return GameView;
        var page = GameView = new GamePage(ViewModel)
        {
            Visibility = Visibility.Collapsed,
            // Alt+Left leads back, from anywhere in the window, as the title bar's Back button does; no tooltip of
            // the page says so.
            KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden,
        };
        var back = new KeyboardAccelerator { Modifiers = VirtualKeyModifiers.Menu, Key = VirtualKey.Left };
        back.Invoked += Back_Invoked;
        page.KeyboardAccelerators.Add(back);
        var rename = new KeyboardAccelerator { Key = VirtualKey.F2 };
        rename.Invoked += (_, e) =>
        {
            e.Handled = true;
            if (ViewModel.Opened is { Manual: not null }) page.Rename();
        };
        page.KeyboardAccelerators.Add(rename);
        Views.Children.Add(page);
        page.Play += Launch;
        page.SaveDetails = SaveDetails;
        page.Hero = ViewModel.HeroOf;
        page.Info = ViewModel.InfoOf;
        page.Description = ViewModel.DescriptionOf;
        page.SearchRawg = ViewModel.SearchRawg;
        page.Link = ViewModel.Link;
        page.Unlink = ViewModel.Unlink;
        page.RefreshData = ViewModel.RefreshData;
        ViewModel.OnlineDataChanged += games =>
        {
            if (ViewModel.Opened is { } opened && games.Contains(opened.Id)) page.AskAgain();
        };
        // Alt+Left in a field of the page leads back too: a field with text in it would take it as Left, and the
        // accelerator would never hear it.
        page.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Left || !e.KeyStatus.IsMenuKeyDown || e.OriginalSource is not TextBox) return;
            e.Handled = true;
            GoBack();
        };
        // Esc leads back as well, unless a field of the page has something to put back with it (GamePage's Row_KeyDown).
        page.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape) return;
            e.Handled = true;
            GoBack();
        };
        page.FavoriteButton.Click += PageFavorite_Click;
        page.HideButton.Click += PageHide_Click;
        page.RemoveButton.Click += PageRemove_Click;
        page.LaunchFailedBar.Closed += Bar_Closed;
        page.LateGamesBar.Closed += Bar_Closed;
        page.LateGamesButton.Click += OpenSteam_Click;
        page.RemoveFailedBar.Closed += Bar_Closed;
        page.DataFailedBar.Closed += Bar_Closed;
        page.OnlineFailedBar.Closed += Bar_Closed;
        page.OnlineLogLink.Click += OpenLogFolder_Click;
        page.DataLogLink.Click += OpenLogFolder_Click;
        return page;
    }

    // The count of the view, or why it is empty, said by a screen reader without moving the keyboard: the latest
    // only, while the player is still typing.
    void AnnounceView() => Announce(
        ViewModel.Empty && !ViewModel.LibraryEmpty && ViewModel.EmptyText != "" ? ViewModel.EmptyText : ViewModel.CountText);

    // What a view emptied by the player's own change says, said aloud too: the keyboard has moved away from it.
    void AnnounceIfEmpty()
    {
        if (ViewModel.Empty)
            Announce(ViewModel.LibraryEmpty ? _strings.GetString("EmptyLibraryTitle/Text") : ViewModel.EmptyText);
    }

    void Announce(string text)
    {
        if (text == "") return;
        (FrameworkElementAutomationPeer.FromElement(CountBlock) ?? FrameworkElementAutomationPeer.CreatePeerForElement(CountBlock))
            .RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent,
                text, "GameLauncher.View");
    }

    async void ChooseSteamFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await new FolderPicker(AppWindow.Id).PickSingleFolderAsync() is { } folder)
            await ViewModel.SetSteamFolder(folder.Path);
    }

    async void ResetSteamFolder_Click(object sender, RoutedEventArgs e) => await ViewModel.SetSteamFolder(null);

    async void ShowKeys() => await ViewModel.ShowKeys();

    // A key leaves its field as it is saved: a saved key is never shown again. Its field then says that one is saved.
    async void SaveSteamGridDbKey_Click(object sender, RoutedEventArgs e)
    {
        var key = SteamGridDbKeyBox.Password;
        SteamGridDbKeyBox.Password = "";
        await ViewModel.SaveKeyAsync(OnlineSource.SteamGridDb, key);
    }

    async void RemoveSteamGridDbKey_Click(object sender, RoutedEventArgs e)
    {
        SteamGridDbKeyBox.Password = "";
        await ViewModel.RemoveKeyAsync(OnlineSource.SteamGridDb);
    }

    async void SaveRawgKey_Click(object sender, RoutedEventArgs e)
    {
        var key = RawgKeyBox.Password;
        RawgKeyBox.Password = "";
        await ViewModel.SaveKeyAsync(OnlineSource.Rawg, key);
    }

    async void RemoveRawgKey_Click(object sender, RoutedEventArgs e)
    {
        RawgKeyBox.Password = "";
        await ViewModel.RemoveKeyAsync(OnlineSource.Rawg);
    }

    async void AddGame_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(AppWindow.Id);
        picker.FileTypeFilter.Add(".exe");
        var file = await picker.PickSingleFileAsync();
        if (file is not null && await AddGame(new(file.Path, Library.SuggestName(file.Path))) is { } added) ShowPage(added);
    }

    // Programs and shortcuts dragged here from the desktop or a folder: each is a game to add, asked about in turn.
    // What they are is told only once they are dropped, for reading them takes the disk.
    void Library_DragOver(object sender, DragEventArgs e)
    {
        if (_dropping || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Copy; // never Move: the file stays where it is
        e.DragUIOverride.Caption = _strings.GetString("AddGameButton/Label");
    }

    async void Library_Drop(object sender, DragEventArgs e)
    {
        if (_dropping || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        _dropping = true;
        try
        {
            // What is typed next goes to the dialog, and not to the program dragged from. Activate leaves the window behind.
            App.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
            AddFailedBar.IsOpen = false;
            // The program dragged from waits until the files are read off the drag, and no longer: not for the dialogs.
            var reading = e.GetDeferral();
            IReadOnlyList<IStorageItem> items;
            try
            {
                items = await e.DataView.GetStorageItemsAsync();
            }
            catch (Exception failure) when (failure is COMException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                return; // gone since it was dragged, or not a file after all: nothing to add, and nothing to name
            }
            finally
            {
                reading.Complete();
            }
            await AddDropped(items);
        }
        finally
        {
            _dropping = false;
        }
    }

    async Task AddDropped(IReadOnlyList<IStorageItem> items)
    {
        var refused = new List<string>();
        Game? added = null;
        foreach (var item in items)
        {
            var (file, failure) = await Task.Run(() => GameFile.Read(item.Path));
            if (file is not null) added = await AddGame(file) ?? added;
            else refused.Add(string.Format(_strings.GetString($"AddFailed_{failure}"), Path.GetFileNameWithoutExtension(item.Name)));
        }
        if (refused.Count == 0)
        {
            if (added is not null) ShowPage(added); // the last of them
            return;
        }
        // What was refused is said in the library, and so it stays there.
        if (added is not null) ShowSelected();
        AddFailedBar.Message = string.Join("\n", refused);
        AddFailedBar.IsOpen = true;
    }

    // Asks about a game to add. The game, once it is in the library.
    async Task<Game?> AddGame(GameFile file)
    {
        Game? added = null;
        await Ask(new GameDialog(AppWindow.Id, file, dialog =>
        {
            (added, var failure) = ViewModel.AddGame(
                dialog.Executable, dialog.GameName, dialog.CoverImage, dialog.Arguments, dialog.WorkingFolder);
            return failure;
        })
        { XamlRoot = Content.XamlRoot });
        return added;
    }

    // The page of a game opened by no press on its tile, which the view may not have, under a search or in a genre: of one
    // just added, and of one that did not start. It has Play and whatever there still is to put right.
    void ShowPage(Game game)
    {
        EndChoosing();
        _gridOffset = ScrollerOf(GamesGrid)?.VerticalOffset ?? 0;
        Page().Open(game, press: null);
        ViewModel.Open(game);
        GameView.FocusPlay();
    }

    // The tile of the selected game, with the keyboard on it. It is brought into view first, the least way: one far down
    // the grid has not been made yet.
    void ShowSelected()
    {
        if (ViewModel.Selected is { } game)
        {
            GamesGrid.UpdateLayout();
            GamesGrid.ScrollIntoView(game);
            GamesGrid.UpdateLayout();
        }
        FocusSelected();
    }

    // The games that a refresh found gone, among all the games there are.
    void ShowGone_Click(object sender, RoutedEventArgs e)
    {
        EndChoosing();
        Navigation.SelectedItem = LibraryItem;
        ViewModel.ShowGone();
        ShowSelected();
    }

    // A detail changed on a game's page goes to the library with the game's other details as they are saved; the page
    // follows the game the library returns. A bar that named the game as it was goes.
    ManualGameFailure? SaveDetails(Game game, Game wanted)
    {
        var manual = wanted.Manual!;
        var failure = ViewModel.EditGame(game, manual.Executable, wanted.Name, wanted.CoverIsIcon ? null : wanted.Cover,
            manual.Arguments, manual.WorkingFolder ?? "");
        if (failure is null) CloseBarsAbout(game);
        return failure;
    }

    // Removing loses the hours for good, so the question says so, and the safe answer is the one Enter and Escape give.
    // From a game's page, a game removed takes its page with it, back to the grid; one that is running stays, and its
    // page says why.
    async void Remove(Game game)
    {
        var question = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Language = ((FrameworkElement)Content).Language, // a dialog is not inside the window's content
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = string.Format(_strings.GetString("RemoveGame_Title"), game.Name),
            Content = new TextBlock { Text = _strings.GetString("RemoveGame_Message"), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = _strings.GetString("RemoveGame_Remove"),
            CloseButtonText = _strings.GetString("Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        if (await Ask(question) != ContentDialogResult.Primary) return;

        var onPage = ViewModel.Opened is not null; // Back may have been pressed while the question was asked
        var removed = ViewModel.RemoveGame(game);
        if (removed) CloseBarsAbout(game);
        else Open(onPage ? GameView.RemoveFailedBar : RemoveFailedBar, game,
            string.Format(_strings.GetString("RemoveFailed_Running"), game.Name));
        if (onPage && removed) BackToGrid(game);
        else if (!onPage) FocusSelected();
        AnnounceIfEmpty();
    }

    // Shows a dialog. For a screen reader it is in a window, a popup that WinUI gives the dialog's title for a name but
    // not its language: that is told here, once the dialog is in the popup and before the keyboard is.
    internal static async Task<ContentDialogResult> Ask(ContentDialog dialog)
    {
        dialog.Loading += (_, _) =>
        {
            if (dialog.Parent is Popup popup) popup.Language = dialog.Language;
        };
        return await dialog.ShowAsync();
    }

    // A bar about a game is opened anew each time, even over itself, so that a screen reader tells it again.
    static void Open(InfoBar bar, Game? game, string message)
    {
        bar.IsOpen = false;
        bar.Message = message;
        bar.Tag = game?.Id;
        bar.IsOpen = true;
    }

    // A closed bar leaves nothing behind: the space after a bar is its own, and there only while it is open. A panel's
    // spacing would be there for the closed ones too.
    internal static void SpaceBars(Panel bars)
    {
        foreach (var bar in bars.Children.OfType<InfoBar>())
        {
            void Space() => bar.Margin = new(0, 0, 0, bar.IsOpen ? 4 : 0);
            bar.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (_, _) => Space());
            Space();
        }
    }

    // A bar that names a game does not outlive the game as it was: once the player changes or removes it, the bar
    // goes, rather than name it by an old name or speak of a game that is gone.
    void CloseBarsAbout(Game game)
    {
        foreach (var bar in new[] { LaunchFailedBar, RemoveFailedBar, GameView?.LaunchFailedBar, GameView?.RemoveFailedBar })
            if (bar?.Tag is long id && id == game.Id) bar.IsOpen = false;
    }

    // A bar closed with its own button had the keyboard: it goes back to the grid.
    void Bar_Closed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        if (args.Reason == InfoBarCloseReason.CloseButton) FocusSelected();
    }

    // Ctrl+F, from anywhere in the window.
    void SearchShortcut_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
    {
        FocusSearch();
        e.Handled = true;
    }

    // Enter in the search box: the keyboard goes to what was found, or, with nothing found, to the first link out of the
    // empty view. A pane that lies over the content folds away.
    void Search_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (Navigation.DisplayMode != NavigationViewDisplayMode.Expanded) Navigation.IsPaneOpen = false;
        if (ViewModel.Games.Count > 0)
        {
            FocusFound();
            return;
        }
        WaysOutList.UpdateLayout(); // the links of what was typed a moment ago
        (FocusManager.FindFirstFocusableElement(WaysOutList) as Control)?.Focus(FocusState.Programmatic);
    }

    // Escape clears the search; in an empty box it leads back to the games. Before the box has the key: it keeps Escape to
    // itself, for the list of suggestions, which it has not.
    void SearchBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape) return;
        e.Handled = true;
        if (ViewModel.Search != "") ViewModel.Search = "";
        else FocusSelected();
    }

    // A link out of an empty view: what stood between it and the games goes, the view by its item in the rail.
    void WayOut_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is WiderLook look)
        {
            (ViewModel.Genre, ViewModel.ShowNotInstalled) = (look.Genre, look.IncludeNotInstalled);
            if (look.View != ViewModel.View) Navigation.SelectedItem = LibraryItem;
        }
        else ViewModel.Search = "";
        FocusFound();
    }

    // Beside the count: every game of the view again, from the top. The link goes with what it has cleared, and the
    // keyboard from it to the games.
    void ClearFilter_Click(object sender, RoutedEventArgs e)
    {
        (ViewModel.Search, ViewModel.Genre) = ("", null);
        ViewModel.Selected = ViewModel.Games.FirstOrDefault();
        FocusSelected();
    }

    // The keyboard goes to the games found: to the selected one if it is among them, or else to the first.
    void FocusFound()
    {
        if (!ViewModel.Choosing) ViewModel.Selected ??= ViewModel.Games.FirstOrDefault();
        FocusSelected();
    }

    // A letter typed anywhere in the library begins a search: the quickest way to one game of thousands. Space is not for
    // that: it opens a tile, or presses a button.
    void Library_CharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
    {
        if (LibraryView.Visibility == Visibility.Collapsed || char.IsControl(e.Character) || char.IsWhiteSpace(e.Character)) return;
        e.Handled = true;
        ViewModel.Search = e.Character.ToString();
        FocusSearch();
    }

    // The order in force has the check mark: it may be one from the last run.
    void SortMenu_Opening(object? sender, object e)
    {
        foreach (var item in ((MenuFlyout)sender!).Items.Cast<RadioMenuFlyoutItem>())
            item.IsChecked = (string)item.Tag == ViewModel.Sort.ToString();
    }

    void Sort_Click(object sender, RoutedEventArgs e)
    {
        var order = Enum.Parse<SortOrder>((string)((FrameworkElement)sender).Tag);
        _afterMenu = () => ShowAnew(() => ViewModel.Sort = order);
    }

    // Another order, or another genre, once its menu has closed and given the keyboard back: to a tile, most often, for a
    // press of the mouse on the button leaves it there. The grid starts from its top then, and the keyboard with it: a grid
    // whose tile has the keyboard stays where it was, and left to itself gives the keyboard to a tile out of sight.
    void ShowAnew(Action change)
    {
        var (games, onTile) = (ViewModel.Games, FocusManager.GetFocusedElement(Content.XamlRoot) is GridViewItem);
        change();
        if (!onTile || ViewModel.Games == games) return; // the same order chosen again changes nothing
        ViewModel.Selected = ViewModel.Games.FirstOrDefault();
        ScrollerOf(GamesGrid)?.ChangeView(null, 0, null, disableAnimation: true);
        FocusSelected();
    }

    // The button says which order the games are in, as its menu has it.
    void ShowSort()
    {
        var order = _strings.GetString($"SortBy{ViewModel.Sort}/Text");
        Relabel(SortButton, string.Format(_strings.GetString("SortButton_Chosen"), char.ToLower(order[0]) + order[1..]));
    }

    // The switch as it is now, for a link may have turned it; then every genre there is now, after the item for all of
    // them, whose tag is null.
    void FilterMenu_Opening(object? sender, object e)
    {
        var menu = (MenuFlyout)sender!;
        NotInstalledItem.IsChecked = ViewModel.ShowNotInstalled;
        while (menu.Items.Count > 1) menu.Items.RemoveAt(1);
        if (ViewModel.Genres.Count == 0) return;
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(null, _strings.GetString("GenreAll"));
        foreach (var genre in ViewModel.Genres) Add(genre.Id, genre.Name);

        void Add(long? id, string name)
        {
            // In its group before it is checked: that unchecks the item of the group that was.
            var item = new RadioMenuFlyoutItem { Text = name, Tag = id, GroupName = "Genre", IsChecked = id == ViewModel.Genre };
            item.Click += Genre_Click;
            menu.Items.Add(item);
        }
    }

    // A genre that has gone since the menu opened filters nothing.
    void Genre_Click(object sender, RoutedEventArgs e)
    {
        var chosen = (long?)((FrameworkElement)sender).Tag;
        _afterMenu = () => ShowAnew(
            () => ViewModel.Genre = ViewModel.Genres.FirstOrDefault(genre => genre.Id == chosen)?.Id);
    }

    void NotInstalled_Click(object sender, RoutedEventArgs e)
    {
        var shown = NotInstalledItem.IsChecked;
        _afterMenu = () => ViewModel.KeepShowNotInstalled(shown);
    }

    // The button says which genre the grid is filtered by, and has the accent's colour while there is one. A genre can go
    // by itself: while the menu is open, whose check mark then moves to the item for all of them, or while another page is
    // shown, and nothing is said of a grid that is not there. A style of null would not be the look it had at first: it
    // turns Windows 11's own style off as well, and an older one, with an arrow after the label, is left.
    void ShowGenre()
    {
        var chosen = ViewModel.ChosenGenre;
        FilterButton.Style = (Style)(chosen is null ? Application.Current.Resources["DefaultAppBarButtonStyle"]
            : Commands.Resources["InForceButtonStyle"]);
        Relabel(FilterButton, chosen is null ? _strings.GetString("FilterButton/Label")
            : string.Format(_strings.GetString("FilterButton_Chosen"), chosen));
        if (chosen is null && ((MenuFlyout)FilterButton.Flyout).Items.OfType<RadioMenuFlyoutItem>().FirstOrDefault() is { } all)
            all.IsChecked = true;
        if (LibraryView.Visibility == Visibility.Visible) AnnounceView();
    }

    // A long label drives buttons into the bar's overflow, and the bar takes them back when it is given more room, but not
    // for a shorter label: so it is given all the room there is, and then its own again.
    void Relabel(AppBarButton button, string label)
    {
        button.Label = label;
        if (!Commands.IsLoaded) return;
        Commands.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        Commands.InvalidateMeasure();
    }

    // Steam was not found where the launcher looked: the way to the setting, with the keyboard on its button.
    void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        Navigation.SelectedItem = SettingsNavItem;
        SettingsView.UpdateLayout();
        ChooseSteamFolderButton.Focus(FocusState.Programmatic);
    }

    void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(ViewModel.LogFolder); // the player may have deleted it
        Process.Start(new ProcessStartInfo(ViewModel.LogFolder) { UseShellExecute = true })?.Dispose();
    }

    // Each tile answers the pointer, and rises into place when its list has just loaded; one that is used again for
    // another game starts at rest, with no shimmer left of the game before.
    void Games_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is not GridViewItem tile) return;
        if (args.InRecycleQueue)
        {
            Motion.Settle(tile);
            Motion.Shimmer(tile, false);
            return;
        }
        Motion.Track(tile);
        Motion.Present(tile, (Game)args.Item);
        Mark(tile, (Game)args.Item);
        Motion.Arrive(tile);
        if (ToolTipService.GetToolTip(tile) is not null) return;
        // Heard before the tooltip hears them: it looks whether it has anything to say.
        tile.PointerEntered += TellName;
        tile.GotFocus += TellName;
        ToolTipService.SetToolTip(tile, new ToolTip());
    }

    // A name that does not fit on its tile is told whole in a tooltip under the pointer; for the keyboard the tile shows it
    // whole itself (Motion.Ring). Looked at as they come, not bound: what is bound is made anew for every tile that
    // scrolls into view.
    static void TellName(object sender, RoutedEventArgs e)
    {
        var tile = (GridViewItem)sender;
        var tip = (ToolTip)ToolTipService.GetToolTip(tile);
        var name = (tile.ContentTemplateRoot as FrameworkElement)?.FindName("NameOnTile") as TextBlock;
        (tip.Content, tip.IsEnabled) = (name?.Text, name is { IsTextTrimmed: true, TextWrapping: TextWrapping.NoWrap });
    }

    void Games_SizeChanged(object sender, SizeChangedEventArgs e) => FitTiles();

    // As many tiles to a row as there is room for at no less than 136 wide, three of them in the smallest window, and each
    // as wide as fills the row: nothing is left empty at its end. A cover is half as high again as it is wide. In whole
    // pixels of the screen, and half a unit short of the row, so that no rounding takes the last tile of it into the next.
    void FitTiles()
    {
        const double margins = 12; // 4 round the cover, and 4 after it, the tile's own
        if (GamesGrid.ItemsPanelRoot is not ItemsWrapGrid panel || Content.XamlRoot is not { RasterizationScale: var scale }) return;
        var row = GamesGrid.ActualWidth - GamesGrid.Padding.Left - GamesGrid.Padding.Right - 0.5;
        var cover = Math.Floor(row / Math.Max(1, Math.Floor(row / (136 + margins))) * scale) / scale - margins;
        if (cover <= 0) return;
        var height = Math.Round(cover * 1.5 * scale) / scale;
        (panel.ItemWidth, panel.ItemHeight) = (cover + margins, height + margins);
        LibraryViewModel.CoverHeight = (int)Math.Ceiling(height);
    }

    // Play on a tile starts its game as Enter on the tile does: the game is selected and the keyboard put on its tile
    // first, so that a failure bar speaks of it and the window comes back to it.
    void TilePlay_Click(object sender, RoutedEventArgs e)
    {
        if (TileAt(sender)?.Content is not Game game) return;
        ViewModel.Selected = game;
        FocusSelected();
        Launch(game);
    }

    // A click, a tap, or Space on a tile opens its game's page, the keyboard on Play; the tile's cover, put at rest,
    // flies into the page. The press that did it may be the first of a double-click, whose second the page hears: it
    // starts the game. With Ctrl or Shift held it begins the choosing of several games, once the grid is done with it.
    void Games_ItemClick(object sender, ItemClickEventArgs e)
    {
        var game = (Game)e.ClickedItem;
        if (Held(VirtualKey.Control) || Held(VirtualKey.Shift))
        {
            DispatcherQueue.TryEnqueue(() => StartChoosing(game));
            return;
        }
        _gridOffset = ScrollerOf(GamesGrid)?.VerticalOffset ?? 0;
        if (GamesGrid.ContainerFromItem(game) is GridViewItem tile) Motion.Settle(tile);
        Motion.CoverFrom(GamesGrid, game);
        Page().Open(game, _press);
        ViewModel.Open(game);
        GameView.FocusPlay();
        Motion.CoverTo(GameView.CoverCard);
        if (game.FileMissing) SayWhy(game, LaunchFailure.ExecutableMissing);
    }

    // The page of the open game takes the place of the library, with Back in the title bar, and gives it back once
    // the game is closed. It follows every change to the game.
    void ShowGame(Game? game)
    {
        if (GameView is null) return; // no game has been opened yet
        if (game is not null) GameView.Show(game);
        var shown = game is not null;
        if (shown != (GameView.Visibility == Visibility.Visible)) Motion.Swap(LibraryView, GameView, shown);
        GameView.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        LibraryView.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
        UpdateBack();
    }

    void GoBack()
    {
        if (ViewModel.Opened is not { } opened) return;
        GameView.SaveFields(); // a field still being typed in is saved, as leaving it would
        Motion.CoverFrom(GameView.CoverCard);
        ViewModel.Close();
        BackToGrid(opened);
    }

    // Back to the grid as it was left: scrolled to where it was, the keyboard on the game's tile, and the page's cover
    // flying back into it. A tile the pointer was over when the page took its place is at rest. A game that has left
    // the view meanwhile (hidden, removed, no longer a favorite) has no tile: the keyboard goes to the neighbour that
    // took its place, and nothing flies.
    void BackToGrid(Game opened)
    {
        GamesGrid.UpdateLayout();
        ScrollerOf(GamesGrid)?.ChangeView(null, _gridOffset, null, disableAnimation: true);
        GamesGrid.UpdateLayout();
        var back = ViewModel.Games.FirstOrDefault(shown => shown.Id == opened.Id);
        if (back is not null) ViewModel.Selected = back;
        var game = ViewModel.Selected;
        if (game is not null && GamesGrid.ContainerFromItem(game) is null)
        {
            GamesGrid.ScrollIntoView(game);
            GamesGrid.UpdateLayout();
        }
        if (game is not null && GamesGrid.ContainerFromItem(game) is GridViewItem tile) Motion.Settle(tile);
        Motion.CoverTo(GamesGrid, back);
        FocusSelected();
    }

    // What a tile's menu does, the page's buttons do for its game. Hiding leads back to the grid, out of the game's
    // sight; unhiding, in the view of hidden games, keeps the page. The keyboard stays on the button.
    void PageFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Opened is { } game) SetFavorite([game], !game.Favorite);
    }

    void PageHide_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Opened is not { } game) return;
        var gone = SetHidden([game], !game.Hidden);
        if (game.Hidden) return; // unhidden
        GoBack();
        AnnounceIfEmpty();
        Tell(gone);
    }

    void PageRemove_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Opened is { } game) Remove(game);
    }

    // The view's own item, chosen again while a game's page is shown, leads back to the grid as Back does. Another
    // item leads to its own view.
    void Navigation_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (ReferenceEquals(args.InvokedItemContainer, sender.SelectedItem)) GoBack();
    }

    void Back_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
    {
        e.Handled = ViewModel.Opened is not null;
        GoBack();
    }

    // Enter launches the tile the keyboard is on, which becomes the selection: at start the first tile has the focus
    // and nothing is selected yet. Delete and F2 are for a game added by hand, as in its menu. The preview event, so that
    // the grid sees the key whatever the focused tile does with it; a key held down acts once. While several games are
    // being chosen the keys are the grid's own: Space checks a tile's box, Ctrl+A every one.
    void Games_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel.Choosing || e.KeyStatus.WasKeyDown
            || (TileAt(e.OriginalSource)?.Content ?? ViewModel.Selected) is not Game game) return;
        Action? act = e.Key switch
        {
            VirtualKey.Enter => () => Launch(game),
            VirtualKey.Delete when game.Manual is not null => () => Remove(game),
            VirtualKey.F2 when game.Manual is not null => () => Rename(game),
            VirtualKey.A when Held(VirtualKey.Control) => () =>
            {
                StartChoosing();
                GamesGrid.SelectAll();
            },
            _ => null,
        };
        if (act is null) return;
        e.Handled = true;
        ViewModel.Selected = game;
        act();
    }

    static bool Held(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    // Its page, with the keyboard in its name.
    void Rename(Game game)
    {
        ShowPage(game);
        GameView.Rename();
    }

    void Refresh_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
    {
        e.Handled = true;
        if (ViewModel.RefreshCommand.CanExecute(null)) ViewModel.RefreshCommand.Execute(null);
    }

    // Several games at once. Every tile has a box then, which a click, a tap or Space checks, and a press with Shift held
    // all those up to it; the commands are the ones for the games chosen. A search, or a change of the library, leaves the
    // choice as it is, with the games it has left out of the view; another view, a game's page or Escape ends it, as does
    // a command carried out.
    readonly Dictionary<long, Game> _chosen = [];
    long? _from; // the game whose box was the last one to change by itself: a range begins at it

    void Choose_Click(object sender, RoutedEventArgs e) => StartChoosing();

    void StartChoosing(Game? first = null)
    {
        var at = first ?? FocusedTile()?.Content as Game ?? ViewModel.Selected;
        if (!ViewModel.Choosing) ShowChoosing(true);
        if (first is not null) GamesGrid.SelectedItems.Add(first);
        FocusGame(at);
    }

    void StopChoosing_Click(object sender, RoutedEventArgs e)
    {
        EndChoosing();
        FocusSelected();
    }

    // The selected tile is the one the keyboard was on, or the first of those chosen.
    void EndChoosing()
    {
        if (!ViewModel.Choosing) return;
        var at = FocusedTile()?.Content as Game ?? _chosen.Values.FirstOrDefault();
        ShowChoosing(false);
        ViewModel.Selected = ViewModel.Games.FirstOrDefault(game => game.Id == at?.Id);
    }

    void ShowChoosing(bool on)
    {
        _chosen.Clear();
        (ViewModel.Choosing, Motion.Still) = (on, on);
        GamesGrid.SelectedItem = null; // the tile that the keyboard comes back to is no choice of the player's
        _from = null;
        GamesGrid.SelectionMode = on ? ListViewSelectionMode.Multiple : ListViewSelectionMode.Single;
        GamesGrid.IsItemClickEnabled = !on;
        Commands.Visibility = LibraryViewModel.Shown(on);
        ChosenCommands.Visibility = LibraryViewModel.Shown(!on);
        if (on) foreach (var tile in Tiles) Motion.Settle(tile);
        ShowChosen();
    }

    void Games_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ViewModel.Choosing || ViewModel.Relisting) return;
        foreach (Game game in e.RemovedItems) _chosen.Remove(game.Id);
        foreach (Game game in e.AddedItems) _chosen[game.Id] = game;
        if (e.AddedItems.Concat(e.RemovedItems).ToList() is [Game only]) _from = only.Id;
        ShowChosen();
    }

    // With Shift held, the boxes from the last one changed to this one become as that one is. The grid would do the same,
    // but its first range begins where the choosing before this one ended.
    void Tile_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!ViewModel.Choosing || !e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift)
            || TileAt(e.OriginalSource)?.Content is not Game game) return;
        e.Handled = true;
        var ids = ViewModel.Games.Select(shown => shown.Id).ToList();
        var to = ids.IndexOf(game.Id);
        var from = _from is { } id && ids.IndexOf(id) is >= 0 and var at ? at : to;
        var range = new ItemIndexRange(Math.Min(from, to), (uint)Math.Abs(to - from) + 1);
        if (_from is { } last && !_chosen.ContainsKey(last)) GamesGrid.DeselectRange(range);
        else GamesGrid.SelectRange(range);
        FocusGame(game);
    }

    // The tiles that have come back, or have been made anew, are chosen as their games are.
    void Rechoose()
    {
        if (!ViewModel.Choosing) return;
        var still = GamesGrid.SelectedItems.Cast<Game>().ToHashSet();
        foreach (var game in ViewModel.Games)
        {
            if (!_chosen.ContainsKey(game.Id)) continue;
            _chosen[game.Id] = game; // as it is now
            if (!still.Contains(game)) GamesGrid.SelectedItems.Add(game);
        }
        ShowChosen();
    }

    // The count, the words of the commands and the boxes, as the choice is now.
    void ShowChosen()
    {
        ViewModel.Chosen = _chosen.Count;
        foreach (var tile in Tiles) Mark(tile, tile.Content as Game);
        var (favorites, hidden) = (AllFavorites, ViewModel.View == View.Hidden);
        ChosenFavoriteButton.Label = _strings.GetString(favorites ? "RemoveFavoriteMenuItem/Text" : "AddFavoriteMenuItem/Text");
        ChosenFavoriteIcon.Glyph = favorites ? "\uE8D9" : "\uE734";
        ChosenHideButton.Label = _strings.GetString(hidden ? "UnhideMenuItem/Text" : "HideMenuItem/Text");
        ChosenHideIcon.Glyph = hidden ? "\uE7B3" : "\uED1A";
        ChosenFavoriteButton.IsEnabled = ChosenHideButton.IsEnabled = _chosen.Count > 0;
    }

    bool AllFavorites => _chosen.Count > 0 && _chosen.Values.All(game => game.Favorite);

    IEnumerable<GridViewItem> Tiles => GamesGrid.ItemsPanelRoot?.Children.OfType<GridViewItem>() ?? [];

    // A tile's box, and the frame of one that is chosen, made the first time the tile needs them; its star goes below.
    void Mark(GridViewItem tile, Game? game)
    {
        if (tile.ContentTemplateRoot is not Panel root) return;
        if (root.Children.Count == 1)
        {
            if (!ViewModel.Choosing) return;
            root.Children.Add((UIElement)((DataTemplate)GamesGrid.Resources["ChoiceMark"]).LoadContent());
        }
        var mark = (Panel)root.Children[1];
        var chosen = game is not null && _chosen.ContainsKey(game.Id);
        mark.Visibility = LibraryViewModel.Shown(!ViewModel.Choosing);
        mark.Children[0].Visibility = LibraryViewModel.Shown(chosen);
        mark.Children[1].Visibility = LibraryViewModel.Shown(!chosen);
        if (root.FindName("StarOnTile") is FrameworkElement star) star.Margin = new(6, ViewModel.Choosing ? 34 : 6, 6, 6);
    }

    void ChooseAll_Click(object sender, RoutedEventArgs e) => GamesGrid.SelectAll();

    void ChosenFavorite_Click(object sender, RoutedEventArgs e)
    {
        var (games, favorite) = (_chosen.Values.ToList(), !AllFavorites);
        EndChoosing();
        Organize(() => SetFavorite(games, favorite));
    }

    void ChosenHide_Click(object sender, RoutedEventArgs e)
    {
        var games = _chosen.Values.ToList();
        EndChoosing();
        Organize(() => SetHidden(games, ViewModel.View != View.Hidden));
    }

    // What the player makes of games, favorites or not, hidden or not, can be taken back: the last of it, by Ctrl+Z at any
    // time, and by a button where the games have left the view.
    Action? _undo;
    Microsoft.UI.Dispatching.DispatcherQueueTimer? _undoTime;

    string? SetFavorite(IReadOnlyList<Game> games, bool on) =>
        Change([.. games.Where(game => game.Favorite != on)], on, ViewModel.SetFavorite, "Unfavorite");

    string? SetHidden(IReadOnlyList<Game> games, bool on) => Change(games, on, ViewModel.SetHidden, on ? "Hide" : "Unhide");

    // Returns what there is to tell (Tell): nothing while every game is still there to be seen.
    string? Change(IReadOnlyList<Game> games, bool on, Action<IReadOnlyList<Game>, bool> set, string name)
    {
        if (games.Count == 0) return null;
        set(games, on);
        _undo = () =>
        {
            set(games, !on);
            ViewModel.Selected = ViewModel.Games.FirstOrDefault(game => game.Id == games[0].Id) ?? ViewModel.Selected;
        };
        UndoBar.IsOpen = false; // it told of the change before
        _undoTime?.Stop();
        var shown = ViewModel.Games.Select(game => game.Id).ToHashSet();
        return games.All(game => shown.Contains(game.Id)) ? null
            : games.Count == 1 ? string.Format(_strings.GetString($"{name}Done"), games[0].Name)
            : string.Format(_strings.GetString($"{name}Done_Several"), games.Count);
    }

    // Ten seconds, and as long again once the pointer or the keyboard has left it.
    void Tell(string? gone)
    {
        if (gone is null) return;
        if (_undoTime is null)
        {
            _undoTime = DispatcherQueue.CreateTimer();
            (_undoTime.Interval, _undoTime.IsRepeating) = (TimeSpan.FromSeconds(10), false);
            _undoTime.Tick += (_, _) => UndoBar.IsOpen = false;
        }
        UndoBar.Message = gone;
        UndoBar.IsOpen = true;
        _undoTime.Start();
    }

    void UndoBar_Held(object sender, RoutedEventArgs e) => _undoTime?.Stop();

    void UndoBar_LetGo(object sender, RoutedEventArgs e) => _undoTime?.Start();

    void Undo_Click(object sender, RoutedEventArgs e) => TakeBack();

    // In a field Ctrl+Z is the field's.
    void Undo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
    {
        if (FocusManager.GetFocusedElement(Content.XamlRoot) is TextBox or PasswordBox) return;
        e.Handled = true;
        TakeBack();
    }

    void TakeBack()
    {
        if (_undo is not { } undo) return;
        _undo = null;
        UndoBar.IsOpen = false;
        EndChoosing();
        undo();
        if (ViewModel.Opened is null && LibraryView.Visibility == Visibility.Visible) ShowSelected();
    }

    // The menu opens only over a tile and selects it first, as Explorer does: its commands act on that game.
    // The keyboard opens it too (the menu key, Shift+F10), over the focused tile.
    void Games_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (TileAt(e.OriginalSource) is not { } tile) return;
        e.Handled = true;
        if (ViewModel.Choosing) return; // the commands for the games chosen are over the grid
        var game = (Game)tile.Content;
        ViewModel.Selected = game;
        PlayItem.IsEnabled = game.RunState == RunState.NotRunning;
        PlayItem.Visibility = game.Installed ? Visibility.Visible : Visibility.Collapsed;
        InstallItem.Visibility = game.Installed ? Visibility.Collapsed : Visibility.Visible;
        AddFavoriteItem.Visibility = game.Favorite ? Visibility.Collapsed : Visibility.Visible;
        RemoveFavoriteItem.Visibility = game.Favorite ? Visibility.Visible : Visibility.Collapsed;
        HideItem.Visibility = game.Hidden ? Visibility.Collapsed : Visibility.Visible;
        UnhideItem.Visibility = game.Hidden ? Visibility.Visible : Visibility.Collapsed;
        ManualSeparator.Visibility = RenameItem.Visibility = RemoveItem.Visibility =
            game.Manual is null ? Visibility.Collapsed : Visibility.Visible;
        var options = new FlyoutShowOptions();
        if (e.TryGetPosition(tile, out var point)) options.Position = point;
        FlyoutBase.GetAttachedFlyout(GamesGrid).ShowAt(tile, options);
    }

    // An open menu is named for a screen reader by what it acts on: the game, or the order or the filter of the grid.
    void Menu_Opened(object? sender, object e)
    {
        var name = ReferenceEquals(sender, SortButton.Flyout) ? _strings.GetString("SortButton/Label")
            : ReferenceEquals(sender, FilterButton.Flyout) ? _strings.GetString("FilterButton/Label")
            : ViewModel.Selected?.Name ?? "";
        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(Content.XamlRoot))
            if (popup.Child is MenuFlyoutPresenter menu) AutomationProperties.SetName(menu, name);
    }

    void Play_Click(object sender, RoutedEventArgs e) => AfterMenu(Launch);

    void AddFavorite_Click(object sender, RoutedEventArgs e) => AfterMenu(game => Organize(() => SetFavorite([game], true)));

    void RemoveFavorite_Click(object sender, RoutedEventArgs e) => AfterMenu(game => Organize(() => SetFavorite([game], false)));

    void Hide_Click(object sender, RoutedEventArgs e) => AfterMenu(game => Organize(() => SetHidden([game], true)));

    void Unhide_Click(object sender, RoutedEventArgs e) => AfterMenu(game => Organize(() => SetHidden([game], false)));

    void Rename_Click(object sender, RoutedEventArgs e) => AfterMenu(Rename);

    void Remove_Click(object sender, RoutedEventArgs e) => AfterMenu(Remove);

    // An item of a tile's menu acts on the game of the tile, which the menu selected as it opened.
    void AfterMenu(Action<Game> act) => _afterMenu = () =>
    {
        if (ViewModel.Selected is { } game) act(game);
    };

    // A chosen item acts once its menu has closed, and after the menu is done giving the focus back to where it was: the
    // focus a change sets is the last word. Launching minimizes the window, and a window minimized under a flyout that is
    // still open keeps the flyout's popup: invisible, but swallowing clicks where the menu was.
    void Menu_Closed(object? sender, object e)
    {
        var action = _afterMenu;
        _afterMenu = null;
        if (action is not null) DispatcherQueue.TryEnqueue(() => action());
    }

    // After a change from a tile's menu, or to the games chosen, the keyboard goes on from the selected tile: the game's own,
    // made anew because its record changed, or the neighbour that took its place when it left the view.
    void Organize(Func<string?> change)
    {
        var gone = change();
        FocusSelected();
        AnnounceIfEmpty();
        Tell(gone);
    }

    // The keyboard goes on from the selected tile. A view left with no game selected hands it to the grid; one left
    // with no game at all to the empty library's button, or else to the view's own item in the pane, or else to the
    // commands: never to whatever the framework would pick.
    // On a game's page, the keyboard goes on from Play.
    void FocusSelected() => FocusGame(ViewModel.Selected);

    void FocusGame(Game? game)
    {
        if (ViewModel.Opened is not null && GameView.FocusPlay()) return;
        GamesGrid.UpdateLayout();
        var now = ViewModel.Games.FirstOrDefault(shown => shown.Id == game?.Id);
        var tile = now is null ? null : GamesGrid.ContainerFromItem(now) as GridViewItem;
        _ = tile?.Focus(FocusState.Programmatic) == true
            || ViewModel.Games.Count > 0 && GamesGrid.Focus(FocusState.Programmatic)
            || ViewModel.LibraryEmpty && EmptyAddGameButton.Focus(FocusState.Programmatic)
            || Navigation.SelectedItem is Control item && item.Focus(FocusState.Programmatic)
            || Commands.Focus(FocusState.Programmatic);
    }

    // Starts a game, and gets the window out of its way; or hands one that is not installed to Steam, to install. Where
    // the launcher cannot do what was asked, or the game is starting already, or running, the player is told (Answer).
    void Launch(Game game)
    {
        if (!game.Installed)
        {
            if (ViewModel.Install(game)) Answer(game, "InstallAsked", InfoBarSeverity.Informational, now => !now.Installed);
            else Answer(game, "InstallFailed");
            return;
        }
        switch (ViewModel.Launch(game))
        {
            case null:
                Answer(game, null);
                _minimizedForGame = true;
                (AppWindow.Presenter as OverlappedPresenter)?.Minimize();
                break;
            case LaunchFailure.AlreadyStarting:
                Answer(game, "LaunchFailed_AlreadyStarting", InfoBarSeverity.Informational,
                    now => now.RunState == RunState.Starting, ("OpenSteamButton/Content", OpenSteam));
                break;
            case LaunchFailure.AlreadyRunning:
                Answer(game, "LaunchFailed_AlreadyRunning", InfoBarSeverity.Informational, now => now.RunState == RunState.Running);
                break;
            case { } failure:
                SayWhy(game, failure);
                break;
        }
    }

    // Why a game did not start, or will not; and the way to put it right, where there is one: another file, or another folder.
    void SayWhy(Game game, LaunchFailure failure) => Answer(game, $"LaunchFailed_{failure}",
        holds: failure == LaunchFailure.ExecutableMissing ? now => now.FileMissing : null,
        way: failure switch
        {
            LaunchFailure.ExecutableMissing or LaunchFailure.CouldNotStart => ("ChooseFile", () => PutRight(game, failure)),
            LaunchFailure.WorkingFolderMissing => ("ChooseFolder", () => PutRight(game, failure)),
            _ => null,
        });

    // It is put right on the game's page, which has the field and says under it what is refused. From the library the page
    // opens first, and says why it did.
    void PutRight(Game game, LaunchFailure failure)
    {
        if (ViewModel.Opened is null)
        {
            ShowPage(ViewModel.Games.FirstOrDefault(now => now.Id == game.Id) ?? game); // as it is now, its file missing
            SayWhy(game, failure);
        }
        GameView.PutRight(folder: failure == LaunchFailure.WorkingFolderMissing);
    }

    void OpenSteam_Click(object sender, RoutedEventArgs e) => OpenSteam();

    // Steam's own window says what keeps a game from opening: an update, a question.
    void OpenSteam()
    {
        if (!ViewModel.OpenSteam()) Answer(null, "OpenSteamFailed");
    }

    // What became of a game's Play is said where it was pressed: the grid, or the game's page. With "holds" it is what is
    // so of the game for now, and goes once it is not; with "way" it has a button. With no text, what was said before goes.
    void Answer(Game? game, string? text, InfoBarSeverity severity = InfoBarSeverity.Error, Func<Game, bool>? holds = null,
        (string Text, Action Take)? way = null)
    {
        var bar = ViewModel.Opened is null ? LaunchFailedBar : GameView.LaunchFailedBar;
        if (_answered is var (before, _, _)) before.IsOpen = false; // given in the library, it would stay there
        _answered = holds is null ? null : (bar, game!.Id, holds);
        bar.IsOpen = false;
        if (text is null) return;
        bar.Severity = severity;
        bar.ActionButton = null;
        if (way is var (label, take))
        {
            bar.ActionButton = new Button { Content = _strings.GetString(label) };
            bar.ActionButton.Click += (_, _) => take();
        }
        Open(bar, game, string.Format(_strings.GetString(text), game?.Name));
    }

    // A cover whose file is gone, or is no picture any more, would leave its card empty. The card shows itself and its
    // sign, as that of a game that has no cover: they are the first thing on it. The tile's own bindings hide them again
    // when the tile is given another game.
    void Cover_ImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (TileAt(sender) is { } tile) Motion.Shimmer(tile, false);
        for (var element = sender as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is Grid card && card.Children[0] is Border { Child: var sign } plain)
            {
                plain.Visibility = sign.Visibility = Visibility.Visible;
                return;
            }
        }
    }

    // A cover decoded ends its tile's shimmer.
    void Cover_ImageOpened(object sender, RoutedEventArgs e)
    {
        if (TileAt(sender) is { } tile) Motion.Shimmer(tile, false);
    }

    /// <summary>The scroller of the grid, for the benchmark; null until the grid's template has been applied.</summary>
    internal ScrollViewer? GridScroller => ScrollerOf(GamesGrid);

    /// <summary>The grid itself, for the benchmark's hover pass.</summary>
    internal GridView Grid => GamesGrid;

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

    // The tile the keyboard is on. A refresh may report before the window is shown, when there is none.
    GridViewItem? FocusedTile() => Content.XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as GridViewItem : null;

    static GridViewItem? TileAt(object source)
    {
        for (var element = source as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
            if (element is GridViewItem tile) return tile;
        return null;
    }
}
