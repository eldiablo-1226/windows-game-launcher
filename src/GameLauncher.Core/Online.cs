using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GameLauncher.Core;

/// <summary>A service the launcher asks about games beside the stores that found them.</summary>
public enum OnlineSource
{
    /// <summary>Covers and hero art, with the player's own key.</summary>
    SteamGridDb,

    /// <summary>
    /// Descriptions, genres, developers and release dates of games added by hand, with the player's own key.
    /// </summary>
    Rawg,

    /// <summary>The descriptions of Steam games, in the language of the interface. It needs no key.</summary>
    SteamStore,
}

/// <summary>A key the player brings, as it is typed into Settings.</summary>
public enum OnlineKey
{
    /// <summary>SteamGridDB's API key.</summary>
    SteamGridDb,

    /// <summary>RAWG's API key.</summary>
    Rawg,
}

/// <summary>What is known of a source's key. Kept in the library, except where it says otherwise.</summary>
public enum KeyState
{
    /// <summary>No key is saved. Nothing is sent to the source.</summary>
    Missing,

    /// <summary>Saved, and not checked since.</summary>
    Unchecked,

    /// <summary>The service took it at the last check.</summary>
    Working,

    /// <summary>The service refused it. Nothing is sent to the source until a key is saved again.</summary>
    Refused,

    /// <summary>The last check got no answer that said either way: a timeout, an unreachable or failing service.</summary>
    CouldNotCheck,

    /// <summary>
    /// Saved, but Windows cannot decrypt it on this account: after an administrator reset the password, or in a
    /// library copied from another account. Not kept: read from the saved key each time. Nothing is sent to the
    /// source until a key is saved again.
    /// </summary>
    Unreadable,
}

/// <summary>Why a source stopped for the rest of the run. Everything else goes on working.</summary>
public enum OnlineFailure
{
    /// <summary>The service refused the key.</summary>
    KeyRefused,

    /// <summary>The service asked for fewer requests, and kept asking.</summary>
    RateLimited,

    /// <summary>The service did not answer in time.</summary>
    TimedOut,

    /// <summary>The service could not be reached: no network, or no such host.</summary>
    Unreachable,

    /// <summary>
    /// The service's answers could not be used: it failed, or several of its answers in a row could not be read. The
    /// log has the details.
    /// </summary>
    Error,
}

/// <summary>The language a Steam store description is asked for in.</summary>
public enum StoreLanguage
{
    English,
    Russian,
}

/// <summary>How a game added by hand is linked to its RAWG entry, if it is.</summary>
public enum LinkState
{
    /// <summary>RAWG was not asked about the game yet. A Steam game stays so: RAWG is never asked about it.</summary>
    NotAsked,

    /// <summary>Linked by the launcher: by name, or to the first search result.</summary>
    Linked,

    /// <summary>RAWG was asked and has no entry for the game.</summary>
    NoMatch,

    /// <summary>Linked by the player, to the entry they chose.</summary>
    LinkedByPlayer,

    /// <summary>The player took the link away. The launcher does not link the game again by itself.</summary>
    UnlinkedByPlayer,
}

/// <summary>A genre, by RAWG's id and its English name. The interface shows its own name for each one it knows.</summary>
public sealed record Genre(long Id, string Name);

/// <summary>
/// What is known of a game, from RAWG or, for a Steam game, from Steam's own files (<see cref="Library.GetInfo"/>). Only
/// what is known: anything not known is null, and a game with no genres known has none.
/// </summary>
/// <param name="Summary">RAWG's description, in English.</param>
/// <param name="Developer">The names of its developers, ", "-joined.</param>
/// <param name="Released">The day of its release, the same in every time zone.</param>
/// <param name="Entry">The RAWG entry it is linked to.</param>
public sealed record GameInfo(
    string? Summary, string? Developer, DateOnly? Released, IReadOnlyList<Genre> Genres, LinkState Link,
    RawgEntry? Entry);

