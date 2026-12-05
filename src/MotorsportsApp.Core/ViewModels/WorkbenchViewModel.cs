using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotorsportsApp.Data;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Core.ViewModels;

public sealed class Preferences
{
    public HashSet<string> Drivers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Teams { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool ShowControl { get; set; } = true;
    public bool MinimizeToTray { get; set; }
    public int Workspace { get; set; }
    public double SidebarWidth { get; set; } = 350;
}

public sealed record StrategyRow(Driver Driver, Stint[] Stints, PitStop[] PitStops)
{
    public string Summary => Stints.Length == 0 ? "No stint data" :
        string.Join("   /   ", Stints.Select(stint => $"{stint.Compound ?? "Unknown"}  L{stint.LapStart}–{stint.LapEnd?.ToString() ?? "?"}"));
}

public sealed record ClassificationRow(Driver Driver, SessionResult? Result, int? Grid)
{
    public int? PlacesGained => Grid is { } grid && Result is { Position: { } finish, Dnf: not true, Dns: not true, Dsq: not true }
        ? grid - finish : null;
    public string GainLabel => PlacesGained?.ToString("+0;-0;0") ?? "—";
}

public sealed record TimelineDriverChoice(int? DriverNumber, string Label);

public sealed record PaceRow(int Lap, PacePoint? A, PacePoint? B)
{
    public double? Delta => A is { } left && B is { } right ? right.Seconds - left.Seconds : null;
}

public sealed partial class WorkbenchViewModel : ObservableObject, IDisposable
{
    private readonly OpenF1Archive openF1;
    private readonly JolpicaArchive jolpica;
    private readonly LocalStorage storage;
    private readonly Preferences preferences;
    private readonly SavedReviews savedReviews;
    private LapTrace[] offlineTraces = [];
    private bool offlineCopy;
    private int? lapCueDriver;
    private bool replacingFrame;
    private readonly CancellationTokenSource lifetime = new();
    private double sidebarWidth;
    private SessionData data;
    private Replay replay;
    private RaceEvent[] timeline = [];

    [ObservableProperty] private string status = "Offline demonstration ready";
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private bool isPlaying;
    [ObservableProperty] private double cursor;
    [ObservableProperty] private double playbackRate = 8;
    [ObservableProperty] private int workspace;
    [ObservableProperty] private bool showControl;
    [ObservableProperty] private bool minimizeToTray;
    [ObservableProperty] private int archiveYear = DateTime.UtcNow.Year;
    [ObservableProperty] private int standingsYear = DateTime.UtcNow.Year;
    [ObservableProperty] private SessionInfo? selectedSession;
    [ObservableProperty] private SessionInfo[] sessions = [];
    [ObservableProperty] private TimingRow? selectedRow;
    [ObservableProperty] private TimingRow[] timing = [];
    [ObservableProperty] private Weather? currentWeather;
    [ObservableProperty] private ControlMessage[] messages = [];
    [ObservableProperty] private Driver? driverA;
    [ObservableProperty] private Driver? driverB;
    [ObservableProperty] private Lap? lapA;
    [ObservableProperty] private Lap? lapB;
    [ObservableProperty] private Lap[] lapsA = [];
    [ObservableProperty] private Lap[] lapsB = [];
    [ObservableProperty] private LapTrace? traceA;
    [ObservableProperty] private LapTrace? traceB;
    [ObservableProperty] private LapComparison? comparison;
    [ObservableProperty] private bool alignProgress = true;
    [ObservableProperty] private string comparisonNote = "Load two timed laps to compare progress.";
    [ObservableProperty] private bool excludePitAndOpening = true;
    [ObservableProperty] private PaceSeries paceA = new(null, [], null, null);
    [ObservableProperty] private PaceSeries paceB = new(null, [], null, null);
    [ObservableProperty] private PaceRow[] paceRows = [];
    [ObservableProperty] private PitCycle[] pitCycles = [];
    [ObservableProperty] private PitCycle? selectedPitCycle;
    [ObservableProperty] private string timelineSearch = "";
    [ObservableProperty] private int timelineCategory;
    [ObservableProperty] private TimelineDriverChoice? timelineDriver;
    [ObservableProperty] private RaceEvent[] visibleTimeline = [];
    [ObservableProperty] private RaceEvent? selectedTimelineEvent;
    [ObservableProperty] private ClassificationRow[] classification = [];
    [ObservableProperty] private Standing[] standings = [];
    [ObservableProperty] private LocalStorage.SavedSessionInfo[] savedSessions = [];
    [ObservableProperty] private LocalStorage.SavedSessionInfo? selectedSavedSession;
    [ObservableProperty] private ReviewBookmark[] bookmarks = [];
    [ObservableProperty] private ReviewBookmark? selectedBookmark;
    [ObservableProperty] private string bookmarkLabel = "";
    [ObservableProperty] private ReplayCue[] eventCues = [];
    [ObservableProperty] private ReplayCue[] lapCues = [];
    [ObservableProperty] private ReplayCue? selectedEventCue;
    [ObservableProperty] private ReplayCue? selectedLapCue;
    [ObservableProperty] private CalendarRace[] calendar = [];
    [ObservableProperty] private bool teamStandings;
    [ObservableProperty] private int historyTab;
    [ObservableProperty] private string historyCaption = "Choose a season and load standings or its race calendar.";

