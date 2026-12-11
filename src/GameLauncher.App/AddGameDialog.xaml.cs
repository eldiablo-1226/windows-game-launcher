using Microsoft.UI.Xaml.Controls;

namespace GameLauncher.App;

public sealed partial class AddGameDialog : ContentDialog
{
    public AddGameDialog(string executablePath, string suggestedName)
    {
        InitializeComponent();
        PathText.Text = executablePath;
        NameBox.Text = suggestedName;
        IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(suggestedName); // TextChanged has not fired yet
    }

    public string GameName => NameBox.Text.Trim();

    void NameBox_TextChanged(object sender, TextChangedEventArgs e) =>
        IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(NameBox.Text);
}