/// <summary>How taking a library back from schema version 9 to 8 went (<see cref="Library.UndoSchema9"/>).</summary>
public enum SchemaUndo
{
    /// <summary>The library is at schema version 8 again; a copy of it as it was is kept beside it.</summary>
    Done,

    /// <summary>The library is not at schema version 9: there is nothing to take out. Nothing was changed.</summary>
    NothingToUndo,

    /// <summary>The library was written by a launcher newer than this one. Nothing was changed.</summary>
    TooNew,

    /// <summary>Something went wrong; the log says what. The library is as it was before.</summary>
    Failed,
}

/// <summary>
/// The player's keys as the library keeps them: encrypted by Windows (DPAPI) for the Windows user, so that the
/// file alone, copied to another account or machine, does not give them away. Windows is called directly: .NET's own
/// wrapper ships only with the desktop frameworks, which Core does not use.
/// </summary>
static partial class Secrets
{
    // Mixed into every key, so that another program of the same Windows user that asks DPAPI without it reads
    // nothing. Not a secret: anything running as the player can read it out of this file.
    static ReadOnlySpan<byte> Entropy => "GameLauncher: keys of online sources"u8;

    const int UiForbidden = 0x1; // CRYPTPROTECT_UI_FORBIDDEN: fail rather than ask the player anything

    /// <summary>The value encrypted for the current Windows user, as base64 text.</summary>
    /// <exception cref="CryptographicException">Windows could not encrypt it.</exception>
    public static unsafe string Protect(string value)
    {
        var plain = Encoding.UTF8.GetBytes(value);
        Blob encrypted = default;
        try
        {
            fixed (byte* data = plain)
            fixed (byte* entropy = Entropy)
            {
                if (!CryptProtectData(new(plain.Length, (nint)data), 0, new(Entropy.Length, (nint)entropy), 0, 0,
                        UiForbidden, out encrypted))
                    throw new CryptographicException(Marshal.GetLastPInvokeErrorMessage());
            }
            return Convert.ToBase64String(new ReadOnlySpan<byte>((void*)encrypted.Data, encrypted.Size));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (encrypted.Data != 0) LocalFree(encrypted.Data);
        }
    }

    /// <summary>
    /// The value <see cref="Protect"/> encrypted; null when it cannot be read here: text that is not what Protect
    /// returns, a damaged blob, or one encrypted for another Windows user or machine. Never throws for any of them.
    /// </summary>
    public static unsafe string? Unprotect(string stored)
    {
        // ponytail: the bytes Windows hands back are wiped, but the key lives on as a string, which .NET cannot wipe,
        // until the garbage collector reuses its memory. Hand callers pinned bytes if keys in a memory dump ever matter.
        byte[] blob;
        try
        {
            blob = Convert.FromBase64String(stored);
        }
        catch (FormatException)
        {
            return null;
        }

        Blob plain = default;
        try
        {
            fixed (byte* data = blob)
            fixed (byte* entropy = Entropy)
            {
                if (!CryptUnprotectData(new(blob.Length, (nint)data), 0, new(Entropy.Length, (nint)entropy), 0, 0,
                        UiForbidden, out plain))
                    return null;
            }
            return Encoding.UTF8.GetString(new ReadOnlySpan<byte>((void*)plain.Data, plain.Size));
        }
        finally
        {
            // Wiped before it goes back to Windows, where the next allocation would find it.
            if (plain.Data != 0)
            {
                CryptographicOperations.ZeroMemory(new Span<byte>((void*)plain.Data, plain.Size));
                LocalFree(plain.Data);
            }
        }
    }

    // DATA_BLOB. What Windows returns in one is its memory, given back with LocalFree.
    internal record struct Blob(int Size, nint Data);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptProtectData(
        in Blob data, nint description, in Blob entropy, nint reserved, nint prompt, int flags, out Blob encrypted);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(
        in Blob data, nint description, in Blob entropy, nint reserved, nint prompt, int flags, out Blob plain);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}

