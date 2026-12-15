using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GameLauncher.Core;

/// <summary>
/// Finds the installed Steam games, and what Steam has on its games, by reading Steam's own files. Local files only:
/// no account, no network, and nothing is ever written.
/// </summary>
/// <param name="folder">Says, each time it is asked, where Steam is installed; null when it is nowhere.</param>
sealed class SteamIntegration(Func<string?> folder) : IIntegration
{
    // Bit 4 of an app's state flags. Other bits may be set with it: an update that is waiting (2) does not make a
    // game any less installed. Without it the app is queued, downloading or half removed.
    const int FullyInstalled = 4;

    // "Steamworks Common Redistributables", which comes along with almost any game. Known by its id, so that it
    // stays out of the library even when the app cache cannot be read.
    const string CommonRedistributables = "228980";

    // What Steam's app cache calls the things that are not played: tools (redistributables, runtimes,
    // compatibility tools, SDKs, dedicated servers), soundtracks, videos and the like. Games, demos and software
    // are listed, as Steam's own library lists them.
    static readonly HashSet<string> NotPlayed = new(StringComparer.OrdinalIgnoreCase) { "tool", "config", "music", "video", "dlc" };

    // The genres a game can have from Steam, by Steam's number for each: as RAWG has them, whose list is the library's
    // one list of genres (C16). What else Steam files under genres is left out: free to play and early access, which
    // are none, and the kinds of software. A number of Steam's is never kept as it is: RAWG may have the same one for
    // something else, as it has 59, which is web publishing at Steam, for massively multiplayer games.
    static readonly Dictionary<int, Genre> Genres = new()
    {
        [1] = new(4, "Action"),
        [2] = new(10, "Strategy"),
        [3] = new(5, "RPG"),
        [4] = new(40, "Casual"),
        [9] = new(1, "Racing"),
        [18] = new(15, "Sports"),
        [23] = new(51, "Indie"),
        [25] = new(3, "Adventure"),
        [28] = new(14, "Simulation"),
        [29] = new(59, "Massively Multiplayer"),
    };

    public string Source => "Steam";

