using Microsoft.Extensions.Logging;

namespace Neapnote.App;

/// <summary>Health Connect in the host (4xxx host block): only events and error types.</summary>
internal static partial class HealthHostLog
{
    public static ILogger Create() =>
        IPlatformApplication.Current?.Services.GetService<ILoggerFactory>()?.CreateLogger("Neapnote.App.Health")
        ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    [LoggerMessage(EventId = 4201, Level = LogLevel.Warning, Message = "Opening Health Connect failed with {ErrorType}.")]
    public static partial void OpenSettingsFailed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 4202, Level = LogLevel.Debug,
        Message = "Opened for the Health Connect privacy page (running activity: {RunningActivity}).")]
    public static partial void PermissionUsageOpened(ILogger logger, bool runningActivity);

    [LoggerMessage(EventId = 4203, Level = LogLevel.Warning, Message = "Giving back the Health Connect access failed with {ErrorType}.")]
    public static partial void RevokeFailed(ILogger logger, string errorType);
}