/// <summary>The HTML that services write their texts in.</summary>
static class Html
{
    /// <summary>
    /// An HTML text as plain text, or null when nothing is left of it. A paragraph is set apart by an empty line. A break,
    /// and the end of a heading or a list item, end a line, as does the start of one of these two in the middle of a
    /// line; every other tag goes. The lines are trimmed, with no more than one empty line together and none at the ends.
    /// RAWG has some texts in Spanish too, under a line that says only "Español": the text ends before it.
    /// </summary>
    public static string? PlainText(string html)
    {
        // One walk, never back: the text comes from outside and may be 16 MB long, and none may take long to read.
        var text = new StringBuilder(html.Length);
        for (var at = 0; at < html.Length; at++)
        {
            if (html[at] == '<' && at + 1 < html.Length && (char.IsAsciiLetter(html[at + 1]) || html[at + 1] is '/' or '!' or '?'))
            {
                var tag = at + 1;
                at = EndOfTag(html, tag);
                var ends = html[tag] == '/';
                if (ends) tag++;
                var name = tag;
                while (name < at && char.IsAsciiLetterOrDigit(html[name])) name++;
                switch (html[tag..name].ToLowerInvariant())
                {
                    case "p":
                        text.Append("\n\n");
                        break;
                    case "br":
                    case "li" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" when ends || InLine():
                        text.Append('\n');
                        break;
                }
            }
            // The text's own line breaks are only spaces in HTML, and several spaces are one.
            else if (html[at] is not (' ' or '\t' or '\r' or '\n')) text.Append(html[at]);
            else if (InLine() && text[^1] != ' ') text.Append(' ');
        }

        var plain = new StringBuilder(text.Length);
        var gap = false;
        foreach (var each in WebUtility.HtmlDecode(text.ToString()).AsSpan().EnumerateLines())
        {
            var line = each.Trim();
            if (line is "Espa\u00F1ol") break;
            if (!line.IsEmpty)
            {
                if (plain.Length > 0) plain.Append(gap ? "\n\n" : "\n");
                plain.Append(line);
            }
            gap = line.IsEmpty;
        }
        return plain.Length == 0 ? null : plain.ToString();

        // Whether the line has something in it already.
        bool InLine() => text.Length > 0 && text[^1] != '\n';
    }

    // Where a tag ends, looked for from just after its "<": at the first ">" that is not within the quotes of an
    // attribute's value. One that is never closed takes the rest of the text with it, as in a browser.
    static int EndOfTag(string html, int at)
    {
        var quote = '\0'; // the one a value is in
        var value = false; // whether a value is to come: the last thing before was "="
        for (; at < html.Length; at++)
        {
            var here = html[at];
            if (quote != '\0')
            {
                if (here == quote) quote = '\0';
            }
            else if (here == '>') return at;
            else if (value && here is '"' or '\'') quote = here;
            if (!char.IsWhiteSpace(here)) value = here == '=' && quote == '\0';
        }
        return at;
    }
}

/// <summary>The JSON that services answer in, read without trusting it: what is not as it should be is null.</summary>
static class Json
{
    /// <summary>What an answer's JSON object says; null when there is no such thing to read.</summary>
    public static T? Read<T>(byte[] body, Func<JsonElement, T?> read) where T : class
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object ? read(json.RootElement) : null;
        }
        // GetString throws the second at what is no text: half of a surrogate pair, or bytes that are not UTF-8.
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A whole number, if that is what is there.</summary>
    public static long? Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt64(out var number)
            ? number
            : null;

    /// <summary>A text with something in it, without the spaces around it; null for anything else.</summary>
    public static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
        value.GetString()!.Trim() is { Length: > 0 } text
            ? text
            : null;
}

/// <summary>What one request to an online source came to (<see cref="WebSource.SendAsync"/>).</summary>
enum WebResult
{
    /// <summary>A 200, with the whole of its body, within the cap.</summary>
    Ok,

