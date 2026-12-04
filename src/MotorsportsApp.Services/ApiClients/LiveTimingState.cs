using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.ApiClients;

// Rollup of provider observations. Historical replay retains the full event timeline separately.
internal sealed class LiveTimingState
{
    private readonly Dictionary<int, Position> positions = [];
    private readonly Dictionary<int, Interval> intervals = [];
    private readonly Dictionary<int, Lap> started = [];
    private readonly Dictionary<int, Lap> completed = [];
    private Driver[] drivers = [];
    private ILookup<int, Stint> stints = Enumerable.Empty<Stint>().ToLookup(stint => stint.DriverNumber);
    private ControlMessage[] control = [];
    private Weather? weather;
    private DateTimeOffset? lastTiming;

    public void SetDrivers(Driver[] rows)
    {
        if (rows.Length > 0)
            drivers = rows.DistinctBy(item => item.DriverNumber).ToArray();
    }

    public void ApplyPositions(Position[] rows) =>
        Apply(rows, positions, item => item.DriverNumber, item => item.Date, item => item.Date);

    public void ApplyIntervals(Interval[] rows) =>
        Apply(rows, intervals, item => item.DriverNumber, item => item.Date, item => item.Date);

    public void ApplyLaps(Lap[] rows)
    {
        // A provider response can revise the same lap when its duration becomes available.
        var withStart = rows.Where(lap => lap.DateStart.HasValue).ToArray();
        Apply(withStart, started, item => item.DriverNumber, item => item.DateStart!.Value, item => item.DateStart!.Value);
        Apply(withStart.Where(lap => lap.LapDuration is > 0), completed, item => item.DriverNumber,
            item => item.DateStart!.Value, item => item.DateStart!.Value);
    }

    public void ApplyControl(ControlMessage[] rows) =>
        control = control.Concat(rows).Distinct().OrderByDescending(row => row.Date).Take(30).ToArray();

    public void ApplyWeather(Weather[] rows)
    {
        if (rows.MaxBy(item => item.Date) is { } latest && (weather is null || latest.Date >= weather.Date))
            weather = latest;
    }

    public void SetStints(Stint[] rows)
    {
        if (rows.Length > 0)
            stints = rows.OrderByDescending(item => item.LapStart).ToLookup(item => item.DriverNumber);
    }

    public LiveFeedUpdate Snapshot(DateTimeOffset now, DateTimeOffset? responseAt)
    {
        var cars = drivers.ToDictionary(driver => driver.DriverNumber);
        var numbers = cars.Keys.Union(positions.Keys).Union(intervals.Keys).Union(started.Keys);
        var timing = numbers.Select(number =>
        {
            var driver = cars.GetValueOrDefault(number) ?? new Driver(number, null, null, null, null);
            var lap = started.GetValueOrDefault(number)?.LapNumber;
            var stint = lap is { } active
                ? stints[number].FirstOrDefault(item => item.LapStart <= active && (item.LapEnd is null || item.LapEnd >= active))
                : null;
            int? age = stint?.TyreAgeAtStart is { } initial ? lap - stint.LapStart + initial : null;
            var gap = intervals.GetValueOrDefault(number);
            return new TimingRow(driver, positions.GetValueOrDefault(number)?.Rank, gap?.GapToLeader,
                gap?.ToAhead, completed.GetValueOrDefault(number), stint?.Compound, age, false);
        }).OrderBy(row => row.Position ?? int.MaxValue).ThenBy(row => row.Driver.DriverNumber).ToArray();
        var frame = new ReplayFrame(timing, weather, control);
        if (lastTiming is not { } latest)
            return new(frame, LiveFeedState.Awaiting, "Waiting for timestamped timing from OpenF1.", null, responseAt);
        return now - latest > TimeSpan.FromSeconds(60)
            ? new(frame, LiveFeedState.Delayed, "No new timing timestamp for over one minute.", latest, responseAt)
            : new(frame, LiveFeedState.Receiving, "Receiving OpenF1 timing.", latest, responseAt);
    }

    private void Apply<T>(IEnumerable<T> rows, Dictionary<int, T> target, Func<T, int> number,
        Func<T, DateTimeOffset> order, Func<T, DateTimeOffset> observedAt)
    {
        foreach (var row in rows)
        {
            var id = number(row);
            if (target.TryGetValue(id, out var previous) && order(previous) > order(row))
                continue;
            target[id] = row;
            var at = observedAt(row);
            if (lastTiming is null || at > lastTiming)
                lastTiming = at;
        }
    }
}
