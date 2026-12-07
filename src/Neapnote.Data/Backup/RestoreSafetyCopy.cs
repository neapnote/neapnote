using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Platform;

namespace Neapnote.Data.Backup;

/// <summary>
/// Copies the current database aside before a restore replaces it: <c>VACUUM INTO</c>
/// <c>unreadable/&lt;UTC time&gt;-restore/</c>. The records stay encrypted with the device's DataKey. The newest
/// <see cref="KeepCopies"/> copies stay; key-mismatch archives are never counted or removed here.
/// </summary>
public sealed class RestoreSafetyCopy(
    NeapnoteDatabase database,
    NeapnoteDatabaseOptions options,
    IClock clock,
    ILogger<RestoreSafetyCopy> logger) : IRestoreCopies
{
    /// <summary>Only the copy of the last restore stays (health values make copies large).</summary>
    public const int KeepCopies = 1;

    /// <summary>A copy older than this is removed at the next app start.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    /// <summary>Room left over after the copy, for the replacing transaction and its journal.</summary>
    public const long ReserveBytes = 16L * 1024 * 1024;

    internal const string FileName = "neapnote.db";

    /// <summary>Free bytes on the volume of a directory. Replaceable for tests.</summary>
    internal Func<string, long> FreeSpace { get; init; } = path => new DriveInfo(path).AvailableFreeSpace;

    /// <summary>Writes the copy to the given file. Replaceable for tests.</summary>
    internal Func<SqliteConnection, string, CancellationToken, Task> Copy { get; init; } = VacuumIntoAsync;

    /// <summary>Writes the copy or changes nothing.</summary>
    /// <exception cref="BackupException">
    /// <see cref="BackupFailure.NotEnoughSpace"/> or <see cref="BackupFailure.SafetyCopyFailed"/>.
    /// </exception>
    /// <summary>
    /// Copies the current database aside. <paramref name="expectedGrowthBytes"/> is about what the restore adds; the
    /// copy and that growth must fit into the free space, or nothing happens (<see cref="BackupFailure.NotEnoughSpace"/>
    /// with the missing bytes). The older copy is removed after the new one exists, or before it when only that makes
    /// room: it shows an older state, and should the new copy fail, the database is still unchanged.
    /// </summary>
    public async Task CreateAsync(long expectedGrowthBytes = 0, CancellationToken cancellationToken = default)
    {
        var start = Stopwatch.GetTimestamp();
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var size = await ScalarAsync(connection, "PRAGMA page_count;", cancellationToken)
            * await ScalarAsync(connection, "PRAGMA page_size;", cancellationToken);

        var directory = RecoveryArchive.Directory(options, RecoveryArchive.Kind.Restore, clock.UtcNow);
        var root = RecoveryArchive.Root(options);
        Directory.CreateDirectory(root);
        EnsureSpace(root, size + Math.Max(0, expectedGrowthBytes) + ReserveBytes);

        try
        {
            // The same name means an older copy made at the same moment (or after the clock went back); VACUUM INTO
            // refuses an existing file, and the older copy goes anyway.
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }

            Directory.CreateDirectory(directory);
            await Copy(connection, Path.Combine(directory, FileName), cancellationToken);
        }
        catch (Exception ex)
        {
            logger.SafetyCopyFailed(ex.GetType().Name);
            Remove(directory);
            throw new BackupException(BackupFailure.SafetyCopyFailed);
        }

        try
        {
            RecoveryArchive.Prune(options, RecoveryArchive.Kind.Restore, KeepCopies, directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.SafetyCopyFailed(ex.GetType().Name);
        }

        logger.SafetyCopied(size, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    public async Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        return RecoveryArchive.Sets(options, RecoveryArchive.Kind.Restore).Count > 0;
    }

    public async Task<int> DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        var removed = RemoveAll(RecoveryArchive.Sets(options, RecoveryArchive.Kind.Restore));
        logger.SafetyCopiesDeleted(removed);
        return removed;
    }

    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        var now = clock.UtcNow;
        // A name this app did not write has no age; it is removed like an expired copy.
        var expired = RecoveryArchive.Sets(options, RecoveryArchive.Kind.Restore)
            .Where(d => RecoveryArchive.CreatedUtc(d) is not { } created || now - created > MaxAge)
            .ToList();
        var removed = RemoveAll(expired);
        if (removed > 0)
        {
            logger.SafetyCopiesExpired(removed);
        }

        return removed;
    }

    private int RemoveAll(IEnumerable<string> directories)
    {
        var removed = 0;
        foreach (var directory in directories)
        {
            if (Remove(directory))
            {
                removed++;
            }
        }

        return removed;
    }

    private void EnsureSpace(string root, long needed)
    {
        long free;
        try
        {
            free = FreeSpace(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            logger.FreeSpaceUnknown(ex.GetType().Name);
            return;
        }

        if (free >= needed)
        {
            return;
        }

        // Only the older copy stands in the way: it goes first.
        var older = RecoveryArchive.Sets(options, RecoveryArchive.Kind.Restore);
        long olderBytes;
        try
        {
            olderBytes = older.Sum(RecoveryArchive.SizeOf);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            olderBytes = 0;
        }

        if (free + olderBytes >= needed && RemoveAll(older) == older.Count)
        {
            logger.SafetyCopyMadeRoom(older.Count);
            return;
        }

        logger.NotEnoughSpace(needed, free);
        throw new BackupException(BackupFailure.NotEnoughSpace) { MissingBytes = needed - free - olderBytes };
    }

    private bool Remove(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.SafetyCopyFailed(ex.GetType().Name);
            return false;
        }
    }

    private static async Task VacuumIntoAsync(SqliteConnection connection, string target, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "VACUUM INTO $target;";
        command.Parameters.AddWithValue("$target", target);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<long> ScalarAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
