using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MotorsportsApp.Data;

namespace MotorsportsApp.Services.ApiClients;

public sealed class ProviderException(string message) : Exception(message);
public sealed class LiveAccessException(string message) : Exception(message);
public sealed class ClubPageUnavailableException(string message) : Exception(message);
public record ProviderResult<T>(T Value, bool IsCached = false, bool IsStale = false);

public sealed class ProviderTransport(HttpClient client, LocalStorage storage, TimeProvider? clock = null)
{
    private const int MaximumResponseSize = 12 * 1024 * 1024;
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly Gate openF1 = new(TimeSpan.FromMilliseconds(2100));
    private readonly Gate clubs = new(TimeSpan.FromSeconds(5));
    private readonly Gate jolpica = new(TimeSpan.FromMilliseconds(7500));

    public async Task<ProviderResult<T>> ReadAsync<T>(Uri uri, TimeSpan freshness, Func<byte[], T> parse,
        CancellationToken token)
    {
        var gate = uri switch
        {
            { Scheme: "https", Host: "api.openf1.org", IsDefaultPort: true } => openF1,
            { Scheme: "https", Host: "api.jolpi.ca", IsDefaultPort: true } => jolpica,
            _ => throw new ArgumentException("Unknown data provider.", nameof(uri))
        };
        var key = uri.AbsoluteUri;
        LocalStorage.CachedResponse? cached = null;
        try { cached = await storage.GetAsync(key, token).ConfigureAwait(false); }
        catch (Exception error) when (IsStorageError(error))
        {
            storage.Log("warning", "cache_read", error.GetType().Name);
        }

        if (cached is not null && clock.GetUtcNow() - cached.StoredAt < freshness
            && TryReadCache(cached, parse, out var current))
            return new(current, IsCached: true);

        try
        {
            var body = await RequestAsync(uri, gate, token).ConfigureAwait(false);
            var value = await Task.Run(() => parse(body), token).ConfigureAwait(false);
            try { await storage.PutAsync(key, body, clock.GetUtcNow(), token).ConfigureAwait(false); }
            catch (Exception error) when (IsStorageError(error))
            {
                storage.Log("warning", "cache_write", error.GetType().Name);
            }
            return new(value);
        }
        catch (Exception error) when (!token.IsCancellationRequested &&
            (error is HttpRequestException or IOException or JsonException or OperationCanceledException or ProviderException))
        {
            storage.Log("warning", uri.Host, error.GetType().Name);
            if (cached is not null && TryReadCache(cached, parse, out var stale))
                return new(stale, IsCached: true, IsStale: true);
            if (error is ProviderException known)
                throw known;
            throw new ProviderException($"Could not read {uri.Host}. Check your connection or open the offline demo.");
        }
    }

    internal async Task<T> ReadLiveAsync<T>(Uri uri, string token, Func<byte[], T> parse, CancellationToken cancellation)
    {
        if (uri is not { Scheme: "https", Host: "api.openf1.org", IsDefaultPort: true } || uri.UserInfo.Length > 0 ||
            !uri.AbsolutePath.StartsWith("/v1/", StringComparison.Ordinal))
            throw new ArgumentException("Unknown live data endpoint.", nameof(uri));
        try
        {
            var bytes = await RequestAsync(uri, openF1, cancellation, token).ConfigureAwait(false);
            return await Task.Run(() => parse(bytes), cancellation).ConfigureAwait(false);
        }
        catch (Exception error) when (!cancellation.IsCancellationRequested &&
            error is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            storage.Log("warning", "openf1_live", error.GetType().Name);
            throw new ProviderException("OpenF1 did not return usable live data.");
        }
    }

