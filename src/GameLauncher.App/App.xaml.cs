using System.Runtime.InteropServices;
using GameLauncher.Core;
using Microsoft.UI.Xaml;
using Microsoft.Windows.ApplicationModel.Resources;

namespace GameLauncher.App;

public partial class App : Application
{
    Window? _window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Library library;
        try
        {
            library = Library.Open(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameLauncher"));
        }
        catch (LibraryTooNewException)
        {
            // There is no window to show an information bar in yet, and none is worth opening without a library.
            var strings = new ResourceLoader();
            MessageBoxW(0, strings.GetString("LibraryTooNew"), strings.GetString("AppTitle/Text"), 0x10 /* MB_ICONERROR */);
            Exit();
            return;
        }

        var viewModel = new LibraryViewModel(library);
        _window = new MainWindow(viewModel);
        _window.Closed += (_, _) => viewModel.Close();
        _window.Activate();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int MessageBoxW(nint owner, string text, string caption, uint type);
}
