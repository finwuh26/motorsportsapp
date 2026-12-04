using System.Net;
using System.Text;
using MotorsportsApp.Data;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Tests;

public sealed class ProviderTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private readonly TestClock clock = new(new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task ArchiveUsesV1SnakeCaseAndCompletedOnly()
    {
        var handler = new Handler(request =>
        {
            Assert.Equal("https://api.openf1.org/v1/sessions?year=2026", request.RequestUri!.AbsoluteUri);
            return Json("""
                [
                  {"session_key":1,"session_name":"Race","session_type":"Race","year":2026,"date_start":"2026-04-02T10:00:00Z","date_end":"2026-04-02T12:00:00Z","circuit_short_name":"Circuit"},
                  {"session_key":2,"session_name":"Race","session_type":"Race","year":2026,"date_start":"2026-04-30T21:00:00Z","date_end":"2026-04-30T23:44:00Z","circuit_short_name":"Circuit"},
                  {"session_key":3,"session_name":"Race","session_type":"Race","year":2026,"date_start":"2026-04-03T10:00:00Z","date_end":"2026-04-03T12:00:00Z","circuit_short_name":"Circuit","is_cancelled":true}
                ]
                """);
        });
        using var client = new HttpClient(handler);
        var archive = new OpenF1Archive(new ProviderTransport(client, new LocalStorage(folder), clock), clock);
        var found = await archive.SessionsAsync(2026, default);
        Assert.Equal(1, Assert.Single(found.Value).SessionKey);
        var second = await archive.SessionsAsync(2026, default);
        Assert.True(second.IsCached);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ArchivesParseMixedIntervalTypesAndMissingOptionalFeeds()
    {
        const string root = "https://api.openf1.org/v1/";
        var storage = new LocalStorage(folder);
        var fixtures = new Dictionary<string, string>
        {
            ["drivers"] = """[{"driver_number":55,"full_name":"Test Driver","name_acronym":"TST","team_name":"Test Team"}]""",
            ["laps"] = """[{"driver_number":55,"lap_number":1,"date_start":"2026-04-02T10:00:00Z","lap_duration":90,"duration_sector_1":30,"segments_sector_1":[2048,null,2049]}]""",
            ["position"] = """[{"driver_number":55,"date":"2026-04-02T10:00:00Z","position":1}]""",
            ["intervals"] = """[{"driver_number":55,"date":"2026-04-02T10:00:00Z","gap_to_leader":"+1 LAP","interval":1.25}]""",
            ["weather"] = "[]",
            ["race_control"] = "[]",
            ["stints"] = "[]",
            ["pit"] = """[{"driver_number":55,"date":"2026-04-02T10:00:00Z","lap_number":1,"lane_duration":23.1}]"""
        };
        foreach (var (topic, json) in fixtures)
            await storage.PutAsync(root + topic + "?session_key=19000", Encoding.UTF8.GetBytes(json), clock.GetUtcNow(), default);
        using var client = new HttpClient(new Handler(_ => throw new InvalidOperationException("Cache miss")));
        var archive = new OpenF1Archive(new ProviderTransport(client, storage, clock), clock);
        var result = await archive.SessionAsync(new(19000, "Race", "Race", "Circuit", null, 2026,
            new DateTimeOffset(2026, 4, 2, 10, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 4, 2, 12, 0, 0, TimeSpan.Zero)), default);
        var interval = Assert.Single(result.Data.Intervals);
        Assert.Equal("+1 LAP", interval.GapToLeader);
        Assert.Equal("+1.250", interval.ToAhead);
        Assert.Equal(1, Assert.Single(result.Data.Positions).Rank);
        Assert.Equal(30, Assert.Single(result.Data.Laps).Sector1);
        Assert.Equal(new int?[] { 2048, null, 2049 }, result.Data.Laps[0].SegmentsSector1);
        Assert.Equal(23.1, Assert.Single(result.Data.PitStops).RecordedLaneDuration);
    }

    [Fact]
    public async Task RateLimitServesStaleCacheAndBlocksAdditionalTraffic()
    {
        var storage = new LocalStorage(folder);
        var uri = new Uri("https://api.openf1.org/v1/drivers?session_key=1");
        await storage.PutAsync(uri.AbsoluteUri, [33], clock.GetUtcNow().AddDays(-1), default);
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(75)) }
        });
        using var client = new HttpClient(handler);
        var transport = new ProviderTransport(client, storage, clock);
        var response = await transport.ReadAsync(uri, TimeSpan.FromMinutes(10), bytes => bytes[0], default);
        Assert.True(response.IsStale);
        Assert.Equal(33, response.Value);
        await Assert.ThrowsAsync<ProviderException>(() => transport.ReadAsync(new Uri("https://api.openf1.org/v1/weather"),
            TimeSpan.Zero, bytes => bytes.Length, default));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ProviderOutageFailsQueuedRequestsWithoutAnotherConnection()
    {
        var handler = new Handler(_ => new(HttpStatusCode.ServiceUnavailable));
        using var client = new HttpClient(handler);
        var transport = new ProviderTransport(client, new LocalStorage(folder), clock);
        var first = transport.ReadAsync(new Uri("https://api.openf1.org/v1/laps"),
            TimeSpan.Zero, bytes => bytes.Length, default);
        await Assert.ThrowsAsync<ProviderException>(() => first);
        var second = await Assert.ThrowsAsync<ProviderException>(() => transport.ReadAsync(
            new Uri("https://api.openf1.org/v1/weather"), TimeSpan.Zero, bytes => bytes.Length, default));
        Assert.Contains("temporarily unavailable", second.Message);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task TransportRejectsUnapprovedHostsAndHonorsCancellation()
    {
        var handler = new Handler(_ => throw new InvalidOperationException("Unexpected HTTP request"));
        using var client = new HttpClient(handler);
        var transport = new ProviderTransport(client, new LocalStorage(folder), clock);
        await Assert.ThrowsAsync<ArgumentException>(() => transport.ReadAsync(new Uri("https://example.com/"),
            TimeSpan.Zero, bytes => bytes.Length, default));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.ReadAsync(new Uri("https://api.openf1.org/v1/laps"),
            TimeSpan.Zero, bytes => bytes.Length, cancelled.Token));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task JolpicaUsesItsOwnSchemaAndPreservesFractionalPoints()
    {
        using var client = new HttpClient(new Handler(request =>
        {
            Assert.Equal("/ergast/f1/1984/driverstandings/", request.RequestUri!.AbsolutePath);
            return Json("""
                {"MRData":{"StandingsTable":{"StandingsLists":[{"DriverStandings":[
                {"position":"1","points":"72.5","wins":"5","Driver":{"givenName":"Niki","familyName":"Lauda"},
                "Constructors":[{"name":"McLaren"}]},
                {"position":"x","points":"0","wins":"0","Driver":{"givenName":"Bad"}}
                ]}]}}}
                """);
        }));
        var jolpica = new JolpicaArchive(new ProviderTransport(client, new LocalStorage(folder), clock));
        var rows = await jolpica.StandingsAsync(1984, false, default);
        var row = Assert.Single(rows.Value);
        Assert.Equal("Niki Lauda", row.Name);
        Assert.Equal(72.5m, row.Points);
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    public void Dispose()
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    private sealed class TestClock(DateTimeOffset time) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => time;
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> handle) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(handle(request));
        }
    }
}
