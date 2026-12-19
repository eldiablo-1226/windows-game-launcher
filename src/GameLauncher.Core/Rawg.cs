using System.Globalization;
using System.Text;
using System.Text.Json;
using static GameLauncher.Core.Json;

namespace GameLauncher.Core;

/// <summary>
/// A game as RAWG lists it, which a game added by hand can be linked to: its number there, its name, and the year it
/// came out, if RAWG knows it.
/// </summary>
public sealed record RawgEntry(long Id, string Name, int? Year)
{
    /// <summary>
    /// The name with the year, which tells games of one name apart: "Portal 2 (2011)". RAWG has the year in some names
    /// itself, "DOOM (2016)", and it is not said twice.
    /// </summary>
    public string Title => Year is { } year && Rawg.WithoutYear(Name) == Name ? $"{Name} ({year})" : Name;

    /// <summary>The game's page on RAWG's site, to link to beside what came from there (C17).</summary>
    public Uri Page => new($"https://rawg.io/games/{Id}");
}

/// <summary>A game that a search of RAWG found, and how many ratings it has, which decides between several of one name.</summary>
sealed record RawgFound(RawgEntry Entry, long Ratings);

/// <summary>What RAWG has on one of its games, as far as the launcher keeps it. Anything RAWG did not say is null.</summary>
/// <param name="Summary">Its description, as plain text.</param>
/// <param name="Developer">The names of its developers, ", "-joined.</param>
sealed record RawgGame(
    long Id, string Name, string? Summary, string? Developer, DateOnly? Released, IReadOnlyList<Genre> Genres);

/// <summary>
/// RAWG's API as the launcher asks it: the requests, and the reading of their answers. Nothing here sends anything:
/// <see cref="Library.AskAsync"/> does. Nothing here trusts what comes back either: an answer that cannot be read is
/// null, never an empty list, so that it is never taken for RAWG having nothing (R5).
/// </summary>
static class Rawg
{
    /// <summary>The request for RAWG's genres, which checks a key.</summary>
    public static HttpRequestMessage GenresRequest(string key) => Request(key, "/genres");

    /// <summary>
    /// The request that searches RAWG for a game by its name, as the player typed it. It asks for forty games, as
    /// RAWG's own site does: a game is not always near the top of a search for its own name.
    /// </summary>
    public static HttpRequestMessage SearchRequest(string key, string name) =>
        Request(key, "/games", $"&search={Uri.EscapeDataString(name)}&page_size=40");

    /// <summary>The request for what RAWG has on the game of this id.</summary>
    public static HttpRequestMessage GameRequest(string key, long id) => Request(key, $"/games/{id}");

    // RAWG takes its key in the address, and in no other way. So an address as it was sent is never logged or kept, and
    // neither is an answer as it came: its links to further pages repeat the address.
    static HttpRequestMessage Request(string key, string path, string query = "") =>
        new(HttpMethod.Get, $"https://api.rawg.io/api{path}?key={Uri.EscapeDataString(key)}{query}");

    /// <summary>
    /// Whether an answer says that the key is wrong: a 401 with one of the two texts RAWG gives it. Any other 401 may
    /// mean something a new key would not help, such as a month whose requests are used up, for which RAWG documents
    /// no answer.
    /// </summary>
    public static bool RefusesKey(WebAnswer answer) =>
        answer is { Status: 401, Body: { } body } &&
        Read(body, said => Text(said, "error")) is "The API key is not found" or "The key parameter is not provided";

    /// <summary>The genres of an answer of <c>/genres</c>. Null when the answer cannot be read.</summary>
    public static List<Genre>? ReadGenres(byte[] body) => Read(body, answer => Genres(answer, "results"));

    /// <summary>
    /// The games a search found, in RAWG's order; one with no id or no name is passed over. Null when the answer cannot
    /// be read.
    /// </summary>
    public static List<RawgFound>? ReadSearch(byte[] body) => Read(body, answer => Items(answer, "results")?
        .Select(game => Number(game, "id") is { } id && Text(game, "name") is { } name
            ? new RawgFound(new(id, name, Released(game)?.Year), Number(game, "ratings_count") ?? 0)
            : null)
        .OfType<RawgFound>()
        .ToList());

    /// <summary>
    /// What RAWG has on the game of this id. Null when the answer cannot be read, or is about no such game; anything
    /// else in it that is not what it should be is something RAWG did not say.
    /// </summary>
    public static RawgGame? ReadGame(byte[] body, long id) => Read(body, game =>
        Number(game, "id") == id && Text(game, "name") is { } name
            ? new RawgGame(
                id, name, Text(game, "description") is { } html ? Html.PlainText(html) : null, Developers(game),
                Released(game), Genres(game, "genres") ?? [])
            : null);