    /// <summary>
    /// Another status, for the caller to judge: a 404, a 401, a 400 … Never a 3xx, a 429 or a 5xx. A 401 comes with
    /// its body, within the cap, where the source reads it.
    /// </summary>
    Status,

    /// <summary>A 200 whose body went over the cap.</summary>
    TooLarge,

    /// <summary>A 3xx: a redirection, which is never followed.</summary>
    Redirected,

    /// <summary>A 429 three times in a row.</summary>
    RateLimited,

    /// <summary>A 5xx.</summary>
    ServerError,

    /// <summary>No answer within the time limit.</summary>
    TimedOut,

    /// <summary>No connection: no network, no such host, or the connection broke.</summary>
    Unreachable,

    /// <summary>
    /// Nothing was sent: the address is not one of the service's, or the source may not be asked now (no key, a key
    /// refused or unreadable, or the source stopped for the run).
    /// </summary>
    NotSent,

    /// <summary>The library was closed before the answer came.</summary>
    Closed,
}

/// <summary>What came of one request: the result, the status if one came, the body if it was read, and where it was sent.</summary>
sealed record WebAnswer(WebResult Result, Uri? Address = null, int Status = 0, byte[]? Body = null)
{
    public static readonly WebAnswer NotSent = new(WebResult.NotSent);

    /// <summary>
    /// Where it was sent, without the query: RAWG's has the player's key, and nothing that comes after the request may
    /// log it.
    /// </summary>
    public Uri? Address { get; } =
        Address is { IsAbsoluteUri: true } ? new(Address.GetLeftPart(UriPartial.Path)) : null;

    /// <summary>For the log: what came back, and from where. Never a body, where a key may be repeated.</summary>
    public override string ToString()
    {
        var where = Address is null ? "" : $" {Address.Host} {Address.AbsolutePath}";
        return Result switch
        {
            WebResult.Ok or WebResult.Status or WebResult.Redirected or WebResult.RateLimited or WebResult.ServerError =>
                $"{Status} from{where}",
            WebResult.TooLarge => $"an answer over {WebSource.Cap >> 20} MB from{where}",
            WebResult.TimedOut => $"no answer in time from{where}",
            WebResult.Unreachable => $"no connection to{where}",
            WebResult.NotSent => Address is null ? "not sent" : $"not sent to {Address.Scheme}://{Address.Authority}",
            _ => "the launcher was closing",
        };
    }
}

/// <summary>
/// The requests to one online service, made as <see cref="SteamCdn"/> makes its own: to the service's own hosts only,
/// over HTTPS on the default port, never redirected, without cookies, and with no header but the credentials the
/// service requires, which the caller adds. No User-Agent: every one of these hosts answers without one. Every answer
/// has a time limit and a size cap, and is not trusted. One request is in flight at a time, their starts paced apart on
/// the library's clock, and a request the player waits for goes before the pass's next one. The client is made at the
/// first request, so a run that asks the service nothing makes none.
/// </summary>
sealed class WebSource : IDisposable
{
    /// <summary>The largest answer taken, JSON or picture alike. Anything larger is a failure (R5).</summary>
    public const int Cap = 16 << 20;

    // An API answers within this or not at all; a picture may take longer.
    static readonly TimeSpan ApiTime = TimeSpan.FromSeconds(20);
    static readonly TimeSpan PictureTime = TimeSpan.FromSeconds(30);

    // A 429 is waited out for as long as its Retry-After asks, up to this; without one, 1 s and then 2 s. The third 429
    // in a row ends the request.
    static readonly TimeSpan LongestRetryWait = TimeSpan.FromSeconds(10);
    const int TriesAtMost = 3;

    readonly string[] _hosts;
    readonly TimeSpan _spacing;
    readonly TimeProvider _time;
    readonly HttpMessageHandler? _handler; // the tests' stand-in for the network; null for the network itself
    readonly CancellationToken _closing;
    readonly Lock _lock = new();
    readonly Queue<TaskCompletionSource> _interactive = new(); // waiting for the slot, ahead of the pass's
    readonly Queue<TaskCompletionSource> _passing = new();
    HttpClient? _client;
    bool _busy; // a request holds the slot
    DateTimeOffset? _lastStart;
    bool _disposed;

