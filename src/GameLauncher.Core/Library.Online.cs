using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Core;

// The online sources: SteamGridDB, IGDB and the Steam store. Their keys and the checks of them, the requests every
// source step sends, the pass that asks them in the background, and the way back from the schema that keeps what they
// found.
public sealed partial class Library
{
    // The service addresses, and what a check of a SteamGridDB key asks: Half-Life 2's hero art, which every key may
    // see. With the hero filters: SteamGridDB's edge cache answers some plain addresses without asking for the key.
    const string SteamGridDbApi = "https://www.steamgriddb.com/api/v2";
    internal const string HeroQuery =
        "?dimensions=1920x620,3840x1240&types=static&nsfw=false&humor=false&epilepsy=false&mimes=image/png,image/jpeg";
    const string CheckedApp = "220";
    const string IgdbApi = "https://api.igdb.com/v4/";
    static readonly Uri TwitchToken = new("https://id.twitch.tv/oauth2/token");

    // A token with less than this to live is replaced before it is used.
    static readonly TimeSpan TokenMargin = TimeSpan.FromDays(1);

    /// <summary>
    /// Raised when an online source stops for the rest of the run: its key was refused, it kept asking for fewer
    /// requests, it did not answer in time, it could not be reached, or what it answered could not be used. Once per
    /// source and run; saving a key of the source lets it be asked again, and so fail again. Never for the Steam store,
    /// whose failures are only logged. Everything else goes on working. May come from any thread.
    /// </summary>
    public event Action<OnlineSource, OnlineFailure>? OnlineFailed;

    /// <summary>
    /// Raised after what the online sources found about games was written (a description, genres, a developer, a
    /// release date, a link, hero art or a cover), with the ids of those games. A <see cref="Game"/> carries none of
    /// it but the cover, so a page that shows one of these games asks again. May come from any thread.
    /// </summary>
    // Raised by the source steps, which write what the sources found; the pass has none yet (CS0067: never used).
#pragma warning disable CS0067
    public event Action<IReadOnlyCollection<long>>? OnlineDataChanged;
#pragma warning restore CS0067

    // The online state that is not in the database: clients, stops, key generations, the token, the pass. Visible to
    // the tests, which look into it.
    internal Online Online { get; }

    /// <summary>
    /// Saves a key the player brings, encrypted for the current Windows user, or takes it away when
    /// <paramref name="value"/> is null, empty or nothing but spaces. Spaces around a key are not kept. The key's
    /// source is then <see cref="KeyState.Unchecked"/>, or <see cref="KeyState.Missing"/> while IGDB lacks one of its
    /// two keys; either Twitch key also drops the IGDB token the launcher holds. A source that stopped for the run may
    /// be asked again. Nothing is sent anywhere, and the key is never written to the log. A key Windows cannot encrypt
    /// is not saved, and everything stays as it was: the log says why.
    /// </summary>
    public void SetKey(OnlineKey key, string? value)
    {
        var row = RowOf(key);
        var source = SourceOf(key);
        string? blob = null;
        if (!string.IsNullOrWhiteSpace(value))
        {
            try
            {
                blob = Secrets.Protect(value.Trim());
            }
            catch (CryptographicException e)
            {
                Note($"Setting: the {NameOf(key)} was not saved: Windows could not encrypt it: {e.Message}");
                return;
            }
        }

        bool tokenDropped;
        lock (_gate)
        {
            if (_disposed) return;
            using var transaction = _db.BeginTransaction();
            Set(row, blob);
            var complete = KeysOf(source).All(each => Setting(RowOf(each)) is not null);
            Set(StateRowOf(source), (complete ? KeyState.Unchecked : KeyState.Missing).ToString());
            // A token was given for the application the keys named; another one needs one of its own.
            tokenDropped = source == OnlineSource.Igdb &&
                Execute("DELETE FROM settings WHERE key IN ('igdb_token', 'igdb_token_expires')") > 0;
            transaction.Commit();
            // In the same hold: an answer to a request sent under the old key, arriving from now on, is the old key's
            // and sets nothing (R10). The source may be asked again in this run, and the token held goes too.
            Online.KeySaved(source);
        }
        Note($"Setting: the {NameOf(key)} was {(blob is null ? "removed" : "saved")}" +
            $"{(tokenDropped ? "; the IGDB token was dropped" : "")}.");
    }

