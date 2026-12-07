using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Neapnote.E2E.Tests;

/// <summary>
/// The seed with analysis effect (730 days, every module on) plus today's note of 10 000 characters: several paragraphs
/// and one paragraph longer than a sheet, so the report must break a note between paragraphs and inside a paragraph.
/// </summary>
public sealed class ReportDevHostFixture : SeededDevHostFixture
{
    public const string NoteStart = "NOTESTART";
    public const string NoteEnd = "NOTEEND";

    /// <summary>The note as typed; exactly the limit of 10 000 characters.</summary>
    public static readonly string LongNote = BuildNote();

    private static string BuildNote()
    {
        var words = new StringBuilder(NoteStart);
        var paragraph = 0;
        while (words.Length < 10_000 - NoteEnd.Length - 12)
        {
            // Short paragraphs first, then one long paragraph to the end.
            words.Append(paragraph < 6 && words.Length > (paragraph + 1) * 400 ? "\n" : " ");
            paragraph += words[^1] == '\n' ? 1 : 0;
            words.Append("word").Append(words.Length % 97);
        }

        words.Append(' ').Append(NoteEnd);
        return words.ToString().PadRight(10_000, '.')[..10_000];
    }

    protected override async Task PrepareAsync()
    {
        await base.PrepareAsync();
        var context = await Browser.NewContextAsync(new() { Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(BaseUrl + "/");
        var note = page.Locator("textarea.text-field__input").Last;
        // The textarea renders before the circuit runs, and the note saves after a pause or on leaving the field:
        // type, leave, reload, and again until the stored note is the whole text.
        for (var attempt = 0; attempt < 6; attempt++)
        {
            await note.WaitForAsync(new() { Timeout = 60_000 });
            await page.WaitForTimeoutAsync(2000);
            await note.FillAsync(LongNote);
            await note.BlurAsync();
            await page.WaitForTimeoutAsync(3000);
            await page.ReloadAsync();
            await note.WaitForAsync(new() { Timeout = 60_000 });
            await page.WaitForTimeoutAsync(2000);
            if ((await note.InputValueAsync()).Length == LongNote.Length)
            {
                break;
            }
        }

        Assert.Equal(LongNote.Length, (await note.InputValueAsync()).Length);
        await context.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ReportDevHostCollection : ICollectionFixture<ReportDevHostFixture>
{
    public const string Name = "Report DevHost";
}

/// <summary>
/// The report in a real browser: the sheets of the static document (nothing over the edge, every
/// chart, card and review on one sheet, page numbers in order), long periods and a long note, and the page /report
/// (locked actions while building, one build for several changes, printing the document, the calendar without
/// well-being, the CSV in both languages).
/// </summary>
[Collection(ReportDevHostCollection.Name)]
public sealed class ReportTests(ReportDevHostFixture host) : IAsyncLifetime
{
    private IBrowserContext _context = null!;

    public async Task InitializeAsync()
    {
        if (!E2EFactAttribute.Enabled)
        {
            return;
        }

        _context = await host.Browser.NewContextAsync(new() { Locale = "en-US", ViewportSize = new() { Width = 900, Height = 1200 } });
    }

    public async Task DisposeAsync()
    {
        if (_context is not null)
        {
            await _context.DisposeAsync();
        }
    }

    private async Task<IPage> DocumentAsync(string query)
    {
        var page = await _context.NewPageAsync();
        await page.GotoAsync($"{host.BaseUrl}/report-document?{query}");
        await page.Locator("html[data-paged]").WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 120_000 });
        return page;
    }

    private sealed record SheetCheck(int Sheets, string[] Overflow, string[] Numbers, string[] Split);

    /// <summary>Every element inside its sheet's body; blocks that must stay whole never continued; the numbers.</summary>
    private static async Task<SheetCheck> CheckSheetsAsync(IPage page)
    {
        var json = await page.EvaluateAsync<string>("""
            () => {
                const sheets = [...document.querySelectorAll('.report-sheet')];
                const overflow = sheets.flatMap((s, i) => {
                    const body = s.querySelector('.report-sheet__body').getBoundingClientRect();
                    return [...s.querySelectorAll('.report-sheet__body *')]
                        .filter(e => { const r = e.getBoundingClientRect(); return r.height > 0 && (r.bottom > body.bottom + 1 || r.right > body.right + 1); })
                        .slice(0, 3).map(e => `sheet ${i + 1}: ${e.className || e.tagName}`);
                });
                const numbers = sheets.map(s => s.querySelector('.report-sheet__number').textContent);
                const split = [...document.querySelectorAll('.report-block--continued')]
                    .filter(b => b.matches('.report-row, .report-pain, .report-review') || b.querySelector('.hint, figure.chart'))
                    .map(b => b.className);
                return JSON.stringify({ sheets: sheets.length, overflow, numbers, split });
            }
            """);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        return new SheetCheck(
            root.GetProperty("sheets").GetInt32(),
            [.. root.GetProperty("overflow").EnumerateArray().Select(e => e.GetString()!)],
            [.. root.GetProperty("numbers").EnumerateArray().Select(e => e.GetString()!)],
            [.. root.GetProperty("split").EnumerateArray().Select(e => e.GetString()!)]);
    }

    private static void AssertSheets(SheetCheck check)
    {
        Assert.Empty(check.Overflow);
        Assert.Empty(check.Split);
        Assert.Equal(Enumerable.Range(1, check.Sheets).Select(i => $"Page {i} of {check.Sheets}"), check.Numbers);
    }

    private static int PdfPages(byte[] pdf) => Regex.Count(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page[^s]");

    [E2EFact]
    public async Task A_90_day_report_fills_whole_sheets_and_prints_as_many_pages()
    {
        var page = await DocumentAsync("days=90");

        var check = await CheckSheetsAsync(page);

        AssertSheets(check);
        Assert.InRange(check.Sheets, 4, 12);
        Assert.Equal(check.Sheets, PdfPages(await page.PdfAsync(new() { PreferCSSPageSize = true, PrintBackground = true })));
        Assert.True(await page.Locator(".hint").CountAsync() > 0);
    }

    [E2EFact]
    public async Task A_180_day_report_with_notes_breaks_only_where_it_may_and_loses_nothing()
    {
        var page = await DocumentAsync("days=180&notes=true");

        var check = await CheckSheetsAsync(page);
        AssertSheets(check);

        // The cover (seven months) goes on to the second sheet.
        Assert.True(await page.Locator(".report-sheet").Nth(1).Locator(".report-cover.report-block--continued").CountAsync() == 1);

        // The long note: over more than one sheet, every character kept and in order.
        var text = await page.EvaluateAsync<string>("() => [...document.querySelectorAll('.report-notes__text p')].map(p => p.textContent).join(' ')");
        var start = text.IndexOf(ReportDevHostFixture.NoteStart, StringComparison.Ordinal);
        var end = text.IndexOf(ReportDevHostFixture.NoteEnd, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        static string Squeeze(string s) => Regex.Replace(s, @"\s+", "");
        Assert.Equal(Squeeze(ReportDevHostFixture.LongNote).TrimEnd('.'), Squeeze(text[start..(end + ReportDevHostFixture.NoteEnd.Length)]));
        var sheetsWithNote = await page.EvaluateAsync<int>($"() => [...document.querySelectorAll('.report-sheet')].filter(s => [...s.querySelectorAll('.report-notes__text p')].some(p => /word|{ReportDevHostFixture.NoteStart}/.test(p.textContent) && p.textContent.length > 300)).length");
        Assert.True(sheetsWithNote >= 2, $"sheets with the long note: {sheetsWithNote}");
    }

    /// <summary>
    /// A module with many marker rows (the seed has at most 6 per module, which always fit): a block of 70 rows in the
    /// report's own sheets breaks between rows, keeps every row in order and runs over no edge.
    /// </summary>
    [E2EFact]
    public async Task A_list_taller_than_a_sheet_breaks_between_its_rows()
    {
        var page = await DocumentAsync("days=30");
        var rows = string.Concat(Enumerable.Range(1, 70).Select(i =>
            $"<div class=\"markers__row\"><div class=\"report-row__side\"><p class=\"report-row__title\">Row {i}</p></div><div style=\"height:7mm\"></div></div>"));
        await page.EvaluateAsync("""
            html => { document.open(); document.write(html); document.close(); }
            """, $$"""
            <!DOCTYPE html><html class="report-document" data-theme="light"><head>
            <link rel="stylesheet" href="_content/Neapnote.Ui/css/app.css"><link rel="stylesheet" href="_content/Neapnote.Ui/css/report.css">
            </head><body><div class="report" data-header="h" data-footer="f" data-page="Page {0} of {1}">
            <div class="report-block report-block--head"><h3 class="report-module">Many rows</h3></div>
            <div class="report-block report-markers" data-split-items=".markers__row"><div class="markers">{{rows}}</div></div>
            </div><script src="_content/Neapnote.Ui/js/reportpages.js"></script></body></html>
            """);
        await page.Locator("html[data-paged]").WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 60_000 });

        var check = await CheckSheetsAsync(page);
        AssertSheets(check);
        Assert.True(check.Sheets >= 3, $"sheets {check.Sheets}");
        var titles = await page.Locator(".report-row__title").AllTextContentsAsync();
        Assert.Equal(Enumerable.Range(1, 70).Select(i => $"Row {i}"), titles);
        Assert.True(await page.Locator(".report-markers.report-block--continued").CountAsync() >= 2);
    }

    /// <summary>
    /// A heading that starts a sheet (--newpage, like "Appendix: notes") followed by a list too tall for any sheet
    /// (seen on the test device: the heading alone on a page, the notes from the next): the list breaks below its heading.
    /// </summary>
    [E2EFact]
    public async Task A_heading_never_stays_alone_when_the_list_after_it_is_taller_than_a_sheet()
    {
        var page = await DocumentAsync("days=30");
        var rows = string.Concat(Enumerable.Range(1, 70).Select(i =>
            $"<div class=\"markers__row\"><div class=\"report-row__side\"><p class=\"report-row__title\">Row {i}</p></div><div style=\"height:7mm\"></div></div>"));
        await page.EvaluateAsync("""
            html => { document.open(); document.write(html); document.close(); }
            """, $$"""
            <!DOCTYPE html><html class="report-document" data-theme="light"><head>
            <link rel="stylesheet" href="_content/Neapnote.Ui/css/app.css"><link rel="stylesheet" href="_content/Neapnote.Ui/css/report.css">
            </head><body><div class="report" data-header="h" data-footer="f" data-page="Page {0} of {1}">
            <div class="report-block" style="height:120mm">Something before</div>
            <div class="report-block report-block--head report-block--newpage"><h3 class="report-module">Notes</h3></div>
            <div class="report-block report-markers" data-split-items=".markers__row"><div class="markers">{{rows}}</div></div>
            </div><script src="_content/Neapnote.Ui/js/reportpages.js"></script></body></html>
            """);
        await page.Locator("html[data-paged]").WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 60_000 });

        AssertSheets(await CheckSheetsAsync(page));
        var alone = await page.EvaluateAsync<int>("""
            () => [...document.querySelectorAll('.report-sheet__body')]
                .filter(b => b.children.length > 0 && [...b.children].every(c => c.classList.contains('report-block--head'))).length
            """);
        Assert.Equal(0, alone);
        var sameSheet = await page.EvaluateAsync<bool>("""
            () => { const head = document.querySelector('.report-block--head');
                    return head.closest('.report-sheet').querySelector('.markers__row') !== null; }
            """);
        Assert.True(sameSheet, "the list starts on the sheet of its heading");
        var titles = await page.Locator(".report-row__title").AllTextContentsAsync();
        Assert.Equal(Enumerable.Range(1, 70).Select(i => $"Row {i}"), titles);
    }

