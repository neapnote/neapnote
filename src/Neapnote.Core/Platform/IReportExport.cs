using Neapnote.Core.Report;

namespace Neapnote.Core.Platform;

/// <summary>
/// The plaintext export of the report: printing the report document through the system print dialog
/// (Android PrintManager, "Save as PDF" included; the app writes no file), saving the CSV straight into a document the
/// person chooses (no temp file, no cache), and sharing the PDF or the CSV (a file in <c>cacheDir/share/</c>, deleted
/// at the next start and before the next share). Each way has its own <c>Can…</c>: sharing the PDF depends on a way
/// outside the SDK, sharing the CSV does not.
/// </summary>
public interface IReportExport
{
    bool CanPrint { get; }

    bool CanSaveCsv { get; }

    bool CanSharePdf { get; }

    bool CanShareCsv { get; }

    /// <summary>
    /// Opens the system print dialog for the report document <paramref name="html"/>: the same static HTML the preview
    /// shows, never the app page around it. <paramref name="jobName"/> holds no health data. Completes once the dialog
    /// is open, not when it closes; <see cref="ReportPrintJob.Finished"/> tells how it ended (for the log only).
    /// </summary>
    /// <exception cref="ReportExportException"><see cref="ReportExportFailure.Document"/>: the document did not get ready.</exception>
    Task<ReportPrintJob> PrintAsync(string jobName, string html, CancellationToken cancellationToken = default);

    /// <summary>Opens the save dialog; <c>false</c> when it was cancelled.</summary>
    /// <exception cref="ArgumentException"><paramref name="fileName"/> is no CSV report name (<see cref="ReportFiles"/>).</exception>
    Task<bool> SaveCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the PDF of <paramref name="html"/> without the print dialog and opens the share dialog for it. Every failure
    /// is caught and comes as <see cref="ReportExportException"/>, never as a crash (three steps).
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="fileName"/> is no PDF report name (<see cref="ReportFiles"/>).</exception>
    /// <exception cref="ReportExportException">
    /// <see cref="ReportExportFailure.Document"/>: the document did not get ready, the print dialog would fail the same
    /// way. Otherwise the direct way does not work here, and the print dialog can still make the PDF.
    /// </exception>
    Task SharePdfAsync(string fileName, string html, CancellationToken cancellationToken = default);

    /// <exception cref="ArgumentException"><paramref name="fileName"/> is no CSV report name (<see cref="ReportFiles"/>).</exception>
    Task ShareCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default);
}

/// <summary>A print dialog that is open; <see cref="Finished"/> completes when the print job left the dialog.</summary>
public sealed record ReportPrintJob(Task<ReportPrintOutcome> Finished)
{
    /// <summary>For a platform that cannot tell how the dialog ended (the browser of the DevHost).</summary>
    public static ReportPrintJob Unknown { get; } = new(Task.FromResult(ReportPrintOutcome.Unknown));
}

/// <summary>How a print job left the dialog (log 8003). The numbers are fixed.</summary>
public enum ReportPrintOutcome
{
    Unknown = 0,

    /// <summary>
    /// The dialog was left without cancelling (printed, saved as PDF, or handed to a printer). Not a success: with a
    /// real printer the job can still fail afterwards, outside the app.
    /// </summary>
    Submitted = 1,

    Cancelled = 2,

    Failed = 3,
}

/// <summary>What failed in a report export, for the page's answer.</summary>
public enum ReportExportFailure
{
    /// <summary>
    /// The report document did not get ready (its page script never reported the sheets, or a time-out before that).
    /// The print dialog would fail the same way.
    /// </summary>
    Document,

    /// <summary>The PDF could not be made without the print dialog; the print dialog can still make it.</summary>
    Pdf,

    /// <summary>The file could not be written or handed to the share dialog.</summary>
    Share,

    /// <summary>
    /// The app went to the background while the file was made: stopped, the file deleted, nothing shared. Not a
    /// failure for the person; the page stays free without a message.
    /// </summary>
    Background,
}

/// <summary>
/// A failed report export. Carries no content: only what failed and the type of the underlying failure
/// (<paramref name="errorType"/>, for example a Java class name such as <c>java.lang.IllegalAccessError</c>), for the log.
/// </summary>
public sealed class ReportExportException(ReportExportFailure failure, string errorType)
    : Exception($"Report export failed: {failure}.")
{
    public ReportExportFailure Failure { get; } = failure;

    public string ErrorType { get; } = errorType;
}

/// <summary>Without a platform: the report page shows the preview only.</summary>
public sealed class NoReportExport : IReportExport
{
    public bool CanPrint => false;

    public bool CanSaveCsv => false;

    public bool CanSharePdf => false;

    public bool CanShareCsv => false;

    public Task<ReportPrintJob> PrintAsync(string jobName, string html, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> SaveCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task SharePdfAsync(string fileName, string html, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task ShareCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
