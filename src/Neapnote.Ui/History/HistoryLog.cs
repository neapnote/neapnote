using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.History;

internal static partial class HistoryLog
{
    // Only the type of the failure: the message may carry data.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Loading the history failed with {ErrorType}.")]
    public static partial void LoadFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the history range failed with {ErrorType}.")]
    public static partial void RangeSaveFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Loading the Health Connect values of the history failed with {ErrorType}.")]
    public static partial void HealthLoadFailed(ILogger logger, string errorType);
}
