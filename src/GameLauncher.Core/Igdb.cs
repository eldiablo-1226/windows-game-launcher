using System.Globalization;
using System.Text.Json;

namespace GameLauncher.Core;

/// <summary>What IGDB has on one of its games, as far as the launcher keeps it. Anything IGDB did not say is null.</summary>
/// <param name="SteamAppId">The Steam app id IGDB records for the game, when the launcher knows it.</param>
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

    // A text in a query. Steam's app ids are digits; whatever else one held could not end the text early.
    static string Quoted(string text) => $"\"{text.Replace("\"", "").Replace("\\", "")}\"";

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
    /// The games of an answer of <c>/v4/games</c>, with what IGDB said of each. Null when the answer cannot be read; a
    /// field of a game that cannot be read is one IGDB did not say.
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
                    id, Text(game, "name"), SteamAppId: null, Text(game, "summary"), Developers(game),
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
