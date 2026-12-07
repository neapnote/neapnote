using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Reminders;

/// <summary>Only the error type: time and language of the reminder are settings values.</summary>
internal static partial class ReminderLog
{
    [LoggerMessage(EventId = 4101, Level = LogLevel.Warning, Message = "Applying the reminder failed with {ErrorType}.")]
    public static partial void ApplyFailed(ILogger logger, string errorType);
}
