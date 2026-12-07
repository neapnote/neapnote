using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Pages;

internal static partial class TodayLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Remembering a completed day failed with {ErrorType}.")]
    public static partial void RememberCompletedFailed(ILogger logger, string errorType);
}
