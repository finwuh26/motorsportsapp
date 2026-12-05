using System.Diagnostics;
using System.Globalization;
using MotorsportsApp.Data;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;
using MotorsportsApp.Services.ApiClients;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["--public-apis"])
{
    await ProbePublicApis();
    return;
}
if (args is ["--public-club"])
{
    await ProbePublicClub();
    return;
}
Console.WriteLine($"Runtime: {Environment.Version} / {Environment.OSVersion}");
var start = Stopwatch.StartNew();
var demo = DemoSession.Create();
var replay = new Replay(demo);
var empty = new HashSet<string>();
_ = replay.At(demo.Session.DateStart, empty, empty);
Console.WriteLine($"First demo build + frame: {start.Elapsed.TotalMilliseconds:0.00} ms");
var drivers = Enumerable.Range(1, 22).Select(i => new Driver(i, $"D{i}", $"Driver {i}", null, null)).ToArray();
const int ticks = 2700; // 3 hours at the documented, approximately four-second race interval cadence.
var positions = new Position[drivers.Length * ticks];
var intervals = new Interval[positions.Length];
for (var tick = 0; tick < ticks; tick++)
{
    var date = demo.Session.DateStart.AddSeconds(tick * 4d);
    for (var i = 0; i < drivers.Length; i++)
    {
        var at = tick * drivers.Length + i;
        positions[at] = new(i + 1, date, i + 1);
        intervals[at] = new(i + 1, date, null, null);
    }
}
var large = demo with
{
    Drivers = drivers, Positions = positions, Intervals = intervals,
    Session = demo.Session with { DateEnd = demo.Session.DateStart.AddHours(3) }
};
start.Restart();
replay = new Replay(large);
Console.WriteLine($"Index 22 drivers / {positions.Length + intervals.Length:N0} timing messages: {start.Elapsed.TotalMilliseconds:0.00} ms");
for (var i = 0; i < 500; i++)
    _ = replay.At(large.Session.DateStart.AddSeconds(i * 13 % 10800), empty, empty);
var times = new double[10000];
var allocated = GC.GetAllocatedBytesForCurrentThread();
for (var i = 0; i < times.Length; i++)
{
    var before = Stopwatch.GetTimestamp();
    _ = replay.At(large.Session.DateStart.AddSeconds(i * 23 % 10800), empty, empty);
    times[i] = Stopwatch.GetElapsedTime(before).TotalMicroseconds;
}
allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
Array.Sort(times);
Console.WriteLine($"Replay frame p50/p95: {times[5000]:0.00} / {times[9500]:0.00} μs; {allocated / times.Length:N0} allocated bytes/frame");
var a = demo.Drivers[0];
var b = demo.Drivers[1];
var traceA = DemoSession.Trace(a, demo.Laps.Single(lap => lap.DriverNumber == a.DriverNumber && lap.LapNumber == 9));
var traceB = DemoSession.Trace(b, demo.Laps.Single(lap => lap.DriverNumber == b.DriverNumber && lap.LapNumber == 9));
if (LapComparisonBuilder.Compare(traceA, traceB, demo).Comparison is null)
    throw new InvalidOperationException("Demo traces are not comparable.");
var compareTimes = new double[1000];
for (var i = 0; i < compareTimes.Length; i++)
{
    var before = Stopwatch.GetTimestamp();
    _ = LapComparisonBuilder.Compare(traceA, traceB, demo);
    compareTimes[i] = Stopwatch.GetElapsedTime(before).TotalMicroseconds;
}
Array.Sort(compareTimes);
Console.WriteLine($"Sector-aligned lap comparison p50/p95: {compareTimes[500]:0.00} / {compareTimes[950]:0.00} μs");
Console.WriteLine($"Headless process peak working set: {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576d:0.00} MiB");