    /// <summary>CSV is folded on the report page; its buttons appear once it is opened.</summary>
    private static async Task OpenCsvAsync(IPage page)
    {
        var fold = page.Locator(".report-csv-fold .list-row--button");
        if (await fold.GetAttributeAsync("aria-expanded") != "true")
        {
            await fold.ClickAsync();
        }

        await Assertions.Expect(page.Locator(".report-csv")).ToBeVisibleAsync();
    }

    private async Task<IPage> ReportPageAsync()
    {
        var page = await _context.NewPageAsync();
        await page.SetViewportSizeAsync(412, 915);
        await page.GotoAsync(host.BaseUrl + "/report");
        await Assertions.Expect(page.Locator("#report-preview-title")).ToHaveTextAsync(new Regex(@"Preview · \d+ pages?"), new() { Timeout = 120_000 });
        return page;
    }

    [E2EFact]
    public async Task Several_quick_changes_lock_the_actions_and_give_exactly_one_build()
    {
        var page = await ReportPageAsync();
        await page.EvaluateAsync("""
            () => {
                window.__builds = 0;
                const frame = document.querySelector('.report-preview iframe');
                new MutationObserver(() => window.__builds++).observe(frame, { attributes: true, attributeFilter: ['srcdoc'] });
            }
            """);

        await OpenCsvAsync(page);
        var choices = page.Locator(".segmented .choice");
        await choices.Nth(0).ClickAsync();
        await Assertions.Expect(page.Locator(".report-print")).ToHaveAttributeAsync("aria-disabled", "true");
        await Assertions.Expect(page.Locator(".report-csv")).ToHaveAttributeAsync("aria-disabled", "true");
        await Assertions.Expect(page.Locator(".report-actions__wait")).ToContainTextAsync("The report is being put together");
        await choices.Nth(2).ClickAsync();
        await page.Locator(".toggle-row input").Last.ClickAsync();
        await choices.Nth(1).ClickAsync();

        await Assertions.Expect(page.Locator(".report-print")).ToHaveAttributeAsync("aria-disabled", "false", new() { Timeout = 120_000 });
        await page.WaitForTimeoutAsync(1500);
        Assert.Equal(1, await page.EvaluateAsync<int>("() => window.__builds"));
    }

