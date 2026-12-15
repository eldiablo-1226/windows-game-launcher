using GameLauncher.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.System;

namespace GameLauncher.App;

/// <summary>
/// Has the player find, by its name, the game of RAWG's that a game added by hand is to be linked to. Nothing is asked
/// of RAWG until the player searches: it counts the requests of a key. Linking is the page's, once the dialog has
/// closed with Link.
/// </summary>
public sealed partial class LinkDialog : ContentDialog
{
    static readonly ResourceLoader Strings = new();

    readonly Func<string, Task<(IReadOnlyList<RawgEntry>? Found, string? Failure)>> _search;
    bool _closed;

    /// <param name="name">What the search starts from: the game's own name.</param>
    /// <param name="search">Searches RAWG by name: returns what it found, or null and why it could not be asked.</param>
    public LinkDialog(string name, Func<string, Task<(IReadOnlyList<RawgEntry>? Found, string? Failure)>> search)
    {
        _search = search;
        InitializeComponent();
        NameBox.Text = name;
        Opened += (_, _) => NameBox.SelectAll(); // the keyboard starts there, and typing replaces the name
        Closing += (_, _) => _closed = true;
        // Enter held down counts once. A button takes only the first press of it: the rest would go on to the dialog,
        // which presses Link, also when the button is Cancel.
        PreviewKeyDown += (_, e) => e.Handled |= e.Key == VirtualKey.Enter && e.KeyStatus.WasKeyDown;
    }

    /// <summary>The game chosen in the list; null when none is, and then Link is disabled.</summary>
    public RawgEntry? Chosen => Entries.SelectedItem as RawgEntry;

    void Entries_SelectionChanged(object sender, SelectionChangedEventArgs e) => IsPrimaryButtonEnabled = Chosen is not null;

    // Enter in the box searches, and never gets to the dialog, which would press Link.
    void NameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        Search();
    }

    void Search_Click(object sender, RoutedEventArgs e) => Search();

    // One search at a time: an answer may take some seconds. One that comes once the dialog has closed is dropped.
    async void Search()
    {
        if (!SearchButton.IsEnabled) return;
        SearchButton.IsEnabled = false;
        Show(line: Strings.GetString("LinkSearch_Searching"));
        try
        {
            var (found, failure) = await _search(NameBox.Text);
            if (_closed) return;
            SearchButton.IsEnabled = true;
            if (found is []) Show(line: Strings.GetString("LinkSearch_Nothing"));
            else Show(found, failure: failure);
        }
        catch (Exception e) when (GamePage.Gone(e)) { }
    }

    // What is under the box: the games found, a line in their place, or the bar, and nothing of what was there before,
    // the choice included. An empty list is folded away, for the keyboard would stop on it. What has changed is said
    // aloud, for the keyboard stays where it is; the bar says itself.
    void Show(IReadOnlyList<RawgEntry>? found = null, string? line = null, string? failure = null)
    {
        Entries.ItemsSource = found;
        Entries.Visibility = found is null ? Visibility.Collapsed : Visibility.Visible;
        Line.Text = line ?? "";
        Line.Visibility = line is null ? Visibility.Collapsed : Visibility.Visible;
        FailedBar.Message = failure ?? "";
        FailedBar.IsOpen = failure is not null;
        if (failure is not null) return;
        FrameworkElementAutomationPeer.CreatePeerForElement(NameBox).RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent,
            line ?? string.Format(Strings.GetString("GameCount"), found!.Count), "GameLauncher.LinkSearch");
    }
}
