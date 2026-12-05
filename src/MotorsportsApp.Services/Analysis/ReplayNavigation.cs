using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public sealed record ReplayCue(double Seconds, string Label)
{
    public string DisplayName => $"{TimeSpan.FromSeconds(Seconds):hh\\:mm\\:ss}  {Label}";
}

public static class ReplayNavigation
{
    public static ReplayCue[] Events(SessionData data) =>
        data.Messages.Where(message => WithinSession(data, message.Date) && !string.IsNullOrWhiteSpace(message.Message))
            .OrderBy(message => message.Date).Select(message =>
                new ReplayCue((message.Date - data.Session.DateStart).TotalSeconds, message.Message!)).Distinct().ToArray();

    public static ReplayCue[] Laps(SessionData data, int? driver) =>
        data.Laps.Where(lap => lap.DriverNumber == driver && lap.DateStart is { } start && WithinSession(data, start))
            .OrderBy(lap => lap.DateStart).DistinctBy(lap => lap.LapNumber)
            .Select(lap => new ReplayCue((lap.DateStart!.Value - data.Session.DateStart).TotalSeconds, $"Lap {lap.LapNumber}"))
            .ToArray();

    public static double? AdjacentLap(IReadOnlyList<ReplayCue> laps, double cursor, bool next)
    {
        const double margin = .05;
        return next ? laps.FirstOrDefault(cue => cue.Seconds > cursor + margin)?.Seconds
            : laps.LastOrDefault(cue => cue.Seconds < cursor - margin)?.Seconds;
    }

    private static bool WithinSession(SessionData data, DateTimeOffset time) =>
        time >= data.Session.DateStart && time <= data.Session.DateEnd;
}
