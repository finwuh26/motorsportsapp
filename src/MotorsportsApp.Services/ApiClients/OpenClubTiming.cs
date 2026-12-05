using System.Text.Json;

namespace MotorsportsApp.Services.ApiClients;

public sealed record ClubListing(string Slug, string Title, string Status, bool IsDemo, DateTimeOffset? StartsAt)
{
    public string Schedule => StartsAt is { } at ? $"{at.ToLocalTime():ddd dd MMM HH:mm} local" : "";
    public string Label => $"{(IsDemo ? "Demo · " : "")}{Title} · {Status}";
}

public sealed record ClubTimingRow(int? Position, string Number, string Class, int? Laps, string Last,
    string Best, string Gap, string Interval);

public sealed record ClubTimingFrame(DateTimeOffset? UpdatedAt, string Track, string Run, string Flag,
    ClubTimingRow[] Drivers);

public sealed class OpenClubTiming(ProviderTransport transport)
{
    public Task<ClubListing[]> DiscoverAsync(bool includeDemos, CancellationToken token) =>
        transport.ReadClubAsync(new Uri($"https://openlivetiming.com/api/directory?limit=50&includeDemos={includeDemos.ToString().ToLowerInvariant()}"),
            bytes =>
            {
                using var document = JsonDocument.Parse(bytes);
                var items = Field(document.RootElement, "entries");
                if (items.ValueKind != JsonValueKind.Array)
                    throw new JsonException();
                return items.EnumerateArray().Take(50).Select(ReadListing).OfType<ClubListing>()
                    .Where(item => includeDemos || !item.IsDemo).DistinctBy(item => item.Slug).ToArray();
            }, token);

    public Task<ClubTimingFrame> SnapshotAsync(ClubListing listing, CancellationToken token)
    {
        if (!ValidSlug(listing.Slug))
            throw new ArgumentException("Invalid timing page slug.", nameof(listing));
        return transport.ReadClubAsync(new Uri($"https://openlivetiming.com/api/instances/{listing.Slug}/race/fullstate"),
            bytes =>
            {
                using var document = JsonDocument.Parse(bytes);
                var state = Field(document.RootElement, "state");
                var session = Field(state, "session");
                var roster = Field(state, "drivers");
                if (session.ValueKind != JsonValueKind.Object || roster.ValueKind != JsonValueKind.Object)
                    throw new JsonException();
                var rows = roster.EnumerateObject().Take(300)
                    .Select(driver => ReadDriver(driver.Value)).OfType<ClubTimingRow>()
                    .OrderBy(item => item.Position ?? int.MaxValue).ToArray();
                return new ClubTimingFrame(Date(document.RootElement, "timestamp"), Text(session, "trackName", 100),
                    Text(session, "runName", 100), Flag(session), rows);
            }, token);
    }

    private static ClubListing? ReadListing(JsonElement item)
    {
        var slug = Text(item, "slug", 64);
        var title = Text(item, "title", 120);
        var status = Text(item, "status", 16);
        var demo = Field(item, "isDemo");
        return ValidSlug(slug) && title.Length != 0 && status is ("live" or "upcoming" or "recent") &&
            demo.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? new(slug, title, status, demo.GetBoolean(), Date(item, "startsAtUtc"))
            : null;
    }

    private static ClubTimingRow? ReadDriver(JsonElement item)
    {
        var number = Text(item, "number", 16);
        return number.Length == 0 ? null : new(Count(item, "position", 1, 1000), number,
            Text(item, "className", 35), Count(item, "laps", 0, 100000), Text(item, "lastTime", 30),
            Text(item, "bestTime", 30), Text(item, "gap", 24), Text(item, "interval", 24));
    }

    private static bool ValidSlug(string text) => text.Length is >= 2 and <= 64 &&
        text[0] != '-' && text[^1] != '-' && text.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    private static JsonElement Field(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) ? value : default;

    private static string Text(JsonElement item, string key, int max)
    {
        var value = Field(item, key);
        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
        return OpenF1Archive.IsText(text, max) ? text! : "";
    }

    private static string Flag(JsonElement session) => Field(session, "flag").ValueKind == JsonValueKind.Number
        ? $"Code {Text(session, "flag", 12)}" : Text(session, "flag", 24);

    private static int? Count(JsonElement item, string key, int min, int max)
    {
        return int.TryParse(Text(item, key, 10), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var number) && number >= min && number <= max
            ? number : null;
    }

    private static DateTimeOffset? Date(JsonElement item, string key)
    {
        var value = Field(item, key);
        return value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var date) &&
            date.Year is >= 2020 and <= 2100 ? date.ToUniversalTime() : null;
    }
}
