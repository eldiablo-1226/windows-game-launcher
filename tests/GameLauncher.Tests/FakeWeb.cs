using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Web;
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
        OnlineSource.Rawg => ["api.rawg.io"],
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

    /// <summary>A JSON answer, with a 200 unless the test says otherwise.</summary>
    public static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK) =>
        Text(JsonSerializer.Serialize(value), status);

    /// <summary>An answer of this very text, with a 200 unless the test says otherwise.</summary>
    public static HttpResponseMessage Text(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>An answer of these very bytes: a picture, or what is sent in place of one.</summary>
    public static HttpResponseMessage Bytes(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    // --- What each service answers, as its documentation and live answers show it.

    /// <summary>RAWG's API, <c>api.rawg.io/api</c>, which takes its key in the address.</summary>
    public static class Rawg
    {
        /// <summary>
        /// What RAWG has on a game. A search says its id, name, day of release and number of ratings; the details have
        /// the rest too. What is null here RAWG writes as null, or as an empty list.
        /// </summary>
        public sealed record Record(
            long Id, string Name, string? Released = null, int Ratings = 0, string? Description = null,
            string[]? Developers = null, (long Id, string Name)[]? Genres = null);

        /// <summary>The answer of <c>/genres</c>: the nineteen RAWG has, not in the order of their ids.</summary>
        public static HttpResponseMessage Genres() => Page(null,
        [
            Named(4, "Action"), Named(51, "Indie"), Named(3, "Adventure"), Named(5, "RPG"), Named(10, "Strategy"),
            Named(2, "Shooter"), Named(40, "Casual"), Named(14, "Simulation"), Named(7, "Puzzle"), Named(11, "Arcade"),
            Named(83, "Platformer"), Named(59, "Massively multiplayer"), Named(1, "Racing"), Named(15, "Sports"),
            Named(6, "Fighting"), Named(19, "Family"), Named(28, "Board games"), Named(17, "Card"), Named(34, "Educational"),
        ]);

        /// <summary>
        /// The answer of a search asked at <paramref name="address"/>: the games found, in RAWG's order. Its link to the
        /// next page is that address, with the key in it.
        /// </summary>
        public static HttpResponseMessage Search(Uri address, params IEnumerable<Record> found) => Page(
            $"{address.AbsoluteUri}&page=2",
            found.Select(game => new { id = game.Id, name = game.Name, released = game.Released, ratings_count = game.Ratings }));

        /// <summary>The answer of <c>/games/{id}</c>.</summary>
        public static HttpResponseMessage Game(Record game) => Json(new
        {
            id = game.Id, name = game.Name, released = game.Released, description = game.Description,
            developers = (game.Developers ?? []).Select((name, at) => Named(9_000 + at, name)),
            genres = (game.Genres ?? []).Select(genre => Named(genre.Id, genre.Name)),
        });

        /// <summary>An answer that is an error, with what RAWG says of it: a 401 that names the key, or any other.</summary>
        public static HttpResponseMessage Error(HttpStatusCode status, string error) => Json(new { error }, status);

        /// <summary>The name a search is for, read from its address as a server reads it; null for another request.</summary>
        public static string? SearchTerm(Uri address) => HttpUtility.ParseQueryString(address.Query)["search"];

        static HttpResponseMessage Page(string? next, IEnumerable<object> results) =>
            Json(new { count = results.Count(), next, previous = (string?)null, results });

        static object Named(long id, string name) => new { id, name };
    }

    /// <summary>
    /// RAWG's API, answering from made-up records: the games a search for each name finds, in RAWG's order (none for a
    /// name not in it), each with its details. The records are read at each request, so a test may change them between
    /// requests.
    /// </summary>
    public void AnswerRawg(IReadOnlyDictionary<string, Rawg.Record[]> searches)
    {
        On("api.rawg.io", "/api/genres", Rawg.Genres);
        On("api.rawg.io", "/api/games", (request, _) => Task.FromResult(Rawg.Search(
            request.RequestUri!, searches.GetValueOrDefault(Rawg.SearchTerm(request.RequestUri!) ?? "") ?? [])));
        On("api.rawg.io", "/api/games/", (request, _) => Task.FromResult(
            searches.Values.SelectMany(found => found)
                .FirstOrDefault(game => request.RequestUri!.AbsolutePath == $"/api/games/{game.Id}") is { } game
                ? Rawg.Game(game)
                : new HttpResponseMessage(HttpStatusCode.NotFound)));
    }

    /// <summary>SteamGridDB's API, <c>www.steamgriddb.com/api/v2</c>, and its pictures on <c>cdn2.steamgriddb.com</c>.</summary>
    public static class Sgdb
    {
        /// <summary>A picture in a list of grids or heroes, as the API describes it.</summary>
        public sealed record Picture(
            string Url, int Width, int Height, int Score = 0, string Mime = "image/png", bool Nsfw = false,
            bool Humor = false, bool Epilepsy = false);

        /// <summary>An answer of <c>/search/autocomplete/…</c>: the games found, in SteamGridDB's order.</summary>
        public static HttpResponseMessage Search(params (long Id, string Name)[] found) => Json(new
        {
            success = true,
            data = found.Select(game => new { id = game.Id, name = game.Name, types = new[] { "steam" }, verified = true }),
        });

        /// <summary>The answer about a game it does not know.</summary>
        public static HttpResponseMessage NotFound() =>
            Json(new { success = false, errors = new[] { "Game not found" } }, HttpStatusCode.NotFound);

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

    /// <summary>
    /// SteamGridDB, answering from made-up records: the games a search for each name finds, in its order (none for a
    /// name not in them), and the pictures at each path, such as "/grids/game/7" or "/heroes/steam/620" (a path not in
    /// them is of a game it does not know). Every picture is there, and is <see cref="Art"/>. The records are read at
    /// each request, so a test may change them between requests.
    /// </summary>
    public void AnswerSteamGridDb(
        IReadOnlyDictionary<string, (long Id, string Name)[]> searches, IReadOnlyDictionary<string, Sgdb.Picture[]> pictures)
    {
        const string api = "/api/v2", search = api + "/search/autocomplete/";
        On("www.steamgriddb.com", search, (request, _) => Task.FromResult(Sgdb.Search(searches.GetValueOrDefault(
            Uri.UnescapeDataString(request.RequestUri!.AbsolutePath[search.Length..])) ?? [])));
        Answer list = (request, _) => Task.FromResult(
            pictures.TryGetValue(request.RequestUri!.AbsolutePath[api.Length..], out var known)
                ? Sgdb.Grids(known)
                : Sgdb.NotFound());
        On("www.steamgriddb.com", api + "/grids/", list);
        On("www.steamgriddb.com", api + "/heroes/", list);
        On("cdn2.steamgriddb.com", "/", () => Bytes(Art));
    }

    /// <summary>The picture <see cref="AnswerSteamGridDb"/> has at every address.</summary>
    public static readonly byte[] Art = CoverTests.Png(60, 90, green: 200);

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
    /// Waits for <paramref name="task"/>, moving the clock on by <paramref name="step"/> ms each time the test yields
    /// to the threads doing the work: 50 ms, or more for a task of so many requests that their spacing alone would take
    /// the test too long. Fails the test after 10 s of real time instead of hanging.
    /// </summary>
    public static async Task RunWithClock(this FakeTimeProvider time, Task task, int step = 50)
    {
        var real = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (real.Elapsed > TimeSpan.FromSeconds(10)) Assert.Fail("The task did not end within 10 s of real time.");
            time.Advance(TimeSpan.FromMilliseconds(step));
            await Task.Delay(1);
        }
        await task;
    }

    public static async Task<T> RunWithClock<T>(this FakeTimeProvider time, Task<T> task, int step = 50)
    {
        await time.RunWithClock((Task)task, step);
        return await task;
    }
}