    /// <summary>Whether a key is saved, whether or not it can be read or works.</summary>
    public bool HasKey(OnlineKey key)
    {
        lock (_gate) return !_disposed && Setting(RowOf(key)) is not null;
    }

    /// <summary>
    /// What is known of the key of <paramref name="source"/>: <see cref="KeyState.Missing"/> until every key it
    /// needs is saved, <see cref="KeyState.Unreadable"/> when Windows cannot decrypt one of them, and otherwise what
    /// the last check found. The Steam store needs no key: <see cref="KeyState.Missing"/>, always.
    /// </summary>
    public KeyState GetKeyState(OnlineSource source)
    {
        var keys = KeysOf(source);
        if (keys.Length == 0) return KeyState.Missing;
        string?[] blobs;
        string? state;
        lock (_gate)
        {
            if (_disposed) return KeyState.Missing;
            blobs = [.. keys.Select(key => Setting(RowOf(key)))];
            state = Setting(StateRowOf(source));
        }

        // Decrypted outside the lock: a running game's session is not kept waiting on Windows.
        // ponytail: decrypted at every call, a fraction of a millisecond per key, to tell an unreadable key. Remember
        // the answer until the key is saved again if anything ever asks this many times a second.
        if (blobs.Any(blob => blob is null)) return KeyState.Missing;
        if (blobs.Any(blob => Secrets.Unprotect(blob!) is null)) return KeyState.Unreadable;
        return Enum.TryParse<KeyState>(state, out var known) &&
            known is KeyState.Working or KeyState.Refused or KeyState.CouldNotCheck
            ? known
            : KeyState.Unchecked;
    }

    // The key as the player typed it; null when none is saved or it cannot be read on this Windows account.
    internal string? ReadKey(OnlineKey key)
    {
        string? blob;
        lock (_gate) blob = _disposed ? null : Setting(RowOf(key));
        return blob is null ? null : Secrets.Unprotect(blob);
    }

    // The keys of a source as they are sent, and the key generation they belong to; null when the source may not be
    // asked: a key missing, refused or unreadable (C10), or the library closed. Read in one hold of the lock, so that
    // the keys and their generation agree; decrypted outside it. The Steam store needs none.
    (string[] Keys, long Generation)? UsableKeys(OnlineSource source)
    {
        string?[] blobs;
        string? state = null;
        long generation;
        lock (_gate)
        {
            if (_disposed) return null;
            blobs = [.. KeysOf(source).Select(key => Setting(RowOf(key)))];
            if (blobs.Length > 0) state = Setting(StateRowOf(source));
            generation = Online.Generation(source);
        }
        if (blobs.Any(blob => blob is null) || state == nameof(KeyState.Refused)) return null;
        var keys = Array.ConvertAll(blobs, blob => Secrets.Unprotect(blob!));
        return keys.Any(key => key is null) ? null : (Array.ConvertAll(keys, key => key!), generation);
    }

    // "IGDB usable", and the same test of SteamGridDB on its own key (item 3): every key it needs saved, and its state
    // neither refused nor unreadable. Nothing is asked of a source that is not.
    internal bool IsUsable(OnlineSource source) => UsableKeys(source) is not null;

