using System.Text;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;

namespace MotorsportsApp.Tests;

public sealed class LapAnalysisTests
{
    [Fact]
    public void AlignmentMatchesSectorAndFinishTimesAndReportsDeltaDirection()
    {
        var session = DemoSession.Create();
        var first = Synthetic(session.Drivers[0], 20, 20, 20);
        var second = Synthetic(session.Drivers[1], 19.5, 21.5, 21);
        var outcome = LapComparisonBuilder.Compare(first, second, session);
        var aligned = Assert.IsType<LapComparison>(outcome.Comparison);
        Assert.Equal(0, aligned.Points[0].Delta);
        Assert.Equal(-.5, aligned.At(aligned.SectorProgress[0]).Delta, 7);
        Assert.Equal(1, aligned.At(aligned.SectorProgress[1]).Delta, 7);
        Assert.Equal(2, aligned.Points[^1].Delta, 7);
        Assert.Equal(.465, aligned.AxisA.ProgressAt(aligned.AxisA.ElapsedAt(.465)), 9);
        Assert.True(aligned.Points.Zip(aligned.Points.Skip(1)).All(pair =>
            pair.First.Progress < pair.Second.Progress && pair.First.SecondsA < pair.Second.SecondsA));
    }

    [Fact]
    public void AlignmentRejectsGapsMissingSectorsAndPitLapsRatherThanFillingThem()
    {
        var session = DemoSession.Create();
        var trace = Synthetic(session.Drivers[0], 20, 20, 20);
        var other = Synthetic(session.Drivers[1], 20, 20, 20);
        var gap = other with
        {
            Samples = other.Samples.Where(sample => (sample.Date - other.Lap.DateStart!.Value).TotalSeconds is < 12 or > 19).ToArray()
        };
        Assert.Contains("sparse", LapComparisonBuilder.Compare(trace, gap, session).Note);
        Assert.Null(LapComparisonBuilder.Compare(trace, other with { Lap = other.Lap with { Sector1 = null } }, session).Comparison);
        Assert.Null(LapComparisonBuilder.Compare(trace, other with { Lap = other.Lap with { IsPitOutLap = true } }, session).Comparison);
        var movingAtDifferentSpeed = other with { Samples = other.Samples.Select(item => item with { Speed = 265 }).ToArray() };
        Assert.Null(LapComparisonBuilder.Compare(trace, movingAtDifferentSpeed, session).Comparison);
    }

    [Fact]
    public void PaceFilterPreservesOriginalLapNumbersAndRecordedTyres()
    {
        var session = DemoSession.Create();
        var driver = session.Drivers[0];
        var all = RacePace.Build(session, driver, excludePitAndOpening: false);
        var filtered = RacePace.Build(session, driver, excludePitAndOpening: true);
        Assert.Equal(12, all.Points.Length);
        Assert.Equal(9, filtered.Points.Length);
        Assert.Equal(new[] { 2, 3, 4, 7, 8, 9, 10, 11, 12 }, filtered.Points.Select(point => point.Lap));
        Assert.Equal("HARD", filtered.Points.Single(point => point.Lap == 7).Compound);
        Assert.True(all.Points.Single(point => point.Lap == 5).PitLane);
        var lapTimes = filtered.Points.Select(point => point.Seconds).Order().ToArray();
        Assert.Equal(lapTimes[4], filtered.Median);
        Assert.Equal(lapTimes[0], filtered.Best);
        Assert.Contains("OFFLINE DEMO · SIMULATED", Encoding.UTF8.GetString(Export.PaceCsv(session, [filtered])));
    }

    [Fact]
    public void DeltaCsvUsesExplicitMethodAndSimulatedProvenance()
    {
        var session = DemoSession.Create();
        var first = Synthetic(session.Drivers[0], 20, 20, 20);
        var second = Synthetic(session.Drivers[1], 20, 20, 21);
        var delta = Assert.IsType<LapComparison>(LapComparisonBuilder.Compare(first, second, session).Comparison);
        var csv = Encoding.UTF8.GetString(Export.DeltaCsv(session, delta));
        Assert.Contains("estimated_lap_percent", csv);
        Assert.Contains("speed_integrated_sector_aligned_v1", csv);
        Assert.Contains("OFFLINE DEMO · SIMULATED", csv);
        Assert.EndsWith(",100,60,61,1\r\n", csv);
    }

    private static LapTrace Synthetic(Driver driver, double s1, double s2, double s3)
    {
        var start = new DateTimeOffset(2026, 1, 1, 13, 0, 0, TimeSpan.Zero);
        var lap = new Lap(driver.DriverNumber, 11, start, s1 + s2 + s3, s1, s2, s3, false);
        var samples = Enumerable.Range(0, (int)(lap.LapDuration!.Value * 4) + 1)
            .Select(index => new CarSample(start.AddSeconds(index / 4d), 180, null, null, null, null, null)).ToArray();
        return new LapTrace(driver, lap, samples, []);
    }
}
