using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Layout;

internal static partial class StartupLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Opening the database failed with {ErrorType}.")]
    public static partial void OpenFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Starting over after a key mismatch failed with {ErrorType}.")]
    public static partial void RecoveryFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Moving unreadable settings aside failed with {ErrorType}.")]
    public static partial void SettingsRecoveryFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Start ready: database {OpenMs} ms, settings {SettingsMs} ms, appearance {AppearanceMs} ms.")]
    public static partial void Ready(ILogger logger, long openMs, long settingsMs, long appearanceMs);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Setting the stored appearance before the first page failed with {ErrorType}.")]
    public static partial void AppearanceFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Removing expired restore copies failed with {ErrorType}.")]
    public static partial void CopiesFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checkpointing the database at the start failed with {ErrorType}.")]
    public static partial void CheckpointFailed(ILogger logger, string errorType);
}
