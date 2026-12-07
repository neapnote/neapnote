using Microsoft.Extensions.Logging;
using Neapnote.Core.Storage;
using Neapnote.Data.Logging;

namespace Neapnote.Data.Crypto;

internal static partial class CryptoLog
{
    [LoggerMessage(EventId = LogEvents.Crypto + 1, Level = LogLevel.Information,
        Message = "Created a new data key")]
    public static partial void DataKeyCreated(this ILogger logger);

    [LoggerMessage(EventId = LogEvents.Crypto + 2, Level = LogLevel.Debug,
        Message = "Data key verified against the key check")]
    public static partial void DataKeyVerified(this ILogger logger);

    [LoggerMessage(EventId = LogEvents.Crypto + 3, Level = LogLevel.Debug,
        Message = "Wrote a missing key check for an empty database")]
    public static partial void KeyCheckWritten(this ILogger logger);

    [LoggerMessage(EventId = LogEvents.Crypto + 4, Level = LogLevel.Error,
        Message = "Data key does not match the database: {Reason}")]
    public static partial void KeyMismatch(this ILogger logger, KeyMismatchReason reason);
}