    public WebSource(
        string name, TimeSpan spacing, TimeProvider time, HttpMessageHandler? handler, CancellationToken closing,
        params string[] hosts)
    {
        Name = name;
        _spacing = spacing;
        _time = time;
        _handler = handler;
        _closing = closing;
        _hosts = hosts;
    }

    /// <summary>The service, as the log names it.</summary>
    public string Name { get; }

    /// <summary>Whether the body of a 401 is read as that of a 200 is: RAWG says there whether the key is wrong.</summary>
    public bool ReadsRefusals { get; init; }

    /// <summary>Whether the client was made, that is, whether anything was ever about to be sent.</summary>
    public bool HasClient
    {
        get { lock (_lock) return _client is not null; }
    }

    /// <summary>Whether the service may be asked at an address: HTTPS, the default port, one of its own hosts.</summary>
    public bool Allows(Uri? address) =>
        address is { IsAbsoluteUri: true } &&
        address is { Scheme: "https", IsDefaultPort: true, UserInfo: "" } &&
        _hosts.Contains(address.Host, StringComparer.OrdinalIgnoreCase);

    /// <summary>What the network is reached through: it follows no redirection, and keeps and sends no cookie.</summary>
    internal static SocketsHttpHandler NetworkHandler() => new() { AllowAutoRedirect = false, UseCookies = false };

    /// <summary>
    /// Sends the request that <paramref name="build"/> makes, once its turn comes, and waits out up to two 429s. Nothing
    /// the network, the service or a close does makes this throw. <paramref name="build"/> is called again for each
    /// try, since a request can be sent only once.
    /// </summary>
    /// <param name="interactive">The player waits for the answer: it goes before the pass's next request.</param>
    /// <param name="picture">A picture, which is given longer to arrive.</param>
    public async Task<WebAnswer> SendAsync(Func<HttpRequestMessage> build, bool interactive, bool picture = false)
    {
        // Refused before anything waits.
        using (var first = build())
        {
            if (!Allows(first.RequestUri)) return new(WebResult.NotSent, first.RequestUri);
        }

        try
        {
            await Turn(interactive).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new(WebResult.Closed);
        }
        try
        {
            for (var tries = 1; ; tries++)
            {
                using var request = build();
                await Paced().ConfigureAwait(false);
                var (answer, retryAfter) = await Exchange(request, picture).ConfigureAwait(false);
                if (answer.Status != 429) return answer;
                if (tries == TriesAtMost) return answer with { Result = WebResult.RateLimited };

                var wait = retryAfter ?? TimeSpan.FromSeconds(tries);
                if (wait > LongestRetryWait) wait = LongestRetryWait;
                if (wait < TimeSpan.Zero) wait = TimeSpan.Zero; // a date in the past; and -1 ms would wait for ever
                await Task.Delay(wait, _time, _closing).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            return new(WebResult.Closed);
        }
        finally
        {
            Release();
        }
    }

    // One try: the answer, and how long a 429 asks to be left alone, when it says.
    async Task<(WebAnswer Answer, TimeSpan? RetryAfter)> Exchange(HttpRequestMessage request, bool picture)
    {
        var address = request.RequestUri!;
        // The time limit runs on the library's clock, and differs between an API and a picture, so it is the
        // request's own and not the client's.
        using var timeout = new CancellationTokenSource(picture ? PictureTime : ApiTime, _time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, _closing);
        try
        {
            if (Client() is not { } client) return (new(WebResult.Closed, address), null);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, either.Token)
                .ConfigureAwait(false);
            var status = (int)response.StatusCode;
            WebResult? failed = status switch
            {
                200 => null,
                >= 300 and < 400 => WebResult.Redirected,
                >= 500 => WebResult.ServerError,
                _ => WebResult.Status, // a 429 among them, which the caller waits out
            };
            var body = failed is null || (status == 401 && ReadsRefusals)
                ? await Read(response.Content, either.Token).ConfigureAwait(false)
                : null;
            var result = failed ?? (body is null ? WebResult.TooLarge : WebResult.Ok);
            return (new(result, address, status, body), status == 429 ? RetryAfter(response) : null);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            return (new(WebResult.Closed, address), null);
        }
        catch (OperationCanceledException)
        {
            // The request's own time limit, or one the client or the network keeps.
            return (new(WebResult.TimedOut, address), null);
        }
        catch (ObjectDisposedException)
        {
            return (new(WebResult.Closed, address), null); // the client, closed with the library
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            return (new(WebResult.Unreachable, address), null);
        }
    }