    internal async Task<T> ReadClubAsync<T>(Uri uri, Func<byte[], T> parse, CancellationToken token)
    {
        if (uri is not { Scheme: "https", Host: "openlivetiming.com", IsDefaultPort: true } ||
            uri.UserInfo.Length > 0 || !uri.AbsolutePath.StartsWith("/api/", StringComparison.Ordinal))
            throw new ArgumentException("Unknown public timing endpoint.", nameof(uri));
        try
        {
            var bytes = await RequestAsync(uri, clubs, token).ConfigureAwait(false);
            return await Task.Run(() => parse(bytes), token).ConfigureAwait(false);
        }
        catch (Exception error) when (!token.IsCancellationRequested &&
            (error is HttpRequestException or IOException or OperationCanceledException or JsonException))
        {
            storage.Log("warning", "open_live_timing", error.GetType().Name);
            throw new ProviderException("Open Live Timing did not return a usable response.");
        }
    }

    private static bool IsStorageError(Exception error) =>
        error is SqliteException or IOException or UnauthorizedAccessException;

    private static bool TryReadCache<T>(LocalStorage.CachedResponse cached, Func<byte[], T> parse, out T value)
    {
        try
        {
            value = parse(cached.Body);
            return true;
        }
        catch (Exception error) when (error is JsonException or ProviderException)
        {
            value = default!;
            return false;
        }
    }

    private async Task<byte[]> RequestAsync(Uri uri, Gate gate, CancellationToken token, string? bearer = null)
    {
        await gate.Mutex.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var now = clock.GetUtcNow();
            if (gate.RetryAfter > now)
                throw new ProviderException($"Provider limit reached. Try again after {gate.RetryAfter.ToLocalTime():HH:mm:ss}.");
            if (gate.UnavailableUntil > now)
                throw new ProviderException("Provider temporarily unavailable. Try again shortly or open the offline demo.");
            if (gate.NextRequest > now)
                await Task.Delay(gate.NextRequest - now, clock, token).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            gate.NextRequest = clock.GetUtcNow() + gate.Spacing;
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (bearer is not null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter;
                var minimum = clock.GetUtcNow().AddSeconds(30);
                var requested = retry?.Date ?? clock.GetUtcNow().Add(retry?.Delta ?? TimeSpan.FromSeconds(30));
                gate.RetryAfter = requested > minimum ? requested : minimum;
                throw new ProviderException("Provider rate limit reached. Try again later.");
            }
            if (ReferenceEquals(gate, clubs) && response.StatusCode is
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
                throw new ClubPageUnavailableException("The page is restricted or has no published snapshot.");
            if (bearer is not null)
            {
                if (response.StatusCode == HttpStatusCode.NotFound)
                    return "[]"u8.ToArray();
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                    throw new LiveAccessException("OpenF1 rejected this token. Supply a fresh access token.");
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    throw new LiveAccessException("This OpenF1 token does not have access to the live feed.");
            }
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ProviderException("The provider restricted this request. Recently active sessions can require paid access.");
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaximumResponseSize)
                throw new ProviderException("Provider response exceeded the local size limit.");
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var output = new MemoryStream();
            var buffer = ArrayPool<byte>.Shared.Rent(32 * 1024);
            try
            {
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(), timeout.Token).ConfigureAwait(false)) != 0)
                {
                    if (output.Length + read > MaximumResponseSize)
                        throw new ProviderException("Provider response exceeded the local size limit.");
                    output.Write(buffer, 0, read);
                }
                return output.ToArray();
            }
            finally { ArrayPool<byte>.Shared.Return(buffer); }
        }
        catch (Exception error) when (!token.IsCancellationRequested && IsTransient(error))
        {
            // One failed connection is enough. Queued requests can fall back to cached feeds immediately.
            gate.UnavailableUntil = clock.GetUtcNow().AddSeconds(20);
            throw;
        }
        finally { gate.Mutex.Release(); }
    }

    private static bool IsTransient(Exception error) => error is IOException or OperationCanceledException ||
        error is HttpRequestException request && (request.StatusCode is null || (int)request.StatusCode.Value >= 500);

    private sealed class Gate(TimeSpan spacing)
    {
        public SemaphoreSlim Mutex { get; } = new(1);
        public TimeSpan Spacing { get; } = spacing;
        public DateTimeOffset NextRequest { get; set; }
        public DateTimeOffset RetryAfter { get; set; }
        public DateTimeOffset UnavailableUntil { get; set; }
    }
}
