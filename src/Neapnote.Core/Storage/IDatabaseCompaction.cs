namespace Neapnote.Core.Storage;

/// <summary>
/// Shrinks the database file after values were deleted and empties the write-ahead log, so nothing
/// of the deleted values is left in the files. Runs after "Delete read values" only; it needs time and free space
/// about the size of what stays.
/// </summary>
public interface IDatabaseCompaction
{
    /// <summary>Never throws: a failure is logged, the deleting has worked already.</summary>
    Task CompactAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Only empties the write-ahead log; the fallback at the app start, when the app was ended before a checkpoint
    /// after deleting or replacing. Never throws; a failed or incomplete checkpoint is logged.
    /// </summary>
    Task CheckpointAsync(CancellationToken cancellationToken = default);
}

/// <summary>Without a database there is nothing to compact (default until the host registers the real one).</summary>
public sealed class NoDatabaseCompaction : IDatabaseCompaction
{
    public Task CompactAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task CheckpointAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
