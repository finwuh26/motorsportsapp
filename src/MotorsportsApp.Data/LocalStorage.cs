using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace MotorsportsApp.Data;

public sealed class LocalStorage(string folder)
{
    public string Folder { get; } = folder;
    private readonly object logLock = new();
    private readonly SemaphoreSlim cacheLock = new(1);
    private const long CacheBudget = 80L * 1024 * 1024;
    private const int CacheEntries = 240;
    private bool initialized;

    public record CachedResponse(byte[] Body, DateTimeOffset StoredAt);

    public Task<CachedResponse?> GetAsync(string key, CancellationToken token) =>
        WithDatabaseAsync<CachedResponse?>(connection =>
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT body, stored FROM responses WHERE key = $key";
            command.Parameters.AddWithValue("$key", key);
            using var reader = command.ExecuteReader();
            return reader.Read()
                ? new CachedResponse((byte[])reader[0], DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1)))
                : null;
        }, token);

    public Task PutAsync(string key, byte[] body, DateTimeOffset storedAt, CancellationToken token) =>
        WithDatabaseAsync(connection =>
        {
            using var transaction = connection.BeginTransaction();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO responses(key, stored, body) VALUES($key, $stored, $body)
                ON CONFLICT(key) DO UPDATE SET stored = excluded.stored, body = excluded.body;
                DELETE FROM responses WHERE key IN (
                  SELECT key FROM (
                    SELECT key, row_number() OVER (ORDER BY stored DESC, key DESC) AS rank,
                    sum(length(body)) OVER (ORDER BY stored DESC, key DESC) AS bytes
                    FROM responses
                  ) WHERE rank > $entries OR bytes > $budget
                );
                """;
            command.Parameters.AddWithValue("$key", key);
            command.Parameters.AddWithValue("$stored", storedAt.ToUnixTimeSeconds());
            command.Parameters.AddWithValue("$body", body);
            command.Parameters.AddWithValue("$entries", CacheEntries);
            command.Parameters.AddWithValue("$budget", CacheBudget);
            command.ExecuteNonQuery();
            transaction.Commit();
            return true;
        }, token);

    private async Task<T> WithDatabaseAsync<T>(Func<SqliteConnection, T> work, CancellationToken token)
    {
        await cacheLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Folder);
                using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = Path.Combine(Folder, "responses-v1.db"),
                    Pooling = false,
                    DefaultTimeout = 2
                }.ToString());
                connection.Open();
                if (!initialized)
                {
                    using var setup = connection.CreateCommand();
                    setup.CommandText = """
                        PRAGMA auto_vacuum = INCREMENTAL;
                        PRAGMA journal_mode = WAL;
                        CREATE TABLE IF NOT EXISTS responses(key TEXT PRIMARY KEY, stored INTEGER NOT NULL, body BLOB NOT NULL);
                        """;
                    setup.ExecuteNonQuery();
                    initialized = true;
                }
                var result = work(connection);
                using var vacuum = connection.CreateCommand();
                vacuum.CommandText = "PRAGMA incremental_vacuum(64)";
                vacuum.ExecuteNonQuery();
                return result;
            }, token).ConfigureAwait(false);
        }
        finally { cacheLock.Release(); }
    }

    public T LoadPreferences<T>() where T : new()
    {
        try
        {
            var path = Path.Combine(Folder, "preferences.json");
            if (new FileInfo(path) is { Exists: true, Length: <= 64 * 1024 })
                return JsonSerializer.Deserialize<T>(File.ReadAllBytes(path)) ?? new T();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Log("warning", "preferences_read", error.GetType().Name);
        }
        return new T();
    }

    public bool SavePreferences<T>(T preferences)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, "preferences.json");
            WriteAtomic(path, JsonSerializer.SerializeToUtf8Bytes(preferences));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log("warning", "preferences_write", error.GetType().Name);
            return false;
        }
    }

    public void Log(string level, string operation, string code)
    {
        lock (logLock)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var path = Path.Combine(Folder, "diagnostics.jsonl");
                if (new FileInfo(path) is { Exists: true, Length: > 256 * 1024 })
                    File.Move(path, path + ".previous", overwrite: true);
                var line = JsonSerializer.Serialize(new { time = DateTimeOffset.UtcNow, level, operation, code });
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.WriteLine("Local diagnostics unavailable.");
            }
        }
    }

    public static void WriteAtomic(string path, byte[] contents)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, contents);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
