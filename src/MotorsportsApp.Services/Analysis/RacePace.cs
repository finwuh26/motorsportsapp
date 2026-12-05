using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public record PacePoint(int Lap, double Seconds, string? Compound, bool PitLane, bool OpeningLap);

public sealed record PaceSeries(Driver? Driver, PacePoint[] Points, double? Median, double? Best)
{
    public string Summary => Median is { } median && Best is { } best
        ? $"{Driver?.NameAcronym}   {Points.Length} laps   Median {median:0.000}s   Best {best:0.000}s"
        : $"{Driver?.NameAcronym ?? "Driver"}   No laps match this filter";
}

public static class RacePace
{
    public static PaceSeries Build(SessionData session, Driver? driver, bool excludePitAndOpening)
    {
        if (driver is null)
            return new PaceSeries(null, [], null, null);
        var number = driver.DriverNumber;
        var stops = session.PitStops.Where(stop => stop.DriverNumber == number)
            .Select(stop => stop.LapNumber).ToHashSet();
        var stints = session.Stints.Where(stint => stint.DriverNumber == number)
            .OrderByDescending(stint => stint.LapStart).ToArray();
        var points = session.Laps.Where(lap => lap.DriverNumber == number && lap.LapDuration is > 0 and <= 900)
            .GroupBy(lap => lap.LapNumber).Select(group => group.OrderByDescending(lap => lap.DateStart).First())
            .Select(lap => new PacePoint(lap.LapNumber, lap.LapDuration!.Value,
                stints.FirstOrDefault(stint => stint.LapStart <= lap.LapNumber
                    && (stint.LapEnd is null || stint.LapEnd >= lap.LapNumber))?.Compound,
                lap.IsPitOutLap || stops.Contains(lap.LapNumber), LapComparisonBuilder.IsRaceStart(lap, session)))
            .Where(point => !excludePitAndOpening || (!point.PitLane && !point.OpeningLap))
            .OrderBy(point => point.Lap).ToArray();
        if (points.Length == 0)
            return new PaceSeries(driver, points, null, null);
        var sorted = points.Select(point => point.Seconds).Order().ToArray();
        return new PaceSeries(driver, points, (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2, sorted[0]);
    }
}
