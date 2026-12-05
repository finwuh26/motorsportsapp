using System.Net;
using MotorsportsApp.Core.ViewModels;
using MotorsportsApp.Data;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Tests;

public sealed class OpenClubTimingTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "workbench-club-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task DirectoryKeepsPublicNonDemoEntriesAndDiscardsInvalidSlugsAndUnlabelledDemos()
    {
        using var client = new HttpClient(new Handler(request =>
        {
            Assert.Equal("https://openlivetiming.com/api/directory?limit=50&includeDemos=false", request.RequestUri!.AbsoluteUri);
            return Json("""
                {"entries":[{"slug":"track-cup","title":"Circuit cup","status":"recent","isDemo":false},
                 {"slug":"demo1","title":"Demo","status":"live","isDemo":true},
                 {"slug":"../private","title":"Invalid","status":"live","isDemo":false},
                 {"slug":"unknown","title":"Missing demo flag","status":"live"}]}
                """);
        }));
        var provider = new OpenClubTiming(new ProviderTransport(client, new LocalStorage(folder)));
        var entry = Assert.Single(await provider.DiscoverAsync(false, default));
        Assert.Equal("track-cup", entry.Slug);
        Assert.False(entry.IsDemo);
    }

    [Fact]
    public async Task LoadsARecentSnapshotOnceAndReadsPublishedTimestampAndPositions()
    {
        var calls = 0;
        using var client = new HttpClient(new Handler(request =>
        {
            calls++;
            Assert.Equal("https://openlivetiming.com/api/instances/fixture-demo/race/fullstate", request.RequestUri!.AbsoluteUri);
            Assert.Empty(request.Headers);
            return Json("""
                {"timestamp":"2026-12-05T08:05:00Z","state":{"session":{"trackName":"Course","runName":"Race 1","flag":2},
                  "drivers":{"44":{"number":"44","position":2,"laps":8,"gap":"+1.2","fullName":"Unneeded"},
                              "7":{"number":"7","position":"1","laps":9,"bestTime":"00:01:02.500"}}}}
                """);
        }));
        using var model = new ClubTimingViewModel(new OpenClubTiming(new ProviderTransport(client, new LocalStorage(folder))));
        model.Selected = new("fixture-demo", "Demo session", "recent", true, null);
        await model.FollowCommand.ExecuteAsync(null);
        Assert.Equal(1, calls);
        Assert.Equal("PROVIDER DEMO · REPLAY", model.Source);
        Assert.Equal("Code 2", model.Snapshot?.Flag);
        Assert.Equal(new[] { "7", "44" }, model.Snapshot!.Drivers.Select(row => row.Number));
        Assert.Contains("08:05:00 UTC", model.Updated);
    }

    [Fact]
    public async Task ARestrictedPageClearsTheSnapshotWithoutRetrying()
    {
        using var client = new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)));
        using var model = new ClubTimingViewModel(new OpenClubTiming(new ProviderTransport(client, new LocalStorage(folder))));
        model.Selected = new("track-cup", "Circuit cup", "live", false, null);
        await model.FollowCommand.ExecuteAsync(null);
        Assert.Null(model.Snapshot);
        Assert.True(model.IsIdle);
        Assert.Contains("restricted", model.Notice);
    }

    private static HttpResponseMessage Json(string value) =>
        new(HttpStatusCode.OK) { Content = new StringContent(value) };

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(send(request));
    }

    public void Dispose()
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }
}
