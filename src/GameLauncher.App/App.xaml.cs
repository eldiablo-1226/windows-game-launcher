using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using GameLauncher.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Globalization;

namespace GameLauncher.App;

public partial class App : Application
{
    // The launcher's own folder, unless "--data-folder <path>" on the command line names another: a switch that
    // nothing in the interface leads to, for checks that must stay away from the player's library. A folder that
    // was refused leaves none: the launcher says why and exits, and records nothing anywhere.
    static readonly DataFolderChoice DataFolderChosen = Library.ChooseDataFolder(Environment.GetCommandLineArgs());
    static readonly string? DataFolder = DataFolderChosen.Folder;

    // One instance per data folder: a check that runs in a folder of its own does not meet the launcher the player
    // has open. The own folder keeps the plain name, which the builds from before the switch hold too.
    static readonly string InstanceName = DataFolder is null || DataFolder == Library.OwnDataFolder
        ? "GameLauncher.OneInstance"
        : "GameLauncher.OneInstance." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(DataFolder.ToUpperInvariant())));

    readonly Library _library;
    Mutex? _oneInstance; // exists for as long as this process does
    Window? _window;

    public App()
    {
        // An exception nobody handled is written to a crash log, and the next start says so. It takes five hooks
        // to see them all. The framework reports the ones thrown from its own callbacks (events, overrides):
        UnhandledException += (_, e) => RecordCrash(e.Exception);
        // .NET reports the ones on background threads, the session timer among them:
        AppDomain.CurrentDomain.UnhandledException += (_, e) => RecordCrash((Exception)e.ExceptionObject);
        // A task nobody waited for does not end the process, and is noticed only when it is garbage collected:
        TaskScheduler.UnobservedTaskException += (_, e) => RecordCrash(e.Exception);

        // The language the player chose is kept in the library, and has to be in force before the first resource
        // is loaded: so the library is opened here, ahead of the framework reading App.xaml. Windows keeps the
        // choice of an app without a package for this run only, which is why every start makes it again. With
        // nothing chosen the resources go by the display language of Windows.
        // Nothing reports what is thrown this early, in the constructor: the process just ends. So it is recorded
        // here.
        try
        {
            if (Environment.GetCommandLineArgs().Contains("--crash-opening"))
                throw new InvalidOperationException("Crash forced from the command line."); // see CrashIfAsked
            _library = OpenLibrary();
            var language = _library.InterfaceLanguage switch
            {
                InterfaceLanguage.English => "en-US",
                InterfaceLanguage.Russian => "ru-RU",
                _ => null,
            };
            if (language is not null)
            {
                ApplicationLanguages.PrimaryLanguageOverride = language;
                // Numbers are written the way the chosen language writes them: "1,234 h", «1 234 ч». The days stay as the
                // player has them in Windows: 04/12 is another day in another country.
                System.Globalization.CultureInfo.DefaultThreadCurrentCulture =
                    System.Globalization.CultureInfo.CurrentCulture = new(language)
                    {
                        DateTimeFormat = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat,
                    };
            }
        }
        catch (Exception e)
        {
            RecordCrash(e);
            throw;
        }

        InitializeComponent();

        // Nor does anything report the ones thrown from work queued to the interface thread, which is where the
        // rest of an async handler runs after an await: the process just ends. So the queue is entered through a
        // context that records them first.
        SynchronizationContext.SetSynchronizationContext(new InterfaceThread(DispatcherQueue.GetForCurrentThread()));
    }

    static void RecordCrash(Exception exception)
    {
        if (DataFolder is not null) Library.RecordCrash(DataFolder, exception);
        if (Benchmark.Kind is not null) Benchmark.Fail(exception.ToString());
    }

    /// <summary>
    /// Queues work to the interface thread; an exception it throws is recorded before the process ends. Go through
    /// <see cref="SynchronizationContext.Post"/>, never <see cref="DispatcherQueue.TryEnqueue(DispatcherQueueHandler)"/>.
    /// </summary>
    sealed class InterfaceThread(DispatcherQueue queue) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback work, object? state) =>
            queue.TryEnqueue(() =>
            {
                try
                {
                    work(state);
                }
                catch (Exception e) when (Record(e))
                {
                }
            });

        public override SynchronizationContext CreateCopy() => this;

        // Recorded from the filter, and never caught: the exception goes on to end the process as it would have.
        static bool Record(Exception exception)
        {
            RecordCrash(exception);
            return false;
        }
    }

    // Opens the library, or ends the process: when this launcher is the second one for its data folder, and when
    // the folder or the library in it is refused. A refusal is said in a plain message box: there is no window to
    // show an information bar in yet, and none is worth opening without a library. It is said in the language of
    // Windows, the language the player chose being in the library that did not open. No refusal is a crash.
    Library OpenLibrary()
    {
        if (DataFolder is null)
        {
            Refuse(string.Format(
                new ResourceLoader().GetString($"DataFolderRefused_{DataFolderChosen.Refusal}"), Library.OwnDataFolder));
        }

        _oneInstance = new Mutex(false, InstanceName, out var first);
        if (!first)
        {
            if (Benchmark.Kind is not null) Benchmark.Fail("another run of this benchmark is still going.");
            ShowRunningInstance();
            Environment.Exit(0);
        }

        // "--undo-schema-9" takes the library back to schema version 8, for a launcher from before the online sources
        // (spec.md, Notes), and does nothing else: once no other launcher has the folder open, and before the library
        // is opened, which would migrate it again. The outcome is said as a refusal is, and the launcher ends. Not heard
        // beside a benchmark switch, whose library is its own.
        if (Benchmark.Kind is null && Environment.GetCommandLineArgs().Contains("--undo-schema-9"))
        {
            var undone = Library.UndoSchema9(DataFolder);
            MessageBoxW(0,
                string.Format(new ResourceLoader().GetString($"UndoSchema9_{undone}"), DataFolder, Path.Combine(DataFolder, "logs")),
                new ResourceLoader().GetString("AppTitle/Text"),
                undone is SchemaUndo.Done or SchemaUndo.NothingToUndo ? 0x40u /* MB_ICONINFORMATION */ : 0x10u /* MB_ICONERROR */);
            Environment.Exit(0);
        }

        try
        {
            // The benchmark's own library is generated, and nothing in it can be started.
            return Benchmark.Kind is null ? Library.Open(DataFolder) : Benchmark.Open(DataFolder);
        }
        catch (LibraryTooNewException)
        {
            Refuse(new ResourceLoader().GetString("LibraryTooNew"));
            throw;
        }
        catch (LibraryUnreadableException e)
        {
            Refuse(string.Format(new ResourceLoader().GetString("LibraryUnreadable"), DataFolder, e.LogFolder));
            throw;
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var viewModel = new LibraryViewModel(_library);
        _window = new MainWindow(viewModel);
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(_window);
        _window.Closed += (_, _) =>
        {
            if (Benchmark.Kind is null) viewModel.WindowPlace = PlaceOf(handle);
            viewModel.CloseLibrary();
        };
        // How a second start tells this window from that of a launcher with another data folder.
        SetPropW(handle, InstanceName, 1);
        if (Benchmark.Kind is not null) Benchmark.Measure((MainWindow)_window, viewModel);
        else if (viewModel.WindowPlace is { } place) PutBack(handle, place);
        _window.Activate();
        CrashIfAsked();
    }

    // The window opens where it was last closed. One whose screen is gone is brought back into sight by Windows itself.
    static void PutBack(nint window, WindowPlace place)
    {
        var at = new Placement
        {
            Length = Marshal.SizeOf<Placement>(),
            Show = place.Maximized ? 3 /* SW_SHOWMAXIMIZED */ : 0 /* SW_HIDE: it is shown once it is activated */,
            Left = place.Left, Top = place.Top, Right = place.Right, Bottom = place.Bottom,
        };
        SetWindowPlacement(window, at);
    }

    // Where the window is as it closes. Minimized, as a launch leaves it, it is where it was before that.
    static WindowPlace PlaceOf(nint window)
    {
        var at = new Placement { Length = Marshal.SizeOf<Placement>() };
        GetWindowPlacement(window, ref at);
        return new(at.Left, at.Top, at.Right, at.Bottom, Maximized: at.Show == 3 /* SW_SHOWMAXIMIZED */
            || at.Show == 2 /* SW_SHOWMINIMIZED */ && (at.Flags & 2 /* WPF_RESTORETOMAXIMIZED */) != 0);
    }

    // Ends the process: what follows a call is there for the compiler, which does not know that.
    [DoesNotReturn]
    static void Refuse(string message)
    {
        MessageBoxW(0, message, new ResourceLoader().GetString("AppTitle/Text"), 0x10 /* MB_ICONERROR */);
        Environment.Exit(0);
    }

    // A second start hands over to the window of the first. Windows lets it: a process the user has just started
    // may choose the foreground window.
    // ponytail: a first instance that has no window yet, or is on its way out, is left alone and nothing shows up.
    // Wait for its window here if that is ever noticed.
    static void ShowRunningInstance()
    {
        using var me = Process.GetCurrentProcess();
        foreach (var other in Process.GetProcessesByName(me.ProcessName))
        {
            var window = other.MainWindowHandle;
            if (other.Id == me.Id || window == 0 || GetPropW(window, InstanceName) == 0) continue;
            if (IsIconic(window)) ShowWindow(window, 9 /* SW_RESTORE */);
            SetForegroundWindow(window);
        }
    }

    // Not offered anywhere in the interface: started with one of these arguments, the launcher throws an exception
    // that nothing handles, to check by hand that a crash is recorded. One argument per hook in the constructor;
    // the fifth, "--crash-opening", is thrown there, before the library is opened.
    static void CrashIfAsked()
    {
        var crash = new InvalidOperationException("Crash forced from the command line.");
        foreach (var argument in Environment.GetCommandLineArgs()) switch (argument)
        {
            case "--crash": // a callback of the framework
                throw crash;
            case "--crash-thread": // a background thread, as the session timer is
                ThreadPool.QueueUserWorkItem(_ => throw crash);
                break;
            case "--crash-task": // a failed task nobody waits for
                Task.FromException(crash);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                break;
            case "--crash-queued": // work queued to the interface thread, as the rest of an async handler is
                SynchronizationContext.Current!.Post(_ => throw crash, null);
                break;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int MessageBoxW(nint owner, string text, string caption, uint type);

    [StructLayout(LayoutKind.Sequential)]
    struct Placement
    {
        public int Length, Flags, Show, MinimizedX, MinimizedY, MaximizedX, MaximizedY, Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    static extern bool GetWindowPlacement(nint window, ref Placement placement);

    [DllImport("user32.dll")]
    static extern bool SetWindowPlacement(nint window, in Placement placement);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool SetPropW(nint window, string name, nint value);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint GetPropW(nint window, string name);

    [DllImport("user32.dll")]
    static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(nint window);
}
