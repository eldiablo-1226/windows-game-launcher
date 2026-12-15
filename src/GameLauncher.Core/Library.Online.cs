using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Core;

// The online sources: SteamGridDB, RAWG and the Steam store. Their keys and the checks of them, the requests every
// source step sends, the pass that asks them in the background, and the way back from the schema that keeps what they
// found.
public sealed partial class Library
{
    // What a check of SteamGridDB's key asks: Half-Life 2's hero art, which every key may see. With the hero filters:
    // SteamGridDB's edge cache answers some plain addresses without asking for the key.
    const string CheckedApp = "220";

    /// <summary>
    /// Raised when an online source stops for the rest of the run: its key was refused, it kept asking for fewer
    /// requests, it did not answer in time, it could not be reached, or what it answered could not be used. Once per
    /// source and run; saving a key of the source lets it be asked again, and so fail again. Never for the Steam store,
    /// whose failures are only logged. Everything else goes on working. May come from any thread.
    /// </summary>
    public event Action<OnlineSource, OnlineFailure>? OnlineFailed;

    /// <summary>
    /// Raised after what the online sources found about games was written (a description, genres, a developer, a
    /// release date, a link, hero art or a cover), or what a store's own files say of its games (genres, a developer, a
    /// release date), with the ids of those games; and when a game whose hero art waits for its link
    /// (<see cref="GetHeroAsync"/>) is not to get one in this run. A <see cref="Game"/> carries none of it but the
    /// cover, so a page that shows one of these games asks again. May come from any thread.
    /// </summary>
    public event Action<IReadOnlyCollection<long>>? OnlineDataChanged;

    // The online state that is not in the database: clients, stops, key generations, the pass. Visible to the tests,
    // which look into it.
    internal Online Online { get; }

