using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GameLauncher.Core;

/// <summary>What IGDB has on one of its games, as far as the launcher keeps it. Anything IGDB did not say is null.</summary>
/// <param name="SteamAppId">
/// The Steam app id IGDB records for the game, when the launcher knows it: the one it was asked by, or the one a search
/// answer names.
/// </param>
/// <param name="Developer">The names of its developers, ", "-joined.</param>
/// <param name="Released">Its first release, in Unix seconds, read as a UTC date (N10).</param>
/// <param name="Ratings">How many ratings it has, which decides between several games for one app id (C7).</param>
sealed record IgdbGame(
    long Id, string? Name, string? SteamAppId, string? Summary, string? Developer, long? Released,
    IReadOnlyList<Genre> Genres, long Ratings);

/// <summary>
/// IGDB's API as the launcher asks it: the queries, in IGDB's own language (Apicalypse), and the reading of their
/// answers. Nothing here sends anything: <see cref="Library.AskIgdbAsync"/> does. Nothing here trusts what comes back
/// either: an answer that cannot be read is null, never an empty list, so that it is never taken for IGDB having
/// nothing (R5).
/// </summary>
static class Igdb
{
    /// <summary>
    /// The most Steam app ids or IGDB ids one query names (R4). IGDB documents no cap on a list; this one is the
    /// launcher's own.
    /// </summary>
    public const int Batch = 250;

    /// <summary>The most entries one answer holds, IGDB's maximum. An answer this long may have been cut short.</summary>
    public const int Limit = 500;

    // Steam's number among IGDB's external game sources: inferred from IGDB's documentation, and checked live at gate 07.
    const int SteamSource = 1;

    /// <summary>The query of <c>/v4/external_games</c> for the IGDB games these Steam apps are, by their app ids.</summary>
    public static string ExternalGames(IEnumerable<string> appIds) =>
        $"fields game,uid; where external_game_source = {SteamSource} & uid = ({string.Join(",", appIds.Select(Quoted))}); " +
        $"limit {Limit};";

    /// <summary>
    /// The query of <c>/v4/games</c> for what IGDB has on these games, by their ids: not their other stores' records,
    /// which the launcher does not keep.
    /// </summary>
    public static string Games(IEnumerable<long> ids) =>
        "fields name,summary,first_release_date,genres.name,involved_companies.developer," +
        "involved_companies.company.name,total_rating_count; " +
        $"where id = ({string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)))}); limit {Limit};";

    /// <summary>The most games one search brings: IGDB's own default, in its order of likeness to the name.</summary>
    public const int Found = 10;

    /// <summary>
    /// The query of <c>/v4/games</c> that searches IGDB for a game added by hand by its name, and brings what IGDB has
    /// on each game found, with the Steam app id it records for it. Never sorted: IGDB gives the games most like the
    /// name first. Null when the name holds nothing to search by once <c>"</c> and <c>\</c> are taken out of it.
    /// </summary>
    public static string? Search(string name) => string.IsNullOrWhiteSpace(Bare(name))
        ? null
        : $"search {Quoted(name)}; fields name,summary,first_release_date,genres.name,involved_companies.developer," +
            "involved_companies.company.name,total_rating_count,external_games.uid,external_games.external_game_source; " +
            $"limit {Found};";

    // A text in a query. Steam's app ids are digits, and a game's name is the player's own text: without " and \,
    // nothing in either can end the text early.
    static string Quoted(string text) => $"\"{Bare(text)}\"";

    static string Bare(string text) => text.Replace("\"", "").Replace("\\", "");