    public Findings FindGames(Action<string> note)
    {
        // No Steam is not a failure: there are just no Steam games. Nor does it say that the games already known were
        // uninstalled: Steam may be on a drive that is not connected, or the folder may have been chosen by mistake.
        var steam = folder();
        if (!IsIn(steam)) return new([], null);

        // An unreadable list of library folders fails the whole integration: half a list would look like half the
        // games having gone. Each folder is a numbered block with a "path", the Steam folder itself being the first
        // (the layout since 2021; a Steam client that still runs has it).
        var libraries = Vdf.Block(Vdf.Parse(ReadText(LibraryFolders(steam))), "libraryfolders").Values
            .OfType<Dictionary<string, object>>().Select(library => Vdf.Text(library, "path"));

        var installed = new Dictionary<string, FoundGame>();
        var unsure = new List<string>(); // where a game that is not listed may still be installed
        foreach (var library in libraries)
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps))
            {
                note($"Steam library folder \"{library}\" is not there (a drive that is not connected?). Skipped; " +
                    "its games keep their state.");
                unsure.Add(Path.GetFullPath(apps));
                continue;
            }
            foreach (var manifest in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                try
                {
                    var app = Vdf.Block(Vdf.Parse(ReadText(manifest)), "AppState");
                    if (!int.TryParse(Vdf.Text(app, "StateFlags"), out var state))
                        throw new InvalidDataException("\"StateFlags\" is not a number.");
                    var installFolder = Path.GetFullPath(Path.Combine(apps, "common", Vdf.Text(app, "installdir")));
                    if ((state & FullyInstalled) == 0)
                    {
                        // Steam is downloading, updating or repairing it. A game in the library stays as it was
                        // until Steam is done: uninstalling takes the manifest away, updating does not.
                        // ponytail: any manifest without the bit counts as work in progress. Should Steam ever be
                        // seen to leave one behind for an app it removed, tell that state apart here.
                        unsure.Add(installFolder);
                        continue;
                    }
                    // The id goes into a link for Steam, a file's path and a network address: digits, or nothing.
                    var id = Vdf.Text(app, "appid");
                    if (id.Length is 0 or > 10 || !id.All(char.IsAsciiDigit))
                        throw new InvalidDataException("\"appid\" is not a number.");
                    installed.TryAdd(id, new(id, Vdf.Text(app, "name"), installFolder));
                }
                catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    // One unreadable manifest costs one game, not the library. Which game it was is not known
                    // (Steam may be writing the file this moment), so no game of this library folder is taken
                    // for uninstalled this time.
                    note($"Skipped the Steam app manifest \"{manifest}\": {e.Message}");
                    unsure.Add(Path.GetFullPath(apps));
                }
            }
        }

        var known = AppCache(steam, installed.Keys, note);
        // A tool that got into the library while the app cache could not be read is not listed now, and so is
        // marked not installed: out of sight, with whatever it had.
        return new(
            [.. from app in installed.Values
                let about = known?.GetValueOrDefault(app.Key)
                where app.Key != CommonRedistributables && !(about?.Type is { } type && NotPlayed.Contains(type))
                select WithCover(app, steam, about?.Cover)],
            unsure,
            Played(steam, note),
            known?.ToDictionary(app => app.Key, app => app.Value.Facts));
    }

    // What Steam recorded as played by the account that signed in to it last on this machine. Each account that
    // ever signed in here has its own record, "userdata\<account id>\config\localconfig.vdf": per app "Playtime"
    // in minutes and "LastPlayed" in Unix seconds, each left out when there is nothing to say. The account id is the
    // low 32 bits of the 64-bit id that config\loginusers.vdf lists the accounts by, with when each last signed in.
    // Steam writes the record when it chooses, so a Steam that is running may hold more than the file does; the
    // file's last write time says as of when it holds what it holds. Null when any of it cannot be read or is not
    // understood: nothing is then imported, and the next refresh tries again. Whatever goes wrong here costs the
    // import, never the games.
    // ponytail: the account is the one with the latest "timestamp", without asking a running Steam who is signed in
    // (HKCU\Software\Valve\Steam\ActiveProcess\ActiveUser). On the one machine looked at, both named the same account.
    static PlayRecord? Played(string steam, Action<string> note)
    {
        try
        {
            var accounts = Vdf.Block(Vdf.Parse(ReadText(Path.Combine(steam, "config", "loginusers.vdf"))), "users");
            var latest = accounts.MaxBy(account => Number(Block(account.Value), "Timestamp")).Key;
            if (!ulong.TryParse(latest, NumberStyles.None, CultureInfo.InvariantCulture, out var steamId))
                throw new InvalidDataException("No account has signed in to Steam here.");

            var file = Path.Combine(
                steam, "userdata", ((uint)steamId).ToString(CultureInfo.InvariantCulture), "config", "localconfig.vdf");
            var asOf = new DateTimeOffset(File.GetLastWriteTimeUtc(file));
            var apps = Vdf.Parse(ReadText(file));
            foreach (var key in (string[])["UserLocalConfigStore", "Software", "Valve", "Steam", "apps"]) apps = Vdf.Block(apps, key);

            var games = new Dictionary<string, (uint, DateTimeOffset?)>();
            foreach (var (app, value) in apps)
            {
                if (value is not Dictionary<string, object> record) continue;
                var lastPlayed = Number(record, "LastPlayed");
                games[app] = (Number(record, "Playtime"), lastPlayed == 0 ? null : DateTimeOffset.FromUnixTimeSeconds(lastPlayed));
            }
            return new(games, asOf);
        }
        catch (Exception e)
        {
            // Not the file's path, nor the text of an error about a file: both name the account.
            note("Steam's record of play time could not be read, so nothing is imported until a refresh can read it: " +
                (e is InvalidDataException ? e.Message : e.GetType().Name));
            return null;
        }

        static Dictionary<string, object> Block(object value) =>
            value as Dictionary<string, object> ?? throw new InvalidDataException("A word where a block should be.");

        // A count Steam wrote down: none is 0, and anything but digits is not understood.
        static uint Number(Dictionary<string, object> block, string key) => block.GetValueOrDefault(key) switch
        {
            null => 0,
            string text when uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) => number,
            _ => throw new InvalidDataException($"\"{key}\" is not a number."),
        };
    }

    // Steam's list of its library folders, which every installation has.
    static string LibraryFolders(string steam) => Path.Combine(steam, "steamapps", "libraryfolders.vdf");

    /// <summary>Whether Steam is installed in this folder: whether a refresh would find its files there.</summary>
    public static bool IsIn([NotNullWhen(true)] string? folder) => folder is not null && File.Exists(LibraryFolders(folder));

    // Where the app's vertical cover is: a file in Steam's own cache of library pictures, and the same picture on
    // Valve's public image CDN. The two are laid out alike: under the app's id, the path the app cache gives, which
    // is a plain name ("library_600x900.jpg") or a name inside a folder named by 40 hex digits
    // ("<hash>/library_capsule.jpg"). The path was read out of a file and becomes part of a file's path and of an
    // address, so one of any other shape is not followed. Without a path the cover goes by the plain name every
    // cover had before the hashes came, which the CDN still answers to.
    // ponytail: the English cover at the size Steam's own library shows it, 300 by 450 pixels. The app cache also
    // lists covers per language and one twice that size ("image2x"), which Steam does not keep on disk; ask the
    // CDN for that one if tiles ever grow beyond 300 pixels.
    static FoundGame WithCover(FoundGame app, string steam, string? path)
    {
        if (path is null || !Regex.IsMatch(path, @"\A([0-9a-f]{40}/)?[A-Za-z0-9_]+\.(jpg|png)\z"))
            path = "library_600x900.jpg";
        return app with
        {
            Cover = new(
                Path.Combine(steam, "appcache", "librarycache", app.Key, path.Replace('/', Path.DirectorySeparatorChar)),
                new($"https://{SteamCdn.Host}/store_item_assets/steam/apps/{app.Key}/{path}")),
        };
    }

    // The folder Steam's client last ran from, else the one its installer recorded.
    public static string? FromRegistry() =>
        (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
            ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string)
        ?.Replace('/', '\\'); // Steam writes forward slashes there; the settings page shows this path to the player

    // Steam may be writing the file at this very moment; reading it must not depend on that.
    static FileStream Open(string file) =>
        new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    static string ReadText(string file)
    {
        using var reader = new StreamReader(Open(file));
        return reader.ReadToEnd();
    }

    // An app as Steam's app cache has it: what kind of thing it is ("Game", "Tool", "Application", ...), where its
    // vertical cover is, and what the library takes over of it.
    sealed record CachedApp(string? Type, string? Cover, GameFacts Facts);

    // What Steam's app cache says, by the app's id, of every app Steam knows of here, installed or not. A manifest says
    // none of it; the only local record is the app cache, a binary file with no published format. An app with a surprise
    // inside its entry is left out, and no other: the entry's size leads to the next one. Null when there is no app
    // cache, or it cannot be read.
    // ponytail: reads the one layout Steam has written since 2024. With any other layout nothing is known: every
    // installed app is then listed, tools included, covers go by their plain name, what the library has of the facts
    // stays, and the log says so. Teach it the new layout when Steam changes it.
    static Dictionary<string, CachedApp>? AppCache(string steam, ICollection<string> installed, Action<string> note)
    {
        var file = Path.Combine(steam, "appcache", "appinfo.vdf");
        if (!File.Exists(file)) return null;
        try
        {
            byte[] data;
            using (var stream = Open(file))
            {
                data = new byte[stream.Length];
                stream.ReadExactly(data);
            }
            if (BitConverter.ToUInt32(data, 0) != 0x07564429) throw new InvalidDataException("a layout this launcher does not know.");

            // After the 16-byte header come the apps, and after them one table of strings, how many there are and then
            // each with a zero byte at its end: every key in an app's data is a number into it.
            var strings = checked((int)BitConverter.ToInt64(data, 8));
            var keys = Encoding.UTF8.GetString(data.AsSpan(strings + 4)).Split('\0');
            if (keys.Length <= BitConverter.ToUInt32(data, strings))
                throw new InvalidDataException("a table of strings that is cut short.");

            var known = new Dictionary<string, CachedApp>();
            // Per app: its id, the size of the rest, 60 bytes of bookkeeping, then its key-value data. Id 0 ends.
            for (var at = 16; BitConverter.ToUInt32(data, at) is var id and not 0;)
            {
                var size = BitConverter.ToInt32(data, at + 4);
                if (size < 60 || size > strings - at - 8) throw new InvalidDataException("an app entry of an impossible size.");
                var key = id.ToString();
                try
                {
                    known[key] = ReadApp(data.AsSpan(at + 68, size - 60), keys);
                }
                catch (Exception e)
                {
                    // Told of an installed app only: the file has many that nobody here misses.
                    if (installed.Contains(key))
                        note($"Steam's app cache could not be read for app {key}, which may be a tool listed as a game: {e.Message}");
                }
                at += 8 + size;
            }
            return known;
        }
        // Whatever goes wrong in a file nobody documents, the answer is the same: carry on without it.
        catch (Exception e)
        {
            note($"Steam's app cache could not be read, so tools may be listed as games: {e.Message}");
            return null;
        }
    }

    // Walks an app's data once, for everything wanted of it. The data is one value after another: a byte for its kind,
    // its key, and what it holds, which for a block is more of them up to a byte 8; another 8 ends the data. A wanted
    // value of a kind it should not be is as good as missing. Throws at anything there is no way past, and never reads
    // outside the app's own data.
    static CachedApp ReadApp(ReadOnlySpan<byte> data, string[] keys)
    {
        string? type = null, cover = null, developer = null;
        string? role = null, name = null; // of the associated company whose block the walk is in
        int original = 0, onSteam = 0; // when it was first released anywhere, and when on Steam
        var developers = new List<string>();
        var genres = new List<Genre>();
        // The blocks the walk is in, the outermost first, and then the key it is at. A list, not a call per block: the
        // zeros that a power loss leaves in a file read as blocks inside blocks, deeper than a stack goes.
        var path = new List<string>();
        var at = 0;
        while (true)
        {
            var kind = data[at++];
            if (kind == 8) // the end of a block, or of the data
            {
                if (path.Count == 0) break;
                if (path is ["appinfo", "common", "associations", _])
                {
                    if (role == "developer" && name is not null) developers.Add(name);
                    (role, name) = (null, null);
                }
            }
            else
            {
                path.Add(keys[BitConverter.ToInt32(data[at..])]);
                at += 4;
                switch (kind)
                {
                    case 0: // a block: the values that follow are inside it
                        continue;
                    case 1: // text, ended by a zero byte
                        var length = data[at..].IndexOf((byte)0);
                        if (length < 0) throw new InvalidDataException("text that never ends.");
                        var text = data.Slice(at, length);
                        switch (path)
                        {
                            case ["appinfo", "common", "type"]: type = Text(text); break;
                            case ["appinfo", "common", "library_assets_full", "library_capsule", "image", "english"]:
                                cover = Text(text);
                                break;
                            case ["appinfo", "common", "associations", _, "type"]: role = Text(text); break;
                            case ["appinfo", "common", "associations", _, "name"]: name = Text(text); break;
                            case ["appinfo", "extended", "developer"]: developer = Text(text); break;
                        }
                        at += length + 1;
                        break;
                    case 2: // a 32-bit number
                        var number = BitConverter.ToInt32(data[at..]);
                        switch (path)
                        {
                            case ["appinfo", "common", "genres", _] when Genres.TryGetValue(number, out var genre):
                                genres.Add(genre);
                                break;
                            case ["appinfo", "common", "original_release_date"]: original = number; break;
                            case ["appinfo", "common", "steam_release_date"]: onSteam = number; break;
                        }
                        at += 4;
                        break;
                    case 3 or 4 or 6: // a fraction, a pointer, a colour: 32 bits too
                        at += 4;
                        break;
                    case 7 or 10: // a 64-bit number, without a sign or with one
                        at += 8;
                        break;
                    default:
                        throw new InvalidDataException($"a value of unknown kind {kind}.");
                }
            }
            path.RemoveAt(path.Count - 1);
        }
        if (developers.Count > 0) developer = string.Join(", ", developers.Distinct());
        return new(type, cover, new(developer, Day(original) ?? Day(onSteam), genres));

        // A text with something in it, without the spaces around it; null for any other.
        static string? Text(ReadOnlySpan<byte> text) =>
            Encoding.UTF8.GetString(text).Trim() is { Length: > 0 } said ? said : null;

        // The day it was in Pacific time at a moment in Unix seconds: that is how the Steam store dates its games. Read
        // in UTC, a release in the evening there would be a day late. Null for a number that is no date.
        static DateOnly? Day(int seconds) => seconds <= 0
            ? null
            : DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
                DateTimeOffset.FromUnixTimeSeconds(seconds), "Pacific Standard Time").DateTime);
    }
}

