using System.Text;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;

namespace MotorsportsApp.Tests;

public sealed class PitCycleTests
{
    private static readonly DateTimeOffset Start = new(2025, 7, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Driver A = new(1, "AAA", null, null, null);
    private static readonly Driver B = new(2, "BBB", null, null, null);
    private static readonly SessionData Race = new(
        new(400, "Race", "Race", null, null, 2025, Start, Start.AddMinutes(15)),
        [A, B], [new(1, Start, 1), new(2, At(320), 1)],
        [new(1, At(168), null, null), new(2, At(168), "4.2", null),
         new(1, At(328), "1.7", null), new(2, At(328), null, null)],
        [], [], [], [new(At(225), "Flag", "YELLOW", "YELLOW FLAG")],
        [new(1, 10, At(200), 20, 2), new(2, 11, At(300), 18, 2)]);

    [Fact]
    public void MeasuresSignedHeadToHeadSwingAndRetainsRaceControl()
    {
        var cycle = Assert.Single(PitCycleReview.Compare(Race, A, B));
        Assert.Equal((At(170), At(330)), (cycle.Before, cycle.After));
        Assert.Equal((4.2, -1.7, -5.9), (cycle.GapBefore, cycle.GapAfter, cycle.Change));
        Assert.Contains("YELLOW FLAG", Assert.Single(cycle.Messages));
        var reverse = Assert.Single(PitCycleReview.Compare(Race, B, A));
        Assert.Equal(5.9, reverse.Change);
        var csv = Encoding.UTF8.GetString(Export.PitCyclesCsv(Race, [cycle]));
        Assert.Contains("OPENF1 · HISTORICAL", csv);
        Assert.Contains("2025-07-01T12:05:30.0000000Z", csv);
        Assert.Contains(",4.2,-1.7,-5.9,", csv);
    }

    [Theory]
    [InlineData("+1 LAP", 168)]
    [InlineData("4.2", 150)]
    [InlineData("4.2", 161)]
    [InlineData("Infinity", 168)]
    [InlineData("4.2", 171)]
    [InlineData(null, 168)]
    public void RejectsLappedStaleSkewedInvalidFutureAndUnconfirmedSamples(string? gap, int seconds)
    {
        var modified = Race with
        {
            Intervals = Race.Intervals.Select(item => item.DriverNumber == 2 && item.Date == At(168)
                ? item with { Date = At(seconds), GapToLeader = gap } : item).ToArray()
        };
        var cycle = Assert.Single(PitCycleReview.Compare(modified, A, B));
        Assert.Null(cycle.GapBefore);
        Assert.Null(cycle.Change);
        Assert.Equal(-1.7, cycle.GapAfter);
    }

    [Fact]
    public void AvoidsAmbiguousPairsAndNonRaceSessions()
    {
        var ambiguous = Race with { PitStops = [.. Race.PitStops, new(2, 12, At(340), null, null)] };
        Assert.Empty(PitCycleReview.Compare(ambiguous, A, B));
        var tooFar = Race with { PitStops = [Race.PitStops[0], Race.PitStops[1] with { LapNumber = 14 }] };
        Assert.Empty(PitCycleReview.Compare(tooFar, A, B));
        Assert.Empty(PitCycleReview.Compare(Race, A, A));
        Assert.Empty(PitCycleReview.Compare(Race with { Session = Race.Session with { SessionType = "Practice" } }, A, B));
    }

    [Fact]
    public void EnlargesTheWindowForLongPitVisitsWithoutCrossingSessionBounds()
    {
        var modified = Race with { PitStops = [Race.PitStops[0] with { LaneDuration = 44 }, Race.PitStops[1]] };
        var cycle = Assert.Single(PitCycleReview.Compare(modified, A, B));
        Assert.Equal((At(146), At(354)), (cycle.Before, cycle.After));
        Assert.Empty(PitCycleReview.Compare(modified with { Session = Race.Session with { DateEnd = At(350) } }, A, B));
    }

    private static DateTimeOffset At(int seconds) => Start.AddSeconds(seconds);
}
