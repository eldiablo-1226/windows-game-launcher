using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

/// <summary>
/// The network as the online sources see it, and nothing of the real one: a handler that answers by host and path,
/// keeps every request it is sent, can fail every host of a source, and can hold a request until the test lets it go.
/// A request no route answers gets a 404. Of several routes for a request, the one given last answers it.
/// </summary>
sealed class FakeWeb(TimeProvider? time = null) : HttpMessageHandler
{
    /// <summary>A request as it arrived: its headers by name, its body as text, and the time on the test's clock.</summary>
    public sealed record Request(
        HttpMethod Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, string? ContentType, string? Body,
        DateTimeOffset At);

    /// <summary>An answer to a request, given the request and the token that ends it.</summary>
    public delegate Task<HttpResponseMessage> Answer(HttpRequestMessage request, CancellationToken token);

    sealed record Route(string Host, string Path, Answer Answer, bool Once);

    readonly TimeProvider _time = time ?? TimeProvider.System;
    readonly Lock _lock = new();
    readonly List<Request> _sent = [];
    readonly List<Route> _routes = [];

    /// <summary>Every request so far, in the order they arrived.</summary>
    public IReadOnlyList<Request> Sent
    {
        get { lock (_lock) return [.. _sent]; }
    }

    /// <summary>The requests so far to the hosts of <paramref name="source"/>.</summary>
    public IReadOnlyList<Request> SentTo(OnlineSource source) =>
        [.. Sent.Where(request => HostsOf(source).Contains(request.Uri.Host))];

    /// <summary>The hosts each source may be asked at.</summary>
    public static string[] HostsOf(OnlineSource source) => source switch
    {
        OnlineSource.Igdb => ["id.twitch.tv", "api.igdb.com"],
        OnlineSource.SteamGridDb => ["www.steamgriddb.com", "cdn2.steamgriddb.com"],
        _ => ["store.steampowered.com"],
    };

    /// <summary>Answers the requests to <paramref name="host"/> whose path starts with <paramref name="path"/>.</summary>
    public void On(string host, string path, Func<HttpResponseMessage> answer) =>
        On(host, path, (_, _) => Task.FromResult(answer()));

    public void On(string host, string path, Answer answer)
    {
        lock (_lock) _routes.Add(new(host, path, answer, Once: false));
    }

    /// <summary>Every host of <paramref name="source"/> answers every request as <paramref name="how"/> says.</summary>
    public void FailAll(OnlineSource source, Answer how)
    {
        foreach (var host in HostsOf(source)) On(host, "/", how);
    }

    /// <summary>
    /// Every request to a host of <paramref name="source"/> fails, as no connection does. A test then checks that
    /// <see cref="SentTo"/> has none: the source was to be asked nothing.
    /// </summary>
    public void Forbid(OnlineSource source) => FailAll(source, Unreachable);

    /// <summary>
    /// Holds the next request to <paramref name="host"/> under <paramref name="path"/> until the test answers it. Unless
    /// <paramref name="seesCancel"/> is false, a request ended meanwhile (a time limit, a close) ends here too, as it
    /// would on the network; otherwise it waits for its answer all the same, as a server that answers late.
    /// </summary>
    public Held Hold(string host, string path, bool seesCancel = true)
    {
        var held = new Held();
        lock (_lock)
        {
            _routes.Add(new(host, path, async (_, token) =>
            {
                held.Came();
                return seesCancel ? await held.Answer.WaitAsync(token) : await held.Answer;
            }, Once: true));
        }
        return held;
    }

    /// <summary>A request held by <see cref="Hold"/>.</summary>
    public sealed class Held
    {
        readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly TaskCompletionSource<HttpResponseMessage> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Done once the request has come, within 10 s of real time.</summary>
        public Task Arrived => _arrived.Task.WaitAsync(TimeSpan.FromSeconds(10));

        internal Task<HttpResponseMessage> Answer => _answer.Task;

        internal void Came() => _arrived.TrySetResult();

        public void Release(HttpResponseMessage answer) => _answer.TrySetResult(answer);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var uri = request.RequestUri!;
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(token);
        Route? route;
        lock (_lock)
        {
            _sent.Add(new(
                request.Method, uri,
                request.Headers.ToDictionary(header => header.Key, header => string.Join(", ", header.Value)),
                request.Content?.Headers.ContentType?.ToString(), body, _time.GetUtcNow()));
            route = _routes.LastOrDefault(each =>
                each.Host == uri.Host && uri.AbsolutePath.StartsWith(each.Path, StringComparison.Ordinal));
            if (route is { Once: true }) _routes.Remove(route);
        }
        return route is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : await route.Answer(request, token);
    }

