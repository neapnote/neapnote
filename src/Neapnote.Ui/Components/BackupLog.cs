using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Components;

/// <summary>Only error types and failure kinds: never the passphrase, the file or anything from it.</summary>
internal static partial class BackupLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Creating a backup failed with {ErrorType} ({Failure}).")]
    public static partial void ExportFailed(ILogger logger, string errorType, string failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the backup file failed with {ErrorType}.")]
    public static partial void SaveFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sharing the backup file failed with {ErrorType}.")]
    public static partial void ShareFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Copying the passphrase failed with {ErrorType}.")]
    public static partial void CopyFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the own wallpaper for the backup option failed with {ErrorType}.")]
    public static partial void WallpaperUnreadable(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checking for stored health values failed with {ErrorType}.")]
    public static partial void HealthCheckFailed(ILogger logger, string errorType);
}
