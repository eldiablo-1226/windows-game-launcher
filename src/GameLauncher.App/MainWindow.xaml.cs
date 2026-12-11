using GameLauncher.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Storage.Pickers;

namespace GameLauncher.App;

public sealed partial class MainWindow : Window
{
    public LibraryViewModel ViewModel { get; }

    public MainWindow(LibraryViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Title = new ResourceLoader().GetString("AppTitle/Text");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarArea);
    }

    async void AddGame_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(AppWindow.Id);
        picker.FileTypeFilter.Add(".exe");
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;

        var dialog = new AddGameDialog(file.Path, Library.SuggestName(file.Path)) { XamlRoot = Content.XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            ViewModel.AddGame(file.Path, dialog.GameName);
    }
}