    /// <summary>
    /// A name as two names are compared (AC 19, C6, K7): Unicode's compatibility form (NFKC), without ™, ®, © and
    /// apostrophes, every other character that is not a letter, a mark or a digit a space, in lower case, with no
    /// spaces around it and none twice. "Baldur's Gate™" and "BALDURS-GATE" are both "baldurs gate".
    /// </summary>
    public static string Normalise(string name)
    {
        // The signs go first: NFKC would make ™ the letters "TM". U+FFFE too, which is no character: it would throw, and
        // a name RAWG or the player gives is never to end the pass.
        var composed = name.Replace("™", "").Replace("®", "").Replace("©", "").Replace('\uFFFE', ' ')
            .Normalize(NormalizationForm.FormKC);
        var normal = new StringBuilder(composed.Length);
        foreach (var rune in composed.EnumerateRunes())
        {
            if (rune.Value is '\'' or '‘' or '’' or 'ʼ') continue; // "Baldur's" is "Baldurs"
            var kept = Rune.GetUnicodeCategory(rune) is
                UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or
                UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.NonSpacingMark or
                UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or
                UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;
            // A space between words once, and none at either end.
            if (kept) normal.Append(Rune.ToLowerInvariant(rune));
            else if (normal.Length > 0 && normal[^1] != ' ') normal.Append(' ');
        }
        return normal.ToString().TrimEnd(' ');
    }

    /// <summary>
    /// A name without the year in brackets at its end, (19xx) or (20xx), by which RAWG tells games of one name apart
    /// (C15): "DOOM (2016)" is "DOOM". A name that has none, "Cyberpunk 2077" among them, is as it was.
    /// </summary>
    public static string WithoutYear(string name)
    {
        var whole = name.TrimEnd();
        var dated = whole is
            [.., '(', '1', '9', >= '0' and <= '9', >= '0' and <= '9', ')'] or
            [.., '(', '2', '0', >= '0' and <= '9', >= '0' and <= '9', ')'];
        return dated && whole[..^6].TrimEnd() is { Length: > 0 } rest ? rest : name;
    }

    /// <summary>
    /// Whether one of two names, both normalised, may be taken for the other (C19): all the words of one are in the
    /// other, "witcher 3" in "the witcher 3 wild hunt", where a number is the same word as its Roman numeral; or they
    /// differ in their spaces alone, as "eldenring" and "elden ring" do. A name of no words is like none.
    /// </summary>
    public static bool Alike(string one, string other)
    {
        var (ones, others) = (Words(one), Words(other));
        return ones.Length > 0 && others.Length > 0 &&
            (ones.All(others.Contains) || others.All(ones.Contains) || string.Concat(ones) == string.Concat(others));

        static string[] Words(string name) => [.. name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Numbered)];
    }

    /// <summary>The number a word in small letters is the Roman numeral of; any other word is as it was.</summary>
    public static string Numbered(string word) => Array.IndexOf(Numerals, word) is var at and >= 0 ? $"{at + 2}" : word;

    // The Roman numerals from 2 on, as games are numbered. "i" is not among them: it is a word of its own too.
    static readonly string[] Numerals =
        ["ii", "iii", "iv", "v", "vi", "vii", "viii", "ix", "x", "xi", "xii", "xiii", "xiv", "xv", "xvi"];

    /// <summary>
    /// Of the games a search for a game added by hand found, in RAWG's order (AC 19, C6, C15, C19): those whose name is
    /// the game's own, as it stands or without RAWG's year at its end, all normalised; of several, the one with the most
    /// ratings, and of those the first found; with none such, the first found, if its name is alike, with its year or
    /// without; else none. <c>Rule</c> is what <c>link_rule</c> keeps of how it was picked: "exact", "first" or "none";
    /// <c>Candidates</c> how many found had the game's name. The game's name normalises to something, or it was not
    /// searched for.
    /// </summary>
    public static (RawgEntry? Entry, string Rule, int Candidates) Pick(string name, IReadOnlyList<RawgFound> found)
    {
        var own = Normalise(name);
        var named = found
            .Where(game => Normalise(game.Entry.Name) == own || Normalise(WithoutYear(game.Entry.Name)) == own)
            .ToList();
        // OrderByDescending keeps the order of those with as many ratings.
        if (named.Count > 0) return (named.OrderByDescending(game => game.Ratings).First().Entry, "exact", named.Count);
        // A search takes any word of a name, so the first result may be any game. One further down is no better a guess.
        return found is [var first, ..] &&
            (Alike(own, Normalise(first.Entry.Name)) || Alike(own, Normalise(WithoutYear(first.Entry.Name))))
                ? (first.Entry, "first", 0)
                : (null, "none", 0);
    }

    // The objects in a list; null without the list.
    static IEnumerable<JsonElement>? Items(JsonElement item, string list) =>
        item.TryGetProperty(list, out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Where(each => each.ValueKind == JsonValueKind.Object)
            : null;

    // The genres in a list, each once; one without an id or a name is left out. Null without the list.
    static List<Genre>? Genres(JsonElement item, string list) => Items(item, list)?
        .Select(genre => Number(genre, "id") is { } id && Text(genre, "name") is { } name ? new Genre(id, name) : null)
        .OfType<Genre>()
        .DistinctBy(genre => genre.Id)
        .ToList();

    // Its developers' names, in RAWG's order, each once.
    static string? Developers(JsonElement game)
    {
        var names = (Items(game, "developers") ?? []).Select(each => Text(each, "name")).OfType<string>().Distinct();
        return string.Join(", ", names) is { Length: > 0 } joined ? joined : null;
    }

    // The day it came out, which RAWG writes "2011-04-18"; null for anything else.
    static DateOnly? Released(JsonElement game) =>
        DateOnly.TryParseExact(
            Text(game, "released"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;
}