    [E2EFact]
    public async Task Print_prints_the_report_document_not_the_app_page()
    {
        // Every frame, the hidden print frame included, reports what window.print() would print.
        await _context.AddInitScriptAsync("""
            window.print = () => {
                const sheets = document.querySelectorAll('.report-sheet').length;
                window.top.__printed = sheets > 0 ? 'report:' + sheets : 'app';
            };
            """);
        var page = await ReportPageAsync();
        var pages = Regex.Match(await page.Locator("#report-preview-title").InnerTextAsync(), @"\d+").Value;

        await page.Locator(".report-print").ClickAsync();

        await page.WaitForFunctionAsync("() => window.__printed !== undefined");
        Assert.Equal("report:" + pages, await page.EvaluateAsync<string>("() => window.__printed"));
    }

    [E2EFact]
    public async Task Without_well_being_the_calendar_shows_neutral_days_and_crashes()
    {
        var page = await ReportPageAsync();

        await page.Locator(".report-areas .list-row--button").ClickAsync();
        await page.Locator(".report-areas .chip", new() { HasText = "Well-being" }).ClickAsync();
        await Assertions.Expect(page.Locator(".report-print")).ToHaveAttributeAsync("aria-disabled", "false", new() { Timeout = 120_000 });

        var report = page.FrameLocator(".report-preview iframe");
        await Assertions.Expect(report.Locator("#report-calendar")).ToHaveTextAsync("Crashes per day");
        Assert.True(await report.Locator(".report-day--plain").CountAsync() > 80);
        Assert.Equal(0, await report.Locator(".report-day.report-day--none").CountAsync());
        await Assertions.Expect(report.Locator(".report-legend")).ToHaveTextAsync("Crash");
        Assert.Equal(0, await report.Locator(".report-figures dt", new() { HasText = "Overall" }).CountAsync());
    }

