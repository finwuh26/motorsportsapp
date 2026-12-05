using System.Text;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;

namespace MotorsportsApp.Tests;

public sealed class RaceTimelineTests
{
    [Fact]
    public void UsesPublishedExchangesWithoutDisguisingIndividualRankChanges()
    {
        var demo = DemoSession.Create();
        var timeline = RaceTimeline.Build(demo);
        Assert.Contains(timeline, item => item.Kind == RaceEventKind.PositionExchange);
        Assert.DoesNotContain(timeline, item => item.Kind == RaceEventKind.RankChange);
        Assert.Contains(timeline, item => item.Kind == RaceEventKind.PitStop);
        Assert.Contains(timeline, item => item.Kind == RaceEventKind.RaceControl);
        Assert.Equal(timeline.OrderBy(item => item.At), timeline);
        var legacy = RaceTimeline.Build(demo with { PositionExchanges = [] });
        Assert.Contains(legacy, item => item.Kind == RaceEventKind.RankChange && item.OtherDriver is null);
        Assert.DoesNotContain(legacy, item => item.Kind == RaceEventKind.PositionExchange);
    }

    [Fact]
    public void DropsAmbiguousSameTimeRanksAndDuplicatesAndStaysInsideReplay()
    {
        var demo = DemoSession.Create();
        var start = demo.Session.DateStart;
        var driver = demo.Drivers[0].DriverNumber;
        var ranks = new Position[]
        {
            new(driver, start.AddSeconds(3), 4), new(driver, start, 4),
            new(driver, start.AddSeconds(1), 3), new(driver, start.AddSeconds(1), 2),
            new(driver, start.AddSeconds(2), 5), new(driver, start.AddSeconds(3), 4)
        };
        var signal = new ControlMessage(start, "Flag", "GREEN", "GREEN FLAG");
        var data = demo with
        {
            Positions = ranks, PositionExchanges = [], PitStops = [],
            Messages = [signal, signal, signal with { Date = start.AddMilliseconds(-1) }]
        };
        var events = RaceTimeline.Build(data);
        Assert.Equal(2, events.Length);
        Assert.Equal(3, events[1].Seconds);
        Assert.Contains("P5 → P4", events[1].Detail);
    }

    [Fact]
    public void MeasuresFreshGapsOnEachSideOfTheExchange()
    {
        var demo = DemoSession.Create();
        var start = demo.Session.DateStart;
        var exchange = new PositionExchange(0, start.AddSeconds(100), 17, 21, 1);
        var data = demo with
        {
            PositionExchanges = [exchange], PitStops = [], Messages = [],
            Positions = [new(21, start, 1), new(17, start.AddSeconds(100), 1)],
            Intervals = [new(17, start.AddSeconds(84), "2.4", null), new(21, start.AddSeconds(85), null, null),
                new(17, start.AddSeconds(114), null, null), new(21, start.AddSeconds(112), "1.3", null)]
        };
        var item = Assert.Single(RaceTimeline.Build(data));
        Assert.Equal((-2.4, 1.3, 3.7), (item.BeforeGap, item.AfterGap, item.GapChange));
        var settledTooEarly = data.Intervals[3] with { Date = exchange.Date };
        var missing = Assert.Single(RaceTimeline.Build(data with
        {
            Intervals = [.. data.Intervals[..3], settledTooEarly]
        }));
        Assert.Equal(-2.4, missing.BeforeGap);
        Assert.Null(missing.AfterGap);
        Assert.Null(missing.GapChange);
    }

    [Fact]
    public void CsvKeepsSessionProvenanceAndNeutralizesMessageFormulas()
    {
        var demo = DemoSession.Create();
        var at = demo.Session.DateStart;
        var csv = Encoding.UTF8.GetString(Export.RaceTimelineCsv(demo,
            [new(at, 0, RaceEventKind.RaceControl, "=ABC()")]));
        Assert.Contains("OFFLINE DEMO · SIMULATED", csv);
        Assert.Contains(",2026-01-01T13:00:00.0000000Z,0,", csv);
        Assert.Contains("\"'=ABC()\"", csv);
    }
}
