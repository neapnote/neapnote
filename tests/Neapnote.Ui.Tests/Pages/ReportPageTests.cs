using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Entries;
using Neapnote.Core.Platform;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>
/// The report page: options, locked actions while building, one build after
/// the pause, a build that is overtaken is dropped. "Today" is 2026-10-28.
/// </summary>
public class ReportPageTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly CapturingLoggerProvider _logs = new();
    private readonly FakeReportExport _export = new();

    public ReportPageTests()
    {
        Services.AddSingleton<ILoggerProvider>(_logs);
        Services.AddSingleton<IReportExport>(_export);
    }

    private sealed class FakeReportExport : IReportExport
    {
        public bool Available { get; set; } = true;

        public List<string> Printed { get; } = [];

        public List<(string Name, byte[] Bytes)> Saved { get; } = [];

        public bool Share { get; set; }

        public List<(string Name, string Html)> SharedPdf { get; } = [];

        public List<(string Name, byte[] Bytes)> SharedCsv { get; } = [];

        /// <summary>When set, making the PDF waits for it.</summary>
        public TaskCompletionSource? PdfGate { get; set; }

        public Exception? PdfFailure { get; set; }

        public Exception? CsvShareFailure { get; set; }

        public Exception? PrintFailure { get; set; }

        /// <summary>When set, opening the print dialog waits for it.</summary>
        public TaskCompletionSource? PrintGate { get; set; }

        /// <summary>How the print job ends; open until the test completes it.</summary>
        public TaskCompletionSource<ReportPrintOutcome> PrintEnd { get; } = new();

        public bool CanPrint => Available;

        public bool CanSaveCsv => Available;

        public bool CanSharePdf => Available && Share;

        public bool CanShareCsv => Available && Share;

        public async Task<ReportPrintJob> PrintAsync(string jobName, string html, CancellationToken cancellationToken = default)
        {
            if (PrintGate is { } gate)
            {
                await gate.Task;
            }

            if (PrintFailure is { } failure)
            {
                throw failure;
            }

            Dialogs++;
            Printed.Add(html);
            return new ReportPrintJob(PrintEnd.Task);
        }

        public async Task SharePdfAsync(string fileName, string html, CancellationToken cancellationToken = default)
        {
            if (PdfGate is { } gate)
            {
                await gate.Task;
            }

            if (PdfFailure is { } failure)
            {
                throw failure;
            }

            Dialogs++;
            SharedPdf.Add((fileName, html));
        }

        /// <summary>When set, the CSV dialogs stay open until it completes.</summary>
        public TaskCompletionSource? CsvGate { get; set; }

        /// <summary>Every dialog that was opened: print, PDF, CSV save and CSV share.</summary>
        public int Dialogs { get; private set; }

        public async Task<bool> SaveCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
        {
            Dialogs++;
            Saved.Add((fileName, [.. content]));
            if (CsvGate is { } gate)
            {
                await gate.Task;
            }

            return true;
        }

        public async Task ShareCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
        {
            Dialogs++;
            if (CsvGate is { } gate)
            {
                await gate.Task;
            }

            if (CsvShareFailure is { } failure)
            {
                throw failure;
            }

            SharedCsv.Add((fileName, [.. content]));
        }
    }

    private void Seed(DateOnly day, ModulePayload payload)
    {
        var entry = Entry.Create(day, payload, Clock);
        EntryRepository.Entries[entry.Id] = entry;
    }

    private void SeedCrash(int daysAgo)
    {
        var day = Clock.Today().AddDays(-daysAgo);
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero);
        Seed(day, new CrashPayload { StartUtc = start, EndUtc = start.AddHours(2) });
    }

    /// <summary>Enough recorded days and crashes for the analysis to unlock (28 days, 3 crashes).</summary>
    private void SeedUnlocked()
    {
        for (var i = 1; i <= 40; i++)
        {
            Seed(Clock.Today().AddDays(-i), new SleepPayload { Quality = 1 + i % 5, DurationMinutes = 300 + i });
        }

        foreach (var ago in new[] { 5, 15, 25, 35 })
        {
            SeedCrash(ago);
        }
    }

    private int Builds => _logs.Entries.Count(e => e.Message.StartsWith("Report built", StringComparison.Ordinal));

    /// <summary>The page once built; CSV (folded on the page) is opened unless <paramref name="openCsv"/> is false.</summary>
    private IRenderedComponent<ReportPage> RenderPage(TimeSpan? debounce = null, string? uri = null, bool openCsv = true)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(uri ?? "report");
        var cut = Render<ReportPage>(p => p.Add(r => r.Debounce, debounce ?? TimeSpan.FromMilliseconds(50)));
        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find(".report-print").GetAttribute("aria-disabled")), Timeout);
        if (openCsv)
        {
            cut.Find(".report-csv-fold .list-row--button").Click();
        }

        return cut;
    }

    // Found and clicked in one go on the renderer: a build that ends in between renders the buttons anew.
    private static void Choose(IRenderedComponent<ReportPage> cut, int index) =>
        cut.InvokeAsync(() => cut.FindAll(".segmented .choice")[index].Click()).GetAwaiter().GetResult();

    private static IReadOnlyList<string> SwitchTitles(IRenderedComponent<ReportPage> cut) =>
        [.. cut.FindAll(".toggle-row .choice-title").Select(t => t.TextContent)];

    [Fact]
    public void The_page_offers_the_period_folded_areas_and_the_actions_before_the_preview()
    {
        SeedCrash(3);

        var cut = RenderPage();

        Assert.Equal("Report", cut.Find("h1").TextContent);
        Assert.Equal(["30 days", "90 days", "180 days"], cut.FindAll(".segmented .choice").Select(c => c.TextContent));
        Assert.Equal("true", cut.FindAll(".segmented .choice")[1].GetAttribute("aria-checked"));
        Assert.Equal("false", cut.Find(".report-areas .list-row--button").GetAttribute("aria-expanded"));
        Assert.Empty(cut.FindAll(".report-areas .chip"));
        Assert.Equal("This file is not encrypted. Anyone who has it can read it.", cut.Find(".report-actions__plain").TextContent);
        Assert.Equal("Daily values of the chosen areas, without notes.", cut.Find(".report-actions__csv").TextContent);
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Share", StringComparison.Ordinal));
        var iframe = cut.Find(".report-preview iframe");
        Assert.Contains("<!DOCTYPE html>", iframe.GetAttribute("srcdoc"), StringComparison.Ordinal);
    }

    [Fact]
    public void Locked_hints_with_a_crash_in_the_period_offer_the_crash_reviews_alone_with_a_quiet_line()
    {
        SeedCrash(3);

        var cut = RenderPage();

        Assert.Equal(["Crash reviews", "Include notes"], SwitchTitles(cut));
        Assert.Equal("Hints are added once the analysis is unlocked.", cut.Find(".report-page__locked").TextContent);
    }

    [Fact]
    public void Locked_hints_without_a_crash_in_the_period_offer_no_switch()
    {
        SeedCrash(120);

        var cut = RenderPage();

        Assert.Equal(["Include notes"], SwitchTitles(cut));
        Assert.Empty(cut.FindAll(".report-page__locked"));
    }

    [Fact]
    public void Unlocked_hints_offer_hints_and_crash_reviews_with_the_note_on_two_years()
    {
        SeedUnlocked();

        var cut = RenderPage();

        Assert.Equal(["Hints and crash reviews", "Include notes"], SwitchTitles(cut));
        Assert.Equal("Hints are based on all entries of the last two years.", cut.FindAll(".toggle-row .choice-note")[0].TextContent);
        Assert.Empty(cut.FindAll(".report-page__locked"));
    }

    [Fact]
    public void The_notes_switch_says_more_once_it_is_on()
    {
        var cut = RenderPage();
        var notes = () => cut.FindAll(".toggle-row").Single(r => r.TextContent.Contains("Include notes"));

        Assert.Equal("Notes are often very personal.", notes().QuerySelector(".choice-note")!.TextContent);
        notes().QuerySelector("input")!.Change(true);

        Assert.Equal("Notes are often very personal. They then appear in the report.", notes().QuerySelector(".choice-note")!.TextContent);
    }

    [Fact]
    public void While_the_report_is_built_again_the_actions_are_locked_and_the_wait_line_says_why()
    {
        var cut = RenderPage(TimeSpan.FromMilliseconds(400));
        var printed = cut.Find(".report-preview iframe").GetAttribute("srcdoc");

        Choose(cut, 2);

        Assert.Equal("true", cut.Find(".report-print").GetAttribute("aria-disabled"));
        Assert.Equal("true", cut.Find(".report-csv").GetAttribute("aria-disabled"));
        Assert.StartsWith("The report is being put together", cut.Find(".report-actions__wait").TextContent, StringComparison.Ordinal);
        cut.Find(".report-print").Click();
        cut.Find(".report-csv").Click();
        Assert.Empty(_export.Printed);
        Assert.Empty(_export.Saved);

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find(".report-print").GetAttribute("aria-disabled")), Timeout);
        Assert.NotEqual(printed, cut.Find(".report-preview iframe").GetAttribute("srcdoc"));
        cut.Find(".report-print").Click();
        Assert.Contains("180 days", Assert.Single(_export.Printed), StringComparison.Ordinal);
    }

    [Fact]
    public void Several_changes_in_a_row_give_a_single_build()
    {
        var cut = RenderPage(TimeSpan.FromMilliseconds(300));
        var before = Builds;

        Choose(cut, 0);
        Choose(cut, 2);
        cut.FindAll(".toggle-row input").Last().Change(true);

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find(".report-print").GetAttribute("aria-disabled")), Timeout);
        Assert.Equal(before + 1, Builds);
    }

    [Fact]
    public void A_build_that_is_overtaken_is_dropped()
    {
        var cut = RenderPage(TimeSpan.FromMilliseconds(10));
        var gate = new TaskCompletionSource();
        EntryRepository.AnalysisGate = gate;
        var before = Builds;

        Choose(cut, 0);
        cut.WaitForState(() => EntryRepository.AnalysisGate is null, Timeout);
        Choose(cut, 2);
        cut.WaitForAssertion(() => Assert.Equal(before + 1, Builds), Timeout);
        gate.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find(".report-print").GetAttribute("aria-disabled")), Timeout);
        Assert.Equal(before + 1, Builds);
        Assert.Contains("180 days", cut.Find(".report-preview iframe").GetAttribute("srcdoc"), StringComparison.Ordinal);
    }

    [Fact]
    public void Saving_the_csv_hands_over_the_report_file_with_a_byte_order_mark()
    {
        Seed(Clock.Today().AddDays(-2), new EnergyPayload { Overall = 3 });
        var cut = RenderPage();

        cut.Find(".report-csv").Click();

        var (name, bytes) = Assert.Single(_export.Saved);
        Assert.Equal("neapnote-report-2026-10-28.csv", name);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("CSV saved.", cut.Find(".report-actions__status").TextContent);
    }

    [Theory]
    [InlineData(".report-csv")]
    [InlineData(".report-share-csv")]
    public void While_a_csv_dialog_is_open_no_action_opens_another(string first)
    {
        _export.Share = true;
        _export.CsvGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = RenderPage();

        cut.Find(first).Click();
        foreach (var action in new[] { ".report-csv", ".report-share-csv", ".report-share-pdf", ".report-print" })
        {
            cut.Find(action).Click();
        }

        Assert.Equal(1, _export.Dialogs);
        _export.CsvGate.SetResult();
        cut.WaitForAssertion(() =>
        {
            cut.Find(".report-csv").Click();
            Assert.Equal(2, _export.Dialogs);
        }, Timeout);
    }

    [Fact]
    public void Without_a_platform_export_the_page_shows_only_the_preview()
    {
        _export.Available = false;
        Services.GetRequiredService<NavigationManager>().NavigateTo("report");

        var cut = Render<ReportPage>(p => p.Add(r => r.Debounce, TimeSpan.FromMilliseconds(10)));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".report-preview iframe")), Timeout);
        Assert.Empty(cut.FindAll(".report-actions"));
    }

    [Theory]
    [InlineData("report?range=30", 0)]
    [InlineData("report?range=90", 1)]
    [InlineData("report?range=180", 1)]
    [InlineData("report", 1)]
    public void The_period_of_the_history_is_the_first_choice(string uri, int checkedIndex)
    {
        var cut = RenderPage(uri: uri);

        Assert.Equal("true", cut.FindAll(".segmented .choice")[checkedIndex].GetAttribute("aria-checked"));
    }

    [Fact]
    public void Settings_lead_to_the_report_under_data()
    {
        var cut = Render<SettingsPage>();

        var row = cut.WaitForElement("nav[aria-labelledby=data-heading] a[href=report]", Timeout);
        Assert.Equal("Report", row.QuerySelector(".choice-title")!.TextContent);
        Assert.Equal("Excerpt to print, as a PDF or CSV", row.QuerySelector(".choice-note")!.TextContent);
    }

    [Fact]
    public void The_history_ends_with_a_row_to_the_report_with_its_period()
    {
        Seed(Clock.Today().AddDays(-2), new EnergyPayload { Overall = 3 });

        var cut = Render<Neapnote.Ui.Pages.History>();

        var link = cut.WaitForElement(".history-report a.list-row", Timeout);
        Assert.Equal("report?range=30", link.GetAttribute("href"));
        Assert.Equal("Create report", link.QuerySelector(".choice-title")!.TextContent);
        Assert.Equal("The last 30 days to print or as a PDF, for example for a doctor's appointment.",
            link.QuerySelector(".choice-note")!.TextContent);
    }

    [Fact]
    public void Areas_are_the_switched_on_modules_with_values_in_the_period()
    {
        Seed(Clock.Today().AddDays(-2), new EnergyPayload { Overall = 3 });
        Seed(Clock.Today().AddDays(-3), new StrainPayload { Overall = 6 });
        Seed(Clock.Today().AddDays(-120), new SleepPayload { Quality = 2 });
        // Switched off: values, but not offered.
        Seed(Clock.Today().AddDays(-3), new PainPayload { Regions = [new PainRegion { RegionId = "head", Intensity = 4 }] });
        var cut = RenderPage();

        Assert.Equal("All 2 with entries", cut.Find(".report-areas .choice-note").TextContent);
        cut.Find(".report-areas .list-row--button").Click();
        Assert.Equal(["Well-being", "Exertion"], cut.FindAll(".report-areas .chip").Select(c => c.TextContent));

        cut.FindAll(".report-areas .chip")[1].Click();
        Assert.Equal("1 of 2", cut.Find(".report-areas .choice-note").TextContent);

        // 180 days reach the sleep entry; the area taken out stays out.
        Choose(cut, 2);
        Assert.Equal(["Well-being", "Sleep", "Exertion"], cut.FindAll(".report-areas .chip").Select(c => c.TextContent));
        Assert.Equal("false", cut.FindAll(".report-areas .chip")[2].GetAttribute("aria-pressed"));
        Assert.Equal("2 of 3", cut.Find(".report-areas .choice-note").TextContent);
    }

    private static string Disabled(IRenderedComponent<ReportPage> cut, string selector) =>
        cut.Find(selector).GetAttribute("aria-disabled")!;

    [Fact]
    public void Sharing_shows_the_pdf_buttons_in_front_the_csv_buttons_folded_and_the_longer_plain_line()
    {
        _export.Share = true;

        var cut = RenderPage();

        Assert.Equal(["Print or save as PDF", "Share PDF"],
            Assert.Single(cut.FindAll(".report-actions__group")).QuerySelectorAll("button").Select(b => b.TextContent));
        Assert.Equal(["Save CSV", "Share CSV"], cut.FindAll(".report-csv-fold__body button").Select(b => b.TextContent));
        Assert.Equal("This file is not encrypted. Anyone who has it can read it. When shared, it goes to the app you choose.",
            cut.Find(".report-actions__plain").TextContent);
        Assert.Empty(cut.FindAll(".report-actions__note p"));
    }

    [Fact]
    public void While_the_pdf_is_made_the_actions_and_the_selection_are_locked()
    {
        _export.Share = true;
        _export.PdfGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = RenderPage();
        var builds = Builds;

        cut.Find(".report-share-pdf").Click();

        Assert.StartsWith("The PDF is being created", cut.Find(".report-actions__wait").TextContent, StringComparison.Ordinal);
        foreach (var action in new[] { ".report-print", ".report-share-pdf", ".report-csv", ".report-share-csv" })
        {
            Assert.Equal("true", Disabled(cut, action));
        }

        Assert.All(cut.FindAll(".segmented .choice"), c => Assert.True(c.HasAttribute("disabled")));
        Assert.True(cut.Find(".report-areas .list-row--button").HasAttribute("disabled"));
        Assert.All(cut.FindAll(".toggle-row input"), i => Assert.True(i.HasAttribute("disabled")));
        Assert.Contains("report-options--locked", cut.Find(".report-options").ClassName, StringComparison.Ordinal);

        // A change that still gets through (a handler already queued) changes nothing; other actions do nothing.
        Choose(cut, 2);
        cut.Find(".report-print").Click();
        cut.Find(".report-share-csv").Click();
        Assert.Equal("true", cut.FindAll(".segmented .choice")[1].GetAttribute("aria-checked"));
        Assert.Empty(_export.Printed);
        Assert.Empty(_export.SharedCsv);

        cut.InvokeAsync(() => _export.PdfGate.SetResult());

        cut.WaitForAssertion(() => Assert.Equal("false", Disabled(cut, ".report-share-pdf")), Timeout);
        var (name, html) = Assert.Single(_export.SharedPdf);
        Assert.Equal("neapnote-report-2026-10-28.pdf", name);
        Assert.Equal(cut.Find(".report-preview iframe").GetAttribute("srcdoc"), html);
        Assert.Equal(builds, Builds);
        Assert.False(cut.FindAll(".segmented .choice")[2].HasAttribute("disabled"));
        Assert.Contains(_logs.Entries, e => e.Message.StartsWith("Report Pdf handed to the share dialog", StringComparison.Ordinal));
    }

    [Fact]
    public void A_failed_direct_pdf_offers_the_print_dialog_right_under_share_and_moves_the_focus_there()
    {
        _export.Share = true;
        _export.PdfFailure = new ReportExportException(ReportExportFailure.Pdf, "java.lang.IllegalAccessError");
        var cut = RenderPage();

        cut.Find(".report-share-pdf").Click();

        var note = cut.Find(".report-actions__note--pdf");
        Assert.Equal("status", note.GetAttribute("role"));
        Assert.Equal("The PDF could not be created directly. In the print dialog you can save it as a PDF and then share it from your files app.",
            note.QuerySelector("p")!.TextContent);
        Assert.Equal("Open print dialog", note.QuerySelector("button")!.TextContent);
        Assert.Contains(JSInterop.Invocations, i => i.Identifier.Contains("focus", StringComparison.OrdinalIgnoreCase));
        var failed = Assert.Single(_logs.Entries, e => e.Message.StartsWith("Report SharePdf failed", StringComparison.Ordinal));
        Assert.Equal("Report SharePdf failed with java.lang.IllegalAccessError", failed.Message);
        Assert.Empty(cut.FindAll(".report-actions__note--csv p"));

        cut.Find(".report-fallback-print").Click();

        Assert.Single(_export.Printed);
        Assert.Empty(cut.FindAll(".report-actions__note--pdf p"));
    }

    [Fact]
    public void A_print_dialog_that_fails_after_the_fallback_says_so_in_the_same_place()
    {
        _export.Share = true;
        _export.PdfFailure = new ReportExportException(ReportExportFailure.Pdf, "TimeoutException");
        var cut = RenderPage();
        cut.Find(".report-share-pdf").Click();
        _export.PrintFailure = new ReportExportException(ReportExportFailure.Document, "TimeoutException");

        cut.Find(".report-fallback-print").Click();

        Assert.Equal("That did not work. The report is unchanged; you can try again.", cut.Find(".report-actions__note--pdf p").TextContent);
        Assert.Empty(cut.FindAll(".report-fallback-print"));
        Assert.Contains(_logs.Entries, e => e.Message == "Report Print failed with TimeoutException");
    }

    [Fact]
    public void A_document_that_never_got_ready_gives_the_message_without_a_button()
    {
        _export.Share = true;
        _export.PdfFailure = new ReportExportException(ReportExportFailure.Document, "TimeoutException");
        var cut = RenderPage();

        cut.Find(".report-share-pdf").Click();

        var note = cut.Find(".report-actions__note--pdf");
        Assert.Equal("That did not work. The report is unchanged; you can try again.", note.QuerySelector("p")!.TextContent);
        Assert.Empty(note.QuerySelectorAll("button"));
    }

    [Fact]
    public void A_message_goes_with_a_change_of_the_selection()
    {
        _export.Share = true;
        _export.PdfFailure = new ReportExportException(ReportExportFailure.Pdf, "TimeoutException");
        var cut = RenderPage();
        cut.Find(".report-share-pdf").Click();
        Assert.NotEmpty(cut.FindAll(".report-actions__note--pdf p"));

        Choose(cut, 0);

        Assert.Empty(cut.FindAll(".report-actions__note--pdf p"));
    }

    [Fact]
    public void A_message_goes_with_the_next_tap_on_an_action()
    {
        _export.Share = true;
        _export.PdfFailure = new ReportExportException(ReportExportFailure.Document, "TimeoutException");
        var cut = RenderPage();
        cut.Find(".report-share-pdf").Click();

        cut.Find(".report-csv").Click();

        Assert.Empty(cut.FindAll(".report-actions__note--pdf p"));
        Assert.Equal("CSV saved.", cut.Find(".report-actions__status").TextContent);
    }

    [Fact]
    public void A_failed_csv_share_says_so_under_share_csv_not_under_the_pdf()
    {
        _export.Share = true;
        _export.CsvShareFailure = new ReportExportException(ReportExportFailure.Share, "IOException");
        var cut = RenderPage();

        cut.Find(".report-share-csv").Click();

        Assert.Equal("That did not work. The report is unchanged; you can try again.", cut.Find(".report-actions__note--csv p").TextContent);
        Assert.Equal("status", cut.Find(".report-actions__note--csv").GetAttribute("role"));
        Assert.Empty(cut.FindAll(".report-actions__note--pdf p"));
        Assert.Contains(_logs.Entries, e => e.Message == "Report ShareCsv failed with IOException");
    }

    [Fact]
    public void Sharing_the_csv_hands_over_the_report_file()
    {
        _export.Share = true;
        Seed(Clock.Today().AddDays(-2), new EnergyPayload { Overall = 3 });
        var cut = RenderPage();

        cut.Find(".report-share-csv").Click();

        var (name, bytes) = Assert.Single(_export.SharedCsv);
        Assert.Equal("neapnote-report-2026-10-28.csv", name);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
    }

    [Fact]
    public void Printing_frees_the_page_once_the_dialog_is_open_and_logs_how_the_job_ended()
    {
        var cut = RenderPage();

        cut.Find(".report-print").Click();

        Assert.Single(_export.Printed);
        Assert.Equal("false", Disabled(cut, ".report-print"));
        Assert.DoesNotContain(_logs.Entries, e => e.Message.StartsWith("Report print job left", StringComparison.Ordinal));

        _export.PrintEnd.SetResult(ReportPrintOutcome.Cancelled);

        cut.WaitForAssertion(() => Assert.Contains(_logs.Entries, e => e.Message == "Report print job left the dialog: Cancelled"), Timeout);
    }

    [Fact]
    public void Opening_the_page_logs_only_how_long_it_took()
    {
        RenderPage();

        var loaded = Assert.Single(_logs.Entries, e => e.Message.StartsWith("Report page loaded", StringComparison.Ordinal));
        Assert.Matches(@"^Report page loaded in \d+ ms$", loaded.Message);
    }

    [Theory]
    [InlineData(ReportExportFailure.Pdf)]
    [InlineData(ReportExportFailure.Document)]
    [InlineData(ReportExportFailure.Share)]
    public void A_failed_csv_share_never_offers_the_print_dialog(ReportExportFailure failure)
    {
        // The print dialog is a way to a PDF, not to a CSV: whatever failed, the CSV gets the plain message only.
        _export.Share = true;
        _export.CsvShareFailure = new ReportExportException(failure, "DebugFault");
        var cut = RenderPage();

        cut.Find(".report-share-csv").Click();

        Assert.Equal("That did not work. The report is unchanged; you can try again.", cut.Find(".report-actions__note--csv p").TextContent);
        Assert.Empty(cut.FindAll(".report-fallback-print"));
        Assert.Empty(cut.FindAll(".report-actions__note--pdf p"));
        Assert.Empty(_export.Printed);
    }

    [Fact]
    public void A_pdf_share_stopped_by_the_background_leaves_the_page_free_without_a_message()
    {
        _export.Share = true;
        _export.PdfFailure = new ReportExportException(ReportExportFailure.Background, "Stopped");
        var cut = RenderPage();

        cut.Find(".report-share-pdf").Click();

        Assert.Empty(cut.FindAll(".report-actions__note p"));
        Assert.Empty(cut.Find(".report-actions__status").TextContent);
        Assert.Equal("false", Disabled(cut, ".report-share-pdf"));
        Assert.False(cut.FindAll(".segmented .choice")[0].HasAttribute("disabled"));
        Assert.Contains(_logs.Entries, e => e.Message == "Report Pdf not shared: the app went to the background");
        Assert.DoesNotContain(_logs.Entries, e => e.Message.Contains("handed to the share dialog", StringComparison.Ordinal));
        Assert.DoesNotContain(_logs.Entries, e => e.Message.Contains("failed", StringComparison.Ordinal));
    }

    [Fact]
    public void A_csv_share_stopped_by_the_background_leaves_the_page_free_without_a_message()
    {
        _export.Share = true;
        _export.CsvShareFailure = new ReportExportException(ReportExportFailure.Background, "Stopped");
        var cut = RenderPage();

        cut.Find(".report-share-csv").Click();

        Assert.Empty(cut.FindAll(".report-actions__note p"));
        Assert.Contains(_logs.Entries, e => e.Message == "Report Csv not shared: the app went to the background");
        Assert.DoesNotContain(_logs.Entries, e => e.Message.Contains("handed to the share dialog", StringComparison.Ordinal));
    }

    [Fact]
    public void While_the_print_dialog_is_prepared_the_actions_and_the_selection_are_locked()
    {
        _export.Share = true;
        _export.PrintGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = RenderPage();

        cut.Find(".report-print").Click();

        Assert.Equal("The report is being prepared for printing … Then the print dialog opens.",
            cut.Find(".report-actions__wait").TextContent.Trim());
        foreach (var action in new[] { ".report-print", ".report-share-pdf", ".report-csv", ".report-share-csv" })
        {
            Assert.Equal("true", Disabled(cut, action));
        }

        Assert.All(cut.FindAll(".segmented .choice"), c => Assert.True(c.HasAttribute("disabled")));
        Assert.Contains("report-options--locked", cut.Find(".report-options").ClassName, StringComparison.Ordinal);

        cut.InvokeAsync(() => _export.PrintGate.SetResult());

        cut.WaitForAssertion(() => Assert.Equal("false", Disabled(cut, ".report-print")), Timeout);
        Assert.False(cut.FindAll(".segmented .choice")[0].HasAttribute("disabled"));
        Assert.Single(_export.Printed);
    }

    [Fact]
    public void A_failed_print_says_so_right_under_the_pdf_group_not_at_the_bottom()
    {
        _export.PrintFailure = new ReportExportException(ReportExportFailure.Document, "TimeoutException");
        var cut = RenderPage();

        cut.Find(".report-print").Click();

        Assert.Equal("That did not work. The report is unchanged; you can try again.", cut.Find(".report-actions__note--pdf p").TextContent);
        Assert.Empty(cut.Find(".report-actions__status").TextContent);
        Assert.Empty(cut.FindAll(".report-fallback-print"));

        Choose(cut, 0);

        Assert.Empty(cut.FindAll(".report-actions__note--pdf p"));
    }

    [Fact]
    public void Csv_is_folded_when_the_page_opens_and_shows_its_buttons_once_opened()
    {
        _export.Share = true;
        var cut = RenderPage(openCsv: false);

        var fold = cut.Find(".report-csv-fold .list-row--button");
        Assert.Equal("false", fold.GetAttribute("aria-expanded"));
        Assert.Equal("Table (CSV)", fold.QuerySelector(".choice-title")!.TextContent);
        Assert.Empty(cut.FindAll(".report-csv"));
        Assert.Empty(cut.FindAll(".report-share-csv"));
        // The PDF stays in front.
        Assert.Equal(["Print or save as PDF", "Share PDF"], cut.Find(".report-actions__group").QuerySelectorAll("button").Select(b => b.TextContent));

        fold.Click();

        Assert.Equal("true", cut.Find(".report-csv-fold .list-row--button").GetAttribute("aria-expanded"));
        Assert.Equal(["Save CSV", "Share CSV"], cut.FindAll(".report-csv-fold__body button").Select(b => b.TextContent));
    }
}
