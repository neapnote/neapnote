using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Storage;
using Neapnote.Data.Repositories;

namespace Neapnote.Data;

/// <summary>
/// <c>VACUUM</c> and then <c>wal_checkpoint(TRUNCATE)</c>. <c>secure_delete</c> already overwrites
/// freed pages; this also gives them back to the file system and removes the old page versions from the -wal.
/// </summary>
public sealed class DatabaseCompaction(NeapnoteDatabase database, ILogger<DatabaseCompaction> logger)
    : IDatabaseCompaction
{
    /// <summary>How long a checkpoint waits for readers. Replaceable for tests.</summary>
    internal int BusyTimeoutMs { get; init; } = NeapnoteDatabase.CheckpointBusyTimeoutMs;

    public Task CheckpointAsync(CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => CheckpointCoreAsync(cancellationToken), CancellationToken.None);

    private async Task CheckpointCoreAsync(CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            await using var connection = await database.OpenConnectionAsync(cancellationToken);
            var complete = await NeapnoteDatabase.CheckpointAsync(connection, cancellationToken, BusyTimeoutMs);
            logger.Checkpointed(complete, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        catch (Exception ex)
        {
            logger.CheckpointFailed(ex.GetType().Name);
        }
    }

    public Task CompactAsync(CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => CompactCoreAsync(cancellationToken), CancellationToken.None);

    private async Task CompactCoreAsync(CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            // A connection of its own, closed afterwards: temp_store would otherwise stay on a pooled connection.
            await using var connection = await database.OpenUnpooledConnectionAsync(cancellationToken);
            await using (var command = connection.CreateCommand())
            {
                // The rebuilt copy stays in memory: no temp file on disk (and Android has no usable temp directory).
                command.CommandText = "PRAGMA temp_store = MEMORY; VACUUM;";
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            var complete = await NeapnoteDatabase.CheckpointAsync(connection, cancellationToken, BusyTimeoutMs);
            logger.DatabaseCompacted(complete, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        catch (Exception ex)
        {
            logger.DatabaseCompactFailed(ex.GetType().Name);
        }
    }
}
