using System.Globalization;
using System.Text;
using System.Text.Json;
using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public static class Export
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static byte[] SessionJson(SessionData data, DateTimeOffset at, LapTrace? first, LapTrace? second) =>
        JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, frameUtc = at, session = data, traceA = first, traceB = second });

    public static byte[] TimingCsv(SessionData data, DateTimeOffset time, IReadOnlyList<TimingRow> rows)
    {
        var output = new StringBuilder("source,session_key,utc,position,driver_number,driver,team,gap,interval,last_lap,s1,s2,s3,compound,tyre_age\r\n");
        foreach (var row in rows)
        {
            Append(output, data.Source, data.Session.SessionKey, time, row.Position, row.Driver.DriverNumber,
                row.Driver.NameAcronym, row.Driver.TeamName, row.Gap, row.Interval, row.LastLap?.LapDuration,
                row.LastLap?.Sector1, row.LastLap?.Sector2, row.LastLap?.Sector3, row.Compound, row.TyreAge);
        }
        return Encoding.UTF8.GetBytes(output.ToString());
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
