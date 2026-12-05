using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.ApiClients;

public sealed class OpenF1Archive(ProviderTransport transport, TimeProvider? clock = null)
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private static readonly TimeSpan ArchiveAge = TimeSpan.FromDays(14);
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        MaxDepth = 24,
        Converters = { new IntervalValueConverter() }
    };

    public async Task<ProviderResult<SessionInfo[]>> SessionsAsync(int year, CancellationToken token, bool refresh = false)
    {
        if (year < 2023 || year > clock.GetUtcNow().Year)
            throw new ArgumentOutOfRangeException(nameof(year));
        var latestAllowed = clock.GetUtcNow().AddMinutes(-30);
        var catalog = await Fetch("sessions", FormattableString.Invariant($"year={year}"), refresh ? TimeSpan.Zero : TimeSpan.FromHours(4),
            (SessionInfo item) => item.SessionKey > 0 && item.Year == year && !item.IsCancelled
                && item.DateStart.Year >= 2023 && item.DateEnd <= latestAllowed && item.DateEnd > item.DateStart
                && item.DateEnd - item.DateStart <= TimeSpan.FromHours(8) && IsText(item.SessionName, 100)
                && IsText(item.CircuitShortName, 100), token).ConfigureAwait(false);
        var weekends = catalog.Value.Where(item => item.MeetingKey is > 0).ToLookup(item => item.MeetingKey);
        return catalog with { Value = catalog.Value.Select(item =>
        {
            if (item.MeetingKey is not > 0)
                return item;
            var qualifying = weekends[item.MeetingKey]
                .Where(other => other.DateStart < item.DateStart && QualifiesFor(item.SessionName, other.SessionName))
                .MaxBy(other => other.DateStart);
            return item with { GridSessionKey = qualifying?.SessionKey };
        }).ToArray() };
    }

    private static bool QualifiesFor(string? race, string? other) => race switch
    {
        "Race" => other == "Qualifying",
        "Sprint" => other is "Sprint Shootout" or "Sprint Qualifying",
        _ => false
    };

    public async Task<(SessionData Data, string Status)> SessionAsync(SessionInfo session, CancellationToken token)
    {
        if (session.SessionKey <= 0 || session.IsCancelled || session.DateEnd > clock.GetUtcNow().AddMinutes(-30))
            throw new ProviderException("Choose a completed OpenF1 session.");
        var query = FormattableString.Invariant($"session_key={session.SessionKey}");
        var freshness = clock.GetUtcNow() - session.DateEnd < TimeSpan.FromDays(2) ? TimeSpan.FromHours(2) : ArchiveAge;
        bool ValidDriver(int number) => number is >= 1 and <= 999;
        bool ValidTime(DateTimeOffset time) =>
            time >= session.DateStart.AddHours(-3) && time <= session.DateEnd.AddHours(4);

        var drivers = Fetch("drivers", query, freshness, (Driver item) => ValidDriver(item.DriverNumber)
            && IsText(item.NameAcronym, 8) && IsText(item.FullName, 100) && IsText(item.TeamName, 100), token);
        var laps = Fetch("laps", query, freshness, (Lap item) => ValidDriver(item.DriverNumber)
            && item.LapNumber is >= 1 and <= 600 && (item.DateStart is null || ValidTime(item.DateStart.Value))
            && InRange(item.LapDuration, 0, 14400) && InRange(item.Sector1, 0, 14400)
            && InRange(item.Sector2, 0, 14400) && InRange(item.Sector3, 0, 14400), token);
        var positions = Optional(Fetch("position", query, freshness, (Position item) => ValidDriver(item.DriverNumber)
            && ValidTime(item.Date) && item.Rank is >= 1 and <= 100, token));
        var weather = Optional(Fetch("weather", query, freshness, (Weather item) => ValidTime(item.Date)
            && InRange(item.AirTemperature, -60, 90) && InRange(item.TrackTemperature, -60, 120)
            && InRange(item.Humidity, 0, 100) && InRange(item.WindSpeed, 0, 150)
            && item.Rainfall is null or 0 or 1, token));
        var control = Optional(Fetch("race_control", query, freshness, (ControlMessage item) =>
            ValidTime(item.Date) && IsText(item.Message, 1000) && OptionalText(item.Category, 100)
            && OptionalText(item.Flag, 100), token));
        var stints = Optional(Fetch("stints", query, freshness, (Stint item) => ValidDriver(item.DriverNumber)
            && item.LapStart is >= 1 and <= 600 && (item.LapEnd is null || item.LapEnd >= item.LapStart)
            && item.TyreAgeAtStart is null or (>= 0 and <= 600) && OptionalText(item.Compound, 30), token));
        var pits = Optional(Fetch("pit", query, freshness, (PitStop item) => ValidDriver(item.DriverNumber)
            && ValidTime(item.Date) && item.LapNumber is >= 1 and <= 600
            && InRange(item.PitDuration, 0, 3600) && InRange(item.StopDuration, 0, 3600)
            && InRange(item.LaneDuration, 0, 3600), token));
        var isRace = string.Equals(session.SessionType, "Race", StringComparison.OrdinalIgnoreCase);
        var resultAge = clock.GetUtcNow() - session.DateEnd < TimeSpan.FromDays(2)
            ? TimeSpan.FromMinutes(10) : TimeSpan.FromHours(12);
        var results = Optional(Fetch("session_result", query, resultAge, (ResultRow item) => ValidDriver(item.DriverNumber)
            && item.Position is null or (>= 1 and <= 100) && item.NumberOfLaps is null or (>= 0 and <= 600)
            && InRange(item.Points, 0, 100), token));
        var grid = isRace
            ? Optional(LoadGridAsync(session, freshness, token))
            : Task.FromResult<ProviderResult<GridSlot[]>?>(new([]));
        var intervals = isRace
            ? Optional(Fetch("intervals", query, freshness, (Interval item) =>
                ValidDriver(item.DriverNumber) && ValidTime(item.Date), token))
            : Task.FromResult<ProviderResult<Interval[]>?>(new([]));

        var exchanges = isRace
            ? Optional(Fetch("overtakes", query, freshness, (PositionExchange item) =>
                item.SessionKey == session.SessionKey && ValidTime(item.Date) &&
                ValidDriver(item.OvertakingDriverNumber) && ValidDriver(item.OvertakenDriverNumber) &&
                item.OvertakingDriverNumber != item.OvertakenDriverNumber && item.Position is >= 1 and <= 100, token))
            : Task.FromResult<ProviderResult<PositionExchange[]>?>(new([]));

        await Task.WhenAll(drivers, laps, positions, weather, control, stints, pits, intervals, results, grid, exchanges).ConfigureAwait(false);
        if (drivers.Result.Value.Length == 0)
            throw new ProviderException("OpenF1 has no driver roster for this session.");
        var metadata = new[]
        {
            Status(drivers.Result, "drivers"), Status(laps.Result, "laps"), Status(positions.Result, "positions"),
            Status(weather.Result, "weather"), Status(control.Result, "race control"), Status(stints.Result, "stints"),
            Status(pits.Result, "pit stops"), Status(intervals.Result, "intervals"),
            Status(results.Result, "classification"), Status(grid.Result, "starting grid"), Status(exchanges.Result, "position exchanges")
        };
        var notices = metadata.OfType<string>().ToArray();
        var end = new[]
        {
            session.DateEnd,
            laps.Result.Value.Select(item => item.CompletedAt ?? item.DateStart ?? session.DateEnd).DefaultIfEmpty(session.DateEnd).Max(),
            (positions.Result?.Value ?? []).Select(item => item.Date).DefaultIfEmpty(session.DateEnd).Max(),
            (control.Result?.Value ?? []).Select(item => item.Date).DefaultIfEmpty(session.DateEnd).Max()
        }.Max();
        // Scheduled end may differ from the recorded finish. Bound the replay even if a feed has a bad timestamp.
        var replayEnd = end < session.DateEnd.AddHours(1) ? end : session.DateEnd.AddHours(1);
        var replayStart = laps.Result.Value.Where(item => item.DateStart.HasValue).Select(item => item.DateStart!.Value)
            .Where(start => start >= session.DateStart.AddMinutes(-15)).DefaultIfEmpty(session.DateStart).Min();
        if (replayStart > session.DateStart)
            replayStart = session.DateStart;
        return (new SessionData(session with { DateEnd = replayEnd, DateStart = replayStart },
            drivers.Result.Value.DistinctBy(item => item.DriverNumber).ToArray(), positions.Result?.Value ?? [],
            intervals.Result?.Value ?? [], laps.Result.Value, stints.Result?.Value ?? [],
            weather.Result?.Value ?? [], control.Result?.Value ?? [], pits.Result?.Value ?? [])
            {
                Results = results.Result?.Value.DistinctBy(item => item.DriverNumber).Select(MapResult).ToArray() ?? [],
                StartingGrid = grid.Result?.Value.DistinctBy(item => item.DriverNumber).ToArray() ?? [],
                PositionExchanges = exchanges.Result?.Value.Where(item => item.Date >= replayStart && item.Date <= replayEnd)
                    .Distinct().ToArray() ?? []
            },
            notices.Length > 0 ? string.Join(" · ", notices) : "Archive ready");
    }

    public async Task<ProviderResult<LapTrace>> TraceAsync(SessionInfo session, Driver driver, Lap lap,
        bool includeRoute, CancellationToken token)
    {
        if (session.SessionKey <= 0 || driver.DriverNumber <= 0 || lap.DriverNumber != driver.DriverNumber
            || lap.DateStart is not { } start || lap.LapDuration is not (> 0 and <= 900))
            throw new ProviderException("Choose a timed lap with a usable start and duration.");
        var end = start.AddSeconds(lap.LapDuration.Value);
        var query = FormattableString.Invariant($"session_key={session.SessionKey}&driver_number={driver.DriverNumber}")
            + "&date%3E=" + DateQuery(start) + "&date%3C=" + DateQuery(end);
        var car = Fetch("car_data", query, ArchiveAge, (CarSample item) => item.Date >= start && item.Date <= end
            && InRange(item.Speed, 0, 500) && InRange(item.Throttle, 0, 105) && InRange(item.Brake, 0, 100)
            && item.NGear is null or (>= 0 and <= 9) && item.Rpm is null or (>= 0 and <= 30000)
            && item.Drs is null or (>= 0 and <= 99), token);
        var route = includeRoute
            ? Optional(Fetch("location", query, ArchiveAge, (Location item) => item.Date >= start && item.Date <= end
                && double.IsFinite(item.X) && Math.Abs(item.X) < 1_000_000
                && double.IsFinite(item.Y) && Math.Abs(item.Y) < 1_000_000, token))
            : Task.FromResult<ProviderResult<Location[]>?>(null);
        await Task.WhenAll(car, route).ConfigureAwait(false);
        return new(new LapTrace(driver, lap, car.Result.Value.OrderBy(item => item.Date).ToArray(),
            (route.Result?.Value ?? []).OrderBy(item => item.Date).ToArray()),
            car.Result.IsCached && (!includeRoute || route.Result?.IsCached == true),
            car.Result.IsStale || route.Result?.IsStale == true);
    }

    private async Task<ProviderResult<GridSlot[]>> LoadGridAsync(SessionInfo session, TimeSpan freshness,
        CancellationToken token)
    {
        var byMeeting = session.MeetingKey is > 0;
        var query = byMeeting ? FormattableString.Invariant($"meeting_key={session.MeetingKey}")
            : FormattableString.Invariant($"session_key={session.SessionKey}");
        var response = await Fetch("starting_grid", query, freshness, (GridRow item) =>
            item.DriverNumber is >= 1 and <= 999 && item.Position is null or (>= 1 and <= 100), token)
            .ConfigureAwait(false);
        var rows = response.Value;
        if (byMeeting)
        {
            // Grids can be attached to qualifying. A sprint weekend can contain both grids.
            var race = rows.Where(item => item.SessionKey == session.SessionKey).ToArray();
            rows = race.Length > 0 ? race : rows.Where(item => item.SessionKey == session.GridSessionKey).ToArray();
        }
        return new(rows.Select(item => new GridSlot(item.DriverNumber, item.Position)).ToArray(),
            response.IsCached, response.IsStale);
    }

    private sealed record GridRow(int DriverNumber, int? Position, int SessionKey);

    private static SessionResult MapResult(ResultRow row)
    {
        var gap = row.GapToLeader;
        return new SessionResult(row.DriverNumber, row.Position, row.NumberOfLaps, row.Points, FormatGap(gap),
            row.Dnf, row.Dns, row.Dsq)
        {
            QualifyingGaps = gap.ValueKind == JsonValueKind.Array && gap.GetArrayLength() <= 3
                ? gap.EnumerateArray().Select(FormatGap).ToArray() : null
        };
    }

    private static string? FormatGap(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetDouble(out var seconds) && double.IsFinite(seconds) =>
            seconds.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture),
        JsonValueKind.String when IsText(value.GetString(), 30) => value.GetString(),
        _ => null
    };

    private sealed record ResultRow(int DriverNumber, int? Position, int? NumberOfLaps, double? Points,
        JsonElement GapToLeader, bool? Dnf, bool? Dns, bool? Dsq);

    private Task<ProviderResult<T[]>> Fetch<T>(string endpoint, string query, TimeSpan age, Func<T, bool> valid,
        CancellationToken token) where T : class =>
        transport.ReadAsync(new Uri($"https://api.openf1.org/v1/{endpoint}?{query}"), age, bytes =>
        {
            var rows = JsonSerializer.Deserialize<T[]>(bytes, Json) ?? throw new JsonException();
            return rows.Where(item => item is not null && valid(item)).ToArray();
        }, token);

    internal static string DateQuery(DateTimeOffset value) =>
        Uri.EscapeDataString(value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
    private static string? Status<T>(ProviderResult<T>? value, string name) =>
        value is null ? $"{name} unavailable" : value.IsStale ? $"{name} from older cache" : null;
    private static async Task<ProviderResult<T>?> Optional<T>(Task<ProviderResult<T>> request)
    {
        try { return await request.ConfigureAwait(false); }
        catch (ProviderException) { return null; }
    }
    internal static bool InRange(double? value, double min, double max) =>
        value is null || (double.IsFinite(value.Value) && value >= min && value <= max);
    internal static bool IsText(string? text, int max) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= max && !text.Any(char.IsControl);
    internal static bool OptionalText(string? text, int max) => text is null || IsText(text, max) || text == "";

    private sealed class IntervalValueConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetDouble(out var value) && double.IsFinite(value))
                return value.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture);
            if (reader.TokenType == JsonTokenType.String)
            {
                var valueText = reader.GetString();
                return OptionalText(valueText, 1000) ? valueText : null;
            }
            throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value);
    }
}