/// <summary>
/// Valve's public image CDN, which is asked for a cover or hero art that Steam's own cache does not have. The request
/// carries the address of the picture and nothing else: no cookie, no account, and no header that names the launcher,
/// the machine or the player. What comes back is not trusted: the library decodes it as it does a picture the player
/// chose before it is kept.
/// </summary>
static class SteamCdn
{
    public const string Host = "shared.steamstatic.com";

    // A cover is some tens of kilobytes. An answer that is larger than any cover, late, or a redirection (to
    // wherever the answer says) is a failed download.
    static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(20),
        MaxResponseContentBufferSize = 8 << 20,
    };

    /// <summary>The bytes at an address of the CDN. Throws for any other address, and when they cannot be had.</summary>
    public static Task<byte[]> Fetch(Uri address) =>
        address is { Scheme: "https", Host: Host, IsDefaultPort: true }
            ? Client.GetByteArrayAsync(address)
            : throw new ArgumentException($"Not an address of Steam's image CDN: {address}");
}

/// <summary>
/// The Steam store as the launcher asks it for the description of a game: the request, and the reading of its answer.
/// The store needs no key, and is told the game's app id and a language and nothing else. Nothing here sends anything:
/// <see cref="Library.AskAsync"/> does. Nothing here trusts what comes back either: an answer that cannot be read is
/// null, never an empty text, so that it is never taken for the store having none (R5).
/// </summary>
static class SteamStore
{
    /// <summary>The store's own name for a language. What it says in that language is kept under the same name.</summary>
    public static string Name(StoreLanguage language) => language == StoreLanguage.Russian ? "russian" : "english";

