using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Backup;

/// <summary>Logs of the restore page: error types and failure kinds only, never names, content or passphrases.</summary>
internal static partial class RestoreLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Picking a backup file failed with {ErrorType} ({Failure}).")]
    public static partial void PickFailed(ILogger logger, string errorType, string failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Opening a backup failed with {ErrorType} ({Failure}).")]
    public static partial void OpenFailed(ILogger logger, string errorType, string failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Restoring a backup failed with {ErrorType} ({Failure}).")]
    public static partial void ReplaceFailed(ILogger logger, string errorType, string failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving a waiting change before a restore failed with {ErrorType}; the restore goes on.")]
    public static partial void FlushBeforeRestoreFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Planning a merge failed with {ErrorType}; merging is not offered.")]
    public static partial void MergePlanFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Merging a backup failed with {ErrorType} ({Failure}).")]
    public static partial void MergeFailed(ILogger logger, string errorType, string failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tidying up after a restore ({Step}) failed with {ErrorType}; the restore is done.")]
    public static partial void AfterRestoreFailed(ILogger logger, string step, string errorType);
}