    public WorkbenchViewModel(OpenF1Archive openF1, JolpicaArchive jolpica, LocalStorage storage,
        LiveWorkspaceViewModel live, ClubTimingViewModel? club = null)
    {
        this.openF1 = openF1;
        this.jolpica = jolpica;
        this.storage = storage;
        savedReviews = new SavedReviews(storage);
        Live = live;
        Clubs = club;
        preferences = storage.LoadPreferences<Preferences>();
        preferences.Drivers = new HashSet<string>(preferences.Drivers ?? [], StringComparer.OrdinalIgnoreCase);
        preferences.Teams = new HashSet<string>(preferences.Teams ?? [], StringComparer.OrdinalIgnoreCase);
        sidebarWidth = double.IsFinite(preferences.SidebarWidth) ? Math.Clamp(preferences.SidebarWidth, 250, 560) : 350;
        workspace = Math.Clamp(preferences.Workspace, 0, TimelineWorkspace);
        showControl = preferences.ShowControl;
        minimizeToTray = preferences.MinimizeToTray;
        data = DemoSession.Create();
        replay = new Replay(data);
        UseSession(data);
    }

    public const int LiveWorkspace = 6;
    public const int SavedWorkspace = 7;
    public const int TimelineWorkspace = 8;
    public LiveWorkspaceViewModel Live { get; }
    public ClubTimingViewModel? Clubs { get; }
    public SimTelemetryViewModel Sim { get; } = new();
    public bool IsArchiveWorkspace => Workspace is not (LiveWorkspace or SavedWorkspace);
    public bool IsLiveWorkspace => Workspace == LiveWorkspace;
    public bool IsSavedWorkspace => Workspace == SavedWorkspace;
    public bool HasTimelineEvent => SelectedTimelineEvent is not null;
    public bool CanReviewTimelinePair => SelectedTimelineEvent is { Driver: not null, OtherDriver: not null };
    public string[] TimelineCategories { get; } = ["All events", "Position exchanges", "Rank changes", "Pit stops", "Race control"];
    public TimelineDriverChoice[] TimelineDrivers { get; private set; } = [];
    public string TimelineCount => $"{VisibleTimeline.Length} of {timeline.Length} events";
    public bool CanOpenSaved => IsIdle && SelectedSavedSession is not null;
    public bool HasBookmark => SelectedBookmark is not null;
    public string SavedUsage => $"{SavedSessions.Length} of {LocalStorage.SavedSessionLimit} copies · {SavedSessions.Sum(row => row.Bytes) / 1048576d:0.0} of {LocalStorage.SavedStorageBudget / 1048576} MB";
    public string NavigationDriver => (SelectedRow?.Driver ?? data.Drivers.FirstOrDefault())?.NameAcronym ?? "Driver";