    /// <summary>The request for what the store says of the app of this id, in the language of this name.</summary>
    public static HttpRequestMessage Request(string app, string language) =>
        new(HttpMethod.Get, $"https://store.steampowered.com/api/appdetails?appids={app}&l={language}");

    /// <summary>
    /// The short description in an answer about the app of this id, as plain text. Empty when the store has none: it
    /// knows no such app, or nothing is left of the text. Null when the answer cannot be read.
    /// </summary>
    public static string? ReadDescription(byte[] body, string app) => Json.Read(body, answer =>
    {
        // Each of these throws at a value of another kind than it reads, and Read takes that for an answer that cannot
        // be read.
        if (!answer.TryGetProperty(app, out var about) || !about.TryGetProperty("success", out var known)) return null;
        if (!known.GetBoolean()) return "";
        return about.TryGetProperty("data", out var data) &&
            data.TryGetProperty("short_description", out var text) && text.GetString() is { } html
                ? Html.PlainText(html) ?? ""
                : null;
    });
}

/// <summary>
/// Valve's key-value text format, as far as Steam's own files use it: quoted words in pairs, where the second of
/// a pair is either a word or a block of pairs in braces. Keys are compared without regard to case, as Steam
/// compares them. Anything else in the text is a reason to refuse it.
/// </summary>
static class Vdf
{
    /// <exception cref="InvalidDataException">The text is not in the format.</exception>
    public static Dictionary<string, object> Parse(string text)
    {
        var at = 0;
        return Block(text, ref at, nested: false);
    }