    TimeSpan? RetryAfter(HttpResponseMessage response) => response.Headers.RetryAfter switch
    {
        { Delta: { } delta } => delta,
        { Date: { } date } => date - _time.GetUtcNow(),
        _ => null,
    };

    // The body, or null when it goes over the cap. Read no further than that, whatever the answer says its length is.
    static async Task<byte[]?> Read(HttpContent content, CancellationToken token)
    {
        if (content.Headers.ContentLength > Cap) return null;
        using var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var body = new MemoryStream();
        var buffer = new byte[81920];
        for (int read; (read = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0;)
        {
            if (body.Length + read > Cap) return null;
            body.Write(buffer, 0, read);
        }
        return body.ToArray();
    }

    // Waits for the service's one slot. A request the player waits for gets it before any of the pass's.
    Task Turn(bool interactive)
    {
        lock (_lock)
        {
            if (_disposed) return Task.FromCanceled(new CancellationToken(canceled: true));
            if (!_busy)
            {
                _busy = true;
                return Task.CompletedTask;
            }
            // Its continuation runs on its own, not inside the Release of the request before it.
            var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            (interactive ? _interactive : _passing).Enqueue(waiter);
            return waiter.Task;
        }
    }

    // Hands the slot to the next request waiting for it, the player's first.
    void Release()
    {
        TaskCompletionSource? next;
        lock (_lock)
        {
            if (!_interactive.TryDequeue(out next) && !_passing.TryDequeue(out next)) _busy = false;
        }
        next?.TrySetResult();
    }

    // Waits until the service's spacing has passed since the last request started, and marks this one's start.
    async Task Paced()
    {
        TimeSpan wait;
        lock (_lock) wait = _lastStart is { } last ? last + _spacing - _time.GetUtcNow() : TimeSpan.Zero;
        if (wait > TimeSpan.Zero) await Task.Delay(wait, _time, _closing).ConfigureAwait(false);
        lock (_lock) _lastStart = _time.GetUtcNow();
    }

    HttpClient? Client()
    {
        lock (_lock)
        {
            if (_disposed) return null;
            return _client ??= new HttpClient(_handler ?? NetworkHandler(), disposeHandler: _handler is null)
            {
                Timeout = Timeout.InfiniteTimeSpan, // each request has its own (Exchange)
            };
        }
    }

    /// <summary>Ends the requests waiting for their turn, and the client with those under way.</summary>
    public void Dispose()
    {
        TaskCompletionSource[] waiting;
        HttpClient? client;
        lock (_lock)
        {
            _disposed = true;
            waiting = [.. _interactive, .. _passing];
            _interactive.Clear();
            _passing.Clear();
            client = _client;
        }
        foreach (var waiter in waiting) waiter.TrySetCanceled();
        client?.Dispose();
    }
}

/// <summary>
/// What the library knows of its online sources beyond the database, for the run (D6): a client for each service,
/// which sources stopped and why, the key generation every request is sent under, how many games in a row each source
/// failed at, the games each source skips for the rest of the run, the games a page waits for, whose covers the stores
/// have settled, and whether a pass runs. Its lock is taken briefly, sometimes while the library's is held, never the
/// other way round, and never across an await.
/// </summary>
sealed class Online : IDisposable
{
    readonly Lock _lock = new();
    // ponytail: never disposed. Requests ending after the close still read its token, which a disposed source no
    // longer hands out; it holds no timer, so the collector takes it with the library.
    readonly CancellationTokenSource _closing = new();
    readonly long[] _generations = new long[3]; // by OnlineSource
    readonly OnlineFailure?[] _stops = new OnlineFailure?[3];
    readonly int[] _failedInRow = new int[3];
    readonly HashSet<long>[] _skipped = [[], [], []];
    readonly List<long> _priority = []; // games added by hand a page waits for, in the order it asked (K6)
    readonly HashSet<string> _coversSettled = [];
    bool _started, _running, _again, _closed;
    int _passes;

