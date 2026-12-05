using System.Globalization;
using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public enum RaceEventKind { PositionExchange, RankChange, PitStop, RaceControl }

public sealed record RaceEvent(DateTimeOffset At, double Seconds, RaceEventKind Kind, string Detail,
    int? Driver = null, int? OtherDriver = null, double? BeforeGap = null, double? AfterGap = null)
{
    public double? GapChange => AfterGap - BeforeGap;
    public string Clock => TimeSpan.FromSeconds(Seconds).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
    public string Category => Kind switch
    {
        RaceEventKind.PositionExchange => "Position exchange",
        RaceEventKind.RankChange => "Rank change",
        RaceEventKind.PitStop => "Pit stop",
        _ => "Race control"
    };
}

public static class RaceTimeline
{
    public static RaceEvent[] Build(SessionData data)
    {
        var events = new List<RaceEvent>();
        var session = data.Session;
        var drivers = data.Drivers.ToDictionary(driver => driver.DriverNumber);
        bool InSession(DateTimeOffset at) => at >= session.DateStart && at <= session.DateEnd;
        string Name(int number) => drivers.GetValueOrDefault(number)?.NameAcronym is { Length: > 0 } code
            ? $"#{number} {code}" : $"#{number}";
        void Add(DateTimeOffset at, RaceEventKind kind, string detail, int? driver = null, int? other = null) =>
            events.Add(new(at, (at - session.DateStart).TotalSeconds, kind, detail, driver, other));

        var exchanges = data.PositionExchanges.Where(item => InSession(item.Date)
            && drivers.ContainsKey(item.OvertakingDriverNumber) && drivers.ContainsKey(item.OvertakenDriverNumber)).Distinct().ToArray();
        if (exchanges.Length > 0)
        {
            var intervals = data.Intervals.ToLookup(item => item.DriverNumber);
            var positions = data.Positions.ToLookup(item => item.DriverNumber);
            var histories = drivers.Keys.ToDictionary(number => number,
                number => new ReportedGapHistory(intervals[number], positions[number]));
            foreach (var change in exchanges)
            {
                var first = change.OvertakingDriverNumber;
                var second = change.OvertakenDriverNumber;
                var before = change.Date.AddSeconds(-15);
                var after = change.Date.AddSeconds(15);
                var a = histories[first];
                var b = histories[second];
                events.Add(new(change.Date, (change.Date - session.DateStart).TotalSeconds, RaceEventKind.PositionExchange,
                    $"{Name(first)} gained P{change.Position} from {Name(second)}", first, second,
                    InSession(before) ? ReportedGapHistory.DifferenceAt(a, b, before, session.DateStart.AddTicks(-1)) : null,
                    InSession(after) ? ReportedGapHistory.DifferenceAt(a, b, after, change.Date) : null));
            }
        }

        if (exchanges.Length == 0 && string.Equals(session.SessionType, "Race", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var history in data.Positions.Where(item => InSession(item.Date) && drivers.ContainsKey(item.DriverNumber))
                         .GroupBy(item => item.DriverNumber))
            {
                int? previous = null;
                foreach (var batch in history.OrderBy(item => item.Date).GroupBy(item => item.Date))
                {
                    var rank = batch.First().Rank;
                    if (batch.Any(item => item.Rank != rank))
                    {
                        previous = null;
                        continue;
                    }
                    if (previous is { } oldRank && rank != oldRank)
                        Add(batch.Key, RaceEventKind.RankChange, $"{Name(history.Key)} P{oldRank} → P{rank}", history.Key);
                    previous = rank;
                }
            }
        }

        foreach (var pit in data.PitStops.Where(item => InSession(item.Date)).DistinctBy(item => (item.DriverNumber, item.LapNumber, item.Date)))
        {
            var duration = pit.RecordedLaneDuration is { } seconds ? $" · {seconds:0.0} s in pit lane" : "";
            Add(pit.Date, RaceEventKind.PitStop, $"{Name(pit.DriverNumber)} · Lap {pit.LapNumber}{duration}", pit.DriverNumber);
        }
        foreach (var message in data.Messages.Where(item => InSession(item.Date) && !string.IsNullOrWhiteSpace(item.Message))
                     .DistinctBy(item => (item.Date, item.Message)))
            Add(message.Date, RaceEventKind.RaceControl, message.Message!);

        return events.OrderBy(item => item.At).ThenBy(item => item.Kind).ThenBy(item => item.Driver).ToArray();
    }
}
