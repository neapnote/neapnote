using Microsoft.Extensions.Logging;
using Neapnote.Core.Health;
using Neapnote.Data.Logging;

namespace Neapnote.Data.Repositories;

/// <summary>
/// Health Connect storage (block 6xxx). Only counts, the kind, durations and error types; never a day,
/// value, origin or record ID.
/// </summary>
internal static partial class HealthLog
{
    [LoggerMessage(EventId = LogEvents.Health + 1, Level = LogLevel.Debug,
        Message = "Applied {Kind}: wrote {Written}, removed {Deleted}, rejected {Rejected}, in {ElapsedMs} ms")]
    public static partial void HealthSamplesApplied(this ILogger logger, HealthDataKind kind, int written, int deleted,
        int rejected, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Health + 2, Level = LogLevel.Debug,
        Message = "Loaded {Count} health samples, skipped {SkippedCount}, in {ElapsedMs} ms")]
    public static partial void HealthSamplesLoaded(this ILogger logger, int count, int skippedCount, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Health + 3, Level = LogLevel.Warning,
        Message = "A health sample is unreadable: {ErrorType}")]
    public static partial void HealthSampleUnreadable(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Health + 4, Level = LogLevel.Information,
        Message = "Deleted all {Count} health samples")]
    public static partial void HealthSamplesDeletedAll(this ILogger logger, int count);
}

/// <summary>Stored day values (<c>health_days</c>): only counts and durations, never a day or a value.</summary>
internal static partial class HealthDayLog
{
    [LoggerMessage(EventId = LogEvents.Health + 5, Level = LogLevel.Debug,
        Message = "Loaded {Count} health days, skipped {SkippedCount}, in {ElapsedMs} ms")]
    public static partial void HealthDaysLoaded(this ILogger logger, int count, int skippedCount, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Health + 6, Level = LogLevel.Warning,
        Message = "A health day is unreadable: {ErrorType}")]
    public static partial void HealthDayUnreadable(this ILogger logger, string errorType);

    [LoggerMessage(EventId = LogEvents.Health + 7, Level = LogLevel.Debug,
        Message = "Replaced health days: removed {Removed}, wrote {Written}, in {ElapsedMs} ms")]
    public static partial void HealthDaysReplaced(this ILogger logger, int removed, int written, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Health + 8, Level = LogLevel.Information,
        Message = "Deleted all {Count} health days")]
    public static partial void HealthDaysDeletedAll(this ILogger logger, int count);
}
