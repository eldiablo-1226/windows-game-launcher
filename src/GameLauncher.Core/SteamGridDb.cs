using System.Text.Json;
using static GameLauncher.Core.Json;

namespace GameLauncher.Core;

/// <summary>A picture SteamGridDB has of a game.</summary>
/// <param name="Extension">The extension a file of it gets, by what SteamGridDB says it is.</param>
/// <param name="Size">Its width and height in pixels: "600x900".</param>
sealed record SgdbPicture(Uri Address, string Extension, string Size, long Score);

/// <summary>
/// SteamGridDB's API as the launcher asks it: the requests, and the reading of their answers. Nothing here sends
/// anything: <see cref="Library.AskAsync"/> does. Nothing here trusts what comes back either: an answer that cannot be
/// read is null, never an empty list, so that it is never taken for SteamGridDB having nothing (R5).
/// </summary>
static class SteamGridDb
{
    // Pictures that stand still and that anyone may see, in the two formats the launcher takes (AC 9, S6).
    const string Filters = "&types=static&nsfw=false&humor=false&epilepsy=false&mimes=image/png,image/jpeg";

    // The size of hero art taken first: as wide as most pages need, at a quarter of the other one's pixels.
    const string FirstHeroSize = "1920x620";

    /// <summary>The covers asked for: portraits, as the library shows them.</summary>
    public const string CoverQuery = "?dimensions=600x900" + Filters;

    /// <summary>The hero art asked for: the wide picture across the top of a game's page, in either of its sizes.</summary>
    public const string HeroQuery = "?dimensions=" + FirstHeroSize + ",3840x1240" + Filters;

    /// <summary>How many pictures are tried for a game at most, one after another that cannot be shown (AC 10).</summary>
    public const int TriedAtMost = 3;

    /// <summary>A request of the API, with the key in its header and nothing else.</summary>
    public static HttpRequestMessage Request(string key, string pathAndQuery) =>
        new(HttpMethod.Get, "https://www.steamgriddb.com/api/v2" + pathAndQuery)
        {
            Headers = { Authorization = new("Bearer", key) },
        };

    /// <summary>
    /// Where a game is searched for by its name as <see cref="Rawg.Normalise"/> has it. A name as it is may hold a "/"
    /// or a "?", which would make another address of it: the 404 that answers would pass for SteamGridDB having no such
    /// game (K7).
    /// </summary>
    public static string SearchPath(string name) => $"/search/autocomplete/{Uri.EscapeDataString(name)}";

    /// <summary>The games a search found, in SteamGridDB's order. Null when the answer cannot be read.</summary>
    public static List<(long Id, string Name)>? ReadSearch(byte[] body) => Read(body, answer =>
    {
        if (List(answer) is not { } list) return null;
        var found = new List<(long, string)>();
        foreach (var game in list.EnumerateArray())
        {
            if (Number(game, "id") is { } id && Text(game, "name") is { } name) found.Add((id, name));
        }
        return found.Count == 0 && list.GetArrayLength() > 0 ? null : found;
    });

    /// <summary>
    /// The game a search for this normalised name is taken to mean (C6, C19): the first found that has the name,
    /// normalised too, or else the first found if its name is alike; null with neither.
    /// </summary>
    public static long? Pick(string name, IReadOnlyList<(long Id, string Name)> found)
    {
        foreach (var game in found)
        {
            if (Rawg.Normalise(game.Name) == name) return game.Id;
        }
        return found is [var first, ..] && Rawg.Alike(name, Rawg.Normalise(first.Name)) ? first.Id : null;
    }

    /// <summary>
    /// The pictures of an answer of <c>/grids</c> or <c>/heroes</c> that may be shown, the best first (S6): the highest
    /// score, and for hero art the first size before any score; of equals, the first in SteamGridDB's order. What it
    /// flags, or has in another format, is left out, whatever was asked for. Null when the answer cannot be read; so it
    /// is when nothing is left of a list for any other reason, which is then no sign that SteamGridDB has nothing.
    /// </summary>
    public static List<SgdbPicture>? ReadPictures(byte[] body, bool hero) => Read(body, answer =>
    {
        if (List(answer) is not { } list) return null;
        var fit = new List<SgdbPicture>();
        var unfit = 0;
        foreach (var picture in list.EnumerateArray())
        {
            var mime = Text(picture, "mime");
            var extension = mime switch { "image/png" => ".png", "image/jpeg" => ".jpg", _ => null };
            if (Flagged(picture, "nsfw") || Flagged(picture, "humor") || Flagged(picture, "epilepsy") ||
                (mime is not null && extension is null))
            {
                unfit++;
                continue;
            }
            if (extension is null || !Uri.TryCreate(Text(picture, "url"), UriKind.Absolute, out var address)) continue;
            var size = $"{Number(picture, "width")}x{Number(picture, "height")}";
            fit.Add(new(address, extension, size, Number(picture, "score") ?? 0));
        }
        if (fit.Count == 0 && unfit < list.GetArrayLength()) return null;
        return fit // both keep the order of equals
            .OrderByDescending(picture => hero && picture.Size == FirstHeroSize)
            .ThenByDescending(picture => picture.Score)
            .ToList();
    });

    // The list in an answer that says it went well; null for any other.
    static JsonElement? List(JsonElement answer) =>
        answer.TryGetProperty("success", out var well) && well.ValueKind == JsonValueKind.True &&
        answer.TryGetProperty("data", out var list) && list.ValueKind == JsonValueKind.Array
            ? list
            : null;

    static bool Flagged(JsonElement picture, string flag) =>
        picture.TryGetProperty(flag, out var value) && value.ValueKind is not (JsonValueKind.False or JsonValueKind.Null);
}
