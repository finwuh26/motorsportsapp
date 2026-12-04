using System.Net;
using System.Text;
using MotorsportsApp.Data;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Tests;

public sealed class LiveProviderTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 5, 17, 13, 0, 0, TimeSpan.Zero);
    private const string Token = "example-fixture-access";
    private readonly string path = Path.Combine(Path.GetTempPath(), "workbench-live-" + Guid.NewGuid().ToString("N"));
    private readonly AdvancingClock clock = new(Now);

    [Fact]
    public async Task DiscoveryFiltersWindowAndKeepsAuthenticationOutOfArchiveRequests()
    {
        var handler = new FixtureHandler(request =>
        {
            if (request.Headers.Authorization is null)
                return Payload("[]");
            CheckAuthorization(request);
            Assert.Contains("date_start%3C=", request.RequestUri!.Query);
            Assert.Contains("date_end%3E=", request.RequestUri.Query);
            return Payload("""
                [
                 {"session_key":8,"session_name":"Qualifying","circuit_short_name":"Test Circuit","date_start":"2026-05-17T13:05:00Z","date_end":"2026-05-17T14:00:00Z"},
                 {"session_key":9,"session_name":"Race","circuit_short_name":"Test Circuit","date_start":"2026-05-17T12:30:00Z","date_end":"2026-05-17T13:30:00Z"},
                 {"session_key":10,"session_name":"Sprint","circuit_short_name":"Test Circuit","date_start":"2026-05-17T11:00:00Z","date_end":"2026-05-17T12:29:00Z"},
                 {"session_key":11,"session_name":"Race","circuit_short_name":"Test Circuit","date_start":"2026-05-17T13:10:00Z","date_end":"2026-05-17T14:00:00Z","is_cancelled":true}
                ]
                """);
        });
        using var client = new HttpClient(handler);
        var transport = new ProviderTransport(client, new LocalStorage(path), clock);
        var live = new OpenF1Live(transport, clock);
        var sessions = await live.DiscoverAsync(Token, default);
        Assert.Equal(new[] { 9, 8 }, sessions.Select(session => session.SessionKey));
        Assert.False(Directory.Exists(path)); // Authenticated responses bypass the archive cache.
        await new OpenF1Archive(transport, clock).SessionsAsync(2026, default);
        Assert.Equal(2, handler.Calls);
        Assert.Null(client.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task FeedUsesRealProviderObservationsAndDoesNotFillMissingSignals()
    {
        var handler = new FixtureHandler(request =>
        {
            CheckAuthorization(request);
            Assert.Contains("session_key=99", request.RequestUri!.Query);
            return Payload(request.RequestUri.AbsolutePath switch
            {
                "/v1/drivers" => """[{"driver_number":4,"name_acronym":"NOR","team_name":"McLaren"},{"driver_number":1,"name_acronym":"VER"}]""",
                "/v1/position" => """[{"driver_number":4,"date":"2026-05-17T12:59:55Z","position":1},{"driver_number":4,"date":"2026-05-17T12:59:45Z","position":2}]""",
                "/v1/intervals" => """[{"driver_number":1,"date":"2026-05-17T12:59:56Z","gap_to_leader":"+1 LAP","interval":1.2}]""",
                "/v1/laps" => """[{"driver_number":4,"lap_number":9,"date_start":"2026-05-17T12:59:59Z"},{"driver_number":4,"lap_number":8,"date_start":"2026-05-17T12:58:30Z","lap_duration":89,"duration_sector_1":30}]""",
                "/v1/race_control" => """[{"date":"2026-05-17T12:59:56Z","flag":"GREEN","message":"GREEN FLAG"}]""",
                "/v1/weather" => """[{"date":"2026-05-17T12:59:50Z","air_temperature":21.5,"track_temperature":32,"rainfall":0}]""",
                "/v1/stints" => """[{"driver_number":4,"stint_number":1,"lap_start":1,"compound":"MEDIUM","tyre_age_at_start":0}]""",
                _ => throw new InvalidOperationException("Unexpected feed.")
            });
        });
        using var client = new HttpClient(handler);
        var live = new OpenF1Live(new ProviderTransport(client, new LocalStorage(path), clock), clock);
        using var cancellation = new CancellationTokenSource();
        await using var feed = live.FollowAsync(Session(), Token, cancellation.Token).GetAsyncEnumerator();
        for (var i = 0; i < 7; i++)
            Assert.True(await feed.MoveNextAsync());
        var last = feed.Current;
        Assert.Equal(LiveFeedState.Receiving, last.State);
        Assert.Equal(Now.AddSeconds(-1), last.LastTimingAt);
        Assert.Equal(1, last.Frame.Rows[0].Position);
        Assert.Equal(8, last.Frame.Rows[0].LastLap?.LapNumber);
        Assert.Equal("30.000", last.Frame.Rows[0].S1);
        Assert.Equal("MEDIUM", last.Frame.Rows[0].Compound);
        Assert.Equal(8, last.Frame.Rows[0].TyreAge);
        Assert.Null(last.Frame.Rows[1].Position);
        Assert.Equal("+1 LAP", last.Frame.Rows[1].Gap);
        Assert.Equal("+1.200", last.Frame.Rows[1].Interval);
        Assert.Equal(21.5, last.Frame.Weather?.AirTemperature);
        Assert.Single(last.Frame.Messages);
        Assert.False(Directory.Exists(path));

        clock.Advance(TimeSpan.FromSeconds(75));
        Assert.True(await feed.MoveNextAsync());
        Assert.Equal(LiveFeedState.Delayed, feed.Current.State);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await feed.MoveNextAsync().AsTask());
    }

    [Fact]
    public async Task ClosedLiveWindowDoesNotStartNetworkRequests()
    {
        var handler = new FixtureHandler(_ => throw new InvalidOperationException("Unexpected request."));
        using var client = new HttpClient(handler);
        var live = new OpenF1Live(new ProviderTransport(client, new LocalStorage(path), clock), clock);
        var ended = Session() with { DateStart = Now.AddHours(-2), DateEnd = Now.AddHours(-1) };
        await using var feed = live.FollowAsync(ended, Token, default).GetAsyncEnumerator();
        Assert.True(await feed.MoveNextAsync());
        Assert.Equal(LiveFeedState.Ended, feed.Current.State);
        Assert.False(await feed.MoveNextAsync());
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task RateLimitsPauseLiveRequestsAndShowRetrying()
    {
        var handler = new FixtureHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(60)) }
        });
        using var client = new HttpClient(handler);
        var live = new OpenF1Live(new ProviderTransport(client, new LocalStorage(path), clock), clock);
        await using var feed = live.FollowAsync(Session(), Token, default).GetAsyncEnumerator();
        Assert.True(await feed.MoveNextAsync());
        Assert.Equal(LiveFeedState.Retrying, feed.Current.State);
        Assert.True(await feed.MoveNextAsync());
        Assert.Equal(LiveFeedState.Retrying, feed.Current.State);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "fresh access token")]
    [InlineData(HttpStatusCode.Forbidden, "does not have access")]
    public async Task AccessFailuresDoNotRevealToken(HttpStatusCode code, string message)
    {
        using var client = new HttpClient(new FixtureHandler(_ => new HttpResponseMessage(code)));
        var live = new OpenF1Live(new ProviderTransport(client, new LocalStorage(path), clock), clock);
        var failure = await Assert.ThrowsAsync<LiveAccessException>(() => live.DiscoverAsync(Token, default));
        Assert.Contains(message, failure.Message);
        Assert.DoesNotContain(Token, failure.Message);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task ViewModelDisconnectClearsTheTokenAndCancelsAnInFlightDiscovery()
    {
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new WaitingHandler(requested);
        using var client = new HttpClient(handler);
        var live = new OpenF1Live(new ProviderTransport(client, new LocalStorage(path), clock), clock);
        using var model = new MotorsportsApp.Core.ViewModels.LiveWorkspaceViewModel(live);
        var discover = model.SetTokenAsync(Token);
        await requested.Task.WaitAsync(TimeSpan.FromSeconds(5));
        model.StopCommand.Execute(null);
        await discover.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Disconnected", model.Connection);
        Assert.False(model.CanRefresh);
        Assert.False(model.CanStart);
        Assert.False(model.IsBusy);
    }

    private static SessionInfo Session() => new(99, "Race", "Race", "Test Circuit", null, 2026, Now.AddHours(-1), Now.AddHours(1));

    private static void CheckAuthorization(HttpRequestMessage request)
    {
        Assert.Equal($"Bearer {Token}", request.Headers.Authorization?.ToString());
        Assert.Equal("api.openf1.org", request.RequestUri!.Host);
        Assert.Equal("https", request.RequestUri.Scheme);
        Assert.DoesNotContain(Token, request.RequestUri.AbsoluteUri);
    }

    private static HttpResponseMessage Payload(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    public void Dispose()
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
    }

    private sealed class FixtureHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(reply(request));
        }
    }

    private sealed class WaitingHandler(TaskCompletionSource requested) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requested.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return Payload("[]");
        }
    }

    private sealed class AdvancingClock(DateTimeOffset start) : TimeProvider
    {
        private long offset;

        public void Advance(TimeSpan by) => Interlocked.Add(ref offset, by.Ticks);
        public override DateTimeOffset GetUtcNow() => start.AddTicks(Interlocked.Read(ref offset));

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Advance(dueTime);
            return TimeProvider.System.CreateTimer(callback, state, TimeSpan.FromMilliseconds(5), Timeout.InfiniteTimeSpan);
        }
    }
}
