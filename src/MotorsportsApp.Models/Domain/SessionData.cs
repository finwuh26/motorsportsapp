using System.Text.Json.Serialization;

namespace MotorsportsApp.Models.Domain;

public record SessionInfo(int SessionKey, string? SessionName, string? SessionType,
    string? CircuitShortName, string? CountryName, int Year, DateTimeOffset DateStart,
    DateTimeOffset DateEnd, bool IsCancelled = false, int? MeetingKey = null)
{
    [JsonIgnore] public int? GridSessionKey { get; init; }
    public string DisplayName => $"{DateStart:dd MMM} · {CircuitShortName} · {SessionName}";
}

public record Driver(int DriverNumber, string? NameAcronym, string? FullName, string? TeamName, string? TeamColour)
{
    public string Label => $"{DriverNumber:00}  {NameAcronym}";
}

public record Position(int DriverNumber, DateTimeOffset Date, int Rank)
{
    [JsonPropertyName("position")] public int Rank { get; init; } = Rank;
}

public record PositionExchange(int SessionKey, DateTimeOffset Date, int OvertakingDriverNumber,
    int OvertakenDriverNumber, int Position);

public record Interval(int DriverNumber, DateTimeOffset Date, string? GapToLeader, string? ToAhead)
{
    [JsonPropertyName("interval")] public string? ToAhead { get; init; } = ToAhead;
}

public record Lap(int DriverNumber, int LapNumber, DateTimeOffset? DateStart, double? LapDuration,
    double? Sector1, double? Sector2, double? Sector3, bool IsPitOutLap,
    int?[]? SegmentsSector1 = null, int?[]? SegmentsSector2 = null, int?[]? SegmentsSector3 = null)
{
    [JsonPropertyName("duration_sector_1")] public double? Sector1 { get; init; } = Sector1;
    [JsonPropertyName("duration_sector_2")] public double? Sector2 { get; init; } = Sector2;
    [JsonPropertyName("duration_sector_3")] public double? Sector3 { get; init; } = Sector3;
    [JsonPropertyName("segments_sector_1")] public int?[]? SegmentsSector1 { get; init; } = SegmentsSector1;
    [JsonPropertyName("segments_sector_2")] public int?[]? SegmentsSector2 { get; init; } = SegmentsSector2;
    [JsonPropertyName("segments_sector_3")] public int?[]? SegmentsSector3 { get; init; } = SegmentsSector3;
    public DateTimeOffset? CompletedAt => DateStart?.AddSeconds(LapDuration ?? 0);
    public string Label => $"Lap {LapNumber:00} · {(LapDuration is { } duration ? $"{duration:0.000} s" : "no time")}";
}

public record Stint(int DriverNumber, int StintNumber, int LapStart, int? LapEnd, string? Compound, int? TyreAgeAtStart);
public record PitStop(int DriverNumber, int LapNumber, DateTimeOffset Date, double? PitDuration, double? StopDuration, double? LaneDuration = null)
{
    public double? RecordedLaneDuration => LaneDuration ?? PitDuration;
}
public record Weather(DateTimeOffset Date, double? AirTemperature, double? TrackTemperature, int? Rainfall,
    double? Humidity, double? WindSpeed);
public record ControlMessage(DateTimeOffset Date, string? Category, string? Flag, string? Message);

public record CarSample(DateTimeOffset Date, double? Speed, double? Throttle, double? Brake,
    int? NGear, int? Rpm, int? Drs);

public record Location(DateTimeOffset Date, double X, double Y);

public record SessionData(SessionInfo Session, Driver[] Drivers, Position[] Positions, Interval[] Intervals,
    Lap[] Laps, Stint[] Stints, Weather[] Weather, ControlMessage[] Messages, PitStop[] PitStops,
    bool IsSample = false)
{
    public SessionResult[] Results { get; init; } = [];
    public GridSlot[] StartingGrid { get; init; } = [];
    public PositionExchange[] PositionExchanges { get; init; } = [];
    public string Source => IsSample ? "OFFLINE DEMO · SIMULATED" : "OPENF1 · HISTORICAL";
}

public record LapTrace(Driver Driver, Lap Lap, CarSample[] Samples, Location[] Route);
public record Standing(int Position, string Name, string Team, decimal Points, int Wins);
public record ScheduledSession(string Name, DateOnly Day, DateTimeOffset? Start)
{
    public string LocalStart => Start is { } start ? $"{start.ToLocalTime():ddd dd MMM · HH:mm}" : $"{Day:ddd dd MMM} · Time TBC";
    public string UtcStart => Start is { } start ? $"{start.UtcDateTime:ddd dd MMM · HH:mm} UTC" : "Time TBC";
}

public record CalendarRace(int Round, string Name, string Circuit, DateTimeOffset Date)
{
    public ScheduledSession[] Sessions { get; init; } = [];
    public string DisplayName => $"R{Round:00} · {Name}";
}

public record SessionResult(int DriverNumber, int? Position, int? NumberOfLaps, double? Points,
    string? GapToLeader, bool? Dnf, bool? Dns, bool? Dsq)
{
    public string?[]? QualifyingGaps { get; init; }
    public string? GapDisplay
    {
        get
        {
            if (QualifyingGaps is not { } gaps)
                return GapToLeader;
            for (var i = gaps.Length - 1; i >= 0; i--)
                if (gaps[i] is { } gap)
                    return $"Q{i + 1} {gap}";
            return null;
        }
    }
    public string? GapDetail => QualifyingGaps is { } gaps
        ? string.Join(" · ", gaps.Select((gap, index) => $"Q{index + 1} {gap ?? "—"}"))
        : GapToLeader;

    public string Status => Dsq == true ? "DSQ" : Dns == true ? "DNS" : Dnf == true ? "DNF" :
        Position.HasValue ? "Classified" : "Unclassified";
}

public record GridSlot(int DriverNumber, int? Position);
