using System.Globalization;
using System.Text;
using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public static class WeekendCalendar
{
    public static byte[] Create(CalendarRace race, DateTimeOffset generatedAt)
    {
        var output = new StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Motorsports Workbench//Weekend schedule//EN\r\n");
        foreach (var session in race.Sessions)
        {
            if (session.Start is not { } start)
                continue;
            var key = Uri.EscapeDataString(session.Name.ToLowerInvariant()).Replace("%20", "-");
            output.Append("BEGIN:VEVENT\r\n");
            WriteLine(output, FormattableString.Invariant($"UID:{start.UtcDateTime.Year}-{race.Round}-{key}@motorsports-workbench.local"));
            WriteLine(output, $"DTSTAMP:{Utc(generatedAt)}");
            WriteLine(output, $"DTSTART:{Utc(start)}");
            WriteLine(output, $"SUMMARY:{Escape($"{race.Name} · {session.Name}")}");
            if (!string.IsNullOrWhiteSpace(race.Circuit))
                WriteLine(output, $"LOCATION:{Escape(race.Circuit)}");
            WriteLine(output, "DESCRIPTION:Jolpica-F1 scheduled start. Session times can change.");
            output.Append("END:VEVENT\r\n");
        }
        output.Append("END:VCALENDAR\r\n");
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    private static string Utc(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\r\n", "\n").Replace('\r', '\n')
        .Replace("\n", "\\n").Replace(";", "\\;").Replace(",", "\\,");

    private static void WriteLine(StringBuilder output, string line)
    {
        var length = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (length + rune.Utf8SequenceLength > 75)
            {
                output.Append("\r\n ");
                length = 1;
            }
            output.Append(rune.ToString());
            length += rune.Utf8SequenceLength;
        }
        output.Append("\r\n");
    }
}
