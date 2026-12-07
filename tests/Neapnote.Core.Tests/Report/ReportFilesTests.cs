using Neapnote.Core.Platform;
using Neapnote.Core.Report;

namespace Neapnote.Core.Tests.Report;

public class ReportFilesTests
{
    [Fact]
    public void Names_carry_the_day()
    {
        Assert.Equal("neapnote-report-2026-11-14.pdf", ReportFiles.PdfName(new DateOnly(2026, 11, 14)));
        Assert.Equal("neapnote-report-2026-11-14.csv", ReportFiles.CsvName(new DateOnly(2026, 11, 14)));
    }

    [Theory]
    [InlineData("neapnote-report-2026-11-14.pdf", true)]
    [InlineData("neapnote-report-2026-11-14.csv", true)]
    [InlineData("neapnote-report-2026-02-30.csv", false)]
    [InlineData("neapnote-report-2026-11-14.CSV", false)]
    [InlineData("neapnote-report-2026-11-14.txt", false)]
    [InlineData("other.pdf", false)]
    [InlineData("../neapnote-report-2026-11-14.pdf", false)]
    [InlineData("neapnote-report-2026-11-14.pdf\n", false)]
    [InlineData("neapnote-2026-11-14.neapbak", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_report_names_pass(string? name, bool expected) => Assert.Equal(expected, ReportFiles.IsReportFile(name));

    [Fact]
    public void Report_names_are_no_backup_names()
    {
        // Sharing a report has its own narrow rule (ShareGuard.IsReportShareAllowed); the backup guard stays as it is.
        Assert.False(ShareGuard.IsAllowed(ReportFiles.CsvName(new DateOnly(2026, 11, 14))));
        Assert.True(ReportFiles.IsCsv("neapnote-report-2026-11-14.csv"));
        Assert.False(ReportFiles.IsCsv("neapnote-report-2026-11-14.pdf"));
    }

    [Fact]
    public async Task Without_a_platform_nothing_can_be_exported()
    {
        var export = new NoReportExport();

        Assert.False(export.CanPrint || export.CanSaveCsv || export.CanSharePdf || export.CanShareCsv);
        await Assert.ThrowsAsync<NotSupportedException>(() => export.PrintAsync("job", "<html></html>"));
        await Assert.ThrowsAsync<NotSupportedException>(() => export.SharePdfAsync("neapnote-report-2026-11-14.pdf", "<html></html>"));
    }
}
