using Microsoft.Extensions.Logging;
using Neapnote.Data.Logging;

namespace Neapnote.Data.Keys;

internal static partial class KeyStoreLog
{
    [LoggerMessage(EventId = LogEvents.Keys + 1, Level = LogLevel.Information,
        Message = "Stored a new wrapped data key")]
    public static partial void WrappedKeyStored(this ILogger logger);

    [LoggerMessage(EventId = LogEvents.Keys + 2, Level = LogLevel.Warning,
        Message = "Key store call failed temporarily ({ErrorType}); retrying once")]
    public static partial void KeyStoreRetry(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Keys + 3, Level = LogLevel.Error,
        Message = "Key store unavailable after a retry ({ErrorType})")]
    public static partial void KeyStoreUnavailable(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Keys + 4, Level = LogLevel.Error,
        Message = "Wrapped data key unusable: {Problem}")]
    public static partial void WrappedKeyUnusable(this ILogger logger, KeyProblem problem);
}

internal static partial class RecoveryLog
{
    [LoggerMessage(EventId = LogEvents.Keys + 10, Level = LogLevel.Warning,
        Message = "Started fresh after a key mismatch; the unreadable data was moved aside")]
    public static partial void StartedFresh(this ILogger logger);

    [LoggerMessage(EventId = LogEvents.Keys + 11, Level = LogLevel.Warning,
        Message = "Moved {Count} unreadable settings aside")]
    public static partial void SettingsSetAside(this ILogger logger, int count);
}

internal enum KeyProblem
{
    BadFormat,
    WrappingKeyMissing,
    WrapperRejected,
}