static async Task ProbePublicApis()
{
    var path = Path.Combine(Path.GetTempPath(), "motorsports-probe-" + Guid.NewGuid().ToString("N"));
    using var client = new HttpClient(new SocketsHttpHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.GZip,
        UseCookies = false,
        AllowAutoRedirect = false
    });
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
    var token = timeout.Token;
    try
    {
        var provider = new ProviderTransport(client, new LocalStorage(path));
        var archive = new OpenF1Archive(provider);
        var jolpica = new JolpicaArchive(provider);
        var seasons = jolpica.StandingsAsync(2024, false, token);
        var calendar = jolpica.CalendarAsync(2024, token);
        var weekend = jolpica.CalendarAsync(2026, token);
        var catalog = await archive.SessionsAsync(2023, token);
        var session = catalog.Value.Single(item => item.SessionKey == 9165);
        var (race, status) = await archive.SessionAsync(session, token);
        Console.WriteLine($"OpenF1 key {session.SessionKey}: {race.Drivers.Length} drivers, {race.Positions.Length} positions, {race.Intervals.Length} intervals, {race.Laps.Length} laps, {race.Stints.Length} stints, {race.Weather.Length} weather, {race.Messages.Length} messages, {race.PitStops.Length} pits ({status})");
        var timeline = RaceTimeline.Build(race);
        var exchangeCount = timeline.Count(item => item.Kind == RaceEventKind.PositionExchange);
        var pairedCoverage = timeline.Count(item => item.BeforeGap.HasValue && item.AfterGap.HasValue);
        Console.WriteLine($"Singapore timeline: {timeline.Length} events, {exchangeCount} published exchanges, {pairedCoverage} with gap context on both sides");
        var driver = race.Drivers.Single(item => item.DriverNumber == 55);
        var lap = race.Laps.Single(item => item.DriverNumber == 55 && item.LapNumber == 12);
        var trace = await archive.TraceAsync(race.Session, driver, lap, includeRoute: true, token);
        Console.WriteLine($"OpenF1 car 55 lap 12: {trace.Value.Samples.Length} car samples and {trace.Value.Route.Length} location points");
        var contender = race.Drivers.Single(item => item.DriverNumber == 4);
        var pitCycles = PitCycleReview.Compare(race, driver, contender);
        Console.WriteLine($"Singapore pit cycles, cars 55/4: {pitCycles.Length} matched, {pitCycles.Count(cycle => cycle.Change.HasValue)} with measured gap change");
        foreach (var cycle in pitCycles)
            Console.WriteLine($"  Stop laps {cycle.A.LapNumber}/{cycle.B.LapNumber}, gap B − A {cycle.GapBefore:+0.0;-0.0;0.0}s to {cycle.GapAfter:+0.0;-0.0;0.0}s, {cycle.Messages.Length} messages");
        var contenderLap = race.Laps.Single(item => item.DriverNumber == 4 && item.LapNumber == 12);
        var traceB = await archive.TraceAsync(race.Session, contender, contenderLap, includeRoute: false, token);
        var comparison = LapComparisonBuilder.Compare(trace.Value, traceB.Value, race);
        if (comparison.Comparison is { } aligned)
            Console.WriteLine($"Singapore lap 12, cars 55/4: {aligned.Points.Count} estimated delta points; finish B − A {aligned.Points[^1].Delta:+0.000;-0.000;0.000}s");
        else
            Console.WriteLine($"Singapore lap 12: {comparison.Note}");
        Console.WriteLine($"Singapore classification: {race.Results.Length} rows, winner car {race.Results.Single(item => item.Position == 1).DriverNumber}");
        var gridSession = catalog.Value.Single(item => item.SessionKey == 7787);
        var gridRace = await archive.SessionAsync(gridSession, token);
        Console.WriteLine($"{gridRace.Data.Session.CircuitShortName} grid {gridSession.SessionKey}: {gridRace.Data.StartingGrid.Length} listed slots");
        var loadedReview = new SavedReview(race, 600, trace.Value, traceB.Value, [new(600, "Singapore review")]);
        var reviews = new SavedReviews(new LocalStorage(path));
        var saveWatch = Stopwatch.StartNew();
        await reviews.SaveAsync(loadedReview, token);
        var saveMilliseconds = saveWatch.Elapsed.TotalMilliseconds;
        saveWatch.Restart();
        var reopened = await new SavedReviews(new LocalStorage(path)).OpenAsync(session.SessionKey, token);
        var openMilliseconds = saveWatch.Elapsed.TotalMilliseconds;
        var stored = (await reviews.ListAsync(token)).Single();
        var reviewMatches = reopened.Cursor == 600 && reopened.TraceA?.Samples.Length == trace.Value.Samples.Length
            && reopened.TraceB?.Samples.Length == traceB.Value.Samples.Length
            && reopened.Bookmarks.Single().Label == "Singapore review" && reopened.Data.Intervals.Length == race.Intervals.Length
            && RaceTimeline.Build(reopened.Data).SequenceEqual(timeline);
        Console.WriteLine($"Offline copy: {stored.Bytes:N0} bytes compressed, save {saveMilliseconds:0.0} ms, reopen {openMilliseconds:0.0} ms, verified {reviewMatches}");
        var standings = await seasons;
        var races = await calendar;
        Console.WriteLine($"Jolpica 2024: {standings.Value.Length} driver standings, {races.Value.Length} races");
        var abuDhabi = (await weekend).Value.Single(item => item.Name.Contains("Abu Dhabi", StringComparison.Ordinal));
        var timedSessions = abuDhabi.Sessions.Count(item => item.Start.HasValue);
        Console.WriteLine($"Jolpica {abuDhabi.Name} 2026: {timedSessions} timed sessions, race at {abuDhabi.Date:yyyy-MM-dd HH:mm} UTC");
        if (timedSessions < 5 || pairedCoverage == 0 || exchangeCount == 0 || race.Positions.Length == 0 || race.Intervals.Length == 0 || race.PitStops.Length == 0
            || trace.Value.Samples.Length == 0 || trace.Value.Route.Length == 0
            || standings.Value.Length == 0 || races.Value.Length == 0
            || comparison.Comparison is null || race.Results.Length == 0 || gridRace.Data.StartingGrid.Length == 0 || !reviewMatches)
            Environment.ExitCode = 1;
    }
    finally
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
    }
}


static async Task ProbePublicClub()
{
    var root = Path.Combine(Path.GetTempPath(), "motorsports-club-probe-" + Guid.NewGuid().ToString("N"));
    using var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
    using var time = new CancellationTokenSource(TimeSpan.FromSeconds(50));
    try
    {
        var club = new OpenClubTiming(new ProviderTransport(client, new LocalStorage(root)));
        var directory = await club.DiscoverAsync(includeDemos: true, time.Token);
        var demo = directory.FirstOrDefault(item => item.IsDemo && item.Status == "live");
        Console.WriteLine($"Open Live Timing: {directory.Length} public pages, {directory.Count(item => !item.IsDemo && item.Status == "live")} live non-demo pages.");
        if (demo is null)
        {
            Console.WriteLine("No provider demo available to verify snapshot parsing.");
            Environment.ExitCode = 1;
            return;
        }
        var frame = await club.SnapshotAsync(demo, time.Token);
        Console.WriteLine($"Provider demo: {frame.Drivers.Length} timing rows; timestamp present: {frame.UpdatedAt.HasValue}.");
        if (frame.Drivers.Length == 0 || !frame.UpdatedAt.HasValue)
            Environment.ExitCode = 1;
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}
