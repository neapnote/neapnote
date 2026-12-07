using Microsoft.Extensions.Logging;
using Neapnote.Core.Platform;

namespace Neapnote.Ui.Report;

/// <summary>
/// The report in the log (8xxx): counts, durations and failure types only. Never the period's
/// content, a module, a feature, a value or a file name with more than its date.
/// </summary>
internal static partial class ReportLog
{
    [LoggerMessage(EventId = 8001, Level = LogLevel.Information,
        Message = "Report built for {Days} days from {Entries} entries in {ElapsedMs} ms")]
    public static partial void Built(ILogger logger, int days, int entries, long elapsedMs);

    [LoggerMessage(EventId = 8002, Level = LogLevel.Information, Message = "Report handed to the print dialog")]
    public static partial void PrintStarted(ILogger logger);

    [LoggerMessage(EventId = 8003, Level = LogLevel.Information, Message = "Report print job left the dialog: {Outcome}")]
    public static partial void PrintFinished(ILogger logger, ReportPrintOutcome outcome);

    [LoggerMessage(EventId = 8004, Level = LogLevel.Information, Message = "Report CSV saved: {Bytes} bytes in {ElapsedMs} ms")]
    public static partial void CsvSaved(ILogger logger, int bytes, long elapsedMs);

    [LoggerMessage(EventId = 8006, Level = LogLevel.Information, Message = "Report CSV not saved: the dialog was cancelled")]
    public static partial void CsvCancelled(ILogger logger);

    [LoggerMessage(EventId = 8007, Level = LogLevel.Information, Message = "Report page loaded in {ElapsedMs} ms")]
    public static partial void PageLoaded(ILogger logger, long elapsedMs);

    [LoggerMessage(EventId = 8008, Level = LogLevel.Information, Message = "Report {Kind} handed to the share dialog in {ElapsedMs} ms")]
    public static partial void Shared(ILogger logger, ReportShareKind kind, long elapsedMs);

    [LoggerMessage(EventId = 8009, Level = LogLevel.Information,
        Message = "Report {Kind} not shared: the app went to the background")]
    public static partial void ShareStopped(ILogger logger, ReportShareKind kind);

    // Only the type of the failure: the message may carry data.
    [LoggerMessage(EventId = 8005, Level = LogLevel.Warning, Message = "Report {Step} failed with {ErrorType}")]
    public static partial void Failed(ILogger logger, ReportStep step, string errorType);
}

/// <summary>What failed, for the log.</summary>
internal enum ReportStep
{
    Build,
    Print,
    Csv,
    SharePdf,
    ShareCsv,
}

/// <summary>What was shared, for the log.</summary>
internal enum ReportShareKind
{
    Pdf,
    Csv,
}