    // --- Ways to fail.

    /// <summary>No connection: no network, or no such host.</summary>
    public static readonly Answer Unreachable = (_, _) =>
        throw new HttpRequestException("No such host is known.", new SocketException((int)SocketError.HostNotFound));

    /// <summary>No answer in time, as HttpClient reports its own time limit.</summary>
    public static readonly Answer TimesOut = (_, _) =>
        throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.",
            new TimeoutException());

    /// <summary>An answer with a status and nothing in it.</summary>
    public static Answer Status(HttpStatusCode status) => (_, _) => Task.FromResult(new HttpResponseMessage(status));

    /// <summary>A JSON answer, with a 200.</summary>
    public static HttpResponseMessage Json(object value) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };

    // --- What each service answers, as its documentation and live answers show it.

    /// <summary>Twitch's token service, <c>id.twitch.tv/oauth2/token</c>.</summary>
    public static class Twitch
    {
        /// <summary>A token, which lives for 60 days unless the test says otherwise.</summary>
        public static HttpResponseMessage Token(string token, long expiresIn = 5_184_000) =>
            Json(new { access_token = token, expires_in = expiresIn, token_type = "bearer" });
    }

    /// <summary>IGDB's API, <c>api.igdb.com/v4</c>.</summary>
    public static class Igdb
    {
        /// <summary>An answer of <c>/v4/external_games</c>: for each entry, the IGDB game and the store's id.</summary>
        public static HttpResponseMessage ExternalGames(params (long Game, string Uid)[] entries) =>
            Json(entries.Select((entry, at) => new { id = 100_000 + at, game = entry.Game, uid = entry.Uid }));
    }

    /// <summary>SteamGridDB's API, <c>www.steamgriddb.com/api/v2</c>, and its pictures on <c>cdn2.steamgriddb.com</c>.</summary>
    public static class Sgdb
    {
        /// <summary>A picture in a list of grids or heroes, as the API describes it.</summary>
        public sealed record Picture(
            string Url, int Width, int Height, int Score = 0, string Mime = "image/png", bool Nsfw = false,
            bool Humor = false, bool Epilepsy = false);

        /// <summary>An answer of <c>/grids/…</c>.</summary>
        public static HttpResponseMessage Grids(params Picture[] pictures) => List(pictures);

        /// <summary>An answer of <c>/heroes/…</c>.</summary>
        public static HttpResponseMessage Heroes(params Picture[] pictures) => List(pictures);

        static HttpResponseMessage List(Picture[] pictures) => Json(new
        {
            success = true,
            data = pictures.Select((picture, at) => new
            {
                id = 5_000 + at, score = picture.Score, style = "alternate", url = picture.Url, thumb = picture.Url,
                width = picture.Width, height = picture.Height, mime = picture.Mime, nsfw = picture.Nsfw,
                humor = picture.Humor, epilepsy = picture.Epilepsy, @lock = false,
            }),
        });
    }

    /// <summary>The Steam store, <c>store.steampowered.com/api/appdetails</c>.</summary>
    public static class Store
    {
        /// <summary>The details of an app: its short description, or, with none given, an app the store does not know.</summary>
        public static HttpResponseMessage AppDetails(string appId, string? description) => Json(
            new Dictionary<string, object>
            {
                [appId] = description is null
                    ? new { success = false }
                    : new { success = true, data = new { short_description = description } },
            });
    }
}

/// <summary>
/// The clock of the tests that wait on pacing, back-off or time limits (S9): a <see cref="FakeTimeProvider"/>, moved on
/// here rather than waited on in real time.
/// </summary>
static class Clock
{
    /// <summary>
    /// Waits for <paramref name="task"/>, moving the clock on by 50 ms each time the test yields to the threads doing
    /// the work. Fails the test after 10 s of real time instead of hanging.
    /// </summary>
    public static async Task RunWithClock(this FakeTimeProvider time, Task task)
    {
        var real = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (real.Elapsed > TimeSpan.FromSeconds(10)) Assert.Fail("The task did not end within 10 s of real time.");
            time.Advance(TimeSpan.FromMilliseconds(50));
            await Task.Delay(1);
        }
        await task;
    }

    public static async Task<T> RunWithClock<T>(this FakeTimeProvider time, Task<T> task)
    {
        await time.RunWithClock((Task)task);
        return await task;
    }
}
