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
    private readonly CancellationTokenSource lifetime = new();
    private double sidebarWidth;
    private SessionData data;
    private Replay replay;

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
    [ObservableProperty] private ClassificationRow[] classification = [];
    [ObservableProperty] private Standing[] standings = [];
    [ObservableProperty] private CalendarRace[] calendar = [];
    [ObservableProperty] private bool teamStandings;
    [ObservableProperty] private int historyTab;
    [ObservableProperty] private string historyCaption = "Choose a season and load standings or its race calendar.";

    public WorkbenchViewModel(OpenF1Archive openF1, JolpicaArchive jolpica, LocalStorage storage,
        LiveWorkspaceViewModel live)
    {
        this.openF1 = openF1;
        this.jolpica = jolpica;
        this.storage = storage;
        Live = live;
        preferences = storage.LoadPreferences<Preferences>();
        preferences.Drivers = new HashSet<string>(preferences.Drivers ?? [], StringComparer.OrdinalIgnoreCase);
        preferences.Teams = new HashSet<string>(preferences.Teams ?? [], StringComparer.OrdinalIgnoreCase);
        sidebarWidth = double.IsFinite(preferences.SidebarWidth) ? Math.Clamp(preferences.SidebarWidth, 250, 560) : 350;
        workspace = Math.Clamp(preferences.Workspace, 0, LiveWorkspace);
        showControl = preferences.ShowControl;
        minimizeToTray = preferences.MinimizeToTray;
        data = DemoSession.Create();
        replay = new Replay(data);
        UseSession(data);
    }

    public const int LiveWorkspace = 6;
    public LiveWorkspaceViewModel Live { get; }
    public bool IsArchiveWorkspace => Workspace != LiveWorkspace;
    public bool IsLiveWorkspace => !IsArchiveWorkspace;

    public SessionData Data => data;
    public Driver[] Drivers => data.Drivers;
    public string CircuitName => data.Session.CircuitShortName ?? "Unknown circuit";
    public string SessionLabel => data.IsSample ? "Fictional 12-lap race" :
        $"{data.Session.SessionName}  ·  {data.Session.DateStart:dd MMM yyyy} UTC";
    public string Source => data.Source;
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
        if (value == LiveWorkspace)
            IsPlaying = false;
    }

    partial void OnCursorChanged(double value) => UpdateFrame();
    partial void OnIsPlayingChanged(bool value) => OnPropertyChanged(nameof(PlaybackLabel));
    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(CanOpenArchive));
    }
    partial void OnSelectedSessionChanged(SessionInfo? value) => OnPropertyChanged(nameof(CanOpenArchive));
    partial void OnSelectedRowChanged(TimingRow? value) => OnPropertyChanged(nameof(FavouritesLabel));
    partial void OnComparisonChanged(LapComparison? value) => OnPropertyChanged(nameof(CanAlign));
    partial void OnExcludePitAndOpeningChanged(bool value) => UpdatePace();
    partial void OnDriverAChanged(Driver? value)
    {
        LapsA = LapsFor(value);
        LapA = PickLap(LapsA);
        UpdatePace();
    }
    partial void OnDriverBChanged(Driver? value)
    {
        LapsB = LapsFor(value);
        LapB = PickLap(LapsB);
        UpdatePace();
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

    private void UseSession(SessionData session)
    {
        IsPlaying = false;
        data = session;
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
        Cursor = session.IsSample ? Math.Min(544, Duration) : Duration;
        UpdateFrame();
        if (session.IsSample && DriverA is { } a && DriverB is { } b && LapA is { } lapA && LapB is { } lapB)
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
        Timing = frame.Rows;
        SelectedRow = frame.Rows.FirstOrDefault(row => row.Driver.DriverNumber == number);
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
    private Task CompareAsync(CancellationToken token) => RunAsync("Loading selected lap traces…", async ct =>
    {
        if (DriverA is not { } a || LapA is not { } lapA)
            return "Choose a driver and a timed lap.";
        var b = DriverB;
        var lapB = LapB;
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

    private async Task RunAsync(string activity, Func<CancellationToken, Task<string>> work, CancellationToken token)
    {
        if (IsBusy)
            return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
        IsBusy = true;
        IsPlaying = false;
        Status = activity;
        try { Status = await work(linked.Token); }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { Status = "Request cancelled"; }
        catch (ProviderException error) { Status = error.Message; }
        catch (Exception error)
        {
            storage.Log("error", "workbench_operation", error.GetType().Name);
            Status = "Operation failed. Check the local diagnostics for the error type.";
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
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
