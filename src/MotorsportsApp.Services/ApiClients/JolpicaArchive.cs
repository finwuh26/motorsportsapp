using System.Globalization;
using System.Text.Json;
using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.ApiClients;

public sealed class JolpicaArchive(ProviderTransport transport)
{
    public Task<ProviderResult<Standing[]>> StandingsAsync(int year, bool teams, CancellationToken token)
    {
        Validate(year);
        var name = teams ? "constructorstandings" : "driverstandings";
        var collection = teams ? "ConstructorStandings" : "DriverStandings";
        return transport.ReadAsync(new Uri(FormattableString.Invariant(
            $"https://api.jolpi.ca/ergast/f1/{year}/{name}/?limit=100")), TimeSpan.FromHours(8), bytes =>
        {
            using var document = JsonDocument.Parse(bytes);
            var lists = Element(Element(Element(document.RootElement, "MRData"), "StandingsTable"), "StandingsLists");
            if (lists.ValueKind != JsonValueKind.Array)
                throw new JsonException();
            if (lists.GetArrayLength() == 0)
                return [];
            var standings = Element(lists[0], collection);
            if (standings.ValueKind != JsonValueKind.Array)
                throw new JsonException();
            var rows = new List<Standing>();
            foreach (var item in standings.EnumerateArray())
            {
                if (!Int(item, "position", out var position) || position is < 1 or > 100
                    || !Int(item, "wins", out var wins) || wins < 0
                    || !decimal.TryParse(Text(item, "points"), CultureInfo.InvariantCulture, out var points))
                    continue;
                if (teams)
                {
                    var team = Text(Element(item, "Constructor"), "name");
                    if (team.Length > 0)
                        rows.Add(new(position, team, team, points, wins));
                    continue;
                }
                var driver = Element(item, "Driver");
                var fullName = (Text(driver, "givenName") + " " + Text(driver, "familyName")).Trim();
                var constructors = Element(item, "Constructors");
                var teamNames = constructors.ValueKind == JsonValueKind.Array
                    ? string.Join(", ", constructors.EnumerateArray().Select(team => Text(team, "name")).Where(team => team.Length > 0))
                    : "";
                if (fullName.Length > 0)
                    rows.Add(new(position, fullName, teamNames, points, wins));
            }
            return rows.OrderBy(row => row.Position).ToArray();
        }, token);
    }

    public Task<ProviderResult<CalendarRace[]>> CalendarAsync(int year, CancellationToken token)
    {
        if (year < 1950 || year > DateTime.UtcNow.Year + 1)
            throw new ArgumentOutOfRangeException(nameof(year));
        return transport.ReadAsync(new Uri(FormattableString.Invariant($"https://api.jolpi.ca/ergast/f1/{year}/?limit=100")),
            year >= DateTime.UtcNow.Year ? TimeSpan.FromHours(1) : TimeSpan.FromHours(8), bytes =>
            {
                using var document = JsonDocument.Parse(bytes);
                var races = Element(Element(Element(document.RootElement, "MRData"), "RaceTable"), "Races");
                if (races.ValueKind != JsonValueKind.Array)
                    throw new JsonException();
                var rows = new List<CalendarRace>();
                foreach (var item in races.EnumerateArray())
                {
                    var name = Text(item, "raceName");
                    var circuit = Text(Element(item, "Circuit"), "circuitName");
                    if (!Int(item, "round", out var round) || round is < 1 or > 100 || name.Length == 0 ||
                        ReadSession(item, "Race", year) is not { } race)
                        continue;
                    var schedule = new (string Key, string Name)[]
                    {
                        ("FirstPractice", "Practice 1"), ("SecondPractice", "Practice 2"),
                        ("ThirdPractice", "Practice 3"), ("SprintShootout", "Sprint Shootout"),
                        ("SprintQualifying", "Sprint Qualifying"), ("Sprint", "Sprint"),
                        ("Qualifying", "Qualifying")
                    };
                    var sessions = schedule.Select(entry => ReadSession(Element(item, entry.Key), entry.Name, year))
                        .OfType<ScheduledSession>().Append(race)
                        .OrderBy(session => session.Day).ThenBy(session => session.Start is null)
                        .ThenBy(session => session.Start).ToArray();
                    rows.Add(new(round, name, circuit,
                        race.Start ?? new DateTimeOffset(race.Day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero))
                        { Sessions = sessions });
                }
                return rows.OrderBy(row => row.Round).ToArray();
            }, token);
    }

    private static ScheduledSession? ReadSession(JsonElement row, string name, int year)
    {
        if (!DateOnly.TryParseExact(Text(row, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var day) || day.Year != year)
            return null;
        var time = Text(row, "time");
        var start = TimeOnly.TryParseExact(time, ["HH:mm:ss'Z'", "HH:mm'Z'"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var clock) ? new DateTimeOffset(day.ToDateTime(clock), TimeSpan.Zero) : (DateTimeOffset?)null;
        return new(name, day, start);
    }

    private static void Validate(int year)
    {
        if (year < 1950 || year > DateTime.UtcNow.Year)
            throw new ArgumentOutOfRangeException(nameof(year));
    }

    private static JsonElement Element(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) ? value : default;

    private static string Text(JsonElement parent, string name)
    {
        var element = Element(parent, name);
        if (element.ValueKind == JsonValueKind.Number)
            return element.GetRawText();
        if (element.ValueKind != JsonValueKind.String || element.GetString() is not { Length: <= 120 } text ||
            text.Any(char.IsControl))
            return "";
        return text;
    }

    private static bool Int(JsonElement parent, string name, out int value) =>
        int.TryParse(Text(parent, name), CultureInfo.InvariantCulture, out value);
}
