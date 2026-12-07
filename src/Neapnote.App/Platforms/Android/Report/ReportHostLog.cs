using Microsoft.Extensions.Logging;

namespace Neapnote.App;

/// <summary>
/// The report's WebView and the export on Android (81xx in the report block): counts, durations, a
/// fixed file number and failure types only. Never a path of a blocked request, a page or the report HTML.
/// </summary>
internal static partial class ReportHostLog
{
    /// <summary>Debug build only: requests outside the five report files, blocked. Counted, never named.</summary>
    [LoggerMessage(EventId = 8101, Level = LogLevel.Debug, Message = "Report WebView blocked {Count} requests")]
    public static partial void Blocked(ILogger logger, int count);

    /// <summary>A file of the fixed list is missing from the APK: the report would look wrong. Must stand out.</summary>
    [LoggerMessage(EventId = 8102, Level = LogLevel.Warning, Message = "Report WebView is missing its file {File}")]
    public static partial void FileMissing(ILogger logger, ReportAsset file);

    [LoggerMessage(EventId = 8103, Level = LogLevel.Debug, Message = "Report document paged in {ElapsedMs} ms")]
    public static partial void Paged(ILogger logger, long elapsedMs);

    /// <summary>Created and destroyed come in pairs: a WebView left over shows as a missing 8106.</summary>
    [LoggerMessage(EventId = 8105, Level = LogLevel.Debug, Message = "Report WebView created")]
    public static partial void Created(ILogger logger);

    [LoggerMessage(EventId = 8106, Level = LogLevel.Debug, Message = "Report WebView destroyed after {ElapsedMs} ms")]
    public static partial void Destroyed(ILogger logger, long elapsedMs);

    /// <summary>Debug diagnosis: a file of the list was handed to the WebView (fixed number, no path).</summary>
    [LoggerMessage(EventId = 8107, Level = LogLevel.Debug, Message = "Report WebView served file {File}")]
    public static partial void Served(ILogger logger, ReportAsset file);

    /// <summary>Debug diagnosis: a blocked request, only its kind and an extension from a fixed set (no path).</summary>
    [LoggerMessage(EventId = 8108, Level = LogLevel.Debug,
        Message = "Report WebView blocked a request: {Kind}, extension {Extension}, main frame {MainFrame}")]
    public static partial void BlockedOne(ILogger logger, BlockedKind kind, string extension, bool mainFrame);

    /// <summary>
    /// Debug diagnosis when the document did not get ready: fixed words and counts of the document's state, never
    /// its text.
    /// </summary>
    [LoggerMessage(EventId = 8109, Level = LogLevel.Debug, Message = "Report document not ready: {State}")]
    public static partial void NotReady(ILogger logger, string state);

    /// <summary>Debug diagnosis: the state number of the print job 1 s after it left the dialog.</summary>
    [LoggerMessage(EventId = 8110, Level = LogLevel.Debug, Message = "Report print job state {State} after it left the dialog")]
    public static partial void PrintJobState(ILogger logger, int state);

    [LoggerMessage(EventId = 8104, Level = LogLevel.Debug, Message = "Report PDF written: {Bytes} bytes in {ElapsedMs} ms")]
    public static partial void PdfWritten(ILogger logger, long bytes, long elapsedMs);
}

/// <summary>What kind of request was blocked (Debug diagnosis).</summary>
internal enum BlockedKind
{
    OtherScheme,
    OtherHost,
    UnknownPath,
}

/// <summary>The files the report document may load (fixed list). The numbers are fixed.</summary>
internal enum ReportAsset
{
    AppStylesheet = 0,
    ReportStylesheet = 1,
    PageScript = 2,
    FontRegular = 3,
    FontBold = 4,
}
