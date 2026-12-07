using System.Globalization;
using System.Text.RegularExpressions;

namespace Neapnote.Core.Report;

/// <summary>
/// The names of the report files: <c>neapnote-report-YYYY-MM-DD.pdf</c> and <c>.csv</c>. Platform code
/// takes only these names for a report export; nothing else is named like that.
/// </summary>
public static partial class ReportFiles
{
    public static string PdfName(DateOnly day) => Name(day, "pdf");

    public static string CsvName(DateOnly day) => Name(day, "csv");

    /// <summary>Exactly a report name: no path, no other extension, a real date.</summary>
    public static bool IsReportFile(string? fileName) =>
        fileName is not null
        && Pattern().Match(fileName) is { Success: true } match
        && DateOnly.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    public static bool IsCsv(string fileName) => IsReportFile(fileName) && fileName.EndsWith(".csv", StringComparison.Ordinal);

    private static string Name(DateOnly day, string extension) =>
        string.Create(CultureInfo.InvariantCulture, $"neapnote-report-{day:yyyy-MM-dd}.{extension}");

    [GeneratedRegex(@"\Aneapnote-report-(\d{4}-\d{2}-\d{2})\.(pdf|csv)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
