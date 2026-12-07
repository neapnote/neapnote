using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Data.Logging;

namespace Neapnote.Data.Backup;

internal static partial class BackupLog
{
    [LoggerMessage(EventId = LogEvents.Backup + 1, Level = LogLevel.Information,
        Message = "Wrote a backup: {Bytes} bytes, {Iterations} iterations, {ElapsedMs} ms")]
    public static partial void Written(this ILogger logger, int bytes, int iterations, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Backup + 2, Level = LogLevel.Information,
        Message = "Read a backup: {Bytes} bytes, {Iterations} iterations, {ElapsedMs} ms")]
    public static partial void Read(this ILogger logger, int bytes, int iterations, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Backup + 3, Level = LogLevel.Warning,
        Message = "Could not read a backup: {Failure}")]
    public static partial void ReadFailed(this ILogger logger, BackupFailure failure);

    [LoggerMessage(EventId = LogEvents.Backup + 4, Level = LogLevel.Information,
        Message = "Exported a backup: {Entries} entries, {Skipped} unreadable records left out")]
    public static partial void Exported(this ILogger logger, int entries, int skipped);

    [LoggerMessage(EventId = LogEvents.Backup + 5, Level = LogLevel.Information,
        Message = "Replaced all data from a backup: {Entries} entries, {Settings} settings, {ElapsedMs} ms")]
    public static partial void Replaced(this ILogger logger, int entries, int settings, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Backup + 6, Level = LogLevel.Error,
        Message = "Restore failed and was rolled back: {ErrorType}")]
    public static partial void ReplaceFailed(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Backup + 7, Level = LogLevel.Information,
        Message = "Wrote the safety copy before a restore: {Bytes} bytes, {ElapsedMs} ms")]
    public static partial void SafetyCopied(this ILogger logger, long bytes, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Backup + 8, Level = LogLevel.Warning,
        Message = "Not enough free storage for the safety copy: {NeededBytes} bytes needed, {FreeBytes} free")]
    public static partial void NotEnoughSpace(this ILogger logger, long neededBytes, long freeBytes);

    [LoggerMessage(EventId = LogEvents.Backup + 9, Level = LogLevel.Error,
        Message = "The safety copy before a restore failed: {ErrorType}")]
    public static partial void SafetyCopyFailed(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Backup + 10, Level = LogLevel.Warning,
        Message = "Free storage could not be determined: {ErrorType}")]
    public static partial void FreeSpaceUnknown(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Backup + 11, Level = LogLevel.Information,
        Message = "Merged a backup: {Entries} entries added, {Settings} settings, {ElapsedMs} ms")]
    public static partial void Merged(this ILogger logger, int entries, int settings, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Backup + 12, Level = LogLevel.Error,
        Message = "Merge failed and was rolled back: {ErrorType}")]
    public static partial void MergeFailed(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Backup + 13, Level = LogLevel.Information,
        Message = "Exported health values: {Samples} raw values, {Days} day values, trimmed {Trimmed}")]
    public static partial void ExportedHealth(this ILogger logger, int samples, int days, bool trimmed);

    [LoggerMessage(EventId = LogEvents.Backup + 14, Level = LogLevel.Warning,
        Message = "The backup was too large; raw health values reduced to {Samples}")]
    public static partial void ExportTrimmedHealth(this ILogger logger, int samples);

    [LoggerMessage(EventId = LogEvents.Backup + 15, Level = LogLevel.Information,
        Message = "Replaced the health values: {Samples} raw values, {Days} day values")]
    public static partial void ReplacedHealth(this ILogger logger, int samples, int days);

    [LoggerMessage(EventId = LogEvents.Backup + 16, Level = LogLevel.Information,
        Message = "Merged health values: {Samples} raw values added, {Days} day values written")]
    public static partial void MergedHealth(this ILogger logger, int samples, int days);

    [LoggerMessage(EventId = LogEvents.Backup + 17, Level = LogLevel.Information,
        Message = "Removed {Count} restore safety copies on request")]
    public static partial void SafetyCopiesDeleted(this ILogger logger, int count);

    [LoggerMessage(EventId = LogEvents.Backup + 18, Level = LogLevel.Information,
        Message = "Removed {Count} restore safety copies older than seven days")]
    public static partial void SafetyCopiesExpired(this ILogger logger, int count);

    [LoggerMessage(EventId = LogEvents.Backup + 19, Level = LogLevel.Information,
        Message = "Removed {Count} older restore safety copies first to make room")]
    public static partial void SafetyCopyMadeRoom(this ILogger logger, int count);

    [LoggerMessage(EventId = LogEvents.Backup + 20, Level = LogLevel.Information,
        Message = "Replace phases: delete {DeleteMs} ms, entries {EntriesMs} ms, settings {SettingsMs} ms, raw values {SamplesMs} ms, day values {DaysMs} ms, commit {CommitMs} ms; within them nonces {NonceMs} ms, buffers and cipher rent {RentMs} ms, encrypting {EncryptMs} ms")]
    public static partial void ReplacePhases(this ILogger logger, long deleteMs, long entriesMs, long settingsMs,
        long samplesMs, long daysMs, long commitMs, long nonceMs, long rentMs, long encryptMs);
}
