using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MotorsportsApp.Data;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;

namespace MotorsportsApp.Tests;

public sealed class SavedReviewsTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "workbench-reviews-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SavedReviewSurvivesReopeningAndKeepsReplayState()
    {
        var demo = DemoSession.Create();
        var trace = DemoSession.Trace(demo.Drivers[0], demo.Laps.First(lap => lap.DriverNumber == demo.Drivers[0].DriverNumber));
        var review = new SavedReview(demo, 218.75, trace, null, [new(123.75, "Race control")]);
        var first = new SavedReviews(new LocalStorage(folder));
        await first.SaveAsync(review, default);

        var second = new SavedReviews(new LocalStorage(folder));
        var metadata = Assert.Single(await second.ListAsync(default));
        Assert.Equal(0, metadata.Key);
        Assert.Equal("Simulated demo", metadata.Source);
        var saved = await second.OpenAsync(metadata.Key, default);
        Assert.True(saved.Data.IsSample);
        Assert.Equal(review.Cursor, saved.Cursor);
        Assert.Equal(trace.Samples.Length, saved.TraceA!.Samples.Length);
        Assert.Equal(trace.Route.Length, saved.TraceA.Route.Length);
        Assert.Equal(review.Bookmarks[0], Assert.Single(saved.Bookmarks));
        Assert.Equal(demo.Results.Length, saved.Data.Results.Length);
        Assert.Equal(demo.PositionExchanges, saved.Data.PositionExchanges);
        Assert.True(await second.RemoveAsync(metadata.Key, default));
        Assert.Empty(await first.ListAsync(default));
    }

    [Fact]
    public async Task OpensAnOfflineCopyCreatedBeforeTheExchangeFeedWasAdded()
    {
        var demo = DemoSession.Create();
        var review = JsonSerializer.SerializeToNode(new SavedReview(demo, 0, null, null, []))!;
        Assert.True(review["Data"]!.AsObject().Remove("PositionExchanges"));
        var envelope = new JsonObject { ["Version"] = 1, ["Review"] = review };
        using var destination = new MemoryStream();
        using (var compression = new BrotliStream(destination, CompressionLevel.Fastest, leaveOpen: true))
            JsonSerializer.Serialize(compression, envelope);
        var storage = new LocalStorage(folder);
        Assert.True(await storage.StoreSavedAsync(0, "Legacy", demo.Session.DateStart,
            demo.Session.DateEnd, destination.ToArray(), default));
        var saved = await new SavedReviews(storage).OpenAsync(0, default);
        Assert.Empty(saved.Data.PositionExchanges);
        Assert.Contains(RaceTimeline.Build(saved.Data), item => item.Kind == RaceEventKind.RankChange);
    }

    [Fact]
    public async Task CapacityNeverEvictsAnExplicitSaveAndAllowsUpdatingItsSlot()
    {
        var storage = new LocalStorage(folder);
        var date = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        for (var key = 1; key <= LocalStorage.SavedSessionLimit; key++)
            Assert.True(await storage.StoreSavedAsync(key, $"Race {key}", date, date, [1], default));

        Assert.False(await storage.StoreSavedAsync(999, "Extra", date, date, [2], default));
        Assert.True(await storage.StoreSavedAsync(1, "Updated", date, date, [3], default));
        var list = await storage.ListSavedAsync(default);
        Assert.Equal(LocalStorage.SavedSessionLimit, list.Length);
        Assert.Equal("Updated", list.Single(entry => entry.Key == 1).Title);
        Assert.Equal(new byte[] { 3 }, await storage.ReadSavedAsync(1, default));
        Assert.Null(await storage.ReadSavedAsync(999, default));
    }

    [Fact]
    public async Task SavedCopiesUseSeparateStoragePolicyFromApiResponses()
    {
        var storage = new LocalStorage(folder);
        var demo = DemoSession.Create();
        var reviews = new SavedReviews(storage);
        await reviews.SaveAsync(new SavedReview(demo, 0, null, null, []), default);
        for (var i = 0; i <= 240; i++)
            await storage.PutAsync($"cache-{i:D3}", [1], demo.Session.DateStart.AddSeconds(i), default);

        Assert.Null(await storage.GetAsync("cache-000", default));
        Assert.Equal(0, (await reviews.OpenAsync(0, default)).Cursor);
        Assert.True(await reviews.RemoveAsync(0, default));
        Assert.NotNull(await storage.GetAsync("cache-240", default));
    }

    [Fact]
    public async Task RejectsDamagedPayloadAndInvalidReplayOffset()
    {
        var demo = DemoSession.Create();
        var storage = new LocalStorage(folder);
        var reviews = new SavedReviews(storage);
        await storage.StoreSavedAsync(0, "Damaged", demo.Session.DateStart, demo.Session.DateEnd, [1, 2, 3], default);
        await Assert.ThrowsAsync<ReviewStorageException>(() => reviews.OpenAsync(0, default));
        await Assert.ThrowsAsync<ReviewStorageException>(() =>
            reviews.SaveAsync(new SavedReview(demo, -1, null, null, []), default));
    }

    [Fact]
    public void NavigationOrdersRecordedCuesAndStepsPastTheCurrentLap()
    {
        var demo = DemoSession.Create();
        var laps = ReplayNavigation.Laps(demo, demo.Drivers[0].DriverNumber);
        var events = ReplayNavigation.Events(demo);
        Assert.NotEmpty(events);
        Assert.Equal(12, laps.Length);
        Assert.True(laps[1].Seconds > laps[0].Seconds);
        Assert.Equal(laps[2].Seconds, ReplayNavigation.AdjacentLap(laps, laps[1].Seconds, next: true));
        Assert.Equal(laps[0].Seconds, ReplayNavigation.AdjacentLap(laps, laps[1].Seconds, next: false));
        Assert.Null(ReplayNavigation.AdjacentLap(laps, laps[^1].Seconds, next: true));
    }

    [Fact]
    public void LiveCsvIncludesConnectionAndTimestampsWithoutLabellingItAsHistorical()
    {
        var demo = DemoSession.Create();
        var type = new TimingRow(demo.Drivers[0] with { TeamName = "=RUN()" }, 1, null, null, null, null, null, false);
        var timingAt = new DateTimeOffset(2026, 12, 4, 12, 15, 0, TimeSpan.Zero);
        var csv = Encoding.UTF8.GetString(Export.LiveTimingCsv(new LiveTimingSnapshot(123, timingAt.AddSeconds(6),
            timingAt, timingAt.AddSeconds(2), "Disconnected", [type])));
        Assert.Contains("OPENF1 · LIVE SNAPSHOT", csv);
        Assert.Contains("2026-12-04T12:15:06.0000000Z,2026-12-04T12:15:00.0000000Z,2026-12-04T12:15:02.0000000Z", csv);
        Assert.Contains("\"Disconnected\"", csv);
        Assert.Contains("\"'=RUN()\"", csv);
    }

    public void Dispose()
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }
}