    /// <summary>
    /// Checks the saved key of <paramref name="source"/> with one request to its service and keeps what it found:
    /// <see cref="KeyState.Working"/>, <see cref="KeyState.Refused"/>, or <see cref="KeyState.CouldNotCheck"/> when no
    /// answer said either way. IGDB's check asks Twitch for a token, which is kept, encrypted, for IGDB's requests. A
    /// key that is missing, unreadable or refused is not sent anywhere; a refused one is checked again once it is saved
    /// again. What a check found is kept only if no key of the source was saved while it waited. Returns the key's
    /// state afterwards, as <see cref="GetKeyState"/> gives it. Never throws: the log says what went wrong.
    /// </summary>
    public async Task<KeyState> CheckKeyAsync(OnlineSource source)
    {
        try
        {
            if (source == OnlineSource.SteamStore) return KeyState.Missing; // it has no key
            if (UsableKeys(source) is not { } usable)
            {
                var state = GetKeyState(source);
                lock (_gate)
                {
                    if (!_disposed) Note($"Setting: {KeysName(source)} {Was(source)} not checked: {state}; nothing was sent.");
                }
                return state;
            }

            var (found, what, token) = source == OnlineSource.SteamGridDb
                ? await CheckSteamGridDb(usable.Keys[0]).ConfigureAwait(false)
                : await CheckTwitch(usable.Keys[0], usable.Keys[1]).ConfigureAwait(false);
            // Encrypted before the lock is taken: Windows takes its time.
            var tokenBlob = token is null ? null : Secrets.Protect(token.Value.Value);
            lock (_gate)
            {
                if (_disposed) return KeyState.Missing;
                if (Online.Generation(source) != usable.Generation)
                {
                    Note($"Setting: the check of {KeysName(source)} is not kept: a key was saved while it waited ({what}).");
                }
                else
                {
                    using var transaction = _db.BeginTransaction();
                    Set(StateRowOf(source), found.ToString());
                    if (token is { } kept) KeepToken(tokenBlob!, kept.Expires);
                    transaction.Commit();
                    if (token is { } held) Online.HoldToken(held.Value, held.Expires, usable.Generation);
                    Note($"Setting: {KeysName(source)} {Was(source)} saved; check: {found} ({what}).");
                }
            }
            return GetKeyState(source);
        }
        catch (Exception e)
        {
            lock (_gate)
            {
                if (_disposed) return KeyState.Missing;
                Note($"Setting: {KeysName(source)} could not be checked: {e}");
            }
            return KeyState.CouldNotCheck;
        }
    }

    // One request for Half-Life 2's hero art, with the key alone. Its line counts the hosts and sizes the answer names,
    // and never gives its body (N18).
    async Task<(KeyState, string, (string Value, DateTimeOffset Expires)?)> CheckSteamGridDb(string key)
    {
        var answer = await Online.SteamGridDb
            .SendAsync(() => SteamGridDbRequest(key, $"/heroes/steam/{CheckedApp}{HeroQuery}"), interactive: true)
            .ConfigureAwait(false);
        return answer switch
        {
            { Result: WebResult.Ok } => (KeyState.Working, HeroesIn(answer.Body!), null),
            { Result: WebResult.Status, Status: 401 or 403 } => (KeyState.Refused, answer.ToString(), null),
            _ => (KeyState.CouldNotCheck, answer.ToString(), null),
        };
    }

    // One request for a token: a token comes only for keys Twitch takes. A wrong Client ID is answered with a 400, a
    // wrong secret with a 403.
    async Task<(KeyState, string, (string Value, DateTimeOffset Expires)?)> CheckTwitch(string clientId, string secret)
    {
        var answer = await Online.Igdb.SendAsync(() => TokenRequest(clientId, secret), interactive: true)
            .ConfigureAwait(false);
        if (answer.Result == WebResult.Ok && ReadToken(answer.Body!) is { } token)
        {
            return (KeyState.Working, $"{answer}; the token lives {(int)token.Lives.TotalDays} day(s)",
                (token.Value, _time.GetUtcNow() + token.Lives));
        }
        return answer switch
        {
            { Result: WebResult.Ok } => (KeyState.CouldNotCheck, $"{answer}, with no token that could be read", null),
            { Result: WebResult.Status, Status: 400 or 403 } => (KeyState.Refused, answer.ToString(), null),
            _ => (KeyState.CouldNotCheck, answer.ToString(), null),
        };
    }

