using Microsoft.Extensions.Logging;
using Neapnote.Data.Logging;

namespace Neapnote.Data.Repositories;

internal static partial class RepositoryLog
{
    [LoggerMessage(EventId = LogEvents.Repositories + 1, Level = LogLevel.Debug,
        Message = "Saved entry {EntryId} in {ElapsedMs} ms")]
    public static partial void EntrySaved(this ILogger logger, Guid entryId, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Repositories + 2, Level = LogLevel.Warning,
        Message = "Rejected entry {EntryId} with {InvalidFieldCount} invalid fields")]
    public static partial void EntryRejected(this ILogger logger, Guid entryId, int invalidFieldCount);

    [LoggerMessage(EventId = LogEvents.Repositories + 3, Level = LogLevel.Debug,
        Message = "Loaded {Count} entries, skipped {SkippedCount}, in {ElapsedMs} ms")]
    public static partial void EntriesLoaded(this ILogger logger, int count, int skippedCount, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Repositories + 4, Level = LogLevel.Warning,
        Message = "Entry {EntryId} is unreadable: {ErrorType}")]
    public static partial void EntryUnreadable(this ILogger logger, Guid entryId, string errorType);

    [LoggerMessage(EventId = LogEvents.Repositories + 5, Level = LogLevel.Debug,
        Message = "Deleted entry {EntryId}")]
    public static partial void EntryDeleted(this ILogger logger, Guid entryId);

    [LoggerMessage(EventId = LogEvents.Repositories + 10, Level = LogLevel.Debug,
        Message = "Saved a setting in {ElapsedMs} ms")]
    public static partial void SettingSaved(this ILogger logger, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Repositories + 11, Level = LogLevel.Warning,
        Message = "A setting is unreadable: {ErrorType}")]
    public static partial void SettingUnreadable(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Repositories + 20, Level = LogLevel.Information,
        Message = "Compacted the database (checkpoint complete: {CheckpointComplete}) in {ElapsedMs} ms")]
    public static partial void DatabaseCompacted(this ILogger logger, bool checkpointComplete, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Repositories + 21, Level = LogLevel.Warning,
        Message = "Compacting the database failed: {ErrorType}")]
    public static partial void DatabaseCompactFailed(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Repositories + 22, Level = LogLevel.Information,
        Message = "Checkpointed the write-ahead log (complete: {Complete}) in {ElapsedMs} ms")]
    public static partial void Checkpointed(this ILogger logger, bool complete, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Repositories + 23, Level = LogLevel.Warning,
        Message = "Checkpointing the write-ahead log failed: {ErrorType}")]
    public static partial void CheckpointFailed(this ILogger logger, string errorType);
}