    public Online(TimeProvider time, HttpMessageHandler? handler)
    {
        // Neither RAWG nor SteamGridDB names a limit for a second: 4 requests is the launcher's own. The Steam store's
        // is about 200 in 5 minutes.
        Rawg = new("RAWG", TimeSpan.FromMilliseconds(250), time, handler, _closing.Token, "api.rawg.io")
        {
            ReadsRefusals = true,
        };
        SteamGridDb = new("SteamGridDB", TimeSpan.FromMilliseconds(250), time, handler, _closing.Token,
            "www.steamgriddb.com", "cdn2.steamgriddb.com");
        SteamStore = new("the Steam store", TimeSpan.FromMilliseconds(1500), time, handler, _closing.Token,
            "store.steampowered.com");
    }

    public WebSource Rawg { get; }
    public WebSource SteamGridDb { get; }
    public WebSource SteamStore { get; }

    public WebSource Web(OnlineSource source) => source switch
    {
        OnlineSource.Rawg => Rawg,
        OnlineSource.SteamGridDb => SteamGridDb,
        _ => SteamStore,
    };

    /// <summary>The task of the passes running now, or of the last ones. For the tests to wait on.</summary>
    public Task Pass { get; set; } = Task.CompletedTask;

    /// <summary>How many passes began in this run.</summary>
    public int PassesBegun
    {
        get { lock (_lock) return _passes; }
    }

    // --- Keys.

    /// <summary>
    /// How many times a key of the source was saved or removed in this run. A request sent under one number and
    /// answered under another was the old key's (R10).
    /// </summary>
    public long Generation(OnlineSource source)
    {
        lock (_lock) return _generations[(int)source];
    }

    /// <summary>
    /// A key of the source was saved or removed, under the library's lock with the write: what is sent from now on is
    /// the new key's, and the source may be asked again in this run.
    /// </summary>
    public void KeySaved(OnlineSource source)
    {
        lock (_lock)
        {
            _generations[(int)source]++;
            _stops[(int)source] = null;
            _failedInRow[(int)source] = 0;
        }
    }

    // --- Stops.

    /// <summary>
    /// Stops the source for the rest of the run, unless a key of it was saved since <paramref name="generation"/> or it
    /// is stopped already: then nothing changes, and this is null. Otherwise whether the player is to be told, which is
    /// once per stop, so once per source and run until a key is saved again, and never for the Steam store (C12).
    /// </summary>
    public bool? Stop(OnlineSource source, OnlineFailure failure, long generation)
    {
        lock (_lock)
        {
            var at = (int)source;
            if (_generations[at] != generation || _stops[at] is not null) return null;
            _stops[at] = failure;
            return source != OnlineSource.SteamStore;
        }
    }

    public bool IsStopped(OnlineSource source)
    {
        lock (_lock) return _stops[(int)source] is not null;
    }

    /// <summary>
    /// An answer of the source about a game could not be used (class 2): how many games in a row that has happened to,
    /// counting this one. The third in a row stops the source (the breaker).
    /// </summary>
    public int GameFailed(OnlineSource source)
    {
        lock (_lock) return ++_failedInRow[(int)source];
    }

