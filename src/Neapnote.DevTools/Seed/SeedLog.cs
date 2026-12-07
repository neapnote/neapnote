using Microsoft.Extensions.Logging;

namespace Neapnote.DevTools.Seed;

internal static partial class SeedLog
{
    [LoggerMessage(EventId = 9001, Level = LogLevel.Warning, Message = "Generating sample data failed with {ErrorType}.")]
    public static partial void Failed(ILogger logger, string errorType);
}
