using System.Globalization;
using System.Text;
using System.Text.Json;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Services.Analysis;

public sealed record LiveTimingSnapshot(int SessionKey, DateTimeOffset CapturedAt, DateTimeOffset LatestTimingAt,
    DateTimeOffset? LastResponseAt, string Connection, IReadOnlyList<TimingRow> Rows);

public static class Export
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static byte[] SessionJson(SessionData data, DateTimeOffset at, LapTrace? first, LapTrace? second) =>
        JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, frameUtc = at, session = data, traceA = first, traceB = second });

    public static byte[] TimingCsv(SessionData data, DateTimeOffset time, IReadOnlyList<TimingRow> rows)
    {
        var output = new StringBuilder("source,session_key,utc,position,driver_number,driver,team,gap,interval,last_lap,s1,s2,s3,compound,tyre_age\r\n");
        AppendTimingRows(output, rows, [data.Source, data.Session.SessionKey, time]);
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static byte[] LiveTimingCsv(LiveTimingSnapshot snapshot)
    {
        var output = new StringBuilder("source,session_key,captured_utc,latest_timing_utc,last_response_utc,connection,position,driver_number,driver,team,gap,interval,last_lap,s1,s2,s3,compound,tyre_age\r\n");
        AppendTimingRows(output, snapshot.Rows, ["OPENF1 · LIVE SNAPSHOT", snapshot.SessionKey, snapshot.CapturedAt,
            snapshot.LatestTimingAt, snapshot.LastResponseAt, snapshot.Connection]);
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    private static void AppendTimingRows(StringBuilder output, IReadOnlyList<TimingRow> rows, object?[] prefix)
    {
        foreach (var row in rows)
            Append(output, [..prefix, row.Position, row.Driver.DriverNumber, row.Driver.NameAcronym, row.Driver.TeamName,
                row.Gap, row.Interval, row.LastLap?.LapDuration, row.LastLap?.Sector1, row.LastLap?.Sector2,
                row.LastLap?.Sector3, row.Compound, row.TyreAge]);
    }

    public static byte[] TelemetryCsv(SessionData data, IEnumerable<LapTrace> traces)
    {
        var output = new StringBuilder("source,session_key,utc,driver_number,lap,elapsed_seconds,speed_kmh,throttle_pct,brake,gear,rpm,drs_code\r\n");
        foreach (var trace in traces)
        foreach (var sample in trace.Samples)
        {
            var elapsed = (sample.Date - trace.Lap.DateStart!.Value).TotalSeconds;
            Append(output, data.Source, data.Session.SessionKey, sample.Date, trace.Driver.DriverNumber,
                trace.Lap.LapNumber, elapsed, sample.Speed, sample.Throttle, sample.Brake, sample.NGear, sample.Rpm, sample.Drs);
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static byte[] DeltaCsv(SessionData data, LapComparison comparison)
    {
        var output = new StringBuilder("source,session_key,method,driver_a,lap_a,driver_b,lap_b,estimated_lap_percent,elapsed_a_s,elapsed_b_s,delta_b_minus_a_s\r\n");
        foreach (var point in comparison.Points)
            Append(output, data.Source, data.Session.SessionKey, "speed_integrated_sector_aligned_v1",
                comparison.A.Driver.DriverNumber, comparison.A.Lap.LapNumber, comparison.B.Driver.DriverNumber,
                comparison.B.Lap.LapNumber, Math.Round(point.Progress * 100, 4), Math.Round(point.SecondsA, 4),
                Math.Round(point.SecondsB, 4), Math.Round(point.Delta, 4));
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static byte[] PaceCsv(SessionData data, IReadOnlyList<PaceSeries> series)
    {
        var output = new StringBuilder("source,session_key,series,driver_number,lap,lap_seconds,compound,pit_lane,opening_race_lap\r\n");
        for (var index = 0; index < series.Count; index++)
        foreach (var point in series[index].Points)
            Append(output, data.Source, data.Session.SessionKey, index == 0 ? "A" : "B", series[index].Driver?.DriverNumber,
                point.Lap, point.Seconds, point.Compound, point.PitLane ? 1 : 0, point.OpeningLap ? 1 : 0);
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static byte[] PitCyclesCsv(SessionData data, IReadOnlyList<PitCycle> cycles)
    {
        var output = new StringBuilder("source,session_key,method,driver_a,stop_lap_a,stop_utc_a,driver_b,stop_lap_b,stop_utc_b,review_before_utc,review_after_utc,gap_before_b_minus_a_s,gap_after_b_minus_a_s,gap_change_s,race_control_messages\r\n");
        foreach (var cycle in cycles)
            Append(output, data.Source, data.Session.SessionKey, "openf1_reported_gap_difference_v1",
                cycle.A.DriverNumber, cycle.A.LapNumber, cycle.A.Date, cycle.B.DriverNumber, cycle.B.LapNumber,
                cycle.B.Date, cycle.Before, cycle.After, cycle.GapBefore, cycle.GapAfter, cycle.Change,
                string.Join(" | ", cycle.Messages));
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static byte[] RaceTimelineCsv(SessionData data, IReadOnlyList<RaceEvent> events)
    {
        var output = new StringBuilder("source,session_key,utc,elapsed_s,category,driver,other_driver,detail,gap_b_minus_a_before_s,gap_b_minus_a_after_s,gap_change_s\r\n");
        foreach (var item in events)
            Append(output, data.Source, data.Session.SessionKey, item.At, item.Seconds,
                item.Category, item.Driver, item.OtherDriver, item.Detail, item.BeforeGap, item.AfterGap, item.GapChange);
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static byte[] SimTelemetryCsv(IReadOnlyList<SimTelemetryFrame> samples)
    {
        var output = new StringBuilder("source,udp_format,session_uid,frame,received_utc,game_seconds,speed_kmh,throttle_pct,brake_pct,gear,rpm\r\n");
        foreach (var item in samples)
            Append(output, "LOCAL GAMEPLAY · UDP", item.Format, item.Session, item.Frame, item.ReceivedAt,
                item.SessionSeconds, item.Speed, item.Throttle * 100, item.Brake * 100, item.Gear, item.Rpm);
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    private static void Append(StringBuilder output, params object?[] fields)
    {
        for (var i = 0; i < fields.Length; i++)
        {
            if (i > 0)
                output.Append(',');
            switch (fields[i])
            {
                case null:
                    break;
                case DateTimeOffset time:
                    output.Append(time.UtcDateTime.ToString("O", Invariant));
                    break;
                case string text:
                    // Spreadsheet applications can execute strings starting with formula markers.
                    if (text.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@' ||
                        text.FirstOrDefault() is '\t' or '\r' or '\n')
                        text = "'" + text;
                    output.Append('"').Append(text.Replace("\"", "\"\"")).Append('"');
                    break;
                case IFormattable value:
                    output.Append(value.ToString(null, Invariant));
                    break;
            }
        }
        output.Append("\r\n");
    }
}