    public SessionData Data => data;
    public Driver[] Drivers => data.Drivers;
    public string CircuitName => data.Session.CircuitShortName ?? "Unknown circuit";
    public string SessionLabel => data.IsSample ? "Fictional 12-lap race" :
        $"{data.Session.SessionName}  ·  {data.Session.DateStart:dd MMM yyyy} UTC";
    public string Source => !offlineCopy ? data.Source : data.IsSample ? "SAVED COPY · SIMULATED" : "OPENF1 · SAVED OFFLINE";
    public double Duration => replay.Duration;
    public DateTimeOffset CurrentTime => data.Session.DateStart.AddSeconds(Cursor);
    public string Clock => $"{TimeSpan.FromSeconds(Cursor):hh\\:mm\\:ss} / {TimeSpan.FromSeconds(Duration):hh\\:mm\\:ss}";
    public string WeatherSummary => CurrentWeather is { } weather
        ? $"{Value(weather.AirTemperature, "° air")}   {Value(weather.TrackTemperature, "° track")}   {Value(weather.Humidity, "% RH")}   {(weather.Rainfall == 1 ? "Rain" : weather.Rainfall == 0 ? "Dry" : "Rain unknown")}"
        : "Weather unavailable at this time";
    public string PlaybackLabel => IsPlaying ? "Pause" : "Play";
    public string FavouritesLabel => SelectedRow?.Favourite == true ? "★  Favourite" : "☆  Favourite";
    public bool IsIdle => !IsBusy;
    public bool CanOpenArchive => IsIdle && SelectedSession is not null;
    public bool CanAlign => Comparison is not null;
    public string ResultCaption => data.IsSample ? "Simulated classification and grid" :
        data.Results.Length == 0 ? "OpenF1 · final classification unavailable for this session" :
        "OpenF1 · final classification · separate from replay positions";
    public int[] ArchiveYears { get; } = Enumerable.Range(2023, Math.Max(1, DateTime.UtcNow.Year - 2022)).Reverse().ToArray();
    public int[] StandingsYears { get; } = Enumerable.Range(1950, DateTime.UtcNow.Year - 1949).Reverse().ToArray();
    public double[] PlaybackRates { get; } = [1, 4, 8, 16, 32];
    public StrategyRow[] Strategy { get; private set; } = [];
    public string PitCycleCaption => PitCycles.Length == 0
        ? "Choose two race drivers with nearby recorded stops."
        : "Reported gap B − A in seconds. Positive means B trails A.";
    public bool HasPitCycle => SelectedPitCycle is not null;
    public int StrategyLaps { get; private set; }
    public PitStop[] PitStops { get; private set; } = [];
    public double SidebarWidth
    {
        get => sidebarWidth;
        set => SetProperty(ref sidebarWidth, Math.Clamp(value, 250, 560));
    }

    private static string Value(double? value, string unit) => value is { } number ? $"{number:0.#}{unit}" : "—";

    partial void OnWorkspaceChanged(int value)
    {
        OnPropertyChanged(nameof(IsArchiveWorkspace));
        OnPropertyChanged(nameof(IsLiveWorkspace));
        OnPropertyChanged(nameof(IsSavedWorkspace));
        if (!IsArchiveWorkspace)
            IsPlaying = false;
    }