    /// <summary>
    /// Everything asked of the source about a game was answered: the count of failed games in a row starts again. Never
    /// for a part of it: an answered search would hide that no game's details can be read.
    /// </summary>
    public void GameAnswered(OnlineSource source)
    {
        lock (_lock) _failedInRow[(int)source] = 0;
    }

    // --- Covers: SteamGridDB fills a store's games only once the store's own covers are settled in the run (S12).

    /// <summary>Every cover a refresh of <paramref name="source"/> found missing was asked for, in this run.</summary>
    public void SettleCovers(string source)
    {
        lock (_lock) _coversSettled.Add(source);
    }

    public bool CoversSettled(string source)
    {
        lock (_lock) return _coversSettled.Contains(source);
    }

    // --- Games skipped for the rest of the run: an answer about them could not be used (class 2).

    public void Skip(OnlineSource source, long game)
    {
        lock (_lock) _skipped[(int)source].Add(game);
    }

    public HashSet<long> Skipped(OnlineSource source)
    {
        lock (_lock) return [.. _skipped[(int)source]];
    }

    /// <summary>The game was removed. The next one added may get its id, and none of this is about that one.</summary>
    public void Forget(long game)
    {
        lock (_lock)
        {
            foreach (var skipped in _skipped) skipped.Remove(game);
            _priority.Remove(game);
        }
    }

    // --- The priority set (K6): games added by hand whose link a page waits for, since its hero art follows the link.
    // They are searched one at a time, before the pass's next chunk and before its next cover.

    /// <summary>
    /// A page waits for the RAWG link of a game added by hand: the pass searches it before whatever it does next, once it
    /// is asked for a pass. False, and nothing changes, for a game RAWG skips for the rest of the run (3b): its page does
    /// not wait for it again.
    /// </summary>
    public bool Prioritise(long game)
    {
        lock (_lock)
        {
            if (_skipped[(int)OnlineSource.Rawg].Contains(game)) return false;
            if (!_priority.Contains(game)) _priority.Add(game);
            return true;
        }
    }

    /// <summary>
    /// The game a page has waited for longest, taken out of the priority set; null when none waits, and once closed.
    /// </summary>
    public long? NextPriority()
    {
        lock (_lock)
        {
            if (_closed || _priority.Count == 0) return null;
            var game = _priority[0];
            _priority.RemoveAt(0);
            return game;
        }
    }

    // --- The pass (N1): one at a time; something that may find new work during one makes it run once more.

    /// <summary>The first call lets passes run, and is true: one is to be queued. Later calls change nothing.</summary>
    public bool Start()
    {
        lock (_lock)
        {
            if (_started || _closed) return false;
            return _started = _running = true;
        }
    }

    /// <summary>
    /// Asks for a pass: true when one is to be queued now. While one runs, it runs once more instead. Before
    /// <see cref="Start"/>, nothing: the first pass looks at everything anyway.
    /// </summary>
    public bool Trigger()
    {
        lock (_lock)
        {
            if (!_started || _closed) return false;
            if (!_running) return _running = true;
            _again = true;
            return false;
        }
    }

    public void PassBegun()
    {
        lock (_lock) _passes++;
    }

    /// <summary>At the end of a pass: true when it was asked for during it, for one more. Otherwise the passes end.</summary>
    public bool Again()
    {
        lock (_lock)
        {
            if (_again && !_closed)
            {
                _again = false;
                return true;
            }
            _again = _running = false;
            return false;
        }
    }

    /// <summary>The passes ended early, by a close or a failure.</summary>
    public void Ended()
    {
        lock (_lock) _again = _running = false;
    }

    /// <summary>
    /// Ends every request still on its way, then the clients. Called once the library is closed, so that what a
    /// request finds when it ends is a closed library, which it writes nothing to and logs nothing in (R7).
    /// </summary>
    public void Dispose()
    {
        lock (_lock) _closed = true;
        _closing.Cancel();
        Rawg.Dispose();
        SteamGridDb.Dispose();
        SteamStore.Dispose();
    }
}