    /// <summary>
    /// A name as two names are compared (AC 19, C6, K7): Unicode's compatibility form (NFKC), without ™, ®, © and
    /// apostrophes, every other character that is not a letter, a mark or a digit a space, in lower case, with no
    /// spaces around it and none twice. "Baldur's Gate™" and "BALDURS-GATE" are both "baldurs gate".
    /// </summary>
    public static string Normalise(string name)
    {
        // The signs go first: NFKC would make ™ the letters "TM".
        var composed = name.Replace("™", "").Replace("®", "").Replace("©", "").Normalize(NormalizationForm.FormKC);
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
    /// The entries of an answer of <c>/v4/external_games</c>: which IGDB game each Steam app id is, one app id possibly
    /// more than one. Null when the answer cannot be read.
    /// </summary>
    public static List<(long Game, string AppId)>? ReadExternalGames(byte[] body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.ValueKind != JsonValueKind.Array) return null;
            var entries = new List<(long, string)>();
            foreach (var entry in json.RootElement.EnumerateArray())
            {
                // ponytail: one entry that cannot be read makes the whole answer unreadable, so that its app id is
                // never taken for one IGDB has no record of. Leave out only that app id if IGDB is ever seen sending
                // such entries.
                if (entry.ValueKind != JsonValueKind.Object || Number(entry, "game") is not { } game ||
                    Text(entry, "uid") is not { } uid)
                    return null;
                entries.Add((game, uid));
            }
            return entries;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The games of an answer of <c>/v4/games</c>, a search's too, in its order, with what IGDB said of each. Null when
    /// the answer cannot be read; a field of a game that cannot be read is one IGDB did not say.
    /// </summary>
    public static List<IgdbGame>? ReadGames(byte[] body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.ValueKind != JsonValueKind.Array) return null;
            var games = new List<IgdbGame>();
            foreach (var game in json.RootElement.EnumerateArray())
            {
                if (game.ValueKind != JsonValueKind.Object || Number(game, "id") is not { } id) return null;
                games.Add(new(
                    id, Text(game, "name"), SteamAppOf(game), Text(game, "summary"), Developers(game),
                    Number(game, "first_release_date") is { } released && released >= EarliestDate && released <= LatestDate
                        ? released
                        : null,
                    Genres(game), Number(game, "total_rating_count") ?? 0));
            }
            return games;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Of the IGDB games one Steam app id is (C7): the one with the most ratings; of several with as many, the lowest
    /// id.
    /// </summary>
    public static IgdbGame Pick(IEnumerable<IgdbGame> games) =>
        games.OrderByDescending(game => game.Ratings).ThenBy(game => game.Id).First();

    /// <summary>
    /// Of the games a search for a game added by hand found, in IGDB's order (AC 19, C6): those whose name is the
    /// game's own, both normalised; of several, the one with the most ratings, and of those the first found; with none
    /// such, the first found; with none found, none. <c>Rule</c> is what <c>link_rule</c> keeps of how it was picked:
    /// "exact", "first" or "none"; <c>Candidates</c> how many found had the game's name.
    /// </summary>
    public static (IgdbGame? Entry, string Rule, int Candidates) Pick(string name, IReadOnlyList<IgdbGame> found)
    {
        var own = Normalise(name);
        // A name of signs alone is no name to equal.
        List<IgdbGame> named = own.Length == 0 ? [] : [.. found.Where(game => game.Name is { } its && Normalise(its) == own)];
        // OrderByDescending keeps the order of those with as many ratings.
        if (named.Count > 0) return (named.OrderByDescending(game => game.Ratings).First(), "exact", named.Count);
        return found.Count > 0 ? (found[0], "first", 0) : (null, "none", 0);
    }

    // The dates a DateTimeOffset holds, in Unix seconds: 0001-01-01 to 9999-12-31.
    const long EarliestDate = -62_135_596_800, LatestDate = 253_402_300_799;

    // Its developers' names, in IGDB's order, each once: the companies it marks as one, publishers and others left out.
    static string? Developers(JsonElement game)
    {
        if (!game.TryGetProperty("involved_companies", out var companies) || companies.ValueKind != JsonValueKind.Array)
            return null;
        var names = companies.EnumerateArray()
            .Where(company => company.ValueKind == JsonValueKind.Object &&
                company.TryGetProperty("developer", out var developer) && developer.ValueKind == JsonValueKind.True)
            .Select(company => company.TryGetProperty("company", out var named) && named.ValueKind == JsonValueKind.Object
                ? Text(named, "name")
                : null)
            .OfType<string>()
            .Distinct()
            .ToList();
        return names.Count == 0 ? null : string.Join(", ", names);
    }

    // The first Steam app id among its other stores' records, which a search asks for; null without one.
    static string? SteamAppOf(JsonElement game)
    {
        if (!game.TryGetProperty("external_games", out var records) || records.ValueKind != JsonValueKind.Array) return null;
        return records.EnumerateArray()
            .Where(record => record.ValueKind == JsonValueKind.Object && Number(record, "external_game_source") == SteamSource)
            .Select(record => Text(record, "uid"))
            .OfType<string>()
            .FirstOrDefault();
    }

    // Its genres, each once; one without an id or a name is left out.
    static List<Genre> Genres(JsonElement game)
    {
        if (!game.TryGetProperty("genres", out var genres) || genres.ValueKind != JsonValueKind.Array) return [];
        return
        [
            .. genres.EnumerateArray()
                .Select(genre => genre.ValueKind == JsonValueKind.Object && Number(genre, "id") is { } id &&
                    Text(genre, "name") is { } name
                    ? new Genre(id, name)
                    : null)
                .OfType<Genre>()
                .DistinctBy(genre => genre.Id),
        ];
    }

    // A whole number, if that is what is there.
    static long? Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt64(out var number)
            ? number
            : null;

    // A text with something in it, without the spaces around it; null for anything else.
    static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
        value.GetString()!.Trim() is { Length: > 0 } text
            ? text
            : null;
}