    // What a check's answer holds, counted: "heroes of 220 on cdn2.steamgriddb.com: 1920x620 ×12, 3840x1240 ×3".
    static string HeroesIn(byte[] body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                return "its answer has no list of heroes";
            var heroes = data.EnumerateArray().Select(hero => (
                Host: hero.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String &&
                    Uri.TryCreate(url.GetString(), UriKind.Absolute, out var address) ? address.Host : "no address",
                Size: $"{Number(hero, "width")}x{Number(hero, "height")}")).ToList();
            if (heroes.Count == 0) return $"no heroes of {CheckedApp}";
            return $"heroes of {CheckedApp} " + string.Join("; ", heroes.GroupBy(hero => hero.Host).Select(host =>
                $"on {host.Key}: " + string.Join(", ", host.GroupBy(hero => hero.Size).Select(size => $"{size.Key} ×{size.Count()}"))));
        }
        catch (JsonException)
        {
            return "its answer could not be read";
        }

        static string Number(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && Whole(value) is { } number ? $"{number}" : "?";
    }

    // A whole number in a JSON answer, if that is what is there.
    static int? Whole(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    // For the log, as Settings names them.
    static string KeysName(OnlineSource source) =>
        source == OnlineSource.SteamGridDb ? "the SteamGridDB key" : "the Twitch keys";

    static string Was(OnlineSource source) => source == OnlineSource.SteamGridDb ? "was" : "were";

    // A request of SteamGridDB's API, with the key and nothing else.
    internal static HttpRequestMessage SteamGridDbRequest(string key, string pathAndQuery) =>
        new(HttpMethod.Get, SteamGridDbApi + pathAndQuery) { Headers = { Authorization = new("Bearer", key) } };

    // The secret goes in the body: an address is kept by whatever it passes through.
    static HttpRequestMessage TokenRequest(string clientId, string secret) => new(HttpMethod.Post, TwitchToken)
    {
        Content = new FormUrlEncodedContent(
        [
            new("client_id", clientId),
            new("client_secret", secret),
            new("grant_type", "client_credentials"),
        ]),
    };

    // Twitch's answer: the token, and how long it lives. Null when it cannot be read. Nothing of it reaches the log.
    static (string Value, TimeSpan Lives)? ReadToken(byte[] body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("access_token", out var token) && token.ValueKind == JsonValueKind.String &&
                token.GetString() is { Length: > 0 } value &&
                root.TryGetProperty("expires_in", out var lives) && Whole(lives) is { } seconds && seconds > 0
                ? (value, TimeSpan.FromSeconds(seconds))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Callers hold _gate, in a transaction. The token, encrypted as the keys are; when it lapses, plain.
    void KeepToken(string blob, DateTimeOffset expires)
    {
        Set("igdb_token", blob);
        Set("igdb_token_expires", expires.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
    }

    // --- The requests of the source steps.

    /// <summary>
    /// Sends a request of a source step to <paramref name="source"/>, built from the source's keys (none for the Steam
    /// store), and returns what came of it. Nothing is sent while the source is not usable or is stopped for the run:
    /// <see cref="WebResult.NotSent"/>. A failure that stops the source (class 3 of "Fetched-once failure classes")
    /// stops it here, under the keys the request was sent with; anything else is the caller's to judge.
    /// </summary>
    /// <param name="interactive">The player waits for the answer: a page's request, or the link dialog's.</param>
    /// <param name="picture">A picture: given longer, and judged by its bytes, so that no status of it refuses the key.</param>
    internal async Task<WebAnswer> AskAsync(
        OnlineSource source, Func<string[], HttpRequestMessage> build, bool interactive, bool picture = false)
    {
        if (UsableKeys(source) is not { } usable || Online.IsStopped(source)) return WebAnswer.NotSent;
        var answer = await Online.Web(source).SendAsync(() => build(usable.Keys), interactive, picture)
            .ConfigureAwait(false);
        Judge(source, answer, usable.Generation, interactive, picture);
        return answer;
    }

    /// <summary>
    /// Sends an Apicalypse <paramref name="query"/> to an endpoint of IGDB's API ("games", "external_games", …) with the
    /// Client ID and a token: the one held, else the one kept while it has more than a day to live, else a new one
    /// from Twitch, which is kept, encrypted. On a 401 the token is replaced once and the query sent again; a second
    /// 401 is a refused key. Nothing is sent while IGDB is not usable or is stopped for the run.
    /// </summary>
    internal async Task<WebAnswer> AskIgdbAsync(string endpoint, string query, bool interactive)
    {
        if (UsableKeys(OnlineSource.Igdb) is not { } usable || Online.IsStopped(OnlineSource.Igdb)) return WebAnswer.NotSent;
        var (clientId, secret) = (usable.Keys[0], usable.Keys[1]);
        for (var renew = false; ; renew = true)
        {
            var (token, failed) = await IgdbToken(clientId, secret, usable.Generation, interactive, renew)
                .ConfigureAwait(false);
            if (token is null) return failed!;
            var answer = await Online.Igdb.SendAsync(() => IgdbRequest(endpoint, query, clientId, token), interactive)
                .ConfigureAwait(false);
            if (answer is not { Result: WebResult.Status, Status: 401 } || renew)
            {
                // A 401 with a token just given: the keys do not go together, or the application is gone.
                Judge(OnlineSource.Igdb, answer, usable.Generation, interactive, picture: false);
                return answer;
            }
        }
    }

    static HttpRequestMessage IgdbRequest(string endpoint, string query, string clientId, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, IgdbApi + endpoint) { Content = new StringContent(query) };
        request.Headers.Add("Client-ID", clientId);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    // The token IGDB's requests carry, or null with what came of asking Twitch for one. renew: the last one was
    // refused, so it is forgotten and Twitch asked for another.
    async Task<(string? Token, WebAnswer? Failed)> IgdbToken(
        string clientId, string secret, long generation, bool interactive, bool renew)
    {
        var now = _time.GetUtcNow();
        if (renew)
        {
            lock (_gate)
            {
                if (_disposed) return (null, new(WebResult.Closed));
                if (Online.Generation(OnlineSource.Igdb) == generation)
                {
                    Execute("DELETE FROM settings WHERE key IN ('igdb_token', 'igdb_token_expires')");
                    Online.DropToken();
                }
            }
        }
        else
        {
            if (Online.Token(generation) is { } held && held.Expires - now > TokenMargin) return (held.Value, null);
            string? blob, expires;
            lock (_gate)
            {
                if (_disposed) return (null, new(WebResult.Closed));
                // Kept for the keys as they are now: if they were saved since they were read, it is not theirs.
                if (Online.Generation(OnlineSource.Igdb) != generation) return (null, WebAnswer.NotSent);
                (blob, expires) = (Setting("igdb_token"), Setting("igdb_token_expires"));
            }
            if (blob is not null && long.TryParse(expires, CultureInfo.InvariantCulture, out var seconds) &&
                DateTimeOffset.FromUnixTimeSeconds(seconds) is var until && until - now > TokenMargin &&
                Secrets.Unprotect(blob) is { } kept)
            {
                Online.HoldToken(kept, until, generation);
                return (kept, null);
            }
        }

        var answer = await Online.Igdb.SendAsync(() => TokenRequest(clientId, secret), interactive).ConfigureAwait(false);
        if (answer.Result == WebResult.Ok && ReadToken(answer.Body!) is { } token)
        {
            var lapses = _time.GetUtcNow() + token.Lives;
            var tokenBlob = Secrets.Protect(token.Value);
            lock (_gate)
            {
                if (_disposed) return (null, new(WebResult.Closed));
                if (Online.Generation(OnlineSource.Igdb) == generation)
                {
                    using var transaction = _db.BeginTransaction();
                    KeepToken(tokenBlob, lapses);
                    transaction.Commit();
                    Online.HoldToken(token.Value, lapses, generation);
                }
            }
            return (token.Value, null);
        }

        // Twitch refuses keys with a 400 (a wrong Client ID) or a 403 (a wrong secret). A 200 with no token in it
        // cannot be used.
        var failure = answer switch
        {
            { Result: WebResult.Status, Status: 400 or 403 } => OnlineFailure.KeyRefused,
            { Result: WebResult.Ok or WebResult.TooLarge } => OnlineFailure.Error,
            _ => StopFor(OnlineSource.Igdb, answer, picture: false),
        };
        if (failure is { } stopping && Stops(stopping, interactive))
            Stop(OnlineSource.Igdb, stopping, generation, $"{Why(stopping)} ({answer})");
        return (null, answer);
    }

    // Stops the source after a failure of class 3; anything else is the caller's to judge.
    void Judge(OnlineSource source, WebAnswer answer, long generation, bool interactive, bool picture)
    {
        if (StopFor(source, answer, picture) is { } failure && Stops(failure, interactive))
            Stop(source, failure, generation, $"{Why(failure)} ({answer})");
    }

    // A refused key and a rate limit stop the source whoever asked. A timeout, no connection or an answer that cannot
    // be used stop it only when the pass asked: a page's request that fails is the page's alone (class 2).
    static bool Stops(OnlineFailure failure, bool interactive) =>
        !interactive || failure is OnlineFailure.KeyRefused or OnlineFailure.RateLimited;

    // The failure of class 3 an answer is, if it is one.
    static OnlineFailure? StopFor(OnlineSource source, WebAnswer answer, bool picture) => answer switch
    {
        { Result: WebResult.TimedOut } => OnlineFailure.TimedOut,
        { Result: WebResult.Unreachable } => OnlineFailure.Unreachable,
        { Result: WebResult.RateLimited } => OnlineFailure.RateLimited,
        { Result: WebResult.ServerError or WebResult.Redirected } => OnlineFailure.Error,
        // The store has no key to refuse: its 403 is a rate limit (N6).
        { Result: WebResult.Status, Status: 403 } when source == OnlineSource.SteamStore => OnlineFailure.RateLimited,
        { Result: WebResult.Status, Status: 401 or 403 } when source != OnlineSource.SteamStore && !picture =>
            OnlineFailure.KeyRefused,
        _ => null,
    };

    static string Why(OnlineFailure failure) => failure switch
    {
        OnlineFailure.KeyRefused => "the key was refused",
        OnlineFailure.RateLimited => "it asked for fewer requests",
        OnlineFailure.TimedOut => "it did not answer in time",
        OnlineFailure.Unreachable => "it could not be reached",
        _ => "its answer could not be used",
    };

    /// <summary>
    /// Stops <paramref name="source"/> for the rest of the run (class 3), unless a key of it was saved since
    /// <paramref name="generation"/>: the old key's failure then sets nothing and tells no one (R10). A refused key is
    /// kept as refused, so that nothing more is sent until a key is saved again (C10). <paramref name="why"/> goes into
    /// the log line. <see cref="OnlineFailed"/> is raised once per stop, outside the lock, except for the Steam store.
    /// </summary>
    internal void Stop(OnlineSource source, OnlineFailure failure, long generation, string why)
    {
        lock (_gate)
        {
            if (_disposed || Online.Stop(source, failure, generation) is not { } tell) return;
            if (failure == OnlineFailure.KeyRefused && source != OnlineSource.SteamStore)
                Set(StateRowOf(source), nameof(KeyState.Refused));
            Note($"Online: {Online.Web(source).Name} stopped for this run: {why}.");
            if (!tell) return;
        }
        OnlineFailed?.Invoke(source, failure);
    }

    // --- The pass.

    /// <summary>
    /// Lets the online sources be asked about the games they have no answer for, and starts asking: in the background,
    /// so this returns at once, before anything is read or sent. Called once the window shows its first frame; nothing
    /// is asked before, and whatever would start a pass until then leaves it to this one. Later calls change nothing.
    /// Never throws: whatever goes wrong in the background costs that source's answers, and the log says why.
    /// </summary>
    public void StartOnlineSources()
    {
        if (Online.Start()) QueuePass();
    }

    // Another pass, when something may have given the sources new work: at once when none runs, else once the one
    // running ends (N1).
    internal void AskOnlineAgain()
    {
        if (Online.Trigger()) QueuePass();
    }

    // On the thread pool, never on the caller's thread: the pending scan, the lock and DPAPI all take time (R8).
    void QueuePass() => Online.Pass = Task.Run(RunPasses);

    // One pass, and one more each time another was asked for while it ran. Whatever goes wrong ends them and costs
    // what they had left to ask, as a failure in GetCovers costs covers; the log says why.
    void RunPasses()
    {
        var running = true;
        try
        {
            while (running)
            {
                lock (_gate)
                {
                    if (_disposed) return;
                }
                Online.PassBegun();
                // The sources are asked here, each usable one that is not stopped, in the order of "The Pass": IGDB
                // about every pending game first, then SteamGridDB. No source has a step yet, so a pass asks nothing.
                running = Online.Again();
            }
        }
        catch (Exception e)
        {
            lock (_gate)
            {
                if (!_disposed) Note($"Online: a pass failed; what it had left to ask waits for the next one: {e}");
            }
        }
        finally
        {
            if (running) Online.Ended();
        }
    }

    // What the next pass would ask of a source now: the games it has no answer for, less those it skips for the rest
    // of the run; none while it is stopped or not usable. The Steam store is asked from a game's page only, never by
    // the pass. The benchmark waits for IGDB's to reach 0 (K1).
    internal int CountPending(OnlineSource source)
    {
        if (source == OnlineSource.SteamStore || Online.IsStopped(source) || !IsUsable(source)) return 0;
        var skipped = Online.Skipped(source);
        var pending = new List<long>();
        lock (_gate)
        {
            if (_disposed) return 0;
            using var command = Command(source == OnlineSource.Igdb ? PendingForIgdb : PendingForSteamGridDb);
            using var reader = command.ExecuteReader();
            while (reader.Read()) pending.Add(reader.GetInt64(0));
        }
        return pending.Count(game => !skipped.Contains(game));
    }

    // Games with no link decided, by the pass or by the player. A game with no row has none.
    const string PendingForIgdb =
        "SELECT g.id FROM games g LEFT JOIN online o ON o.game_id = g.id WHERE o.link_rule IS NULL";

    // Games with a cover slot SteamGridDB may fill and has not settled: no cover, the executable's icon, or a
    // SteamGridDB cover to be asked for again.
    const string PendingForSteamGridDb =
        """
        SELECT g.id FROM games g LEFT JOIN online o ON o.game_id = g.id
        WHERE COALESCE(o.sgdb_cover_asked, 0) = 0 AND (g.cover IS NULL OR g.cover_is_icon = 1 OR g.cover_from_sgdb = 1)
        """;

    // The settings rows of the keys, each holding the base64 of a DPAPI blob, and of the states of their sources.
    static string RowOf(OnlineKey key) => key switch
    {
        OnlineKey.SteamGridDb => "sgdb_key",
        OnlineKey.TwitchClientId => "twitch_client_id",
        OnlineKey.TwitchClientSecret => "twitch_secret",
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    static string StateRowOf(OnlineSource source) => source switch
    {
        OnlineSource.SteamGridDb => "sgdb_key_state",
        OnlineSource.Igdb => "igdb_key_state",
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    static OnlineSource SourceOf(OnlineKey key) =>
        key == OnlineKey.SteamGridDb ? OnlineSource.SteamGridDb : OnlineSource.Igdb;

    static OnlineKey[] KeysOf(OnlineSource source) => source switch
    {
        OnlineSource.SteamGridDb => [OnlineKey.SteamGridDb],
        OnlineSource.Igdb => [OnlineKey.TwitchClientId, OnlineKey.TwitchClientSecret],
        _ => [],
    };

    // For the log, as Settings names them.
    static string NameOf(OnlineKey key) => key switch
    {
        OnlineKey.SteamGridDb => "SteamGridDB key",
        OnlineKey.TwitchClientId => "Twitch Client ID",
        _ => "Twitch Client Secret",
    };

    /// <summary>
    /// Takes the library in <paramref name="dataFolder"/> back from schema version 9 to 8, for a launcher from before
    /// the online sources: what they found goes, and SteamGridDB's covers of Steam games with it, so that the earlier
    /// launcher asks Steam for those again. Every game, session, hour played, flag and setting stays, the keys too, and
    /// so do the covers of games added by hand, wherever they came from. The library as it was is kept beside it in
    /// "library.v9.db". Run while no launcher has the library open: this opens its own connection, never
    /// <see cref="Open"/>. Never throws: anything that goes wrong is <see cref="SchemaUndo.Failed"/>, with the
    /// library as it was, and the reason is in the log.
    /// </summary>
    public static SchemaUndo UndoSchema9(string dataFolder)
    {
        var library = Path.Combine(dataFolder, "library.db");
        var logFolder = LogFolderIn(dataFolder);
        void Line(string message) => Log.Line(logFolder, TimeProvider.System.GetLocalNow(), message);

        // No library is not one at version 9, and nothing is made where there was none: not even the log.
        if (!File.Exists(library)) return SchemaUndo.NothingToUndo;
        try
        {
            List<string> standIns = [];
            using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = library,
                Mode = SqliteOpenMode.ReadWrite, // never creates a file
                Pooling = false, // a pooled connection would keep the file open after this returns
                ForeignKeys = true, // as the library opens it, so the tables go in an order its keys allow
            }.ToString()))
            {
                db.Open();
                SqliteCommand Command(string sql)
                {
                    var command = db.CreateCommand(); // in the transaction, once one is begun
                    command.CommandText = sql;
                    return command;
                }

                // Checked before anything is written, so that a library at any other version stays exactly as it was.
                long version;
                using (var command = Command("PRAGMA user_version")) version = (long)command.ExecuteScalar()!;
                if (version != 9)
                {
                    Line($"Schema 9 was not undone: the library has schema version {version}" +
                        $"{(version > 9 ? ", from a newer launcher" : "")}. Nothing was changed.");
                    return version > 9 ? SchemaUndo.TooNew : SchemaUndo.NothingToUndo;
                }

                // As the migrations keep their copies: VACUUM INTO, which a file copy is not, holds what is still in
                // the write-ahead log. One left by an earlier undo is of an older state, and gives way.
                var copy = Path.Combine(dataFolder, "library.v9.db");
                File.Delete(copy);
                using (var command = Command("VACUUM INTO $copy"))
                {
                    command.Parameters.AddWithValue("$copy", copy);
                    command.ExecuteNonQuery();
                }

                // One transaction: a failure anywhere leaves the library at version 9, as it was.
                using var transaction = db.BeginTransaction();
                using (var command = Command(
                    "SELECT cover FROM games WHERE source <> 'Manual' AND cover_from_sgdb = 1 AND cover IS NOT NULL"))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read()) standIns.Add(reader.GetString(0));
                }
                // The tables that point to others go first.
                using (var command = Command(
                    """
                    UPDATE games SET cover = NULL WHERE source <> 'Manual' AND cover_from_sgdb = 1;
                    DROP TABLE game_genres;
                    DROP TABLE genres;
                    DROP TABLE steam_descriptions;
                    DROP TABLE online;
                    ALTER TABLE games DROP COLUMN cover_from_sgdb;
                    PRAGMA user_version = 8
                    """))
                {
                    command.ExecuteNonQuery();
                }
                transaction.Commit();
            }

            // Only now that no game uses them. One that cannot be deleted stays behind, unused, as DeleteCover leaves it.
            var covers = Path.Combine(dataFolder, "covers");
            foreach (var file in standIns)
            {
                try
                {
                    File.Delete(Path.Combine(covers, file));
                    File.Delete(Path.Combine(covers, file + ".tint"));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Line($"The cover file {file} is no longer used and could not be deleted: {e.Message}");
                }
            }
            Line("Schema 9 undone: the library is at schema version 8 again; the library as it was is kept in " +
                $"library.v9.db. {standIns.Count} SteamGridDB cover(s) of Steam games were taken out and their files " +
                "deleted, for Steam to be asked again.");
            return SchemaUndo.Done;
        }
        catch (Exception e)
        {
            Line($"Schema 9 could not be undone; the library is as it was: {e}");
            return SchemaUndo.Failed;
        }
    }
}
