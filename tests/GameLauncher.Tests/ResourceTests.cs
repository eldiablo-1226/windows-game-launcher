using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using GameLauncher.Core;

namespace GameLauncher.Tests;

// The texts of the interface, read from the two files App has them in, without a window: that one of them is missing
// would come out no sooner than on the page that asks for it.
public sealed class ResourceTests
{
    static readonly Dictionary<string, string> English = Texts("en-US"), Russian = Texts("ru-RU");

    [Fact]
    public void Every_text_is_there_in_both_languages()
    {
        Assert.Empty(English.Keys.Except(Russian.Keys));
        Assert.Empty(Russian.Keys.Except(English.Keys));
    }

    // RAWG has these nineteen, and names them in English.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(14)]
    [InlineData(15)]
    [InlineData(17)]
    [InlineData(19)]
    [InlineData(28)]
    [InlineData(34)]
    [InlineData(40)]
    [InlineData(51)]
    [InlineData(59)]
    [InlineData(83)]
    public void Each_of_RAWGs_genres_has_a_name_in_both_languages(int id)
    {
        Assert.False(string.IsNullOrWhiteSpace(English.GetValueOrDefault($"Genre_{id}")));
        Assert.False(string.IsNullOrWhiteSpace(Russian.GetValueOrDefault($"Genre_{id}")));
    }

    // Asked for by the names of Core's values: one without its text would bring the launcher down where it is first shown.
    [Fact]
    public void An_empty_view_has_its_words_in_both_languages_and_so_has_each_way_to_the_games_there_are()
    {
        foreach (var texts in new[] { English, Russian })
        {
            Assert.All(Enum.GetNames<View>(), view => Assert.False(string.IsNullOrWhiteSpace(texts.GetValueOrDefault($"Empty_{view}"))));
            Assert.All(Enum.GetNames<Widening>(), by => Assert.Contains("{0", texts.GetValueOrDefault($"Show_{by}") ?? ""));
            Assert.Contains("{0}", texts["Empty_NoMatch"]);
            Assert.Contains("{0}", texts.GetValueOrDefault("Empty_NoMatchInGenre") ?? "");
            Assert.Contains("{1}", texts.GetValueOrDefault("Empty_NoMatchInGenre") ?? "");
            Assert.Contains("{0}", texts["Empty_NoGenre"]);
        }
    }

    // Asked for by the names of Core's values, too, in the moment the player presses Play.
    [Fact]
    public void Play_has_its_words_in_both_languages_whatever_the_game_is_doing_and_so_has_each_reason_not_to_start_it()
    {
        foreach (var texts in new[] { English, Russian })
        {
            Assert.All(Enum.GetNames<RunState>(), state => Assert.False(string.IsNullOrWhiteSpace(texts.GetValueOrDefault($"Play_{state}"))));
            Assert.Contains("{0}", texts.GetValueOrDefault("TileName_Starting") ?? "");
            Assert.Contains("{0}", texts.GetValueOrDefault("TileName_Running") ?? "");
            Assert.All(Enum.GetNames<LaunchFailure>(), failure => Assert.Contains("{0}", texts.GetValueOrDefault($"LaunchFailed_{failure}") ?? ""));
            Assert.All(new[] { "LaunchLate", "InstallAsked", "InstallFailed" }, text => Assert.Contains("{0}", texts.GetValueOrDefault(text) ?? ""));
        }
    }

    // A tile shows when its game was last played while the grid is in the order of that: its name says it, too.
    [Fact]
    public void A_tiles_name_says_in_both_languages_when_the_game_was_last_played()
    {
        foreach (var texts in new[] { English, Russian })
        {
            Assert.Contains("{0}", texts.GetValueOrDefault("TileName_LastPlayed") ?? "");
            Assert.Contains("{1:d}", texts.GetValueOrDefault("TileName_LastPlayed") ?? "");
        }
    }

    // "2 h 14 min" goes to the next line whole: its spaces are ones that no line ends at.
    [Theory]
    [InlineData("TimePlayed_Minutes")]
    [InlineData("TimePlayed_WholeHours")]
    [InlineData("TimePlayed_Hours")]
    public void A_time_played_is_never_broken_between_two_lines(string text) =>
        Assert.All([English[text], Russian[text]], time => Assert.DoesNotContain(' ', time));

    // One that did not have the names in it would say that something changed, and not what.
    [Fact]
    public void What_a_refresh_changed_is_said_with_its_games_in_both_languages()
    {
        foreach (var texts in new[] { English, Russian })
        {
            Assert.Contains("{0}", texts.GetValueOrDefault("Refreshed_Came") ?? "");
            Assert.Contains("{0}", texts.GetValueOrDefault("Refreshed_Gone") ?? "");
            Assert.Contains("{0}", texts.GetValueOrDefault("Refreshed_AndMore") ?? "");
            Assert.Contains("{1", texts.GetValueOrDefault("Refreshed_AndMore") ?? "");
            Assert.Contains("{0}", texts.GetValueOrDefault("Refreshed_NoChanges") ?? "");
        }
    }

    // Whoever speaks to the computer says the word on the button. An item of the rail shows it on a label of its own.
    [Fact]
    public void What_a_control_is_called_has_the_words_it_shows()
    {
        const string name = ".[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name";
        foreach (var texts in new[] { English, Russian })
        {
            Assert.All(texts.Where(text => text.Key.EndsWith(name)), text =>
            {
                var control = text.Key[..^name.Length].Replace("NavItem", "NavLabel");
                foreach (var shown in new[] { ".Content", ".Label", ".Text", ".Header" })
                {
                    if (texts.GetValueOrDefault(control + shown) is { } words)
                        Assert.Contains(words, text.Value, StringComparison.OrdinalIgnoreCase);
                }
            });
        }
    }

    [Fact]
    public void The_Steam_store_is_asked_in_the_language_of_the_texts()
    {
        Assert.Equal(StoreLanguage.English, Enum.Parse<StoreLanguage>(English["StoreLanguage"], ignoreCase: true));
        Assert.Equal(StoreLanguage.Russian, Enum.Parse<StoreLanguage>(Russian["StoreLanguage"], ignoreCase: true));
    }

    // Root.Language, and what does not take it from there: by them a screen reader picks the voice.
    [Fact]
    public void The_texts_say_what_language_they_are_in()
    {
        Assert.All(English, text => Says(text, "en-US"));
        Assert.All(Russian, text => Says(text, "ru-RU"));
        Assert.Contains("Root.Language", English.Keys);
        Assert.All(English.Keys.Where(key => key.EndsWith("Dialog.Title")),
            title => Assert.Contains(title.Replace(".Title", ".Language"), English.Keys));

        static void Says(KeyValuePair<string, string> text, string language)
        {
            if (text.Key.EndsWith(".Language")) Assert.Equal(language, text.Value);
            if (text.Key.EndsWith(".Culture")) Assert.Equal($"{CultureInfo.GetCultureInfo(language).LCID}", text.Value);
        }
    }

    static Dictionary<string, string> Texts(string language, [CallerFilePath] string here = "") =>
        XDocument.Load(Path.Combine(
            Path.GetDirectoryName(here)!, "..", "..", "src", "GameLauncher.App", "Strings", language, "Resources.resw"))
            .Root!.Elements("data").ToDictionary(text => text.Attribute("name")!.Value, text => text.Element("value")!.Value);
}
