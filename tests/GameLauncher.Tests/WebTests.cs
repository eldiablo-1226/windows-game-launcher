using System.Net;
using System.Net.Http.Headers;
using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// The requests to the online services, as every source step sends them: where they may go, what they carry, how long
// an answer is waited for, how large it may be, and in what order they go. The network is FakeWeb; the clock is a fake
// one, moved on by RunWithClock where a test waits on it.
public sealed class WebTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeTimeProvider _time = new();
    readonly FakeWeb _web;
    readonly Online _online; // the services on their own, without a library
    readonly List<(OnlineSource, OnlineFailure)> _failures = [];
    readonly Library _library;

    public WebTests()
    {
        _web = new(_time);
        _online = new(_time, _web);
        _library = Library.Open(_dataFolder, time: _time, web: _web);
        _library.OnlineFailed += (source, failure) =>
        {
            lock (_failures) _failures.Add((source, failure));
        };
    }

    public void Dispose()
    {
        _online.Dispose();
        _library.Dispose();
        Directory.Delete(_dataFolder, recursive: true);
    }

    const string Grids = "https://www.steamgriddb.com/api/v2/grids/steam/570";

    // --- Where a request may go.

    [Theory]
    [InlineData("http://www.steamgriddb.com/api/v2/grids/steam/570")]
    [InlineData("https://steamgriddb.com/api/v2/grids/steam/570")]
    [InlineData("https://www.steamgriddb.com.example.org/api/v2/grids/steam/570")]
    [InlineData("https://www.steamgriddb.com:8443/api/v2/grids/steam/570")]
    [InlineData("https://someone@www.steamgriddb.com/api/v2/grids/steam/570")]
    [InlineData("https://api.rawg.io/api/games")] // another service's
    public async Task A_request_that_is_not_HTTPS_on_the_default_port_to_a_host_of_its_service_is_refused_before_it_is_sent(
        string address)
    {
        var answer = await _online.SteamGridDb.SendAsync(() => new(HttpMethod.Get, address), interactive: false);

        Assert.Equal(WebResult.NotSent, answer.Result);
        Assert.Empty(_web.Sent);
        Assert.False(_online.SteamGridDb.HasClient);
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task A_redirection_is_a_failure_and_is_not_followed(HttpStatusCode status)
    {
        _web.On("www.steamgriddb.com", "/api/v2/", () => new(status)
        {
            Headers = { Location = new("https://cdn2.steamgriddb.com/grid/elsewhere.png") },
        });

        var answer = await _online.SteamGridDb.SendAsync(() => new(HttpMethod.Get, Grids), interactive: false);

        Assert.Equal(WebResult.Redirected, answer.Result);
        Assert.Equal((int)status, answer.Status);
        Assert.Single(_web.Sent);
    }

    [Theory]
    [InlineData(true)] // the answer says how long it is
    [InlineData(false)] // it does not, as a chunked answer
    public async Task An_answer_over_16_MB_is_a_failure_and_one_of_16_MB_is_taken(bool saysLength)
    {
        _web.On("www.steamgriddb.com", "/api/v2/over", () => Zeros(WebSource.Cap + 1, saysLength));
        _web.On("www.steamgriddb.com", "/api/v2/full", () => Zeros(WebSource.Cap, saysLength));

        var over = await _time.RunWithClock(_online.SteamGridDb.SendAsync(
            () => new(HttpMethod.Get, "https://www.steamgriddb.com/api/v2/over"), interactive: false));
        var full = await _time.RunWithClock(_online.SteamGridDb.SendAsync(
            () => new(HttpMethod.Get, "https://www.steamgriddb.com/api/v2/full"), interactive: false));

        Assert.Equal(WebResult.TooLarge, over.Result);
        Assert.Null(over.Body);
        Assert.Equal(WebResult.Ok, full.Result);
        Assert.Equal(WebSource.Cap, full.Body!.Length);
    }

    [Theory]
    [InlineData(false, 20)] // an API's answer
    [InlineData(true, 30)] // a picture
    public async Task An_answer_is_waited_for_20_s_and_a_picture_30_s(bool picture, int seconds)
    {
        var held = _web.Hold("cdn2.steamgriddb.com", "/"); // never answered
        var answer = _online.SteamGridDb.SendAsync(
            () => new(HttpMethod.Get, "https://cdn2.steamgriddb.com/grid/a.png"), interactive: false, picture);
        await held.Arrived;

        _time.Advance(TimeSpan.FromSeconds(seconds) - TimeSpan.FromMilliseconds(1));
        await Task.Delay(50);
        Assert.False(answer.IsCompleted);
        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(WebResult.TimedOut, (await answer.WaitAsync(TimeSpan.FromSeconds(10))).Result);
    }

    // --- What an answer keeps.

    [Fact]
    public async Task An_answer_keeps_the_address_it_came_from_without_its_query_where_RAWGs_key_is()
    {
        _web.On("api.rawg.io", "/api/games", FakeWeb.Status(HttpStatusCode.BadRequest));

        var answer = await _online.Rawg.SendAsync(() => Rawg.SearchRequest("made-up-key", "Doom"), interactive: false);
        var notSent = await _online.Rawg.SendAsync(
            () => new(HttpMethod.Get, "https://rawg.io/api/games?key=made-up-key"), interactive: false);

        Assert.Equal("?key=made-up-key&search=Doom&page_size=40", Assert.Single(_web.Sent).Uri.Query);
        Assert.Equal("https://api.rawg.io/api/games", answer.Address!.AbsoluteUri);
        Assert.Equal("400 from api.rawg.io /api/games", answer.ToString());
        Assert.Equal("https://rawg.io/api/games", notSent.Address!.AbsoluteUri);
        Assert.Equal("not sent to https://rawg.io", notSent.ToString());
    }

    [Theory]
    [InlineData(OnlineSource.Rawg, 401, true)]
    [InlineData(OnlineSource.Rawg, 403, false)]
    [InlineData(OnlineSource.Rawg, 400, false)]
    [InlineData(OnlineSource.SteamGridDb, 401, false)]
    [InlineData(OnlineSource.SteamStore, 401, false)]
    public async Task Of_the_answers_that_are_no_200_only_RAWGs_401_is_read(OnlineSource source, int status, bool read)
    {
        var host = FakeWeb.HostsOf(source)[0];
        _web.On(host, "/", () => FakeWeb.Text("why", (HttpStatusCode)status));

        var answer = await _online.Web(source).SendAsync(() => new(HttpMethod.Get, $"https://{host}/"), interactive: false);

        Assert.Equal((WebResult.Status, status), (answer.Result, answer.Status));
        Assert.Equal(read ? "why"u8.ToArray() : null, answer.Body);
    }

    [Fact]
    public async Task RAWGs_401_is_read_up_to_the_cap_and_for_20_s_as_a_200_is()
    {
        _web.On("api.rawg.io", "/over", () => Refusal(new ZeroStream(WebSource.Cap + 1)));
        var stuck = new StuckStream();
        _web.On("api.rawg.io", "/stuck", () => Refusal(stuck));

        var over = await _online.Rawg.SendAsync(() => new(HttpMethod.Get, "https://api.rawg.io/over"), interactive: false);
        var late = _online.Rawg.SendAsync(() => new(HttpMethod.Get, "https://api.rawg.io/stuck"), interactive: false);
        await _time.RunWithClock(stuck.Read);

        // Too long to be one of RAWG's refusals: a 401 that says nothing.
        Assert.Equal((WebResult.Status, 401), (over.Result, over.Status));
        Assert.Null(over.Body);
        Assert.False(late.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal(WebResult.TimedOut, (await late.WaitAsync(TimeSpan.FromSeconds(10))).Result);

        static HttpResponseMessage Refusal(Stream body) =>
            new(HttpStatusCode.Unauthorized) { Content = new StreamContent(body) };
    }

    // --- What a request carries.

    [Fact]
    public async Task Requests_carry_no_User_Agent_and_no_cookie_and_no_header_but_their_services_credentials()
    {
        _library.SetKey(OnlineKey.SteamGridDb, "made-up-key");
        _library.SetKey(OnlineKey.Rawg, "made-up-key");
        // Every answer sets a cookie, as the Steam store's do: none is sent back.
        foreach (var host in Enum.GetValues<OnlineSource>().SelectMany(FakeWeb.HostsOf))
            _web.On(host, "/", () => WithCookie(FakeWeb.Json(new { success = true, data = Array.Empty<object>() })));

        await _library.CheckKeyAsync(OnlineSource.SteamGridDb);
        await _library.CheckKeyAsync(OnlineSource.Rawg);
        await _time.RunWithClock(Task.WhenAll(
            _library.AskAsync(OnlineSource.Rawg, key => Rawg.SearchRequest(key, "Doom"), interactive: false),
            _library.AskAsync(OnlineSource.Rawg, key => Rawg.GameRequest(key, 2454), interactive: true),
            _library.AskAsync(OnlineSource.SteamGridDb, key => SteamGridDb.Request(key, "/grids/steam/570"),
                interactive: false),
            _library.AskAsync(OnlineSource.SteamGridDb, _ => new(HttpMethod.Get, "https://cdn2.steamgriddb.com/grid/a.png"),
                interactive: false, picture: true),
            _library.AskAsync(OnlineSource.SteamStore, _ => SteamStore.Request("620", "english"), interactive: true)));

        Assert.Equal(7, _web.Sent.Count);
        // RAWG's key is in its address; a picture and the Steam store need none.
        Assert.All(_web.Sent, sent =>
            Assert.Equal(sent.Uri.Host == "www.steamgriddb.com" ? ["Authorization"] : [], sent.Headers.Keys));
    }

    [Fact]
    public void The_network_is_reached_through_a_handler_that_follows_no_redirection_and_keeps_no_cookie()
    {
        using var handler = WebSource.NetworkHandler();

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
    }

    // --- 429.

    [Fact]
    public async Task A_429_is_waited_out_for_as_long_as_its_Retry_After_asks_but_never_more_than_10_s()
    {
        _library.SetKey(OnlineKey.SteamGridDb, "made-up-key");
        var tries = 0;
        _web.On("www.steamgriddb.com", "/api/v2/", () => ++tries == 1 ? TooManyRequests(TimeSpan.FromSeconds(60)) : FakeWeb.Sgdb.Grids());

        var answer = await _time.RunWithClock(AskSteamGridDb());

        Assert.Equal(WebResult.Ok, answer.Result);
        Assert.Equal(2, _web.Sent.Count);
        Assert.InRange(_web.Sent[1].At - _web.Sent[0].At, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(11));
        Assert.Empty(_failures);
    }

    [Fact]
    public async Task Without_Retry_After_a_429_is_waited_out_1_s_then_2_s_and_the_third_stops_the_source_as_rate_limited_once()
    {
        _library.SetKey(OnlineKey.SteamGridDb, "made-up-key");
        _web.On("www.steamgriddb.com", "/api/v2/", () => TooManyRequests(null));

        var answer = await _time.RunWithClock(AskSteamGridDb());

        Assert.Equal(WebResult.RateLimited, answer.Result);
        var at = _web.Sent.Select(sent => sent.At).ToList();
        Assert.Equal(3, at.Count);
        Assert.InRange(at[1] - at[0], TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1.5));
        Assert.InRange(at[2] - at[1], TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2.5));
        Assert.Equal([(OnlineSource.SteamGridDb, OnlineFailure.RateLimited)], _failures);
        Assert.Contains(
            "Online: SteamGridDB stopped for this run: it asked for fewer requests (429 from www.steamgriddb.com " +
            "/api/v2/grids/steam/570).", Log());
        // Stopped: nothing more is sent this run, and the player is told once.
        Assert.Equal(WebResult.NotSent, (await AskSteamGridDb()).Result);
        Assert.Equal(3, _web.Sent.Count);
        Assert.Single(_failures);
        Assert.Equal(0, _library.CountPending(OnlineSource.SteamGridDb));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
    }

    // --- Order and pace.

    [Fact]
    public async Task A_request_the_player_waits_for_goes_before_the_passs_next_one()
    {
        _web.On("www.steamgriddb.com", "/api/v2/", () => FakeWeb.Sgdb.Grids());
        var held = _web.Hold("www.steamgriddb.com", "/api/v2/grids/steam/1");
        var running = Send("/grids/steam/1", interactive: false);
        await held.Arrived;

        var passNext = Send("/grids/steam/2", interactive: false);
        var player = Send("/heroes/steam/3", interactive: true);
        held.Release(FakeWeb.Sgdb.Grids());
        await _time.RunWithClock(Task.WhenAll(running, passNext, player));

        Assert.Equal(
            ["/api/v2/grids/steam/1", "/api/v2/heroes/steam/3", "/api/v2/grids/steam/2"],
            _web.Sent.Select(sent => sent.Uri.AbsolutePath));

        Task<WebAnswer> Send(string path, bool interactive) => _online.SteamGridDb.SendAsync(
            () => new(HttpMethod.Get, "https://www.steamgriddb.com/api/v2" + path), interactive);
    }

    [Theory]
    [InlineData(OnlineSource.Rawg, 250)]
    [InlineData(OnlineSource.SteamGridDb, 250)]
    [InlineData(OnlineSource.SteamStore, 1500)]
    public async Task Requests_to_a_service_go_one_at_a_time_and_start_at_least_its_spacing_apart(
        OnlineSource source, int spacing)
    {
        var host = FakeWeb.HostsOf(source)[^1];
        var (inFlight, most) = (0, 0);
        _web.On(host, "/", async (_, _) =>
        {
            most = Math.Max(most, Interlocked.Increment(ref inFlight));
            await Task.Delay(5);
            Interlocked.Decrement(ref inFlight);
            return FakeWeb.Json(new { });
        });

        await _time.RunWithClock(Task.WhenAll(Enumerable.Range(0, 4).Select(each =>
            _online.Web(source).SendAsync(() => new(HttpMethod.Get, $"https://{host}/{each}"), interactive: each % 2 == 0))));

        var starts = _web.Sent.Select(sent => sent.At).ToList();
        Assert.Equal(4, starts.Count);
        // Less one step of the clock (RunWithClock), which may fall between the start of a request and its coming here.
        Assert.All(starts.Zip(starts.Skip(1)), pair => Assert.True(pair.Second - pair.First >= TimeSpan.FromMilliseconds(spacing - 50)));
        Assert.Equal(1, most);
    }

    // --- Lazy clients (S10).

    [Fact]
    public async Task A_run_without_keys_makes_no_client_and_sends_nothing()
    {
        _library.AddManualGame(@"C:\Games\Hollow\hollow.exe", "Hollow");

        _library.StartOnlineSources();
        await _library.Online.Pass;
        await _library.CheckKeyAsync(OnlineSource.SteamGridDb);
        await _library.CheckKeyAsync(OnlineSource.Rawg);
        Assert.Equal(WebResult.NotSent, (await AskSteamGridDb()).Result);
        Assert.Equal(WebResult.NotSent, (await _library.AskAsync(
            OnlineSource.Rawg, key => Rawg.SearchRequest(key, "Hollow"), interactive: false)).Result);

        Assert.All(Enum.GetValues<OnlineSource>(), source =>
        {
            Assert.False(_library.Online.Web(source).HasClient);
            Assert.Equal(0, _library.CountPending(source));
        });
        Assert.Empty(_web.Sent);
    }

    [Fact]
    public async Task A_services_first_request_makes_its_client_and_no_other()
    {
        _library.SetKey(OnlineKey.SteamGridDb, "made-up-key");
        _web.On("www.steamgriddb.com", "/api/v2/", () => FakeWeb.Sgdb.Heroes());

        await _library.CheckKeyAsync(OnlineSource.SteamGridDb);

        Assert.True(_library.Online.SteamGridDb.HasClient);
        Assert.False(_library.Online.Rawg.HasClient);
        Assert.False(_library.Online.SteamStore.HasClient);
    }

    Task<WebAnswer> AskSteamGridDb() => _library.AskAsync(
        OnlineSource.SteamGridDb, key => SteamGridDb.Request(key, "/grids/steam/570"), interactive: false);

    static HttpResponseMessage TooManyRequests(TimeSpan? retryAfter) => new(HttpStatusCode.TooManyRequests)
    {
        Headers = { RetryAfter = retryAfter is { } wait ? new RetryConditionHeaderValue(wait) : null },
    };

    static HttpResponseMessage WithCookie(HttpResponseMessage answer)
    {
        answer.Headers.Add("Set-Cookie", "sessionid=made-up; Path=/; Secure");
        return answer;
    }

    // A 200 with a body of zeros.
    internal static HttpResponseMessage Zeros(long length, bool saysLength)
    {
        var content = new StreamContent(new ZeroStream(length));
        content.Headers.ContentLength = saysLength ? length : null;
        return new(HttpStatusCode.OK) { Content = content };
    }

    // A body that does not go on: the first read of it waits until the request is given up.
    sealed class StuckStream() : ZeroStream(1)
    {
        readonly TaskCompletionSource _read = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public new Task Read => _read.Task;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            _read.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return 0;
        }
    }

    // Zeros, as many as asked for, made as they are read; its length is not known beforehand.
    class ZeroStream(long length) : Stream
    {
        long _left = length;

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = (int)Math.Min(count, _left);
            Array.Clear(buffer, offset, read);
            _left -= read;
            return read;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // The log so far. The library may be writing a line at this very moment.
    string Log() => string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(file =>
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }));
}
