using System.Globalization;

namespace MotorsportsApp.Models.Domain;

public record TimingRow(Driver Driver, int? Position, string? Gap, string? Interval, Lap? LastLap,
    string? Compound, int? TyreAge, bool Favourite)
{
    public string Rank => Position?.ToString("00", CultureInfo.InvariantCulture) ?? "—";
    public string Last => FormatSector(LastLap?.LapDuration);
    public string S1 => FormatSector(LastLap?.Sector1);
    public string S2 => FormatSector(LastLap?.Sector2);
    public string S3 => FormatSector(LastLap?.Sector3);
    private static string FormatSector(double? value) => value?.ToString("0.000", CultureInfo.InvariantCulture) ?? "—";
}

public record ReplayFrame(TimingRow[] Rows, Weather? Weather, ControlMessage[] Messages);

public sealed class Replay
{
    private readonly SessionData data;
    private readonly DriverHistory[] drivers;
    private readonly Weather[] weather;
    private readonly ControlMessage[] messages;

    public Replay(SessionData data)
    {
        this.data = data;
        var positions = data.Positions.ToLookup(item => item.DriverNumber);
        var gaps = data.Intervals.ToLookup(item => item.DriverNumber);
        var laps = data.Laps.ToLookup(item => item.DriverNumber);
        var stints = data.Stints.ToLookup(item => item.DriverNumber);
        drivers = data.Drivers.Select(driver => new DriverHistory(driver,
            positions[driver.DriverNumber].OrderBy(item => item.Date).ToArray(),
            gaps[driver.DriverNumber].OrderBy(item => item.Date).ToArray(),
            laps[driver.DriverNumber].Where(item => item.DateStart.HasValue).OrderBy(item => item.DateStart).ToArray(),
            laps[driver.DriverNumber].Where(item => item.LapDuration is > 0 && item.CompletedAt.HasValue)
                .OrderBy(item => item.CompletedAt).ToArray(),
            stints[driver.DriverNumber].OrderByDescending(item => item.LapStart).ToArray())).ToArray();
        weather = data.Weather.OrderBy(item => item.Date).ToArray();
        messages = data.Messages.OrderBy(item => item.Date).ToArray();
    }

    public ReplayFrame At(DateTimeOffset time, IReadOnlySet<string> favouriteDrivers, IReadOnlySet<string> favouriteTeams)
    {
        var rows = new TimingRow[drivers.Length];
        for (var i = 0; i < drivers.Length; i++)
        {
            var history = drivers[i];
            var rank = Latest(history.Positions, time, item => item.Date)?.Rank;
            var gap = Latest(history.Gaps, time, item => item.Date);
            var lastLap = Latest(history.Completed, time, item => item.CompletedAt!.Value);
            var activeLap = Latest(history.Laps, time, item => item.DateStart!.Value)?.LapNumber;
            var stint = activeLap is { } lap
                ? history.Stints.FirstOrDefault(item => item.LapStart <= lap && (item.LapEnd is null || item.LapEnd >= lap))
                : null;
            int? age = stint?.TyreAgeAtStart is { } initialAge ? activeLap - stint.LapStart + initialAge : null;
            var driver = history.Driver;
            rows[i] = new TimingRow(driver, rank, gap?.GapToLeader, gap?.ToAhead, lastLap, stint?.Compound,
                age, favouriteDrivers.Contains(driver.NameAcronym ?? "") || favouriteTeams.Contains(driver.TeamName ?? ""));
        }
        Array.Sort(rows, (left, right) =>
        {
            var rankOrder = (left.Position ?? int.MaxValue).CompareTo(right.Position ?? int.MaxValue);
            return rankOrder != 0 ? rankOrder : left.Driver.DriverNumber.CompareTo(right.Driver.DriverNumber);
        });
        var end = UpperBound(messages, time, item => item.Date);
        var recent = messages[Math.Max(0, end - 30)..end];
        Array.Reverse(recent);
        return new ReplayFrame(rows, Latest(weather, time, item => item.Date), recent);
    }

    public double Duration => (data.Session.DateEnd - data.Session.DateStart).TotalSeconds;

    private static T? Latest<T>(T[] items, DateTimeOffset time, Func<T, DateTimeOffset> date) where T : class
    {
        var end = UpperBound(items, time, date);
        return end == 0 ? null : items[end - 1];
    }

    private static int UpperBound<T>(T[] items, DateTimeOffset time, Func<T, DateTimeOffset> date)
    {
        var start = 0;
        var end = items.Length;
        while (start < end)
        {
            var middle = start + (end - start) / 2;
            if (date(items[middle]) <= time)
                start = middle + 1;
            else
                end = middle;
        }
        return start;
    }

    private record DriverHistory(Driver Driver, Position[] Positions, Interval[] Gaps, Lap[] Laps, Lap[] Completed, Stint[] Stints);
}
