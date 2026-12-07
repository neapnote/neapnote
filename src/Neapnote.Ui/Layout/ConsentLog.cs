using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Layout;

internal static partial class ConsentLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Loading the settings failed with {ErrorType}.")]
    public static partial void SettingsLoadFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the consent failed with {ErrorType}.")]
    public static partial void SaveFailed(ILogger logger, string errorType);
}
