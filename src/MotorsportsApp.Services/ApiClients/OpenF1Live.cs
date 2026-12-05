using System.Runtime.CompilerServices;
using System.Text.Json;
using MotorsportsApp.Models.Domain;
using static MotorsportsApp.Services.ApiClients.OpenF1Archive;

namespace MotorsportsApp.Services.ApiClients;

public enum LiveFeedState { Awaiting, Receiving, Delayed, Retrying, Ended }

public record LiveFeedUpdate(ReplayFrame Frame, LiveFeedState State, string Detail,
    DateTimeOffset? LastTimingAt = null, DateTimeOffset? LastResponseAt = null);

public sealed class OpenF1Live(ProviderTransport transport, TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(30);

    public static bool IsValidToken(string token) => token is { Length: >= 16 and <= 4096 }
        && token.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.' or '~' or '+' or '/' or '=');

    public async Task<SessionInfo[]> DiscoverAsync(string token, CancellationToken cancellation)
    {
        RequireToken(token);
        var now = clock.GetUtcNow();
        var query = $"date_end%3E={DateQuery(now - Window)}&date_start%3C={DateQuery(now + Window)}";
        var sessions = await ReadAsync("sessions", query, token, (SessionInfo session) =>
            session.SessionKey > 0 && !session.IsCancelled && session.DateStart <= now + Window &&
            session.DateEnd >= now - Window && session.DateEnd > session.DateStart &&
            session.DateEnd - session.DateStart <= TimeSpan.FromHours(8) &&
            IsText(session.SessionName, 100) && IsText(session.CircuitShortName, 100), cancellation).ConfigureAwait(false);
        return sessions.DistinctBy(session => session.SessionKey)
            .OrderBy(session => session.DateStart > now).ThenBy(session => Math.Abs((session.DateStart - now).TotalSeconds)).ToArray();
    }

    public async IAsyncEnumerable<LiveFeedUpdate> FollowAsync(SessionInfo session, string token,
        [EnumeratorCancellation] CancellationToken cancellation)
    {
        RequireToken(token);
        var state = new LiveTimingState();
        var now = clock.GetUtcNow();
        if (session.SessionKey <= 0 || session.IsCancelled || session.DateStart > now + Window ||
            session.DateEnd <= session.DateStart || session.DateEnd - session.DateStart > TimeSpan.FromHours(8))
            throw new ProviderException("Select a session from the current live window.");

        var feeds = CreateSchedule(session, state, token);
        DateTimeOffset? responseAt = null;
        while (clock.GetUtcNow() <= session.DateEnd + Window)
        {
            cancellation.ThrowIfCancellationRequested();
            var next = feeds.MinBy(feed => feed.Due)!;
            var before = clock.GetUtcNow();
            if (next.Due > before)
                await Task.Delay(next.Due - before, clock, cancellation).ConfigureAwait(false);
            if (clock.GetUtcNow() > session.DateEnd + Window)
                break;

            string? failure = null;
            try
            {
                await next.Fetch(next.LastSuccess, cancellation).ConfigureAwait(false);
                next.LastSuccess = responseAt = clock.GetUtcNow();
                next.Due = responseAt.Value + next.Period;
            }
            catch (ProviderException)
            {
                next.Due = clock.GetUtcNow() + next.Period;
                failure = "OpenF1 is unavailable or has limited requests. Retrying with the last received timing shown.";
            }

            now = clock.GetUtcNow();
            var update = state.Snapshot(now, responseAt);
            if (failure is not null)
            {
                yield return update with { State = LiveFeedState.Retrying, Detail = failure };
                await Task.Delay(TimeSpan.FromSeconds(10), clock, cancellation).ConfigureAwait(false);
            }
            else
                yield return update;
        }

        yield return state.Snapshot(clock.GetUtcNow(), responseAt) with
        {
            State = LiveFeedState.Ended,
            Detail = "The provider’s live window has ended. Look for the session in the archive."
        };
    }

    private List<Poll> CreateSchedule(SessionInfo session, LiveTimingState state, string token)
    {
        var key = FormattableString.Invariant($"session_key={session.SessionKey}");
        var sessionFloor = session.DateStart.AddMinutes(-30);
        var race = string.Equals(session.SessionType, "Race", StringComparison.OrdinalIgnoreCase);
        bool ValidDriver(int id) => id is >= 1 and <= 999;
        bool ValidDate(DateTimeOffset at) =>
            at >= sessionFloor && at <= clock.GetUtcNow().AddSeconds(15);

        Poll Schedule<T>(string path, int period, Func<T, bool> valid, Action<T[]> receive,
            Func<DateTimeOffset?, string>? filter = null) where T : class =>
            new(TimeSpan.FromSeconds(period), async (last, cancellation) =>
            {
                var rows = await ReadAsync(path, key + (filter?.Invoke(last) ?? ""), token, valid, cancellation)
                    .ConfigureAwait(false);
                receive(rows);
            });

        var feeds = new List<Poll>
        {
            Schedule<Driver>("drivers", 60, x => ValidDriver(x.DriverNumber) && IsText(x.NameAcronym, 8)
                && OptionalText(x.FullName, 100) && OptionalText(x.TeamName, 100), state.SetDrivers),
            Schedule<Position>("position", 6, x => ValidDriver(x.DriverNumber) && ValidDate(x.Date)
                && x.Rank is >= 1 and <= 100, state.ApplyPositions,
                last => DateFilter("date", last?.AddMinutes(-2) ?? sessionFloor)),
            Schedule<Lap>("laps", 12, x => ValidDriver(x.DriverNumber) && x.LapNumber is >= 1 and <= 600 &&
                x.DateStart is { } start && ValidDate(start) && InRange(x.LapDuration, 0, 14400)
                && InRange(x.Sector1, 0, 14400) && InRange(x.Sector2, 0, 14400) && InRange(x.Sector3, 0, 14400), state.ApplyLaps,
                _ => DateFilter("date_start", Later(sessionFloor, clock.GetUtcNow().AddMinutes(-15)))),
            Schedule<ControlMessage>("race_control", 14, x => ValidDate(x.Date) && IsText(x.Message, 1000)
                && OptionalText(x.Category, 100) && OptionalText(x.Flag, 100), state.ApplyControl,
                last => DateFilter("date", last?.AddMinutes(-2) ?? sessionFloor)),
            Schedule<Weather>("weather", 32, x => ValidDate(x.Date) && InRange(x.AirTemperature, -60, 90)
                && InRange(x.TrackTemperature, -60, 120) && InRange(x.Humidity, 0, 100) && InRange(x.WindSpeed, 0, 150)
                && x.Rainfall is null or 0 or 1, state.ApplyWeather,
                _ => DateFilter("date", Later(sessionFloor, clock.GetUtcNow().AddMinutes(-12)))),
            Schedule<Stint>("stints", 38, x => ValidDriver(x.DriverNumber) && x.StintNumber is >= 1 and <= 100
                && x.LapStart is >= 1 and <= 600 && (x.LapEnd is null || x.LapEnd >= x.LapStart)
                && x.TyreAgeAtStart is null or (>= 0 and <= 600) && OptionalText(x.Compound, 30), state.SetStints)
        };
        if (race)
            feeds.Insert(2, Schedule<Interval>("intervals", 8, x => ValidDriver(x.DriverNumber) && ValidDate(x.Date),
                state.ApplyIntervals, last => DateFilter("date", Later(sessionFloor,
                    last?.AddMinutes(-2) ?? clock.GetUtcNow().AddMinutes(-5)))));
        return feeds;
    }

    private static string DateFilter(string name, DateTimeOffset since) => $"&{name}%3E={DateQuery(since)}";
    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private Task<T[]> ReadAsync<T>(string path, string query, string token, Func<T, bool> valid,
        CancellationToken cancellation) where T : class =>
        transport.ReadLiveAsync(new Uri($"https://api.openf1.org/v1/{path}?{query}"), token, bytes =>
            (JsonSerializer.Deserialize<T[]>(bytes, Json) ?? throw new JsonException())
                .Where(item => item is not null && valid(item)).ToArray(), cancellation);

    private static void RequireToken(string token)
    {
        if (!IsValidToken(token))
            throw new LiveAccessException("Paste a valid OpenF1 access token.");
    }

    private sealed record Poll(TimeSpan Period, Func<DateTimeOffset?, CancellationToken, Task> Fetch)
    {
        public DateTimeOffset Due { get; set; } = DateTimeOffset.MinValue;
        public DateTimeOffset? LastSuccess { get; set; }
    }
}
