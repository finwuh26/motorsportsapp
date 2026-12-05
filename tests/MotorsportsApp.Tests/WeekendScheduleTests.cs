using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;

namespace MotorsportsApp.Tests;

public sealed class WeekendScheduleTests
{
    [Fact]
    public void RequiresOneCompletedMatchOfTheRightSessionType()
    {
        var start = new DateTimeOffset(2026, 12, 5, 14, 0, 0, TimeSpan.Zero);
        var planned = new ScheduledSession("Sprint Qualifying", new(2026, 12, 5), start);
        var archive = new SessionInfo(50, "Sprint Shootout", "Qualifying", "Yas Marina", null, 2026,
            start.AddMinutes(50), start.AddHours(1));
        var qualifying = archive with { SessionKey = 51, SessionName = "Qualifying", DateStart = start };
        Assert.Equal(50, WeekendSchedule.Match(planned, [qualifying, archive])?.SessionKey);
        Assert.Null(WeekendSchedule.Match(planned, [archive, archive with { SessionKey = 52 }]));
        Assert.Null(WeekendSchedule.Match(planned, [archive with { DateStart = start.AddHours(4) }]));
        Assert.Null(WeekendSchedule.Match(planned with { Start = null }, [archive]));
    }

    [Fact]
    public void KeepsTheRecentWeekendAvailableForArchiveHandoff()
    {
        var race = new DateTimeOffset(2026, 12, 6, 13, 0, 0, TimeSpan.Zero);
        var latest = new CalendarRace(23, "Abu Dhabi Grand Prix", "Yas Marina", race);
        var previous = new CalendarRace(22, "Qatar Grand Prix", "Lusail", race.AddDays(-7));
        Assert.Equal(latest, WeekendSchedule.Choose([previous, latest], race.AddDays(-2)));
        Assert.Equal(latest, WeekendSchedule.Choose([previous, latest], race.AddDays(40)));
    }
}