    /// <summary>The block stored under <paramref name="key"/>.</summary>
    public static Dictionary<string, object> Block(Dictionary<string, object> block, string key) =>
        block.GetValueOrDefault(key) as Dictionary<string, object> ?? throw new InvalidDataException($"No \"{key}\" block.");

    /// <summary>The word stored under <paramref name="key"/>.</summary>
    public static string Text(Dictionary<string, object> block, string key) =>
        block.GetValueOrDefault(key) as string ?? throw new InvalidDataException($"No \"{key}\" value.");

    static Dictionary<string, object> Block(string text, ref int at, bool nested)
    {
        var block = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            var (kind, key) = Next(text, ref at);
            if (kind is '}' or '\0')
            {
                if ((kind == '}') != nested) throw new InvalidDataException(nested ? "A block is never closed." : "A } without its {.");
                return block;
            }
            var (valueKind, value) = Next(text, ref at);
            if (kind != '"' || valueKind is '}' or '\0') throw new InvalidDataException("A key without a value.");
            block[key] = valueKind == '{' ? Block(text, ref at, nested: true) : value;
        }
    }

    // The next token: a brace, a quoted word ('"', with its text unescaped), or '\0' at the end of the text.
    static (char Kind, string Word) Next(string text, ref int at)
    {
        while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
        if (at == text.Length) return ('\0', "");
        var first = text[at++];
        if (first is '{' or '}') return (first, "");
        if (first != '"') throw new InvalidDataException($"Unexpected character at position {at - 1}.");

        var word = new StringBuilder();
        for (; at < text.Length; at++)
        {
            var c = text[at];
            if (c == '"')
            {
                at++;
                return ('"', word.ToString());
            }
            if (c == '\\' && ++at < text.Length) c = text[at] switch { 'n' => '\n', 't' => '\t', var other => other };
            word.Append(c);
        }
        throw new InvalidDataException("A quoted word is never closed.");
    }
}
