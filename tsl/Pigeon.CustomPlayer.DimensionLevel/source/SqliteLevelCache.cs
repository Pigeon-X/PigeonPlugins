using System.Diagnostics;
using System.Security.Cryptography;
using Dimensions.Core;
using Microsoft.Data.Sqlite;

namespace Pigeon.CustomPlayer.DimensionLevel;

internal sealed record SqliteLevelOptions(string DatabasePath, string LevelTablePath, string LevelTableSha256);
internal sealed record SqliteLevelReading(PlayerLevelSnapshot Level, long RetrievedAt);

internal sealed class SqliteLevelCache
{
    internal const int RefreshSeconds = 5;
    private static readonly TimeSpan MaximumSnapshotAge = TimeSpan.FromMinutes(2);
    private readonly object refreshLock = new();
    private readonly SqliteLevelOptions options;
    private Task<Snapshot?>? refresh;
    private long lastScheduled;
    private Snapshot? lastValid;

    private sealed record Snapshot(Dictionary<string, int?> Points, LevelInfo[] Levels, long RetrievedAt);

    internal SqliteLevelCache(SqliteLevelOptions options)
    {
        if (!IsLocalAbsolute(options.DatabasePath) || !IsLocalAbsolute(options.LevelTablePath) ||
            !(string.Equals(options.LevelTableSha256, "builtin", StringComparison.OrdinalIgnoreCase) ||
                (options.LevelTableSha256 is { Length: 64 } hash && hash.All(Uri.IsHexDigit))))
            throw new ArgumentException("SQLite level source requires absolute local paths and a pinned table SHA256 or builtin.");
        this.options = options;
    }

    private static bool IsLocalAbsolute(string? path) =>
        path is not null && Path.IsPathFullyQualified(path) &&
        !path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith("//", StringComparison.Ordinal);

    internal async Task<SqliteLevelReading?> ReadAsync(string accountName)
    {
        Task<Snapshot?> current;
        lock (refreshLock)
        {
            long now = Stopwatch.GetTimestamp();
            if (refresh is null || (refresh.IsCompleted &&
                Stopwatch.GetElapsedTime(lastScheduled, now) >= TimeSpan.FromSeconds(RefreshSeconds)))
            {
                lastScheduled = now;
                refresh = Task.Run(Refresh);
            }
            current = refresh;
        }

        Snapshot? snapshot = await current.ConfigureAwait(false);
        string name = accountName.Trim();
        return snapshot is not null && Stopwatch.GetElapsedTime(snapshot.RetrievedAt) < MaximumSnapshotAge &&
            snapshot.Points.TryGetValue(name, out int? points) && points is int value
            ? new(OriginalLevelCalculation.Calculate(name, value, snapshot.Levels), snapshot.RetrievedAt)
            : null;
    }

    private Snapshot? Refresh()
    {
        try
        {
            long started = Stopwatch.GetTimestamp();
            LevelInfo[] levels = ReadLevelTable();
            using var connection = OpenReadOnly(options.DatabasePath);
            lastValid = new Snapshot(ReadPoints(connection), levels, started);
        }
        catch (Exception error) when (error is SqliteException or IOException or InvalidDataException or UnauthorizedAccessException or
            Newtonsoft.Json.JsonException or InvalidCastException or OverflowException)
        {
            // Keep the previous complete snapshot and its real sampling time.
        }
        return lastValid;
    }

    internal static SqliteConnection OpenReadOnly(string db)
    {
        // SQLite owns WAL lifecycle, shared memory coordination and reader locking.
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = db, Mode = SqliteOpenMode.ReadOnly, Cache = SqliteCacheMode.Private,
            Pooling = false, DefaultTimeout = 1
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    internal static Dictionary<string, int?> ReadPoints(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name, CASE WHEN typeof(points) = 'integer' THEN points END FROM player_stats";
        using var reader = command.ExecuteReader();
        var points = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
        {
            string name = reader.GetString(0);
            long? value = reader.IsDBNull(1) ? null : reader.GetInt64(1);
            if (!points.TryAdd(name, value is >= 0 and <= int.MaxValue ? (int)value.Value : null))
                points[name] = null;
        }
        return points;
    }

    private LevelInfo[] ReadLevelTable()
    {
        if (string.Equals(options.LevelTableSha256, "builtin", StringComparison.OrdinalIgnoreCase))
        {
            try { File.GetAttributes(options.LevelTablePath); }
            catch (FileNotFoundException) { return OriginalLevelCalculation.BuiltIn(); }
            catch (DirectoryNotFoundException) { return OriginalLevelCalculation.BuiltIn(); }
            throw new InvalidDataException("A configured level table appeared after pinning the builtin table.");
        }
        byte[] bytes = File.ReadAllBytes(options.LevelTablePath);
        string sha = Convert.ToHexString(SHA256.HashData(bytes));
        if (!string.Equals(sha, options.LevelTableSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The level table SHA256 no longer matches the approved active table.");
        return OriginalLevelCalculation.ParseTable(bytes);
    }
}
