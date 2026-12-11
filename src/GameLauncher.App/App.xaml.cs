using GameLauncher.Core;
using Microsoft.UI.Xaml;

namespace GameLauncher.App;

public partial class App : Application
{
    Window? _window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var library = Library.Open(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameLauncher"));
        _window = new MainWindow(new LibraryViewModel(library));
        _window.Closed += (_, _) => library.Dispose();
        _window.Activate();
    }
}