    /// <summary>
    /// Saves a key the player brings, encrypted for the current Windows user, or takes it away when
    /// <paramref name="value"/> is null, empty or nothing but spaces. Spaces around a key are not kept. The key's
    /// source is then <see cref="KeyState.Unchecked"/>, or <see cref="KeyState.Missing"/> with the key taken away; one
    /// that stopped for the run may be asked again. Nothing is sent anywhere, and the key is never written to the log.
    /// A key Windows cannot encrypt is not saved, and everything stays as it was: the log says why.
    /// </summary>
    public void SetKey(OnlineKey key, string? value)
    {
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
                Note($"Setting: the {NameOf(source)} was not saved: Windows could not encrypt it: {e.Message}");
                return;
            }
        }

        lock (_gate)
        {
            if (_disposed) return;
            using var transaction = _db.BeginTransaction();
            Set(RowOf(key), blob);
            Set(StateRowOf(source), (blob is null ? KeyState.Missing : KeyState.Unchecked).ToString());
            transaction.Commit();
            // In the same hold: an answer to a request sent under the old key, arriving from now on, is the old key's
            // and sets nothing (R10). The source may be asked again in this run.
            Online.KeySaved(source);
        }
        Note($"Setting: the {NameOf(source)} was {(blob is null ? "removed" : "saved")}.");
    }

    /// <summary>Whether a key is saved, whether or not it can be read or works.</summary>
    public bool HasKey(OnlineKey key)
    {
        lock (_gate) return !_disposed && Setting(RowOf(key)) is not null;
    }

    /// <summary>
    /// What is known of the key of <paramref name="source"/>: <see cref="KeyState.Missing"/> until it is saved,
    /// <see cref="KeyState.Unreadable"/> when Windows cannot decrypt it, and otherwise what the last check found. The
    /// Steam store needs no key: <see cref="KeyState.Missing"/>, always.
    /// </summary>
    public KeyState GetKeyState(OnlineSource source)
    {
        if (KeyOf(source) is not { } key) return KeyState.Missing;
        string? blob, state;
        lock (_gate)
        {
            if (_disposed) return KeyState.Missing;
            (blob, state) = (Setting(RowOf(key)), Setting(StateRowOf(source)));
        }

        // Decrypted outside the lock: a running game's session is not kept waiting on Windows.
        // ponytail: decrypted at every call, a fraction of a millisecond, to tell an unreadable key. Remember the
        // answer until the key is saved again if anything ever asks this many times a second.
        if (blob is null) return KeyState.Missing;
        if (Secrets.Unprotect(blob) is null) return KeyState.Unreadable;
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

    // The key of a source as it is sent, and the key generation it belongs to; null when the source may not be asked:
    // its key missing, refused or unreadable (C10), or the library closed. Read in one hold of the lock, so that the
    // key and its generation agree; decrypted outside it. The Steam store needs none, and has "".
    (string Key, long Generation)? UsableKey(OnlineSource source)
    {
        string? blob, state;
        long generation;
        lock (_gate)
        {
            if (_disposed) return null;
            generation = Online.Generation(source);
            if (KeyOf(source) is not { } key) return ("", generation);
            (blob, state) = (Setting(RowOf(key)), Setting(StateRowOf(source)));
        }
        if (blob is null || state == nameof(KeyState.Refused)) return null;
        return Secrets.Unprotect(blob) is { } value ? (value, generation) : null;
    }

    // "RAWG usable", and the same test of SteamGridDB on its own key (item 3): its key saved, and its state neither
    // refused nor unreadable. Nothing is asked of a source that is not.
    internal bool IsUsable(OnlineSource source) => UsableKey(source) is not null;

    /// <summary>
    /// Checks the saved key of <paramref name="source"/> with one request to its service and keeps what it found:
    /// <see cref="KeyState.Working"/>, <see cref="KeyState.Refused"/>, or <see cref="KeyState.CouldNotCheck"/> when no
    /// answer said either way. A key that is missing, unreadable or refused is not sent anywhere; a refused one is
    /// checked again once it is saved again. What a check found is kept only if the key was not saved while it waited;
    /// a key kept as working starts a pass, once <see cref="StartOnlineSources"/> was called. Returns the key's state
    /// afterwards, as <see cref="GetKeyState"/> gives it. Never throws: the log says what went wrong.
    /// </summary>
    public async Task<KeyState> CheckKeyAsync(OnlineSource source)
    {
        try
        {
            if (source == OnlineSource.SteamStore) return KeyState.Missing; // it has no key
            if (UsableKey(source) is not { } usable)
            {
                var state = GetKeyState(source);
                lock (_gate)
                {
                    if (!_disposed) Note($"Setting: the {NameOf(source)} was not checked: {state}; nothing was sent.");
                }
                return state;
            }

            var (found, what) = source == OnlineSource.SteamGridDb
                ? await CheckSteamGridDb(usable.Key).ConfigureAwait(false)
                : await CheckRawg(usable.Key).ConfigureAwait(false);
            var working = false;
            lock (_gate)
            {
                if (_disposed) return KeyState.Missing;
                if (Online.Generation(source) != usable.Generation)
                {
                    Note($"Setting: the check of the {NameOf(source)} is not kept: a key was saved while it waited ({what}).");
                }
                else
                {
                    Set(StateRowOf(source), found.ToString());
                    Note($"Setting: the {NameOf(source)} was saved; check: {found} ({what}).");
                    working = found == KeyState.Working;
                }
            }
            // A key that works can be asked about the games that wait for its source.
            if (working) AskOnlineAgain();
            return GetKeyState(source);
        }
        catch (Exception e)
        {
            lock (_gate)
            {
                if (_disposed) return KeyState.Missing;
                Note($"Setting: the {NameOf(source)} could not be checked: {e}");
            }
            return KeyState.CouldNotCheck;
        }
    }

    // One request for Half-Life 2's hero art, with the key alone. Its line counts the hosts and sizes the answer names,
    // and never gives its body (N18).
    async Task<(KeyState, string)> CheckSteamGridDb(string key)
    {
        var answer = await Online.SteamGridDb
            .SendAsync(() => SteamGridDb.Request(key, $"/heroes/steam/{CheckedApp}{SteamGridDb.HeroQuery}"), interactive: true)
            .ConfigureAwait(false);
        return answer switch
        {
            { Result: WebResult.Ok } => (KeyState.Working, HeroesIn(answer.Body!)),
            { Result: WebResult.Status, Status: 401 or 403 } => (KeyState.Refused, answer.ToString()),
            _ => (KeyState.CouldNotCheck, answer.ToString()),
        };
    }

    // One request for RAWG's genres, with the key alone. Its line has the id and the name of each, by which the names
    // the interface has for them are checked, and never the body.
    async Task<(KeyState, string)> CheckRawg(string key)
    {
        var answer = await Online.Rawg.SendAsync(() => Rawg.GenresRequest(key), interactive: true).ConfigureAwait(false);
        if (answer.Result != WebResult.Ok)
            return (Rawg.RefusesKey(answer) ? KeyState.Refused : KeyState.CouldNotCheck, Told(OnlineSource.Rawg, answer));
        return (KeyState.Working, Rawg.ReadGenres(answer.Body!) is { Count: > 0 } genres
            ? $"{genres.Count} genres: " +
                string.Join(", ", genres.OrderBy(genre => genre.Id).Select(genre => $"{genre.Id} {genre.Name}"))
            : "its answer has no genres that could be read");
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

    // --- The requests of the source steps.

    /// <summary>
    /// Sends a request of a source step to <paramref name="source"/>, built from the source's key ("" for the Steam
    /// store, which has none), and returns what came of it. Nothing is sent while the source is not usable or is
    /// stopped for the run: <see cref="WebResult.NotSent"/>. A failure that stops the source (class 3 of "Fetched-once
    /// failure classes") stops it here, under the key the request was sent with; anything else is the caller's to judge.
    /// </summary>
    /// <param name="interactive">The player waits for the answer: a page's request, or the link dialog's.</param>
    /// <param name="picture">A picture: given longer, and judged by its bytes, so that no status of it refuses the key.</param>
    internal async Task<WebAnswer> AskAsync(
        OnlineSource source, Func<string, HttpRequestMessage> build, bool interactive, bool picture = false)
    {
        if (UsableKey(source) is not { } usable || Online.IsStopped(source)) return WebAnswer.NotSent;
        var answer = await Online.Web(source).SendAsync(() => build(usable.Key), interactive, picture)
            .ConfigureAwait(false);
        Judge(source, answer, usable.Generation, interactive, picture);
        return answer;
    }

    // Stops the source after a failure of class 3; anything else is the caller's to judge.
    void Judge(OnlineSource source, WebAnswer answer, long generation, bool interactive, bool picture)
    {
        if (StopFor(source, answer, picture) is { } failure && Stops(failure, interactive))
            Stop(source, failure, generation, $"{Why(failure)} ({Told(source, answer)})");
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
        { Result: WebResult.ServerError } => OnlineFailure.Error,
        // A picture that is elsewhere now says as little of the service as one that is gone.
        { Result: WebResult.Redirected } when !picture => OnlineFailure.Error,
        // The store has no key to refuse: its 403 is a rate limit (N6).
        { Result: WebResult.Status, Status: 403 } when source == OnlineSource.SteamStore => OnlineFailure.RateLimited,
        // RAWG refuses a key in words. Without them its 401 or 403 may be a month whose requests are used up, and a key
        // kept as refused would keep RAWG from being asked until the player saved it again (C10).
        { Result: WebResult.Status, Status: 401 or 403 } when source == OnlineSource.Rawg =>
            Rawg.RefusesKey(answer) ? OnlineFailure.KeyRefused : OnlineFailure.RateLimited,
        { Result: WebResult.Status, Status: 401 or 403 } when source == OnlineSource.SteamGridDb && !picture =>
            OnlineFailure.KeyRefused,
        _ => null,
    };

    // Whether a step of the pass ends with this answer: its source stopped (class 3) or is not to be asked now, or the
    // library closed. Any other answer is about what was asked, and the step goes on with the next game.
    static bool EndsStep(OnlineSource source, WebAnswer answer, bool picture = false) =>
        answer.Result is WebResult.NotSent or WebResult.Closed || StopFor(source, answer, picture) is not null;

    // An answer, for the log. A 401 or a 403 of RAWG that is not taken for a refused key says why not.
    static string Told(OnlineSource source, WebAnswer answer) =>
        source == OnlineSource.Rawg && answer.Status is 401 or 403 && !Rawg.RefusesKey(answer)
            ? $"{answer}, which does not say that the key is wrong"
            : answer.ToString();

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
    void QueuePass() => Online.Pass = Task.Run(RunPassesAsync);

    // One pass, and one more each time another was asked for while it ran. Whatever goes wrong ends them and costs
    // what they had left to ask, as a failure in GetCovers costs covers; the log says why.
    async Task RunPassesAsync()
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
                // Each usable source that is not stopped, in the order of "The Pass" (K1): RAWG about every pending
                // game first, with the games a page waits for before each next chunk; then SteamGridDB, whose covers
                // of games added by hand follow their links.
                var asked = new HashSet<long>(); // the games RAWG was asked about in this pass
                await LinkHandAddedGamesAsync(asked).ConfigureAwait(false);
                await FillCoversAsync(asked).ConfigureAwait(false);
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
    // the pass. The benchmark waits for RAWG's to reach 0 (K1).
    internal int CountPending(OnlineSource source)
    {
        if (source == OnlineSource.SteamStore || Online.IsStopped(source) || !IsUsable(source)) return 0;
        if (source == OnlineSource.SteamGridDb) return PendingCovers().Count;
        var skipped = Online.Skipped(source);
        var pending = new List<long>();
        lock (_gate)
        {
            if (_disposed) return 0;
            using var command = Command(PendingHandAddedGames);
            using var reader = command.ExecuteReader();
            while (reader.Read()) pending.Add(reader.GetInt64(0));
        }
        return pending.Count(game => !skipped.Contains(game));
    }

    // The games added by hand RAWG was not asked about yet, with their link stamps. A game with no row has no link, and
    // the stamp (0, null, null). A link the player chose or took away ('player', 'unlinked') is never null, so never
    // pending: the pass does not touch it.
    const string HandAddedGames =
        """
        SELECT g.id, g.name, COALESCE(o.generation, 0), o.link_rule, o.rawg_id
        FROM games g LEFT JOIN online o ON o.game_id = g.id
        WHERE g.source = 'Manual' AND o.link_rule IS NULL
        """;

    // All of them, as the RAWG step asks about them: those that failed at earlier starts last (failed_runs only orders
    // this queue).
    const string PendingHandAddedGames = HandAddedGames + "\nORDER BY COALESCE(o.failed_runs, 0), g.id";

    // One of them, if it is one: a game a page waits for.
    const string PendingHandAddedGame = HandAddedGames + "\nAND g.id = $id";

    // --- RAWG for games added by hand (step 2 of "The Pass"): linked by a search of their names (AC 19), then given what
    // RAWG has on what they are linked to. Their names are never changed by it (AC 22). It is never asked about a Steam
    // game (C14).

    // How many games in a row may fail, an answer about each of them unusable, before the source is asked nothing more
    // in the run (the breaker).
    const int FailedAtMost = 3;

    // The games asked about before what was found is written, at most.
    const int AskedAtOnce = 20;

    // A game's link stamp (R2, item 1): what its online row says of its link, read before a request about it, and read
    // again under the lock with the write of the answer, which is dropped unless all three are as they were.
    readonly record struct LinkStamp(long Generation, string? Rule, long? RawgId);

    // A game the step asks about by its name, with its stamp.
    sealed record PendingGame(long Id, string Name, LinkStamp Stamp);

    // What the step came to for a game: the RAWG game it is linked to and by which rule ("exact", "first"), or none
    // ("none", class 1), with what the log says of it once it is written; or a failure, when an answer about it could
    // not be used (class 2).
    readonly record struct Outcome(
        PendingGame Game, RawgGame? Entry = null, string Rule = "none", string? Line = null, bool Failed = false);

    // Asks RAWG about every game added by hand it was not asked about yet, 20 at a time, those that failed at earlier
    // starts last, until none is left, RAWG stops or the library closes; before each chunk, the games a page waits for
    // (K6). Each game is asked about at most once in a pass, unless a page waits for it: one whose answer was dropped
    // waits for the next pass.
    async Task LinkHandAddedGamesAsync(HashSet<long> asked)
    {
        while (await LinkWaitedForAsync(asked).ConfigureAwait(false) && NextHandAddedGames(asked) is { Count: > 0 } games)
        {
            asked.UnionWith(games.Select(game => game.Id));
            var outcomes = new List<Outcome>();
            var going = true;
            foreach (var game in games)
            {
                (var outcome, going) = await MatchAsync(game).ConfigureAwait(false);
                if (outcome is { } came) outcomes.Add(came);
                if (!going) break;
            }
            // What was settled before the step ended is written all the same; the rest stays as it was.
            Write(outcomes);
            if (!going) break;
        }
    }

    // Whether RAWG may link games in this run, as far as one can tell now.
    bool LinksCome() => !Online.IsStopped(OnlineSource.Rawg) && IsUsable(OnlineSource.Rawg);

    // The games a page waits for (K6), each asked about alone and written at once, so that the page does not wait for a
    // chunk. A game that gets no link here, because RAWG stopped, or failed at it, or has linked it already, waits no
    // longer either: its page is told to ask again, and what it asks for then goes by the game's own name (3b). False
    // when RAWG is to be asked nothing more.
    async Task<bool> LinkWaitedForAsync(HashSet<long> asked)
    {
        var goOn = LinksCome();
        while (Online.NextPriority() is { } id)
        {
            var written = 0;
            if (goOn && !Online.Skipped(OnlineSource.Rawg).Contains(id) && PendingHandAdded(id) is { } game)
            {
                asked.Add(id);
                (var outcome, goOn) = await MatchAsync(game).ConfigureAwait(false);
                if (outcome is { } came) written = Write([came]);
            }
            if (written == 0) OnlineDataChanged?.Invoke([id]);
        }
        return goOn;
    }

    // The next games to ask about, as many as a chunk holds, less those asked about in this pass and those skipped for
    // the run; null once the library is closed.
    List<PendingGame>? NextHandAddedGames(HashSet<long> asked)
    {
        var skipped = Online.Skipped(OnlineSource.Rawg);
        var games = new List<PendingGame>();
        lock (_gate)
        {
            if (_disposed) return null;
            using var command = Command(PendingHandAddedGames);
            using var reader = command.ExecuteReader();
            while (games.Count < AskedAtOnce && reader.Read())
            {
                var id = reader.GetInt64(0);
                if (!asked.Contains(id) && !skipped.Contains(id)) games.Add(new(id, reader.GetString(1), StampFrom(reader, 2)));
            }
        }
        return games;
    }

    // A game added by hand with its stamp, while RAWG was not asked about it yet; null for any other game, and once the
    // library is closed.
    PendingGame? PendingHandAdded(long id)
    {
        lock (_gate)
        {
            if (_disposed) return null;
            using var command = Command(PendingHandAddedGame, ("$id", id));
            using var reader = command.ExecuteReader();
            return reader.Read() ? new(id, reader.GetString(1), StampFrom(reader, 2)) : null;
        }
    }

    // Searches RAWG for the game by its name, picks what it is linked to (Rawg.Pick), and asks what RAWG has on that.
    // The one stamp the game came with covers both requests. The outcome is null when nothing was settled; GoOn is
    // false when the step is to end.
    async Task<(Outcome? Outcome, bool GoOn)> MatchAsync(PendingGame game)
    {
        // A name of signs alone is no name to search by or to compare: as if the search had found nothing.
        if (Rawg.Normalise(game.Name).Length == 0)
        {
            return (new Outcome(game,
                Line: $"Online: \"{game.Name}\" not linked to RAWG: no result (its name has nothing to search by)."), true);
        }

        // The key generation the requests are sent under is read just before them, for the breaker's stop: AskAsync
        // does not give it back.
        var generation = Online.Generation(OnlineSource.Rawg);
        var answer = await AskAsync(OnlineSource.Rawg, key => Rawg.SearchRequest(key, game.Name), interactive: false)
            .ConfigureAwait(false);
        if (EndsStep(OnlineSource.Rawg, answer)) return (null, false);
        if (answer.Body is not { } list || Rawg.ReadSearch(list) is not { } found) return Failed();

        var (entry, rule, candidates) = Rawg.Pick(game.Name, found);
        RawgGame? details = null;
        if (entry is not null)
        {
            answer = await AskAsync(OnlineSource.Rawg, key => Rawg.GameRequest(key, entry.Id), interactive: false)
                .ConfigureAwait(false);
            if (EndsStep(OnlineSource.Rawg, answer)) return (null, false);
            if (answer.Body is not { } body || (details = Rawg.ReadGame(body, entry.Id)) is null) return Failed();
        }

        Online.GameAnswered(OnlineSource.Rawg); // only now: an answered search alone clears nothing
        return (new Outcome(game, details, rule, LinkLine(game, details, rule, candidates, found)), true);

        (Outcome?, bool) Failed() =>
            (new Outcome(game, Failed: true), Unusable(OnlineSource.Rawg, game.Name, answer.ToString(), generation));
    }

    // An answer that could not be used (class 2) leaves the game it was about as it was: it is skipped for the rest of
    // the run, and asked about again at the next start, after the others. The third game in a row that it happens to
    // stops the source for the run (the breaker): false then.
    bool Unusable(OnlineSource source, string game, string why, long generation)
    {
        NoteIfOpen($"Online: a {Online.Web(source).Name} answer about \"{game}\" could not be read ({why}); asked again at the next start, after the others.");
        if (Online.GameFailed(source) < FailedAtMost) return true;
        Stop(source, OnlineFailure.Error, generation, $"{FailedAtMost} games in a row could not be read ({why})");
        return false;
    }

    // What the log says of a link: `"Doom" linked to RAWG 2454 "DOOM (2016)" (2016): exact name, 3 candidate(s); has a
    // description, a developer, a release date, 2 genre(s).`, where the candidates are the games found with its name;
    // "…: first result; has …"; or, of one not linked, "…: no result.", or "…: its first result, "Broken Age (2014)", has
    // another name."
    static string LinkLine(PendingGame game, RawgGame? entry, string rule, int candidates, IReadOnlyList<RawgFound> found)
    {
        if (entry is null) return $"Online: \"{game.Name}\" not linked to RAWG: " +
            (found is [var first, ..] ? $"its first result, \"{first.Entry.Title}\", has another name." : "no result.");
        string?[] has =
        [
            entry.Summary is null ? null : "a description",
            entry.Developer is null ? null : "a developer",
            entry.Released is null ? null : "a release date",
            entry.Genres.Count == 0 ? null : $"{entry.Genres.Count} genre(s)",
        ];
        var known = string.Join(", ", has.OfType<string>());
        return $"Online: \"{game.Name}\" linked to RAWG {entry.Id} \"{entry.Name}\"" +
            $"{(entry.Released is { } released ? $" ({released.Year})" : "")}: " +
            $"{(rule == "exact" ? $"exact name, {candidates} candidate(s)" : "first result")}; " +
            $"has {(known.Length == 0 ? "nothing more" : known)}.";
    }

    // Writes what the step came to, in one transaction. Each game's answer is written only while its link stamp is
    // still the one read before it was asked about (R2), and only for a game still in the library (R3); its link and
    // what RAWG has on it together, under one check (3b). A failure is never written as anything RAWG said: the game is
    // skipped for the rest of the run, and counts one more failed start, under the same check. OnlineDataChanged names
    // the games linked or found none for; nothing written raises Changed, since no tile shows any of it (K5, S3). A
    // link is told in the log once it is written. Returns how many games it named.
    int Write(List<Outcome> outcomes)
    {
        foreach (var outcome in outcomes.Where(outcome => outcome.Failed)) Online.Skip(OnlineSource.Rawg, outcome.Game.Id);
        var written = new List<long>();
        lock (_gate)
        {
            if (_disposed) return 0;
            using var transaction = _db.BeginTransaction();
            foreach (var (game, entry, rule, line, failed) in outcomes)
            {
                if (StampOf(game.Id) != game.Stamp) continue; // its link changed while it was asked about
                if (failed)
                {
                    CountFailedRun(game.Id);
                    continue;
                }
                if (WriteLink(game.Id, entry, rule) == 0) continue; // no longer in the library
                written.Add(game.Id);
                if (line is not null) Note(line);
            }
            transaction.Commit();
        }
        if (written.Count > 0) OnlineDataChanged?.Invoke(written);
        return written.Count;
    }

    // Callers hold _gate. One more start at which a source failed at the game: it only orders what is asked again.
    void CountFailedRun(long game) => Execute(
        """
        INSERT INTO online (game_id, failed_runs) SELECT $id, 1 WHERE EXISTS (SELECT 1 FROM games WHERE id = $id)
        ON CONFLICT (game_id) DO UPDATE SET failed_runs = failed_runs + 1
        """,
        ("$id", game));

    // Callers hold _gate, in a transaction. The game's link by the rule that found it and what RAWG has on it, or none:
    // what it had before goes, its genres too, and the game SteamGridDB found for the name it went by until now; its
    // failed starts are forgotten. Its name stays its own (AC 22), and its art what it is. 0 when the game is no longer
    // in the library.
    int WriteLink(long game, RawgGame? entry, string rule)
    {
        var rows = Execute(
            """
            INSERT INTO online (game_id, link_rule, rawg_id, rawg_name, summary, developer, released, failed_runs)
            SELECT $id, $rule, $rawg, $name, $summary, $developer, $released, 0 WHERE EXISTS (SELECT 1 FROM games WHERE id = $id)
            ON CONFLICT (game_id) DO UPDATE SET
                link_rule = excluded.link_rule, rawg_id = excluded.rawg_id, rawg_name = excluded.rawg_name,
                summary = excluded.summary, developer = excluded.developer, released = excluded.released,
                failed_runs = 0, sgdb_id = NULL
            """,
            ("$id", game), ("$rule", rule), ("$rawg", (object?)entry?.Id ?? DBNull.Value),
            ("$name", (object?)entry?.Name ?? DBNull.Value), ("$summary", (object?)entry?.Summary ?? DBNull.Value),
            ("$developer", (object?)entry?.Developer ?? DBNull.Value),
            ("$released", (object?)SecondsOf(entry?.Released) ?? DBNull.Value));
        if (rows > 0) WriteGenres(game, entry?.Genres ?? []);
        return rows;
    }

    // Callers hold _gate, in a transaction. The genres the game has from now on, in place of any it had.
    void WriteGenres(long game, IReadOnlyList<Genre> genres)
    {
        Execute("DELETE FROM game_genres WHERE game_id = $id", ("$id", game));
        foreach (var genre in genres)
        {
            Execute("INSERT INTO genres (id, name) VALUES ($id, $name) ON CONFLICT (id) DO UPDATE SET name = excluded.name",
                ("$id", genre.Id), ("$name", genre.Name));
            Execute(
                """
                INSERT INTO game_genres (genre_id, game_id) SELECT $genre, $id WHERE EXISTS (SELECT 1 FROM games WHERE id = $id)
                ON CONFLICT DO NOTHING
                """,
                ("$genre", genre.Id), ("$id", game));
        }
    }

    // The day of a release as it is kept: its midnight in UTC, in Unix seconds, so that no time zone moves it (N10).
    static long? SecondsOf(DateOnly? released) =>
        released is { } day ? new DateTimeOffset(day, TimeOnly.MinValue, TimeSpan.Zero).ToUnixTimeSeconds() : null;

    // Callers hold _gate. A game with no row has the stamp (0, null, null).
    LinkStamp StampOf(long game)
    {
        using var command = Command("SELECT generation, link_rule, rawg_id FROM online WHERE game_id = $id", ("$id", game));
        using var reader = command.ExecuteReader();
        return reader.Read() ? StampFrom(reader, 0) : default;
    }

    static LinkStamp StampFrom(SqliteDataReader row, int at) =>
        new(row.GetInt64(at), row[at + 1] as string, row.IsDBNull(at + 2) ? null : row.GetInt64(at + 2));

    // --- SteamGridDB: a cover for every game that has none, or its executable's icon for one (step 3 of "The Pass"), and
    // the hero art a page asks for (FindHeroAsync). A Steam game goes by its own app id (C11); a game added by hand by a name.

    // A game as its art is asked for: its row as it was before the first request about it, its link stamp included.
    sealed record ArtGame(
        long Id, string Source, string Key, string Name, string? Cover, LinkStamp Stamp, string? RawgName, long? SgdbId,
        string? Hero, long FailedRuns)
    {
        public bool ByHand => Source == "Manual";
    }

    // What looking for a game's art at SteamGridDB came to.
    enum Sought
    {
        Found,
        None, // SteamGridDB has none that can be shown: final (class 1)
        Unusable, // an answer, or a picture, that says nothing of what there is to have (class 2)
        Stopped, // no answer: SteamGridDB failed or may not be asked (class 3), or the library closed
        Dropped, // the game's link changed, or the game went, while it was looked for
    }

    // Told is the line for the log once a picture, or that there is none, is kept; otherwise what went wrong.
    sealed record Art(Sought Came, string Told = "", SgdbPicture? Picture = null, byte[]? Bytes = null);

    // What a cover or hero art from SteamGridDB is checked with. The tests make it fail as it does on a Windows without
    // its imaging component.
    internal Action<byte[]> CheckPicture { get; set; } = Pictures.Check;

    // The columns an ArtGame is read from, for ArtFrom; the caller adds the conditions.
    const string ArtRows =
        """
        SELECT g.id, g.source, g.source_key, g.name, g.cover, COALESCE(o.generation, 0), o.link_rule, o.rawg_id,
               o.rawg_name, o.sgdb_id, o.sgdb_hero, COALESCE(o.failed_runs, 0)
        FROM games g LEFT JOIN online o ON o.game_id = g.id

        """;

    // The games with a cover slot SteamGridDB may fill and has not settled (no cover, an icon, or a cover of its own that
    // is to be asked for again), those that failed at earlier starts last.
    const string UnsettledCovers = ArtRows +
        """
        WHERE COALESCE(o.sgdb_cover_asked, 0) = 0 AND (g.cover IS NULL OR g.cover_is_icon = 1 OR g.cover_from_sgdb = 1)
        ORDER BY COALESCE(o.failed_runs, 0), g.id
        """;

    static ArtGame ArtFrom(SqliteDataReader row) => new(
        row.GetInt64(0), row.GetString(1), row.GetString(2), row.GetString(3), row[4] as string, StampFrom(row, 5),
        row[8] as string, row[9] as long?, row[10] as string, row.GetInt64(11));

    // Callers hold _gate. Null for a game no longer in the library.
    ArtGame? ArtOf(long game)
    {
        using var command = Command(ArtRows + "WHERE g.id = $id", ("$id", game));
        using var reader = command.ExecuteReader();
        return reader.Read() ? ArtFrom(reader) : null;
    }

    // Callers hold _gate. Whether what was found for a game's art may be written: its link stamp is the one read before
    // it was asked for (R2), and the game is still the same one, since the next one added may get the id of one that was
    // removed (R3).
    bool IsStill(ArtGame game) => ArtOf(game.Id) is { } now && now.Stamp == game.Stamp && now.Key == game.Key;

    // Whether the art of a game added by hand waits for its link, to follow it (AC 20, K6): only while RAWG may still bring
    // one in this run. Otherwise it goes by the game's own name, so that a failure of RAWG's never holds back art (3b).
    static bool Waits(ArtGame game, bool linksCome) =>
        linksCome && game is { ByHand: true, Stamp.Rule: null, FailedRuns: 0 };

    // The games SteamGridDB would be asked for a cover of now, in the order it is asked; none once the library is closed. A
    // store's game comes only after its store's own covers are settled in this run, and never while its own is on its way
    // (S12).
    List<ArtGame> PendingCovers()
    {
        var linksCome = LinksCome(); // before the lock: it decrypts a key
        var skipped = Online.Skipped(OnlineSource.SteamGridDb);
        var games = new List<ArtGame>();
        lock (_gate)
        {
            if (_disposed) return games;
            using var command = Command(UnsettledCovers);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var game = ArtFrom(reader);
                var ready = game.ByHand
                    ? !Waits(game, linksCome)
                    : Online.CoversSettled(game.Source) && !_awaitingCover.Contains(game.Id);
                if (ready && !skipped.Contains(game.Id)) games.Add(game);
            }
        }
        return games;
    }

    // Asks SteamGridDB for a cover of every game that may have one from it, until none is left, SteamGridDB stops or the
    // library closes. Each game is asked about at most once in a pass: one whose answer was dropped waits for the next.
    async Task FillCoversAsync(HashSet<long> asked)
    {
        if (Online.IsStopped(OnlineSource.SteamGridDb) || !IsUsable(OnlineSource.SteamGridDb)) return;
        lock (_gate)
        {
            if (_disposed) return;
            // A game with a cover that stays needs none: nothing is asked for it, not even once its player has put the
            // icon in that cover's place.
            Execute(
                """
                INSERT INTO online (game_id, sgdb_cover_asked)
                SELECT g.id, 1 FROM games g LEFT JOIN online o ON o.game_id = g.id
                WHERE g.cover IS NOT NULL AND g.cover_is_icon = 0 AND g.cover_from_sgdb = 0 AND COALESCE(o.sgdb_cover_asked, 0) = 0
                ON CONFLICT (game_id) DO UPDATE SET sgdb_cover_asked = 1
                """);
        }

        var tried = new HashSet<long>();
        var hosts = new SortedSet<string>(StringComparer.Ordinal);
        var (given, none) = (0, 0);
        while (true)
        {
            // A page that waits for a link does not wait for all the covers too (K6).
            await LinkWaitedForAsync(asked).ConfigureAwait(false);
            // ponytail: every pending game is read again before each cover, so that a link or a cover that came meanwhile
            // counts: a millisecond for every thousand of them, beside the requests of one. Stop at the first row that may
            // be asked about if a library ever makes it show.
            if (Online.IsStopped(OnlineSource.SteamGridDb) ||
                PendingCovers().Find(pending => !tried.Contains(pending.Id)) is not { } game) break;
            tried.Add(game.Id);

            var generation = Online.Generation(OnlineSource.SteamGridDb); // as in MatchAsync
            var art = await FindArtAsync(game, hero: false, interactive: false).ConfigureAwait(false);
            if (art.Came == Sought.Stopped) break;
            if (art.Came == Sought.Dropped) continue;
            var fault = art.Came == Sought.Unusable ? art.Told : null;
            if (fault is null)
            {
                try
                {
                    var kept = KeepCover(game, art);
                    Online.GameAnswered(OnlineSource.SteamGridDb);
                    if (kept && art.Picture is null) none++;
                    if (kept && art.Picture is { } picture)
                    {
                        given++;
                        hosts.Add(picture.Address.Host);
                    }
                    continue;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    fault = $"its picture could not be kept: {e.Message}"; // this game's alone, perhaps: the others go on
                }
            }

            Online.Skip(OnlineSource.SteamGridDb, game.Id);
            lock (_gate)
            {
                // Once in a start: a game RAWG failed at in this run is counted already.
                if (!_disposed && IsStill(game) && !Online.Skipped(OnlineSource.Rawg).Contains(game.Id)) CountFailedRun(game.Id);
            }
            if (!Unusable(OnlineSource.SteamGridDb, game.Name, fault, generation)) break;
        }
        if (given + none == 0) return;
        NoteIfOpen($"Online: SteamGridDB gave {given} cover(s){(given == 0 ? "" : $" from {string.Join(", ", hosts)}")}; " +
            $"{none} game(s) have none.");
    }

    // Looks for a cover or hero art of the game at SteamGridDB: finds the game there, unless it is known already, and
    // takes the best picture it has that can be shown. Nothing is written but which game it is there.
    async Task<Art> FindArtAsync(ArtGame game, bool hero, bool interactive)
    {
        var what = hero ? "hero art" : "a cover";
        var none = None();
        var path = $"/steam/{game.Key}";
        if (game.ByHand)
        {
            if (game.SgdbId is not { } id)
            {
                // By the RAWG entry it is linked to, without the year RAWG puts in some names, or by its own name while it
                // has no link (C15). A name of signs alone is none to search by.
                var name = Rawg.Normalise(game.RawgName is { } entry ? Rawg.WithoutYear(entry) : game.Name);
                if (name.Length == 0) return none;
                var (found, why) = await Ask(SteamGridDb.SearchPath(name), SteamGridDb.ReadSearch).ConfigureAwait(false);
                if (found is null) return why!;
                if (SteamGridDb.Pick(name, found) is not { } picked)
                {
                    return found is [var first, ..] ? None($": its first result, \"{first.Name}\", has another name") : none;
                }
                lock (_gate)
                {
                    if (_disposed) return new(Sought.Stopped);
                    if (!IsStill(game)) return new(Sought.Dropped);
                    SetArt(game.Id, "sgdb_id", picked);
                }
                id = picked;
            }
            path = $"/game/{id}";
        }

        path = (hero ? "/heroes" : "/grids") + path;
        var (pictures, failed) = await Ask(
            path + (hero ? SteamGridDb.HeroQuery : SteamGridDb.CoverQuery), body => SteamGridDb.ReadPictures(body, hero)).ConfigureAwait(false);
        if (pictures is null) return failed!;
        // Before any is chosen (S6). Pictures that are all elsewhere say where SteamGridDB has them now, not that it has none.
        var own = pictures.Where(picture => Online.SteamGridDb.Allows(picture.Address)).ToList();
        if (own.Count < pictures.Count)
        {
            var elsewhere = $"not on its own hosts: {string.Join(", ", pictures.Except(own)
                .Select(picture => $"{picture.Address.Scheme}://{picture.Address.Authority}").Distinct())}";
            if (own.Count == 0) return new(Sought.Unusable, $"its pictures are {elsewhere}");
            NoteIfOpen($"Online: some of SteamGridDB's pictures for \"{game.Name}\" were refused, as {elsewhere}.");
        }

        foreach (var picture in own.Take(SteamGridDb.TriedAtMost))
        {
            var answer = await AskAsync(
                OnlineSource.SteamGridDb, _ => new(HttpMethod.Get, picture.Address), interactive, picture: true).ConfigureAwait(false);
            if (EndsStep(OnlineSource.SteamGridDb, answer, picture: true)) return new(Sought.Stopped, answer.ToString());
            // Only a picture that came whole, or was too large to, is judged; a status says nothing of the picture (3b).
            if (answer.Body is null && answer.Result != WebResult.TooLarge) return new(Sought.Unusable, answer.ToString());
            var fault = ".";
            if (answer.Body is { } bytes)
            {
                try
                {
                    CheckPicture(bytes);
                    var like = own.Where(each => each.Size == picture.Size).ToList();
                    return new(Sought.Found,
                        $"Online: \"{game.Name}\" has {what} from SteamGridDB (/api/v2{path}): score {picture.Score}, the highest of " +
                        $"its {like.Count} candidate(s) of {picture.Size} is {like.Max(each => each.Score)}.", picture, bytes);
                }
                catch (InvalidOperationException e)
                {
                    return new(Sought.Unusable, e.Message); // nothing was there to judge it
                }
                catch (Exception e)
                {
                    fault = $": {e.Message}";
                }
            }
            NoteIfOpen($"Online: a picture SteamGridDB has for \"{game.Name}\" cannot be shown ({answer}){fault}");
        }
        return none;

        Art None(string why = "") =>
            new(Sought.None, $"Online: SteamGridDB has no {(hero ? "hero art" : "cover")} for \"{game.Name}\"{why}.");

        // An answer of the API, read; or else what there being none to read means for the game.
        async Task<(T? Said, Art? Failed)> Ask<T>(string pathAndQuery, Func<byte[], T?> read) where T : class
        {
            var answer = await AskAsync(
                OnlineSource.SteamGridDb, key => SteamGridDb.Request(key, pathAndQuery), interactive).ConfigureAwait(false);
            if (EndsStep(OnlineSource.SteamGridDb, answer)) return (null, new(Sought.Stopped, answer.ToString()));
            if (answer.Status == 404) return (null, none); // it knows no such game
            return answer.Body is { } body && read(body) is { } said
                ? (said, null)
                : (null, new(Sought.Unusable, answer.ToString()));
        }
    }

    // Keeps the cover that was found, or that there is none, and settles the slot: while the game is still the one it was
    // looked for (IsStill), and has the cover it had then, so that nothing the player or Steam put there since is lost
    // (R1). The file that no game has after it, the new one when it was not kept, is deleted. False when nothing was
    // written.
    bool KeepCover(ArtGame game, Art art)
    {
        // The failed starts of a game RAWG has still to be asked about are RAWG's: no answer of SteamGridDB's puts it
        // before the others again there.
        var rawgs = game.ByHand && game.Stamp.Rule is null && IsUsable(OnlineSource.Rawg); // before the lock: it decrypts a key
        string? unused = null;
        try
        {
            lock (_gate)
            {
                if (_disposed || !IsStill(game)) return false;
                string? replaced = null;
                using var transaction = _db.BeginTransaction();
                if (art.Picture is { } picture)
                {
                    unused = StoreCover(game.Id, picture.Extension, art.Bytes!);
                    (var written, replaced) = PutCover(
                        game.Id, unused, isIcon: false, fromSgdb: true, when: "cover IS $seen", game.Cover);
                    if (!written) return false;
                }
                Execute(
                    """
                    INSERT INTO online (game_id, sgdb_cover_asked) VALUES ($id, 1)
                    ON CONFLICT (game_id) DO UPDATE SET
                        sgdb_cover_asked = 1, failed_runs = CASE WHEN $rawgs THEN failed_runs ELSE 0 END
                    """,
                    ("$id", game.Id), ("$rawgs", rawgs));
                transaction.Commit();
                unused = replaced;
                Note(art.Told);
            }
        }
        finally
        {
            if (unused is not null) DeleteCover(unused);
        }
        if (art.Picture is null) return true;
        Changed?.Invoke();
        OnlineDataChanged?.Invoke([game.Id]);
        return true;
    }

    // The hero art SteamGridDB gave this game, if its file is there: one whose file went is looked for again.
    // ponytail: a library built again has no row that names the files of the one before, and they stay. Delete those no
    // row names if libraries are ever built again anywhere but in the benchmark.
    string? SavedHero(ArtGame game) =>
        game.Hero is { Length: > 0 } name && Path.Combine(_heroes, name) is var file && File.Exists(file) ? file : null;

    // Whether the hero art of a game waits for its link. If so, the pass is asked to look for that before anything else
    // it does, and the page is told when to ask again (K6).
    bool WaitsForLink(ArtGame game)
    {
        if (!Waits(game, LinksCome()) || !Online.Prioritise(game.Id)) return false;
        AskOnlineAgain();
        return true;
    }

    // Looks for a game's hero art at SteamGridDB, for its page (GetHeroAsync), by its row as it is by now, and keeps it, or
    // that there is none. A failure is the page's alone: remembered, logged once, and no reason to skip the game's cover
    // or to stop SteamGridDB, unless the key was refused or it asked for fewer requests.
    async Task<string?> FindHeroAsync(long id)
    {
        while (true) // again only when the game's link changed while this looked for its hero art
        {
            ArtGame? game;
            lock (_gate) game = _disposed ? null : ArtOf(id);
            if (game is null || game.Hero == "") return null; // the game went, or SteamGridDB has none
            if (SavedHero(game) is { } saved) return saved; // one that came since it was looked for
            if (WaitsForLink(game)) return null;
            if (Online.IsStopped(OnlineSource.SteamGridDb) || !IsUsable(OnlineSource.SteamGridDb)) return null;

            Art art;
            var file = ""; // as the game's row has it when SteamGridDB has none
            var kept = false;
            try
            {
                art = await FindArtAsync(game, hero: true, interactive: true).ConfigureAwait(false);
                if (art is { Picture: { } picture, Bytes: { } bytes })
                {
                    file = $"{id}-{Guid.NewGuid():N}{picture.Extension}";
                    kept = KeepHero(Path.Combine(_heroes, file), bytes, Row);
                }
                else if (art.Came == Sought.None)
                {
                    lock (_gate) kept = !_disposed && Row();
                }

                // Callers hold _gate. While the game is still the one it was looked for, its row says what was found.
                bool Row()
                {
                    if (!IsStill(game)) return false;
                    SetArt(id, "sgdb_hero", file);
                    Note(art.Told);
                    return true;
                }
            }
            catch (Exception e)
            {
                art = new(Sought.Unusable, e.Message); // the disk's doing, for one
            }

            if (kept)
            {
                if (file == "") return null;
                OnlineDataChanged?.Invoke([id]);
                return Path.Combine(_heroes, file);
            }
            if (art.Came is Sought.Found or Sought.None or Sought.Dropped) continue;
            // SteamGridDB being asked nothing more says nothing of the game: with another key it is asked again.
            if (Online.IsStopped(OnlineSource.SteamGridDb) || !IsUsable(OnlineSource.SteamGridDb)) return null;
            lock (_gate)
            {
                if (_disposed) return null;
                if (!IsStill(game)) continue;
                _failedDownloads[$"game-{id}"] = false;
                Note($"\"{game.Name}\" has no hero art; it is not asked for again until the launcher is next started ({art.Told}).");
                return null;
            }
        }
    }

    // Callers hold _gate, and the game is in the library. One thing SteamGridDB said of it.
    void SetArt(long game, string column, object value) => Execute(
        $"INSERT INTO online (game_id, {column}) VALUES ($id, $value) ON CONFLICT (game_id) DO UPDATE SET {column} = excluded.{column}",
        ("$id", game), ("$value", value));

    // A line of a step in the log, unless the library is closed (R7).
    void NoteIfOpen(string message)
    {
        lock (_gate)
        {
            if (!_disposed) Note(message);
        }
    }

    // --- The Steam store's descriptions.

    /// <summary>
    /// The Steam store's short description of a Steam game in <paramref name="language"/>, as plain text; empty when the
    /// store has none. The store is asked when it is first asked for, once however many ask at the same time, and what it
    /// answers is kept, also that it has none. Null when the answer could not be had: it is not asked for again until the
    /// library is next opened. Null too for a game added by hand, about which the store is never asked. Never throws:
    /// whatever goes wrong costs the description, and the log says why.
    /// </summary>
    public async Task<string?> GetSteamDescriptionAsync(Game game, StoreLanguage language)
    {
        try
        {
            var name = SteamStore.Name(language);
            return await Fetched($"{name}-{game.Id}", () => FindDescriptionAsync(game, name)).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            NoteIfOpen($"Online: the Steam store description of \"{game.Name}\" could not be looked for: {e}");
            return null;
        }
    }

    // The description kept of a Steam game, for its page (GetSteamDescriptionAsync), or else the store's, which is then
    // kept, as is that the store has none. A failure is the page's alone: remembered, logged once, and no reason to stop
    // the store, unless it asked for fewer requests.
    async Task<string?> FindDescriptionAsync(Game game, string language)
    {
        string app;
        lock (_gate)
        {
            if (_disposed) return null;
            using var command = Command(
                """
                SELECT g.source_key, d.text FROM games g
                LEFT JOIN steam_descriptions d ON d.game_id = g.id AND d.language = $language
                WHERE g.id = $id AND g.source = 'Steam'
                """,
                ("$id", game.Id), ("$language", language));
            using var reader = command.ExecuteReader();
            if (!reader.Read()) return null; // added by hand, or no longer in the library
            if (reader[1] is string kept) return kept;
            app = reader.GetString(0);
        }

        var line = $"Online: Steam store description of \"{game.Name}\" ({language})";
        string? text;
        string told;
        try
        {
            var answer = await AskAsync(
                OnlineSource.SteamStore, _ => SteamStore.Request(app, language), interactive: true).ConfigureAwait(false);
            told = answer.ToString();
            text = answer.Body is { } body ? SteamStore.ReadDescription(body, app) : null;
            if (text is not null)
            {
                lock (_gate)
                {
                    if (_disposed) return null;
                    var rows = Execute(
                        """
                        INSERT INTO steam_descriptions (game_id, language, text)
                        SELECT $id, $language, $text WHERE EXISTS (SELECT 1 FROM games WHERE id = $id AND source_key = $app)
                        """,
                        ("$id", game.Id), ("$language", language), ("$text", text), ("$app", app));
                    if (rows == 0) return null; // the game went while the store was asked about it
                    Note(text == "" ? $"{line}: the store has none." : $"{line}: kept.");
                }
            }
        }
        catch (Exception e)
        {
            (text, told) = (null, e.Message); // the disk's doing, for one
        }
        if (text is not null)
        {
            OnlineDataChanged?.Invoke([game.Id]);
            return text;
        }

        lock (_gate)
        {
            // The store being asked nothing more says nothing of the game, and the line of its stop says why.
            if (_disposed || Online.IsStopped(OnlineSource.SteamStore)) return null;
            _failedDownloads[$"{language}-{game.Id}"] = false;
            Note($"{line}: could not be had; it is not asked for again until the launcher is next started ({told}).");
        }
        return null;
    }

    // --- What is known of the games: what the online sources found, and what a store's own files say.

    /// <summary>
    /// What is known of <paramref name="game"/>. Of a game added by hand, from RAWG: its description, in English, its
    /// developers, the day of its release, its genres, and how and to what it is linked there. Of a Steam game, from
    /// Steam's own files as of the last refresh: its developers, the day of its release and its genres. Only what is
    /// known: what they did not say is null. Nothing is asked of any source. Once the library is closed, nothing is
    /// known.
    /// </summary>
    public GameInfo GetInfo(Game game)
    {
        lock (_gate)
        {
            if (_disposed) return new(null, null, null, [], LinkState.NotAsked, null);
            string? rule = null, summary = null, developer = null;
            DateOnly? released = null;
            RawgEntry? entry = null;
            using (var command = Command(
                "SELECT link_rule, summary, developer, released, rawg_id, rawg_name FROM online WHERE game_id = $id",
                ("$id", game.Id)))
            using (var reader = command.ExecuteReader())
            {
                if (reader.Read())
                {
                    (rule, summary, developer) = (reader[0] as string, reader[1] as string, reader[2] as string);
                    // In UTC, as it was written: read in the player's time zone, midnight would be the day before west
                    // of Greenwich (N10).
                    if (reader[3] is long seconds)
                        released = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime);
                    if (reader[4] is long id && reader[5] is string name) entry = new(id, name, released?.Year);
                }
            }
            var genres = new List<Genre>();
            using (var command = Command(
                """
                SELECT ge.id, ge.name FROM game_genres gg JOIN genres ge ON ge.id = gg.genre_id
                WHERE gg.game_id = $id ORDER BY ge.id
                """,
                ("$id", game.Id)))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read()) genres.Add(new(reader.GetInt64(0), reader.GetString(1)));
            }
            return new(
                summary is "" ? null : summary, developer is "" ? null : developer, released, genres,
                rule switch
                {
                    "exact" or "first" => LinkState.Linked, // by the pass, by one rule or the other
                    "none" => LinkState.NoMatch,
                    "player" => LinkState.LinkedByPlayer,
                    "unlinked" => LinkState.UnlinkedByPlayer,
                    _ => LinkState.NotAsked,
                },
                entry);
        }
    }

    /// <summary>
    /// The genres at least one game of the library has, whatever its view, by RAWG's id. Empty while no game has any,
    /// and once the library is closed.
    /// </summary>
    public IReadOnlyList<Genre> GetGenres()
    {
        var genres = new List<Genre>();
        lock (_gate)
        {
            if (_disposed) return genres;
            using var command = Command(
                "SELECT id, name FROM genres ge WHERE EXISTS (SELECT 1 FROM game_genres gg WHERE gg.genre_id = ge.id) ORDER BY id");
            using var reader = command.ExecuteReader();
            while (reader.Read()) genres.Add(new(reader.GetInt64(0), reader.GetString(1)));
        }
        return genres;
    }

    // The settings rows of the keys, each holding the base64 of a DPAPI blob, and of the states of their sources.
    static string RowOf(OnlineKey key) => key switch
    {
        OnlineKey.SteamGridDb => "sgdb_key",
        OnlineKey.Rawg => "rawg_key",
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    static string StateRowOf(OnlineSource source) => source switch
    {
        OnlineSource.SteamGridDb => "sgdb_key_state",
        OnlineSource.Rawg => "rawg_key_state",
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    static OnlineSource SourceOf(OnlineKey key) =>
        key == OnlineKey.SteamGridDb ? OnlineSource.SteamGridDb : OnlineSource.Rawg;

    // The key a source needs; none for the Steam store.
    static OnlineKey? KeyOf(OnlineSource source) => source switch
    {
        OnlineSource.SteamGridDb => OnlineKey.SteamGridDb,
        OnlineSource.Rawg => OnlineKey.Rawg,
        _ => null,
    };

    // The key of a source, for the log, as Settings names it.
    static string NameOf(OnlineSource source) =>
        source == OnlineSource.SteamGridDb ? "SteamGridDB key" : "RAWG key";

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