    partial void OnCursorChanged(double value) => UpdateFrame();
    partial void OnIsPlayingChanged(bool value) => OnPropertyChanged(nameof(PlaybackLabel));
    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(CanOpenArchive));
        OnPropertyChanged(nameof(CanOpenSaved));
        UpdateScheduleClock(DateTimeOffset.UtcNow);
    }
    partial void OnSavedSessionsChanged(LocalStorage.SavedSessionInfo[] value) => OnPropertyChanged(nameof(SavedUsage));
    partial void OnSelectedSavedSessionChanged(LocalStorage.SavedSessionInfo? value) => OnPropertyChanged(nameof(CanOpenSaved));
    partial void OnSelectedBookmarkChanged(ReviewBookmark? value) => OnPropertyChanged(nameof(HasBookmark));
    partial void OnSelectedSessionChanged(SessionInfo? value) => OnPropertyChanged(nameof(CanOpenArchive));
    partial void OnSelectedRowChanged(TimingRow? value)
    {
        OnPropertyChanged(nameof(FavouritesLabel));
        if (!replacingFrame)
            UpdateLapCues();
    }
    partial void OnComparisonChanged(LapComparison? value) => OnPropertyChanged(nameof(CanAlign));
    partial void OnExcludePitAndOpeningChanged(bool value) => UpdatePace();
    partial void OnTimelineSearchChanged(string value) => FilterTimeline();
    partial void OnTimelineCategoryChanged(int value) => FilterTimeline();
    partial void OnTimelineDriverChanged(TimelineDriverChoice? value) => FilterTimeline();
    partial void OnSelectedTimelineEventChanged(RaceEvent? value)
    {
        OnPropertyChanged(nameof(HasTimelineEvent));
        OnPropertyChanged(nameof(CanReviewTimelinePair));
    }

    private void FilterTimeline()
    {
        var query = TimelineSearch.Trim();
        var previous = SelectedTimelineEvent;
        var driver = TimelineDriver?.DriverNumber;
        VisibleTimeline = timeline.Where(item =>
            (TimelineCategory <= 0 || (int)item.Kind + 1 == TimelineCategory) &&
            (driver is null || item.Driver == driver || item.OtherDriver == driver) &&
            (query.Length == 0 || item.Detail.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        SelectedTimelineEvent = previous is not null && VisibleTimeline.Contains(previous)
            ? previous : VisibleTimeline.FirstOrDefault();
        OnPropertyChanged(nameof(TimelineCount));
    }

    partial void OnSelectedPitCycleChanged(PitCycle? value) => OnPropertyChanged(nameof(HasPitCycle));

    partial void OnDriverAChanged(Driver? value)
    {
        LapsA = LapsFor(value);
        LapA = PickLap(LapsA);
        UpdatePace();
        UpdatePitCycles();
    }
    partial void OnDriverBChanged(Driver? value)
    {
        LapsB = LapsFor(value);
        LapB = PickLap(LapsB);
        UpdatePace();
        UpdatePitCycles();
    }
    partial void OnArchiveYearChanged(int value)
    {
        Sessions = [];
        SelectedSession = null;
    }

    private Lap[] LapsFor(Driver? driver) => driver is null ? [] :
        data.Laps.Where(item => item.DriverNumber == driver.DriverNumber && item.DateStart.HasValue
            && item.LapDuration is > 0 and <= 900).DistinctBy(item => item.LapNumber)
            .OrderBy(item => item.LapNumber).ToArray();
    private Lap? PickLap(Lap[] laps) =>
        laps.Where(item => !LapComparisonBuilder.IsPitLap(item, data) && !LapComparisonBuilder.IsRaceStart(item, data))
            .OrderBy(item => item.LapDuration).FirstOrDefault() ?? laps.FirstOrDefault();

    private void UpdatePace()
    {
        PaceA = RacePace.Build(data, DriverA, ExcludePitAndOpening);
        PaceB = RacePace.Build(data, DriverB, ExcludePitAndOpening);
        var a = PaceA.Points.ToDictionary(point => point.Lap);
        var b = PaceB.Points.ToDictionary(point => point.Lap);
        PaceRows = a.Keys.Union(b.Keys).Order().Select(lap => new PaceRow(lap, a.GetValueOrDefault(lap), b.GetValueOrDefault(lap))).ToArray();
    }

    private void UpdatePitCycles()
    {
        PitCycles = PitCycleReview.Compare(data, DriverA, DriverB);
        SelectedPitCycle = PitCycles.FirstOrDefault();
        OnPropertyChanged(nameof(PitCycleCaption));
    }

    private void SetTraces(LapTrace? first, LapTrace? second)
    {
        TraceA = first;
        TraceB = second;
        var comparison = LapComparisonBuilder.Compare(first, second, data);
        Comparison = comparison.Comparison;
        ComparisonNote = comparison.Note;
    }

    private static ClassificationRow[] ReadClassification(SessionData session)
    {
        var results = session.Results.ToDictionary(item => item.DriverNumber);
        var grid = session.StartingGrid.ToDictionary(item => item.DriverNumber);
        var roster = session.Drivers.ToDictionary(driver => driver.DriverNumber);
        return results.Keys.Union(grid.Keys).Select(number => new ClassificationRow(
                roster.GetValueOrDefault(number) ?? new Driver(number, null, null, null, null),
                results.GetValueOrDefault(number), grid.GetValueOrDefault(number)?.Position))
            .OrderBy(row => row.Result?.Position ?? int.MaxValue).ThenBy(row => row.Grid ?? int.MaxValue)
            .ThenBy(row => row.Driver.DriverNumber).ToArray();
    }

    private void UpdateLapCues()
    {
        var driver = (SelectedRow?.Driver ?? data.Drivers.FirstOrDefault())?.DriverNumber;
        if (lapCueDriver == driver)
            return;
        lapCueDriver = driver;
        LapCues = ReplayNavigation.Laps(data, driver);
        SelectedLapCue = null;
        OnPropertyChanged(nameof(NavigationDriver));
    }

    private void UseSession(SessionData session, bool saved = false)
    {
        IsPlaying = false;
        offlineCopy = saved;
        offlineTraces = [];
        data = session;
        lapCueDriver = null;
        EventCues = ReplayNavigation.Events(data);
        timeline = RaceTimeline.Build(data);
        TimelineDrivers = [new(null, "All drivers"), .. session.Drivers.OrderBy(item => item.DriverNumber)
            .Select(item => new TimelineDriverChoice(item.DriverNumber, item.Label))];
        OnPropertyChanged(nameof(TimelineDrivers));
        TimelineDriver = TimelineDrivers[0];
        SelectedTimelineEvent = null;
        FilterTimeline();
        SelectedEventCue = null;
        Bookmarks = [];
        SelectedBookmark = null;
        BookmarkLabel = "";
        replay = new Replay(session);
        OnPropertyChanged(nameof(Duration));
        SetTraces(null, null);
        OnPropertyChanged(nameof(Drivers));
        DriverA = session.Drivers.FirstOrDefault();
        DriverB = session.Drivers.Skip(1).FirstOrDefault();
        // The roster can carry equal records across consecutive sessions with different lap data.
        LapsA = LapsFor(DriverA);
        LapsB = LapsFor(DriverB);
        LapA = PickLap(LapsA);
        LapB = PickLap(LapsB);
        UpdatePace();
        UpdatePitCycles();
        Classification = ReadClassification(session);
        OnPropertyChanged(nameof(ResultCaption));
        var stints = session.Stints.ToLookup(item => item.DriverNumber);
        var stops = session.PitStops.ToLookup(item => item.DriverNumber);
        Strategy = session.Drivers.Select(driver => new StrategyRow(driver,
            stints[driver.DriverNumber].OrderBy(item => item.LapStart).ToArray(),
            stops[driver.DriverNumber].OrderBy(item => item.LapNumber).ToArray())).ToArray();
        StrategyLaps = Math.Max(1, Math.Max(session.Laps.Select(lap => lap.LapNumber).DefaultIfEmpty().Max(),
            session.Stints.Select(stint => stint.LapEnd ?? stint.LapStart).DefaultIfEmpty().Max()));
        PitStops = session.PitStops.OrderBy(item => item.Date).ToArray();
        SelectedRow = null;
        UpdateLapCues();
        Cursor = session.IsSample ? Math.Min(544, Duration) : Duration;
        UpdateFrame();
        if (session.IsSample && !saved && DriverA is { } a && DriverB is { } b && LapA is { } lapA && LapB is { } lapB)
        {
            SetTraces(DemoSession.Trace(a, lapA), DemoSession.Trace(b, lapB));
        }

        foreach (var property in new[] { nameof(CircuitName), nameof(Source), nameof(SessionLabel),
                     nameof(Strategy), nameof(StrategyLaps), nameof(PitStops), nameof(Data) })
            OnPropertyChanged(property);
    }

    private void UpdateFrame()
    {
        var number = SelectedRow?.Driver.DriverNumber;
        var frame = replay.At(CurrentTime, preferences.Drivers, preferences.Teams);
        replacingFrame = true;
        try
        {
            Timing = frame.Rows;
            SelectedRow = frame.Rows.FirstOrDefault(row => row.Driver.DriverNumber == number);
        }
        finally { replacingFrame = false; }
        UpdateLapCues();
        CurrentWeather = frame.Weather;
        Messages = frame.Messages;
        OnPropertyChanged(nameof(Clock));
        OnPropertyChanged(nameof(WeatherSummary));
    }

    public void Advance(double seconds)
    {
        if (!IsPlaying)
            return;
        Cursor = Math.Min(Duration, Cursor + seconds * PlaybackRate);
        if (Cursor >= Duration)
            IsPlaying = false;
    }

    [RelayCommand]
    private void TogglePlayback()
    {
        if (IsBusy || !IsArchiveWorkspace)
            return;
        if (!IsPlaying && Cursor >= Duration)
            Cursor = 0;
        IsPlaying = !IsPlaying;
    }

    [RelayCommand]
    private void ToggleFavourite()
    {
        if (SelectedRow?.Driver.NameAcronym is not { } driver)
            return;
        if (!preferences.Drivers.Add(driver))
            preferences.Drivers.Remove(driver);
        UpdateFrame();
    }

    [RelayCommand]
    private void ToggleTeam()
    {
        if (SelectedRow?.Driver.TeamName is not { } team)
            return;
        if (preferences.Teams.Add(team))
            Status = $"Added {team} to favourites";
        else
        {
            preferences.Teams.Remove(team);
            Status = $"Removed {team} from favourites";
        }
        UpdateFrame();
    }

    [RelayCommand]
    private void ShowDemo()
    {
        if (IsBusy)
            return;
        if (!IsArchiveWorkspace)
            Workspace = 0;
        UseSession(DemoSession.Create());
        Status = "Offline demonstration ready";
    }

    [RelayCommand]
    private Task FindSessionsAsync(CancellationToken token) => RunAsync("Finding completed OpenF1 sessions…", async ct =>
    {
        var year = ArchiveYear;
        var result = await openF1.SessionsAsync(year, ct);
        if (year != ArchiveYear)
            return "Archive year changed. Search again for that season.";
        Sessions = result.Value.OrderByDescending(item => item.DateStart).ToArray();
        SelectedSession = Sessions.FirstOrDefault(item => item.SessionName == "Race") ?? Sessions.FirstOrDefault();
        return Sessions.Length == 0 ? "No completed sessions found." :
            $"{Sessions.Length} completed sessions · OpenF1{CacheLabel(result)}";
    }, token);

    [RelayCommand]
    private Task OpenArchiveAsync(CancellationToken token) => RunAsync("Loading OpenF1 session feeds…", async ct =>
    {
        if (SelectedSession is not { } session)
            return "Find and select an archived session first.";
        var result = await openF1.SessionAsync(session, ct);
        ct.ThrowIfCancellationRequested();
        UseSession(result.Data);
        return result.Status;
    }, token);

    [RelayCommand]
    private Task RefreshSavedAsync(CancellationToken token) => RunAsync("Reading offline copies…", async ct =>
    {
        await UpdateSavedListAsync(SelectedSavedSession?.Key, ct);
        return SavedSessions.Length > 0 ? "Offline library ready" : "Save an open session to replay later.";
    }, token);

    [RelayCommand]
    private Task SaveCurrentAsync(CancellationToken token) => RunAsync("Saving an offline copy…", async ct =>
    {
        var review = new SavedReview(data, Cursor, TraceA, TraceB, Bookmarks);
        await savedReviews.SaveAsync(review, ct);
        await UpdateSavedListAsync(review.Data.Session.SessionKey, ct);
        return "Offline copy saved with the replay position, bookmarks and loaded traces.";
    }, token);

    [RelayCommand]
    private Task OpenSavedAsync(CancellationToken token) => RunAsync("Opening offline copy…", async ct =>
    {
        if (SelectedSavedSession is not { } selected)
            return "Select an offline copy first.";
        var review = await savedReviews.OpenAsync(selected.Key, ct);
        ct.ThrowIfCancellationRequested();
        UseSession(review.Data, saved: true);
        Bookmarks = review.Bookmarks.OrderBy(mark => mark.Seconds).ToArray();
        offlineTraces = new[] { review.TraceA, review.TraceB }.OfType<LapTrace>().ToArray();
        RestoreLapChoices(review.TraceA, review.TraceB);
        SetTraces(review.TraceA, review.TraceB);
        Cursor = Math.Min(review.Cursor, Duration);
        Workspace = 0;
        return "Offline copy opened.";
    }, token);

    [RelayCommand]
    private Task DeleteSavedAsync(int key, CancellationToken token) => RunAsync("Removing offline copy…", async ct =>
    {
        var removed = await savedReviews.RemoveAsync(key, ct);
        await UpdateSavedListAsync(null, ct);
        return removed ? "Offline copy removed." : "That offline copy was already removed.";
    }, token);

    private async Task UpdateSavedListAsync(int? key, CancellationToken token)
    {
        SavedSessions = await savedReviews.ListAsync(token);
        SelectedSavedSession = SavedSessions.FirstOrDefault(row => row.Key == key);
    }

    private void RestoreLapChoices(LapTrace? first, LapTrace? second)
    {
        if (first is not null)
        {
            DriverA = Drivers.FirstOrDefault(item => item.DriverNumber == first.Driver.DriverNumber);
            LapA = LapsA.FirstOrDefault(item => item.LapNumber == first.Lap.LapNumber);
        }
        if (second is not null)
        {
            DriverB = Drivers.FirstOrDefault(item => item.DriverNumber == second.Driver.DriverNumber);
            LapB = LapsB.FirstOrDefault(item => item.LapNumber == second.Lap.LapNumber);
        }
    }

    [RelayCommand]
    private void AddBookmark()
    {
        if (StoreBookmark(Cursor, BookmarkLabel.Trim()))
            BookmarkLabel = "";
    }

    private bool StoreBookmark(double seconds, string label)
    {
        if (IsBusy || !IsArchiveWorkspace)
            return false;
        if (Bookmarks.Length >= SavedReviews.BookmarkLimit)
        {
            Status = "Bookmark limit reached. Remove a bookmark before adding another.";
            return false;
        }
        if (label.Length > 72 || label.Any(char.IsControl))
        {
            Status = "Use a single-line bookmark name up to 72 characters.";
            return false;
        }
        var mark = new ReviewBookmark(seconds, label.Length == 0 ? "Bookmark" : label);
        Bookmarks = Bookmarks.Append(mark).OrderBy(item => item.Seconds).ToArray();
        SelectedBookmark = mark;
        Status = "Bookmark added. Save an offline copy to keep it.";
        return true;
    }

    [RelayCommand]
    private void RemoveBookmark()
    {
        if (!IsBusy && SelectedBookmark is { } mark)
        {
            Bookmarks = Bookmarks.Where(item => !ReferenceEquals(item, mark)).ToArray();
            SelectedBookmark = null;
        }
    }

    [RelayCommand]
    private void JumpBookmark() => JumpTo(SelectedBookmark?.Seconds);

    [RelayCommand]
    private void JumpCue(ReplayCue? cue) => JumpTo(cue?.Seconds);

    [RelayCommand]
    private void JumpLap(string? direction) =>
        JumpTo(ReplayNavigation.AdjacentLap(LapCues, Cursor, direction == "next"));

    [RelayCommand]
    private void JumpPitCycle(string? side)
    {
        if (SelectedPitCycle is not { } cycle)
            return;
        var target = side == "before" ? cycle.Before : cycle.After;
        JumpTo((target - data.Session.DateStart).TotalSeconds);
    }

    [RelayCommand]
    private void JumpTimeline(string? position)
    {
        if (SelectedTimelineEvent is { } item)
            JumpTo(item.Seconds - (position == "lead-in" ? 10 : 0));
    }

    [RelayCommand]
    private void BookmarkTimeline()
    {
        if (SelectedTimelineEvent is { } item)
            StoreBookmark(item.Seconds, item.Detail.Length <= 72 && !item.Detail.Any(char.IsControl)
                ? item.Detail : item.Category);
    }

    [RelayCommand]
    private void ReviewTimelinePair()
    {
        if (IsBusy || SelectedTimelineEvent is not { Driver: { } a, OtherDriver: { } b } item)
            return;
        if (DriverA?.DriverNumber != a || DriverB?.DriverNumber != b)
        {
            SetTraces(null, null);
            DriverA = Drivers.First(driver => driver.DriverNumber == a);
            DriverB = Drivers.First(driver => driver.DriverNumber == b);
        }
        JumpTo(item.Seconds);
        Workspace = 2;
    }

    private void JumpTo(double? seconds)
    {
        if (IsBusy || !IsArchiveWorkspace || seconds is not { } offset)
            return;
        IsPlaying = false;
        Cursor = Math.Clamp(offset, 0, Duration);
    }

    [RelayCommand]
    private Task CompareAsync(CancellationToken token) => RunAsync("Loading selected lap traces…", async ct =>
    {
        if (DriverA is not { } a || LapA is not { } lapA)
            return "Choose a driver and a timed lap.";
        var b = DriverB;
        var lapB = LapB;
        if (offlineCopy && !data.IsSample)
        {
            LapTrace? Find(Lap lap) => offlineTraces.FirstOrDefault(trace =>
                trace.Driver.DriverNumber == lap.DriverNumber && trace.Lap.LapNumber == lap.LapNumber);
            var first = Find(lapA);
            var second = lapB is not null ? Find(lapB) : null;
            if (first is null || lapB is not null && second is null)
                return "This offline copy does not contain the selected lap traces. Open the source archive to fetch them.";
            SetTraces(first, second);
            return "Saved lap traces loaded offline.";
        }
        if (data.IsSample)
        {
            SetTraces(DemoSession.Trace(a, lapA), b is not null && lapB is not null ? DemoSession.Trace(b, lapB) : null);
            return "Demo traces loaded · simulated";
        }
        var primary = openF1.TraceAsync(data.Session, a, lapA, includeRoute: true, ct);
        var secondary = b is not null && lapB is not null
            ? LoadOptionalTraceAsync(b, lapB, ct)
            : Task.FromResult<ProviderResult<LapTrace>?>(null);
        await Task.WhenAll((Task)primary, secondary);
        ct.ThrowIfCancellationRequested();
        var trace = primary.Result.Value;
        SetTraces(trace, secondary.Result?.Value);
        var note = trace.Route.Length == 0 ? " · GPS unavailable" : "";
        if (b is not null && lapB is not null && TraceB is null)
            note += " · trace B unavailable";
        if (primary.Result.IsStale || secondary.Result?.IsStale == true)
            note += " · older cache";
        return trace.Samples.Length == 0 && (TraceB?.Samples.Length ?? 0) == 0
            ? "No recorded car samples for the selected laps" + note
            : "Lap traces ready" + note;
    }, token);

    private async Task<ProviderResult<LapTrace>?> LoadOptionalTraceAsync(Driver driver, Lap lap, CancellationToken token)
    {
        try { return await openF1.TraceAsync(data.Session, driver, lap, includeRoute: false, token); }
        catch (ProviderException) { return null; }
    }

    [RelayCommand]
    private Task LoadStandingsAsync(CancellationToken token) => RunAsync("Loading Jolpica championship standings…", async ct =>
    {
        var year = StandingsYear;
        var teams = TeamStandings;
        var result = await jolpica.StandingsAsync(year, teams, ct);
        Standings = result.Value;
        HistoryTab = 0;
        HistoryCaption = $"{year} {(teams ? "constructor" : "driver")} standings · Jolpica-F1{CacheLabel(result)}";
        return Standings.Length > 0 ? HistoryCaption : "No standings published for this selection.";
    }, token);

    [RelayCommand]
    private Task LoadCalendarAsync(CancellationToken token) => RunAsync("Loading Jolpica race calendar…", async ct =>
    {
        var year = StandingsYear;
        var result = await jolpica.CalendarAsync(year, ct);
        Calendar = result.Value;
        HistoryTab = 1;
        HistoryCaption = $"{year} race calendar · Jolpica-F1{CacheLabel(result)}";
        return Calendar.Length > 0 ? HistoryCaption : "No races found for this season.";
    }, token);

    private static string CacheLabel<T>(ProviderResult<T> result) =>
        result.IsStale ? " · older cache" : result.IsCached ? " · cached" : "";

    private async Task RunAsync(string activity, Func<CancellationToken, Task<string>> work, CancellationToken token,
        Action<string>? report = null)
    {
        if (IsBusy)
            return;
        report ??= message => Status = message;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
        IsBusy = true;
        IsPlaying = false;
        report(activity);
        try { report(await work(linked.Token)); }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { report("Request cancelled"); }
        catch (ProviderException error) { report(error.Message); }
        catch (ReviewStorageException error) { report(error.Message); }
        catch (Exception error)
        {
            storage.Log("error", "workbench_operation", error.GetType().Name);
            report("Operation failed. Check the local diagnostics for the error type.");
        }
        finally { IsBusy = false; }
    }

    public bool SavePreferences()
    {
        preferences.Workspace = Workspace;
        preferences.ShowControl = ShowControl;
        preferences.MinimizeToTray = MinimizeToTray;
        preferences.SidebarWidth = SidebarWidth;
        return storage.SavePreferences(preferences);
    }

    public void Dispose()
    {
        Live.Dispose();
        Clubs?.Dispose();
        Sim.Dispose();
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
