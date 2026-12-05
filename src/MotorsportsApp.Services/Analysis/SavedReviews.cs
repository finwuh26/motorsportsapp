using System.IO.Compression;
using System.Text.Json;
using MotorsportsApp.Data;
using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public sealed record ReviewBookmark(double Seconds, string Label)
{
    public string DisplayName => $"{TimeSpan.FromSeconds(Seconds):hh\\:mm\\:ss}  {Label}";
}

public sealed record SavedReview(SessionData Data, double Cursor, LapTrace? TraceA, LapTrace? TraceB,
    ReviewBookmark[] Bookmarks);

public sealed class ReviewStorageException(string message) : Exception(message);

public sealed class SavedReviews(LocalStorage storage, TimeProvider? time = null)
{
    public const int BookmarkLimit = 100;
    private const int MaxDecodedBytes = 64 * 1024 * 1024;
    private const int Schema = 1;
    private static readonly JsonSerializerOptions Json = new() { MaxDepth = 32 };
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public Task<LocalStorage.SavedSessionInfo[]> ListAsync(CancellationToken token) => storage.ListSavedAsync(token);
    public Task<bool> RemoveAsync(int key, CancellationToken token) => storage.DeleteSavedAsync(key, token);

    public async Task SaveAsync(SavedReview review, CancellationToken token)
    {
        var session = review.Data.Session;
        var body = await Task.Run(() =>
        {
            Validate(review, session.SessionKey);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Envelope(Schema, review), Json);
            if (bytes.Length > MaxDecodedBytes)
                throw new ReviewStorageException("This session is too large for an offline copy.");
            using var destination = new MemoryStream();
            using (var compression = new BrotliStream(destination, CompressionLevel.Fastest, leaveOpen: true))
                compression.Write(bytes);
            return destination.ToArray();
        }, token).ConfigureAwait(false);
        var title = review.Data.IsSample ? "Meridian Circuit · Simulated demo" :
            $"{session.CircuitShortName ?? "Session"} · {session.SessionName ?? "Archive"}";
        if (body.Length > LocalStorage.SavedSessionMaxBytes)
            throw new ReviewStorageException("This session is too large for an offline copy.");
        if (!await storage.StoreSavedAsync(session.SessionKey, title, session.DateStart, clock.GetUtcNow(), body, token)
                .ConfigureAwait(false))
            throw new ReviewStorageException("Offline library is full. Remove a saved copy to free space.");
    }

    public async Task<SavedReview> OpenAsync(int key, CancellationToken token)
    {
        var bytes = await storage.ReadSavedAsync(key, token).ConfigureAwait(false);
        if (bytes is null)
            throw new ReviewStorageException("That offline copy is unavailable.");
        return await Task.Run(() =>
        {
            try
            {
                using var compressed = new MemoryStream(bytes);
                using var input = new BrotliStream(compressed, CompressionMode.Decompress);
                using var decoded = new MemoryStream();
                var buffer = new byte[32768];
                int count;
                while ((count = input.Read(buffer)) != 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (decoded.Length + count > MaxDecodedBytes)
                        throw new InvalidDataException();
                    decoded.Write(buffer, 0, count);
                }
                var envelope = JsonSerializer.Deserialize<Envelope>(
                    decoded.GetBuffer().AsSpan(0, checked((int)decoded.Length)), Json);
                if (envelope is not { Version: Schema, Review: { } review })
                    throw new InvalidDataException();
                Validate(review, key);
                return review;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or JsonException or InvalidOperationException)
            {
                throw new ReviewStorageException("This offline copy is damaged or uses an unsupported format.");
            }
        }, token).ConfigureAwait(false);
    }

    private static void Validate(SavedReview review, int key)
    {
        if (review.Data is not { Session: { } session, Drivers: { Length: > 0 }, Positions: not null,
                Intervals: not null, Laps: not null, Stints: not null, Weather: not null, Messages: not null,
                PitStops: not null, Results: not null, StartingGrid: not null, PositionExchanges: not null } data
            || session.SessionKey != key || key < 0 || (data.IsSample != (key == 0)) ||
            session.DateStart.Year is < 2023 or > 2100 ||
            session.DateEnd <= session.DateStart || session.DateEnd - session.DateStart > TimeSpan.FromHours(10) ||
            !double.IsFinite(review.Cursor) || review.Cursor < 0 || review.Cursor > (session.DateEnd - session.DateStart).TotalSeconds + .001 ||
            review.Bookmarks is not { Length: <= BookmarkLimit } ||
            review.Bookmarks.Any(mark => !ValidBookmark(mark, session)) ||
            data.Drivers.Any(driver => driver is null || driver.DriverNumber is < 1 or > 999) ||
            data.Drivers.Select(driver => driver.DriverNumber).Distinct().Count() != data.Drivers.Length ||
            data.Laps.Any(lap => lap is null || lap.LapDuration is < 0 or > 14400 ||
                lap.DateStart is { Year: < 2023 or > 2100 }) ||
            data.PositionExchanges.Any(item => item is null || item.SessionKey != key ||
                item.Date < session.DateStart || item.Date > session.DateEnd ||
                item.OvertakingDriverNumber is < 1 or > 999 || item.OvertakenDriverNumber is < 1 or > 999 ||
                item.OvertakingDriverNumber == item.OvertakenDriverNumber || item.Position is < 1 or > 100) ||
            !ValidTrace(review.TraceA) || !ValidTrace(review.TraceB))
            throw new ReviewStorageException("This offline copy has invalid session data.");
    }

    private static bool ValidTrace(LapTrace? trace) => trace is null ||
        trace is { Driver.DriverNumber: >= 1 and <= 999, Lap.DateStart: not null, Lap.LapDuration: > 0 and <= 900,
            Samples: { Length: <= 20000 }, Route: { Length: <= 20000 } }
        && trace.Driver.DriverNumber == trace.Lap.DriverNumber
        && trace.Samples.All(sample => sample is not null) && trace.Route.All(point => point is not null);

    private static bool ValidBookmark(ReviewBookmark? mark, SessionInfo session) =>
        mark is { Label.Length: >= 1 and <= 72 } && double.IsFinite(mark.Seconds) && mark.Seconds >= 0 &&
        mark.Seconds <= (session.DateEnd - session.DateStart).TotalSeconds && !mark.Label.Any(char.IsControl);

    private sealed record Envelope(int Version, SavedReview Review);
}
