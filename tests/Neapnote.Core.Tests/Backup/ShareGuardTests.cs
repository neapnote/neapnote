using Neapnote.Core.Platform;

namespace Neapnote.Core.Tests.Backup;

public class ShareGuardTests
{
    [Theory]
    [InlineData("neapnote-2026-11-02.neapbak", true)]
    [InlineData("a.NEAPBAK", true)]
    [InlineData(".neapbak", false)]
    [InlineData("backup.zip", false)]
    [InlineData("neapnote.db", false)]
    [InlineData("neapnote.neapbak.txt", false)]
    [InlineData("../keys/datakey.neapbak", false)]
    [InlineData("dir/file.neapbak", false)]
    [InlineData("dir\\file.neapbak", false)]
    [InlineData("..neapbak", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_backup_file_names_pass(string? name, bool expected)
    {
        Assert.Equal(expected, ShareGuard.IsAllowed(name));
    }

    [Fact]
    public void Generated_file_name_passes_the_guard()
    {
        var name = ShareGuard.FileNameFor(new DateOnly(2026, 11, 2));

        Assert.Equal("neapnote-2026-11-02.neapbak", name);
        Assert.True(ShareGuard.IsAllowed(name));
    }

    [Theory]
    [InlineData("neapnote-report-2026-11-14.pdf", "application/pdf", true)]
    [InlineData("neapnote-report-2026-11-14.csv", "text/csv", true)]
    // The type must fit the name.
    [InlineData("neapnote-report-2026-11-14.pdf", "text/csv", false)]
    [InlineData("neapnote-report-2026-11-14.csv", "application/pdf", false)]
    [InlineData("neapnote-report-2026-11-14.pdf", "application/octet-stream", false)]
    [InlineData("neapnote-report-2026-11-14.pdf", null, false)]
    // A backup never goes out under a report rule, with whatever type.
    [InlineData("neapnote-2026-11-14.neapbak", "application/pdf", false)]
    [InlineData("neapnote-2026-11-14.neapbak", "application/octet-stream", false)]
    // Another folder or a way out of the share folder.
    [InlineData("share/neapnote-report-2026-11-14.pdf", "application/pdf", false)]
    [InlineData("cache/share/neapnote-report-2026-11-14.csv", "text/csv", false)]
    [InlineData("..\\neapnote-report-2026-11-14.pdf", "application/pdf", false)]
    [InlineData("../neapnote-report-2026-11-14.pdf", "application/pdf", false)]
    [InlineData("../files/data/neapnote-report-2026-11-14.pdf", "application/pdf", false)]
    // No real date.
    [InlineData("neapnote-report-2026-02-30.pdf", "application/pdf", false)]
    [InlineData("neapnote-report-2026-13-01.csv", "text/csv", false)]
    [InlineData("neapnote-report-26-11-14.pdf", "application/pdf", false)]
    // Other spelling.
    [InlineData("neapnote-report-2026-11-14.PDF", "application/pdf", false)]
    [InlineData("Neapnote-Report-2026-11-14.pdf", "application/pdf", false)]
    [InlineData("neapnote-report-2026-11-14.Csv", "text/csv", false)]
    // A second extension, a trailing character.
    [InlineData("neapnote-report-2026-11-14.pdf.exe", "application/pdf", false)]
    [InlineData("neapnote-report-2026-11-14.csv.pdf", "application/pdf", false)]
    [InlineData("neapnote-report-2026-11-14.pdf ", "application/pdf", false)]
    [InlineData("neapnote-report-2026-11-14.pdf\0", "application/pdf", false)]
    [InlineData("other.pdf", "application/pdf", false)]
    [InlineData("", "application/pdf", false)]
    [InlineData(null, "application/pdf", false)]
    public void Only_report_files_pass_the_report_rule_with_their_own_type(string? name, string? contentType, bool expected)
    {
        Assert.Equal(expected, ShareGuard.IsReportShareAllowed(name, contentType));
    }

    [Fact]
    public void The_report_rule_does_not_widen_the_backup_rule()
    {
        Assert.False(ShareGuard.IsAllowed("neapnote-report-2026-11-14.pdf"));
        Assert.Null(ShareGuard.ReportContentType("neapnote-2026-11-14.neapbak"));
        Assert.Equal("application/pdf", ShareGuard.ReportContentType("neapnote-report-2026-11-14.pdf"));
        Assert.Equal("text/csv", ShareGuard.ReportContentType("neapnote-report-2026-11-14.csv"));
    }
}
