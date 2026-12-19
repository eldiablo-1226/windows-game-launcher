using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

public sealed class QueryTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly SessionTests.FakeProcesses _processes = new();
    readonly FakeTimeProvider _time = new();
    readonly Library _library;
    readonly Dictionary<string, Game> _games = [];

    public QueryTests() => _library = Library.Open(_dataFolder, _processes, _time);

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_dataFolder, recursive: true);
    }

    // Manual games whose executables exist on disk, as launching requires. A name may hold what a path may not,
    // so the folders are numbered.
    void Add(params string[] names)
    {
        foreach (var name in names)
        {
            var executable = Path.Combine(_dataFolder, $"{_games.Count}", "game.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
            File.WriteAllText(executable, "not a real executable");
            _games[name] = _library.AddManualGame(executable, name).Game!;
        }
    }

    // One session of the game, from launch to exit. Time passes in small steps, as it does for real.
    void Play(string name, int minutes)
    {
        Assert.Null(_library.Launch(_games[name]));
        for (var step = 0; step < minutes * 2; step++) _time.Advance(TimeSpan.FromSeconds(30));
        _processes.End(_processes.Started[^1].Executable);
    }

    IEnumerable<string> Names(string search = "", SortOrder sort = SortOrder.Name) =>
        _library.GetGames(search, sort).Select(game => game.Name);

    [Theory]
    [InlineData("witcher", "The Witcher 3: Wild Hunt")] // in the middle
    [InlineData("THE WITCH", "The Witcher 3: Wild Hunt")] // at the start, in another case
    [InlineData("hunt", "The Witcher 3: Wild Hunt")] // at the end
    [InlineData("ведьмак", "ВЕДЬМАК 3: Дикая Охота")] // case is not a matter of Latin letters only
    [InlineData("ДИКАЯ охота", "ВЕДЬМАК 3: Дикая Охота")]
    [InlineData("ёж", "Ёжик в тумане")]
    [InlineData("3: ", "ВЕДЬМАК 3: Дикая Охота", "The Witcher 3: Wild Hunt")]
    [InlineData(" knight ", "Hollow Knight")] // spaces around the text are not part of it
    [InlineData("%", "100% Orange Juice")] // no character stands for other characters
    [InlineData("_", "Snake_Pass")]
    [InlineData("w%r")]
    [InlineData("hollow knight 2")]
    [InlineData("", "100% Orange Juice", "Hollow Knight", "Snake_Pass", "The Witcher 3: Wild Hunt", "ВЕДЬМАК 3: Дикая Охота", "Ёжик в тумане")]
    [InlineData("  ", "100% Orange Juice", "Hollow Knight", "Snake_Pass", "The Witcher 3: Wild Hunt", "ВЕДЬМАК 3: Дикая Охота", "Ёжик в тумане")]
    public void Search_matches_regardless_of_case_and_position_in_the_name_and_an_empty_search_returns_everything(
        string search, params string[] expected)
    {
        Add("The Witcher 3: Wild Hunt", "ВЕДЬМАК 3: Дикая Охота", "Hollow Knight", "100% Orange Juice", "Snake_Pass",
            "Ёжик в тумане");

        Assert.Equal(expected.Order(), Names(search).Order());
    }

    [Theory]
    [InlineData("counter strike", "Counter-Strike 2")] // a sign in the name is not one that has to be typed
    [InlineData("counter-strike", "Counter-Strike 2")]
    [InlineData("counter - strike", "Counter-Strike 2")]
    [InlineData("stalker", "S.T.A.L.K.E.R.: Тень Чернобыля")]
    [InlineData("dont starve", "Don't Starve Together")]
    [InlineData("don’t starve", "Don't Starve Together")] // nor is it the very sign that was typed
    [InlineData("40000", "Warhammer 40,000: Dawn of War")]
    [InlineData("pokemon", "Pokémon")] // an accent makes no other letter of it, in the name or in the search
    [InlineData("елка", "Ёлка")]
    [InlineData("tömb", "Tomb Raider")]
    [InlineData("together starve", "Don't Starve Together")] // each word by itself, in any order and any spaces
    [InlineData("тень   stalker", "S.T.A.L.K.E.R.: Тень Чернобыля")]
    [InlineData("tomb strike")] // all of them, not some
    [InlineData("br")] // within a word: not the end of one and the beginning of the next, as in "Tomb Raider"
    public void Search_finds_every_word_typed_whatever_the_signs_accents_and_order(string search, params string[] expected)
    {
        Add("Counter-Strike 2", "S.T.A.L.K.E.R.: Тень Чернобыля", "Don't Starve Together", "Warhammer 40,000: Dawn of War",
            "Pokémon", "Ёлка", "Tomb Raider");

        Assert.Equal(expected, Names(search));
    }

    [Theory]
    [InlineData("dark souls 3", "DARK SOULS III")] // a number is the same as its Roman numeral
    [InlineData("witcher iii", "The Witcher 3: Wild Hunt")]
    [InlineData("civ 5", "Sid Meier's Civilization V")]
    [InlineData("civ6", "Sid Meier's Civilization VI")] // and needs no space before it
    [InlineData("готика2", "Готика II: Ночь Ворона")]
    [InlineData("gta", "Grand Theft Auto V")] // the first letters of the words
    [InlineData("gta v", "Grand Theft Auto V")]
    [InlineData("gta5", "Grand Theft Auto V")]
    [InlineData("gtav", "Grand Theft Auto V")]
    [InlineData("tf2", "Team Fortress 2")]
    [InlineData("cs2", "Counter-Strike 2")] // of which a sign parts two,
    [InlineData("dst", "Don't Starve Together")] // but not an apostrophe
    [InlineData("l4d2", "Left 4 Dead 2")]
    [InlineData("gta6")]
    [InlineData("dark souls 2")]
    public void Search_finds_a_game_by_the_short_ways_players_write_its_name(string search, params string[] expected)
    {
        Add("DARK SOULS III", "The Witcher 3: Wild Hunt", "Sid Meier's Civilization V", "Sid Meier's Civilization VI",
            "Готика II: Ночь Ворона", "Grand Theft Auto V", "Team Fortress 2", "Counter-Strike 2", "Don't Starve Together",
            "Left 4 Dead 2");

        Assert.Equal(expected, Names(search));
    }

    [Theory]
    [InlineData("вщщь", "DOOM")] // "doom", typed with the Russian layout on
    [InlineData("ВЩЩЬ", "DOOM")]
    [InlineData("пеф5", "Grand Theft Auto V")] // the short ways too
    [InlineData("цшесрук 3Ж цшдв", "The Witcher 3: Wild Hunt")] // and the signs, some of which are letters there
    [InlineData("вщтэе ы", "Don't Starve Together")]
    [InlineData("ьщгте ? и", "Mount & Blade")]
    [InlineData("dtlmvfr", "Ведьмак 3: Дикая Охота")] // "ведьмак", typed with the English one on
    [InlineData("\"djk.wbz", "Эволюция")]
    [InlineData("жук")] // ";er": a letter that is a sign there is not dropped, or every name with "er" would be found
    [InlineData("б3")] // ",3"
    [InlineData("б")] // "," alone is no name
    [InlineData("зельда")] // "ptkmlf": in neither
    public void Search_finds_a_game_whose_name_was_typed_with_the_other_keyboard_layout_on(string search, params string[] expected)
    {
        Add("DOOM", "Grand Theft Auto V", "The Witcher 3: Wild Hunt", "Don't Starve Together", "Mount & Blade",
            "Warhammer 40,000", "Ведьмак 3: Дикая Охота", "Эволюция");

        Assert.Equal(expected, Names(search));
    }

    [Fact]
    public void Every_letter_is_known_in_both_keyboard_layouts()
    {
        const string english = "The quick brown fox jumps over the lazy dog";
        const string russian = "Съешь же ещё этих мягких французских булок, да выпей чаю";
        Add(english, russian);

        Assert.Equal([english], Names("еру йгшсл икщцт ащч огьзы щмук еру дфян вщп"));
        Assert.Equal([english], Names("ЕРУ ЙГШСЛ ИКЩЦТ АЩЧ ОГЬЗЫ ЩМУК ЕРУ ДФЯН ВЩП"));
        Assert.Equal([russian], Names("c]tim ;t to` 'nb[ vzurb[ ahfywepcrb[ ,ekjr? lf dsgtq xf."));
        Assert.Equal([russian], Names("C}TIM :T TO~ \"NB{ VZURB{ AHFYWEPCRB{ <EKJR? LF DSGTQ XF>"));
    }

    [Fact]
    public void What_a_name_in_the_library_has_as_it_was_typed_is_never_read_in_the_other_layout()
    {
        Add("Kenshi", "Тёмный лес", "DOOM");
        _library.SetFavorite(_games["Тёмный лес"], true);

        Assert.Equal(["Kenshi"], Names("k")); // which is "л"
        Assert.Equal(["Тёмный лес"], Names("л"));
        // Nor in a view whose own games do not have it: it means the same in all of them.
        Assert.Empty(_library.GetGames("k", view: View.Favorites));
        Assert.Equal([new(Widening.WholeLibrary, 1, false, View.All, null)],
            _library.GetWiderLooks("k", includeNotInstalled: false, View.Favorites, genre: null));
    }

    [Fact]
    public void Search_puts_the_names_nearest_to_what_was_typed_first_each_lot_in_the_order_asked_for()
    {
        Add("Dwarf Fortress", "God of War", "Mount & Blade: Warband", "Warframe", "Warhammer", "Wild Arms Reborn",
            "Red Dead Redemption 2", "Resident Evil 2");
        Play("Dwarf Fortress", minutes: 50);
        Play("Warhammer", minutes: 5);

        // It begins with it, or has it for its initials; a word of it does; it has it somewhere inside.
        Assert.Equal(
            ["Warframe", "Warhammer", "Wild Arms Reborn", "God of War", "Mount & Blade: Warband", "Dwarf Fortress"],
            Names("war"));
        Assert.Equal(
            ["Warhammer", "Warframe", "Wild Arms Reborn", "God of War", "Mount & Blade: Warband", "Dwarf Fortress"],
            Names("war", SortOrder.TimePlayed));
        Assert.Equal(["Resident Evil 2", "Red Dead Redemption 2"], Names("re2"));
    }

    // Half of an emoji and U+FFFE are no text, and .NET's normalisation of a text throws on them: at every key typed, for
    // a name that has one.
    [Fact]
    public void What_is_no_character_in_a_name_or_a_search_is_looked_past()
    {
        Add("Odd \uFFFE Name", "Tomb Raider");

        Assert.Equal(["Odd \uFFFE Name"], Names("odd name"));
        Assert.Equal(["Tomb Raider"], Names("tomb \uD83D"));
        Assert.Equal(["Tomb Raider"], Names("raider\uFFFE"));
    }

    [Fact]
    public void By_name_games_come_in_the_order_of_a_dictionary_whatever_their_case_and_alphabet()
    {
        // Compared code by code, capitals would come before all small letters, "Ё" before "А", "ё" after "я",
        // and "10" before "2".
        Add("Яблоко", "ёлка", "Zeus", "Game 10", "anno 1800", "Ёрш", "Борщ", "Game 2", "Егерь", "Banner Saga", "арбуз",
            "Жук");

        Assert.Equal(
            ["anno 1800", "Banner Saga", "Game 2", "Game 10", "Zeus", "арбуз", "Борщ", "Егерь", "ёлка", "Ёрш", "Жук", "Яблоко"],
            Names());
        Assert.Equal(Names(), Names(sort: SortOrder.Name));
    }

    [Fact]
    public void By_last_played_the_most_recent_game_comes_first_and_games_never_played_come_last_by_name()
    {
        Add("Zeta", "Delta", "alpha", "Bravo", "Ёрш");
        Play("Bravo", minutes: 5);
        Play("Delta", minutes: 1);
        Play("Ёрш", minutes: 20);
        Play("Bravo", minutes: 1);

        Assert.Equal(["Bravo", "Ёрш", "Delta", "alpha", "Zeta"], Names(sort: SortOrder.LastPlayed));
    }

    [Fact]
    public void By_time_played_the_most_played_game_comes_first_equal_times_by_name_and_games_never_played_last()
    {
        Add("Zeta", "echo", "Delta", "alpha", "Bravo");
        Play("echo", minutes: 30);
        Play("Delta", minutes: 20);
        Play("Bravo", minutes: 30);
        Play("Delta", minutes: 70); // two sessions count together

        Assert.Equal(["Delta", "Bravo", "echo", "alpha", "Zeta"], Names(sort: SortOrder.TimePlayed));
    }

    [Fact]
    public void Search_and_sort_combine()
    {
        Add("Dark Souls", "Темные души", "DARK SOULS II", "Hollow Knight", "Darkest Dungeon", "Тёмный лес");
        Play("Darkest Dungeon", minutes: 10);
        Play("Dark Souls", minutes: 40);
        Play("Hollow Knight", minutes: 90);
        Play("Темные души", minutes: 15);

        Assert.Equal(["Dark Souls", "DARK SOULS II", "Darkest Dungeon"], Names("dark"));
        Assert.Equal(["Dark Souls", "Darkest Dungeon", "DARK SOULS II"], Names("DARK", SortOrder.TimePlayed));
        Assert.Equal(["Hollow Knight", "Dark Souls", "Darkest Dungeon", "DARK SOULS II"], Names("k", SortOrder.LastPlayed));
        Assert.Equal(["Темные души", "Тёмный лес"], Names("т", SortOrder.LastPlayed));
        Assert.Empty(Names("zelda", SortOrder.TimePlayed));
    }
}
