using Neapnote.Core.Backup;
using Neapnote.Core.Report;

namespace Neapnote.Core.Platform;

/// <summary>
/// Only backup files may leave the app through the share dialog or the FileProvider, plus one narrow
/// exception: the report files of a share, each with its own content type. Platform code asks here before it
/// hands out a file.
/// </summary>
public static class ShareGuard
{
    public const string PdfContentType = "application/pdf";
    public const string CsvContentType = "text/csv";

    /// <summary>A backup file name (the contract of <see cref="IFileShareService"/>); report files do not pass.</summary>
    public static bool IsAllowed(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)
            || fileName.IndexOfAny(['/', '\\', '\0']) >= 0
            || fileName.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        return fileName.Length > BackupFormat.FileExtension.Length
            && fileName.EndsWith(BackupFormat.FileExtension, StringComparison.OrdinalIgnoreCase);
    }

    public static string FileNameFor(DateOnly day) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"neapnote-{day:yyyy-MM-dd}{BackupFormat.FileExtension}");

    /// <summary>
    /// The content type a report file is shared with, or <c>null</c> for any other name: exactly
    /// <c>neapnote-report-YYYY-MM-DD.pdf</c> or <c>.csv</c> (<see cref="ReportFiles"/>), no path, no other spelling.
    /// </summary>
    public static string? ReportContentType(string? fileName) =>
        !ReportFiles.IsReportFile(fileName) ? null
        : ReportFiles.IsCsv(fileName!) ? CsvContentType
        : PdfContentType;

    /// <summary>A report file that is shared with exactly its own content type.</summary>
    public static bool IsReportShareAllowed(string? fileName, string? contentType) =>
        contentType is not null && string.Equals(ReportContentType(fileName), contentType, StringComparison.Ordinal);
}
