using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public static class WeekendSchedule
{
    public static CalendarRace? Choose(IReadOnlyList<CalendarRace> calendar, DateTimeOffset now) =>
        calendar.FirstOrDefault(item => item.Date.UtcDateTime.Date >= now.UtcDateTime.Date.AddDays(-1))
        ?? calendar.LastOrDefault();

    public static SessionInfo? Match(ScheduledSession session, IEnumerable<SessionInfo> completed)
    {
        if (session.Start is not { } start)
            return null;

        // Join the catalog by session kind and clock time, keeping ambiguous matches manual.
        var matches = completed.Where(candidate => SameName(session.Name, candidate.SessionName) &&
            (candidate.DateStart - start).Duration() <= TimeSpan.FromHours(3)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static bool SameName(string planned, string? actual) =>
        string.Equals(planned, actual, StringComparison.OrdinalIgnoreCase) ||
        ((planned is "Sprint Shootout" or "Sprint Qualifying") &&
            actual is "Sprint Shootout" or "Sprint Qualifying");
}
