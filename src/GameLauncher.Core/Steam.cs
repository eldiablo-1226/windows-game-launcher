using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GameLauncher.Core;

/// <summary>
/// Finds the installed Steam games by reading Steam's own files. Local files only: no account, no network, and
/// nothing is ever written.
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
                let about = known.GetValueOrDefault(app.Key)
                where app.Key != CommonRedistributables && !(about.Kind is { } kind && NotPlayed.Contains(kind))
                select WithCover(app, steam, about.Cover)],
            unsure,
            Played(steam, note));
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

    // What Steam's app cache says of each of these apps: what kind of thing it is ("Game", "Tool", "Application",
    // ...) and where its vertical cover is. A manifest says neither; the only local record is the app cache, a
    // binary file with no published format.
    // ponytail: reads the one layout Steam has written since 2024. With any other layout, or any surprise inside
    // it, nothing is known: every installed app is then listed, tools included, covers go by their plain name, and
    // the log says so. Teach it the new layout when Steam changes it.
    static Dictionary<string, (string? Kind, string? Cover)> AppCache(string steam, ICollection<string> ids, Action<string> note)
    {
        var known = new Dictionary<string, (string? Kind, string? Cover)>();
        var file = Path.Combine(steam, "appcache", "appinfo.vdf");
        if (!File.Exists(file)) return known;
        try
        {
            byte[] data;
            using (var stream = Open(file))
            {
                data = new byte[stream.Length];
                stream.ReadExactly(data);
            }
            if (BitConverter.ToUInt32(data, 0) != 0x07564429) throw new InvalidDataException("a layout this launcher does not know.");

            // After the 16-byte header come the apps, and after them one table of strings: every key in an app's
            // data is a number into it.
            var keys = Encoding.UTF8.GetString(data.AsSpan(checked((int)BitConverter.ToInt64(data, 8) + 4))).Split('\0');
            // Per app: its id, the size of the rest, 60 bytes of bookkeeping, then its key-value data. Id 0 ends.
            for (var at = 16; BitConverter.ToUInt32(data, at) is var id and not 0;)
            {
                var size = BitConverter.ToInt32(data, at + 4);
                if (size < 60) throw new InvalidDataException("an app entry of an impossible size.");
                if (ids.Contains(id.ToString()))
                {
                    int kind = at + 68, cover = at + 68; // the app's data is walked once for each
                    known[id.ToString()] = (
                        Find(data, ref kind, keys, ["appinfo", "common", "type"]),
                        Find(data, ref cover, keys, ["appinfo", "common", "library_assets_full", "library_capsule", "image", "english"]));
                }
                at += 8 + size;
            }
        }
        // Whatever goes wrong in a file nobody documents, the answer is the same: carry on without it.
        catch (Exception e)
        {
            note($"Steam's app cache could not be read, so tools may be listed as games: {e.Message}");
        }
        return known;
    }

    // Walks one block of the app cache's binary key-value data, from `at` to the block's end, and returns the text
    // found at `path` when the block has it.
    static string? Find(ReadOnlySpan<byte> data, ref int at, string[] keys, ReadOnlySpan<string> path)
    {
        string? found = null;
        while (data[at++] is var kind and not 8) // 8 ends a block
        {
            var wanted = path.Length > 0 && keys[BitConverter.ToInt32(data[at..])] == path[0];
            at += 4;
            switch (kind)
            {
                case 0: // a block inside this one
                    var inside = Find(data, ref at, keys, wanted ? path[1..] : []);
                    found ??= inside;
                    break;
                case 1: // text, ended by a zero byte
                    var length = data[at..].IndexOf((byte)0);
                    if (length < 0) throw new InvalidDataException("text that never ends.");
                    if (wanted && path.Length == 1) found = Encoding.UTF8.GetString(data.Slice(at, length));
                    at += length + 1;
                    break;
                case 2: // a 32-bit number
                    at += 4;
                    break;
                case 7: // a 64-bit number
                    at += 8;
                    break;
                default:
                    throw new InvalidDataException($"a value of unknown kind {kind}.");
            }
        }
        return found;
    }
}

/// <summary>
/// The launcher's only use of the network: a cover that Steam's own cache does not have is asked of Valve's public
/// image CDN. The request carries the address of the picture and nothing else: no cookie, no account, and no header
/// that names the launcher, the machine or the player. What comes back is not trusted: the library decodes it as it
/// does a picture the player chose before it is kept.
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
