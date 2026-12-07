using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Analysis;

/// <summary>
/// The analysis in the log (7xxx): counts and durations only. Never a hint count, a feature key, a
/// day or a value.
/// </summary>
internal static partial class AnalysisLog
{
    [LoggerMessage(EventId = 7001, Level = LogLevel.Information,
        Message = "Analysis loaded {Entries} entries ({Skipped} unreadable) and {HealthDays} health days in {ElapsedMs} ms")]
    public static partial void Loaded(ILogger logger, int entries, int skipped, int healthDays, long elapsedMs);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Information,
        Message = "Analysis computed {Features} features and {Hypotheses} hypotheses: features {FeaturesMs} ms, statistics {StatisticsMs} ms")]
    public static partial void Computed(ILogger logger, int features, int hypotheses, long featuresMs, long statisticsMs);

    [LoggerMessage(EventId = 7003, Level = LogLevel.Information, Message = "Analysis taken from the cache in {ElapsedMs} ms")]
    public static partial void CacheHit(ILogger logger, long elapsedMs);

    [LoggerMessage(EventId = 7005, Level = LogLevel.Information, Message = "Analysis built {Crashes} crash reviews in {ElapsedMs} ms")]
    public static partial void Reviewed(ILogger logger, int crashes, long elapsedMs);

    // Only the type of the failure: the message may carry data.
    [LoggerMessage(EventId = 7004, Level = LogLevel.Warning, Message = "Analysis failed with {ErrorType}")]
    public static partial void Failed(ILogger logger, string errorType);
}
