using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;

namespace MotorsportsApp.Core.ViewModels;

public sealed partial class WorkbenchViewModel
{
    [ObservableProperty] private int weekendYear = DateTime.UtcNow.Year;
    [ObservableProperty] private CalendarRace[] weekends = [];
    [ObservableProperty] private CalendarRace? selectedWeekend;
    [ObservableProperty] private ScheduledSession? selectedScheduledSession;
    [ObservableProperty] private string weekendNotice = "Load a season to browse its weekends.";
    [ObservableProperty] private string weekendSource = "Jolpica-F1 · schedule";
    [ObservableProperty] private string scheduleHint = "Load a weekend schedule to see session start times.";
    [ObservableProperty] private bool canOpenScheduledArchive;

    public bool CanExportWeekend => SelectedWeekend?.Sessions.Any(session => session.Start.HasValue) == true;

    public int[] WeekendYears { get; } =
        Enumerable.Range(2023, Math.Max(1, DateTime.UtcNow.Year - 2021)).Reverse().ToArray();

    partial void OnWeekendYearChanged(int value)
    {
        Weekends = [];
        SelectedWeekend = null;
        WeekendSource = "Jolpica-F1 · schedule";
    }

    partial void OnSelectedWeekendChanged(CalendarRace? value)
    {
        var now = DateTimeOffset.UtcNow;
        SelectedScheduledSession = value?.Sessions.FirstOrDefault(item => item.Start >= now)
            ?? value?.Sessions.LastOrDefault();
        UpdateScheduleClock(now);
        OnPropertyChanged(nameof(CanExportWeekend));
    }

    partial void OnSelectedScheduledSessionChanged(ScheduledSession? value) => UpdateScheduleClock(DateTimeOffset.UtcNow);

    public void UpdateScheduleClock(DateTimeOffset now)
    {
        CanOpenScheduledArchive = IsIdle && SelectedScheduledSession?.Start is { } start && start <= now;
        ScheduleHint = SelectedScheduledSession switch
        {
            null => "Select a session to check its scheduled start.",
            { Start: null } => "Start time to be confirmed.",
            { Start: { } at } when at > now =>
                $"Scheduled in {TimeUntil(at - now)} · {at.ToLocalTime():ddd HH:mm} local",
            _ => "Scheduled start passed · check official timing or look for a completed archive."
        };
    }

    private static string TimeUntil(TimeSpan interval)
    {
        var minutes = (int)Math.Ceiling(interval.TotalMinutes);
        return minutes >= 1440 ? $"{minutes / 1440}d {minutes / 60 % 24}h" :
            minutes >= 60 ? $"{minutes / 60}h {minutes % 60}m" : $"{minutes} min";
    }

    [RelayCommand]
    private Task LoadWeekendsAsync(CancellationToken token) => RunAsync("Loading the race weekend schedule…", async ct =>
    {
        var year = WeekendYear;
        var result = await jolpica.CalendarAsync(year, ct);
        ct.ThrowIfCancellationRequested();
        if (year != WeekendYear)
            return "Season changed. Load the selected schedule again.";
        Weekends = result.Value;
        SelectedWeekend = WeekendSchedule.Choose(Weekends, DateTimeOffset.UtcNow);
        WeekendSource = $"Jolpica-F1 · schedule{CacheLabel(result)}";
        return Weekends.Length > 0 ? "Weekend schedule loaded." : "No weekends published for this season.";
    }, token, message => WeekendNotice = message);

    [RelayCommand]
    private Task OpenScheduledArchiveAsync(CancellationToken token) => RunAsync("Checking the free OpenF1 archive…", async ct =>
    {
        if (SelectedScheduledSession is not { Start: { } start } scheduled || start > DateTimeOffset.UtcNow)
            return "Choose a session whose scheduled start has passed.";
        var catalog = await openF1.SessionsAsync(start.Year, ct, refresh: true);
        var match = WeekendSchedule.Match(scheduled, catalog.Value);
        if (match is null)
            return catalog.IsStale
                ? "The archive could not be refreshed. Check your connection and try again."
                : "No unique completed archive is available yet. Check again later or browse completed sessions in Timing.";
        var result = await openF1.SessionAsync(match, ct);
        ct.ThrowIfCancellationRequested();
        ArchiveYear = start.Year;
        Sessions = catalog.Value.OrderByDescending(item => item.DateStart).ToArray();
        SelectedSession = match;
        UseSession(result.Data);
        Workspace = 0;
        Status = result.Status;
        return result.Status;
    }, token, message => WeekendNotice = message);
}