    private static async Task<string[]> SaveCsvAsync(IPage page, string button)
    {
        await OpenCsvAsync(page);
        var download = await page.RunAndWaitForDownloadAsync(() => page.GetByRole(AriaRole.Button, new() { Name = button }).ClickAsync());
        var path = await download.PathAsync();
        var bytes = await File.ReadAllBytesAsync(path);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// The machine-translated languages have the longest words of the app (es) and other date formats (bs): every
    /// element stays inside its sheet, no text is cut off in its box, and the page numbers follow the language.
    /// </summary>
    [E2EFact]
    public async Task In_spanish_and_bks_nothing_runs_over_the_sheet()
    {
        var page = await _context.NewPageAsync();
        try
        {
            foreach (var (language, pageNumber) in new[] { ("Español", "Página {0} de {1}"), ("Bosanski", "Stranica {0} od {1}") })
            {
                await ChooseLanguageAsync(page, language);
                var document = await DocumentAsync("days=180&notes=true");

                var check = await CheckSheetsAsync(document);
                var clipped = await document.EvaluateAsync<string[]>("""
                    () => [...document.querySelectorAll('.report-sheet *')]
                        .filter(e => e.children.length === 0 && !e.closest('.visually-hidden') && e.clientWidth > 2
                            && e.scrollWidth > e.clientWidth + 1)
                        .slice(0, 5).map(e => `${e.className || e.tagName}: ${e.textContent.trim().slice(0, 40)}`)
                    """);

                Assert.Empty(check.Overflow);
                Assert.Empty(check.Split);
                Assert.Empty(clipped);
                Assert.Equal(Enumerable.Range(1, check.Sheets).Select(i => string.Format(pageNumber, i, check.Sheets)), check.Numbers);
                await document.CloseAsync();
            }
        }
        finally
        {
            await ChooseLanguageAsync(page, "English");
            await page.CloseAsync();
        }
    }

    /// <summary>
    /// The day ruler's popup in BKS: the day comes from the app's culture, not from the browser's locale data, which
    /// lacks bs here (it showed "M02 3, Tue").
    /// </summary>
    [E2EFact]
    public async Task The_day_ruler_names_the_day_in_bks()
    {
        var page = await _context.NewPageAsync();
        try
        {
            await ChooseLanguageAsync(page, "Bosanski");
            await page.GotoAsync(host.BaseUrl + "/history");
            var plot = page.Locator("figure.chart [data-ruler-plot]").First;
            var head = page.Locator(".ruler-pop:not([hidden]) .ruler-pop__head").First;
            // The page renders before the circuit runs and again after it; hover until the popup answers.
            for (var attempt = 0; attempt < 40 && await head.CountAsync() == 0; attempt++)
            {
                await page.WaitForTimeoutAsync(500);
                try
                {
                    await plot.HoverAsync(new() { Position = new() { X = 20 + attempt, Y = 20 }, Timeout = 5000 });
                }
                catch (PlaywrightException)
                {
                    // Re-rendered under the pointer; the next attempt finds the new element.
                }
            }

            Assert.Matches(@"^(pon|uto|sri|čet|pet|sub|ned) \d{1,2}\. (jan|feb|mar|apr|maj|jun|jul|aug|sep|okt|nov|dec)\b",
                await head.TextContentAsync());
        }
        finally
        {
            await ChooseLanguageAsync(page, "English");
            await page.CloseAsync();
        }
    }

    private async Task ChooseLanguageAsync(IPage page, string language)
    {
        await page.GotoAsync(host.BaseUrl + "/settings");
        var choice = page.Locator("[data-tour=settings-appearance] .choice", new() { HasText = language });
        for (var attempt = 0; attempt < 40 && await choice.GetAttributeAsync("aria-checked") != "true"; attempt++)
        {
            await choice.ClickAsync();
            await page.WaitForTimeoutAsync(250);
        }

        Assert.Equal("true", await choice.GetAttributeAsync("aria-checked"));
    }

    [E2EFact]
    public async Task The_csv_names_units_and_follows_the_language()
    {
        var page = await ReportPageAsync();

        var english = await SaveCsvAsync(page, "Save CSV");
        Assert.StartsWith("Date,Crash day,Crash began,", english[0], StringComparison.Ordinal);
        Assert.Contains("(min)", english[0], StringComparison.Ordinal);
        Assert.Contains("(1–5)", english[0], StringComparison.Ordinal);
        Assert.Equal(91, english.Length);
        // "," separates and "." is the decimal point: every row has as many fields as the header.
        var columns = english[0].Split(',').Length;
        Assert.All(english.Skip(1), line => Assert.Equal(columns, line.Split(',').Length));

        // German: semicolon and decimal comma.
        await page.GotoAsync(host.BaseUrl + "/settings");
        var german = page.Locator("[data-tour=settings-appearance] .choice", new() { HasText = "Deutsch" });
        for (var attempt = 0; attempt < 40 && await german.GetAttributeAsync("aria-checked") != "true"; attempt++)
        {
            await german.ClickAsync();
            await page.WaitForTimeoutAsync(250);
        }

        try
        {
            await page.GotoAsync(host.BaseUrl + "/report");
            await Assertions.Expect(page.Locator("#report-preview-title")).ToHaveTextAsync(new Regex(@"Vorschau · \d+ Seiten?"), new() { Timeout = 120_000 });
            var lines = await SaveCsvAsync(page, "CSV speichern");
            Assert.StartsWith("Datum;Crash-Tag;Crash-Beginn;", lines[0], StringComparison.Ordinal);
            Assert.Contains("(min)", lines[0], StringComparison.Ordinal);
            // ";" separates and "," is the decimal comma: the same number of fields, no decimal point.
            var germanColumns = lines[0].Split(';').Length;
            Assert.All(lines.Skip(1), line => Assert.Equal(germanColumns, line.Split(';').Length));
            Assert.DoesNotContain(lines.Skip(1), line => Regex.IsMatch(line, @"\d\.\d"));
        }
        finally
        {
            await page.GotoAsync(host.BaseUrl + "/settings");
            var back = page.Locator("[data-tour=settings-appearance] .choice", new() { HasText = "English" });
            for (var attempt = 0; attempt < 40 && await back.GetAttributeAsync("aria-checked") != "true"; attempt++)
            {
                await back.ClickAsync();
                await page.WaitForTimeoutAsync(250);
            }
        }
    }
}

/// <summary>A fresh DevHost with one running crash and nothing else: the analysis is locked.</summary>
public sealed class LockedDevHostFixture : DevHostFixture
{
    protected override async Task PrepareAsync()
    {
        var context = await Browser.NewContextAsync(new() { Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(BaseUrl + "/");
        var start = page.Locator(".crash-start");
        for (var attempt = 0; attempt < 40 && await page.Locator(".crash-row--running, .crash-banner").CountAsync() == 0; attempt++)
        {
            await start.ClickAsync();
            await page.WaitForTimeoutAsync(500);
        }

        await context.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class LockedDevHostCollection : ICollectionFixture<LockedDevHostFixture>
{
    public const string Name = "Locked DevHost";
}

/// <summary>The report while hints are locked but a crash lies in the period.</summary>
[Collection(LockedDevHostCollection.Name)]
public sealed class LockedReportTests(LockedDevHostFixture host)
{
    [E2EFact]
    public async Task Locked_hints_offer_only_the_crash_reviews_and_the_report_has_no_hints_section()
    {
        var context = await host.Browser.NewContextAsync(new() { Locale = "en-US", ViewportSize = new() { Width = 412, Height = 915 } });
        try
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync(host.BaseUrl + "/report");
            await Assertions.Expect(page.Locator("#report-preview-title")).ToHaveTextAsync(new Regex(@"Preview · \d+ pages?"), new() { Timeout = 120_000 });

            await Assertions.Expect(page.Locator(".toggle-row .choice-title")).ToHaveTextAsync(["Crash reviews", "Include notes"]);
            await Assertions.Expect(page.Locator(".report-page__locked")).ToHaveTextAsync("Hints are added once the analysis is unlocked.");
            var report = page.FrameLocator(".report-preview iframe");
            Assert.Equal(0, await report.Locator(".report-section", new() { HasText = "Hints" }).CountAsync());
            Assert.Equal(1, await report.Locator(".report-crashes li").CountAsync());
        }
        finally
        {
            await context.DisposeAsync();
        }
    }
}
