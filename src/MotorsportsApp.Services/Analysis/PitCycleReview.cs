using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public sealed record PitCycle(PitStop A, PitStop B, DateTimeOffset Before, DateTimeOffset After,
    double? GapBefore, double? GapAfter, string[] Messages)
{
    public double? Change => GapAfter - GapBefore;
    public string Context => Messages.Length == 0
        ? "No race-control messages recorded in this window."
        : string.Join(Environment.NewLine, Messages);
    public string Summary => Change.HasValue ? $"Race-control messages: {Messages.Length}"
        : $"Incomplete timing coverage · Race-control messages: {Messages.Length}";
}

public static class PitCycleReview
{
    private const int MatchLaps = 3;

    public static PitCycle[] Compare(SessionData session, Driver? a, Driver? b)
    {
        if (a is null || b is null || a.DriverNumber == b.DriverNumber ||
            !string.Equals(session.Session.SessionType, "Race", StringComparison.OrdinalIgnoreCase))
            return [];

        var stopsA = Stops(session, a.DriverNumber);
        var stopsB = Stops(session, b.DriverNumber);
        if (stopsA.Length == 0 || stopsB.Length == 0)
            return [];

        ReportedGapHistory Timing(int number) => new(
            session.Intervals.Where(item => item.DriverNumber == number),
            session.Positions.Where(item => item.DriverNumber == number));
        var timingA = Timing(a.DriverNumber);
        var timingB = Timing(b.DriverNumber);
        var result = new List<PitCycle>();
        foreach (var first in stopsA)
        {
            var candidates = stopsB.Where(stop => Nearby(first, stop)).Take(2).ToArray();
            if (candidates.Length != 1)
                continue;
            var second = candidates[0];
            if (stopsA.Count(stop => Nearby(stop, second)) != 1)
                continue;

            var buffer = Math.Max(Buffer(first), Buffer(second));
            var before = Earlier(first.Date, second.Date).AddSeconds(-buffer);
            var after = Later(first.Date, second.Date).AddSeconds(buffer);
            if (before < session.Session.DateStart || after > session.Session.DateEnd ||
                stopsA.Concat(stopsB).Any(stop => stop != first && stop != second && stop.Date >= before && stop.Date <= after))
                continue;

            var messages = session.Messages.Where(message => message.Date >= before && message.Date <= after
                    && !string.IsNullOrWhiteSpace(message.Message))
                .OrderBy(message => message.Date)
                .Select(message => $"{message.Date.UtcDateTime:HH:mm:ss} UTC  {message.Message}").ToArray();
            result.Add(new(first, second, before, after,
                ReportedGapHistory.DifferenceAt(timingA, timingB, before),
                ReportedGapHistory.DifferenceAt(timingA, timingB, after), messages));
        }
        return result.ToArray();
    }

    private static PitStop[] Stops(SessionData session, int driver) => session.PitStops
        .Where(stop => stop.DriverNumber == driver && stop.LapNumber > 0 &&
            stop.Date >= session.Session.DateStart && stop.Date <= session.Session.DateEnd)
        .GroupBy(stop => (stop.LapNumber, stop.Date)).Select(group => group.Last())
        .OrderBy(stop => stop.Date).ToArray();

    private static bool Nearby(PitStop a, PitStop b) => Math.Abs((long)a.LapNumber - b.LapNumber) <= MatchLaps;
    private static double Buffer(PitStop stop) => stop.RecordedLaneDuration is > 0 and <= 300 and var lane
        ? Math.Max(30, lane + 10) : 30;

    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a <= b ? a : b;
    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a >= b ? a : b;
}
