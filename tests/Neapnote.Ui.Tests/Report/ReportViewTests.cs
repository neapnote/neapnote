using System.Globalization;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Report;
using Neapnote.Ui.Report;
using static Neapnote.Ui.Tests.Analysis.AnalysisTestData;

namespace Neapnote.Ui.Tests.Report;

/// <summary>
/// The report document, loaded by the real <see cref="ReportService"/> from in-memory entries and
/// rendered as it is printed. "Today" is 2026-10-28, the zone is UTC; 90 days start on 2026-07-31.
/// </summary>
public partial class ReportViewTests : UiTestContext
{
    private static readonly HashSet<ModuleId> AllModules = [.. ModuleCatalog.All.Select(m => m.Id)];

    private static DateOnly D(int month, int day) => new(2026, month, day);

    private void Seed(DateOnly day, ModulePayload payload)
    {
        var entry = Entry.Create(day, payload, Clock);
        EntryRepository.Entries[entry.Id] = entry;
    }

    private void SeedDays()
    {
        Seed(D(10, 20), new EnergyPayload { Overall = 2 });
        Seed(D(10, 21), new EnergyPayload { Overall = 4 });
        Seed(D(10, 22), new EnergyPayload { Overall = 3 });
        Seed(D(10, 21), new PainPayload { Regions = [new PainRegion { RegionId = "head", Intensity = 6 }] });
        Seed(D(10, 22), new PainPayload { Regions = [new PainRegion { RegionId = "head", Intensity = 3 }, new PainRegion { RegionId = "kneeLeft" }] });
        Seed(D(10, 18), new CrashPayload
        {
            StartUtc = new DateTimeOffset(2026, 10, 18, 10, 30, 0, TimeSpan.Zero),
            EndUtc = new DateTimeOffset(2026, 10, 19, 15, 0, 0, TimeSpan.Zero),
            Severity = 8,
            SuspectedTrigger = "Long appointment",
        });
    }

    private async Task<ReportData> LoadAsync(IReadOnlySet<ModuleId>? modules = null, bool notes = false, int days = 90) =>
        await Services.GetRequiredService<ReportService>().LoadAsync(new ReportRequest(days, modules ?? AllModules, false, notes));

    private IRenderedComponent<ReportView> RenderReport(ReportData data, string culture = "en") =>
        Render<ReportView>(p => p.Add(v => v.Data, data).Add(v => v.Culture, CultureInfo.GetCultureInfo(culture)));

    private static AnalysisRun Unlocked(IReadOnlyList<AnalysisHint> hints, IReadOnlyList<CrashReview>? reviews = null) =>
        new(new AnalysisResult(new AnalysisProgress(200, 12), 512, hints, hints, reviews ?? []) { FirstRecordedDay = D(1, 5).AddYears(-1) },
            [], true, new AnalysisRunStats(0, 0, 0, 0, 0, 0, 0, 0, 0));

    private static CrashReview ReviewWithRows(int rows) =>
        new(D(10, 18), 61,
        [
            .. new[] { "sleep.quality", "strain.overall", "energy.overall", "energy.energy", "energy.mood", "strain.physical" }
                .Take(rows)
                .Select(k => new CrashReviewRow(Feature(k), 1, 8, 4, 3, 6, 0, 10, [8, 8, 8], 60)),
        ], [], []);

    [Fact]
    public async Task The_cover_shows_title_period_figures_months_and_crashes()
    {
        SeedDays();

        var cut = RenderReport(await LoadAsync());

        Assert.Equal("Excerpt from my diary", cut.Find(".report-cover__title").TextContent);
        Assert.Equal("July 31 – October 28, 2026 · 90 days", cut.Find(".report-cover__period").TextContent);
        var figures = cut.FindAll(".report-figures > div").Select(f => (f.QuerySelector("dt")!.TextContent, f.QuerySelector("dd")!.TextContent)).ToList();
        Assert.Equal(
            [("of 90 days recorded", "3"), ("Crashes", "1"), ("Days in a crash", "2"), ("Overall, average (1–5)", "3.0"), ("Days with pain", "2")],
            figures);
        Assert.Equal(["July 2026", "August 2026", "September 2026", "October 2026"], cut.FindAll(".report-month caption").Select(c => c.TextContent));
        Assert.Single(cut.FindAll(".report-crashes li"));
        Assert.Equal(2, cut.FindAll(".report-day--crash").Count);
        Assert.Contains("not a medical assessment", cut.Find(".report-disclaimer").TextContent);
    }

    [Fact]
    public async Task Days_before_the_period_are_faint_in_the_calendar()
    {
        SeedDays();

        var cut = RenderReport(await LoadAsync());

        var july = cut.FindAll(".report-month")[0];
        Assert.Equal(30, july.QuerySelectorAll(".report-day--out").Length);
        Assert.Equal("31", july.QuerySelector(".report-day:not(.report-day--out)")!.TextContent);
    }

    [Fact]
    public async Task Without_the_well_being_module_the_calendar_shows_neutral_days_and_crashes_only()
    {
        SeedDays();

        var cut = RenderReport(await LoadAsync(new HashSet<ModuleId> { ModuleId.Pain }));

        Assert.Equal("Crashes per day", cut.Find("#report-calendar").TextContent);
        Assert.Equal(4, cut.FindAll(".report-month").Count);
        Assert.Empty(cut.FindAll(".report-day--none"));
        Assert.Empty(cut.FindAll(".report-day[class*=cal__tile--v]"));
        Assert.Equal(90, cut.FindAll(".report-day--plain").Count);
        Assert.Equal("Crash", cut.Find(".report-legend").TextContent.Trim());
        var crashDay = cut.FindAll(".report-day--crash")[0];
        Assert.Equal("October 18, crash", crashDay.GetAttribute("aria-label"));
        Assert.Equal("October 21", cut.FindAll(".report-day").Single(d => d.GetAttribute("aria-label") == "October 21").GetAttribute("aria-label"));
        Assert.DoesNotContain(cut.FindAll(".report-figures dt"), dt => dt.TextContent.StartsWith("Overall", StringComparison.Ordinal));
        Assert.DoesNotContain(cut.FindAll(".report-module"), h => h.TextContent == "Well-being");
    }

    [Fact]
    public async Task With_the_well_being_module_each_day_reads_its_value()
    {
        SeedDays();

        var cut = RenderReport(await LoadAsync());

        Assert.Equal("Overall per day", cut.Find("#report-calendar").TextContent);
        Assert.Contains(cut.FindAll(".report-day"), d => d.GetAttribute("aria-label") is { } label && label.StartsWith("October 21", StringComparison.Ordinal) && label.Contains('4'));
    }

    [Fact]
    public async Task Without_hints_the_section_names_the_period_analysed()
    {
        SeedDays();
        var data = await LoadAsync() with { Analysis = Unlocked([]) };

        var cut = RenderReport(data);

        Assert.Contains(cut.FindAll(".report-section"), h => h.TextContent == "Hints");
        Assert.Contains(cut.FindAll("p"), p => p.TextContent == "Nothing stands out in my entries from Jan 5, 2025 to Oct 28, 2026 so far.");
        Assert.Empty(cut.FindAll(".report-intro"));
        Assert.Contains("can hardly stand out", cut.Find(".report-footnote").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_chart_has_its_margin_column_with_uniform_figures()
    {
        SeedDays();

        var cut = RenderReport(await LoadAsync());

        // The range never breaks at its dash (word joiners around it).
        var row = cut.FindAll(".report-row").First(r => r.QuerySelector(".report-row__title")!.TextContent == "Overall (1\u2060–\u20605)");
        Assert.Equal(["Days recorded", "Lowest", "Highest", "Average"], row.QuerySelectorAll("dt").Select(d => d.TextContent));
        Assert.Equal(["3 of 90", "2", "4", "3.0"], row.QuerySelectorAll("dd").Select(d => d.TextContent));
        Assert.NotNull(row.QuerySelector("figure.chart"));
    }

    [Fact]
    public async Task The_pain_module_ends_with_the_body_map_and_its_table()
    {
        SeedDays();

        var cut = RenderReport(await LoadAsync());

        var pain = cut.Find(".report-pain");
        Assert.NotNull(pain.QuerySelector(".body-map--both"));
        var rows = pain.QuerySelectorAll("tbody tr").Select(r => r.TextContent.Trim()).ToList();
        Assert.Equal(2, rows.Count);
        Assert.StartsWith("Head", rows[0]);
        Assert.EndsWith("4.5", rows[0]);
        Assert.EndsWith("–", rows[1]);
    }

    [Fact]
    public async Task Notes_appear_only_with_the_option_and_the_marker_row_never()
    {
        SeedDays();
        Seed(D(10, 21), new NotePayload { Text = "First line\nSecond line" });

        var without = RenderReport(await LoadAsync());
        Assert.Empty(without.FindAll(".report-notes"));
        Assert.DoesNotContain("Note present", without.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("First line", without.Markup, StringComparison.Ordinal);

        var with = RenderReport(await LoadAsync(notes: true));
        var items = with.FindAll(".report-notes li");
        Assert.Equal(2, items.Count);
        Assert.Equal("What came before? (crash Oct 18): ", items[0].QuerySelector(".report-notes__kind")!.TextContent);
        Assert.Equal("What came before? (crash Oct 18): Long appointment", items[0].QuerySelector("p")!.TextContent);
        Assert.Equal(["First line", "Second line"], items[1].QuerySelectorAll("p").Select(p => p.TextContent));
        Assert.Null(items[1].QuerySelector(".report-notes__kind"));
        Assert.DoesNotContain("Note present", with.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hints_are_printed_with_the_period_analysed_and_without_controls()
    {
        SeedDays();
        var hint = Hint(Low("sleep.quality", 2), strength: HintStrength.Strong);
        var data = await LoadAsync() with { Analysis = Unlocked([hint]), Hints = [hint], HiddenFeatures = 2 };

        var cut = RenderReport(data);

        Assert.Contains("from Jan 5, 2025 to Oct 28, 2026", cut.Markup, StringComparison.Ordinal);
        var card = cut.Find(".hint");
        Assert.Equal("512 days analysed, 8 crashes (Jan 2025 – Oct 2026)", card.QuerySelector(".hint__basis")!.TextContent);
        Assert.Null(card.QuerySelector(".hint__self"));
        Assert.Null(card.QuerySelector(".hint__toggle"));
        Assert.Empty(cut.FindAll("button:not(.chart__head)"));
        Assert.Contains("can hardly stand out", cut.Find(".report-footnote").TextContent, StringComparison.Ordinal);
        Assert.Contains(cut.FindAll(".report-muted"), p => p.TextContent == "2 features are hidden and do not appear here.");
    }

    [Fact]
    public async Task While_hints_are_locked_only_the_reviews_appear()
    {
        SeedDays();
        var locked = new AnalysisRun(new AnalysisResult(new AnalysisProgress(10, 1), 0, [], [], []), [], true,
            new AnalysisRunStats(0, 0, 0, 0, 0, 0, 0, 0, 0));
        var data = await LoadAsync() with { Analysis = locked, Reviews = [ReviewWithRows(2)] };

        var cut = RenderReport(data);

        var sections = cut.FindAll(".report-section").Select(h => h.TextContent).ToList();
        Assert.DoesNotContain("Hints", sections);
        Assert.Contains("Crash reviews", sections);
        // The date breaks only before the dash, the severity has a line of its own; inside a date nothing breaks.
        var lines = cut.Find(".report-review__date p").InnerHtml.Split("<br>");
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("Oct&nbsp;18&nbsp;", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("–&nbsp;Oct&nbsp;19&nbsp;", lines[1], StringComparison.Ordinal);
        Assert.DoesNotContain(" ", lines[0] + lines[1], StringComparison.Ordinal);
        Assert.Equal("Severe", lines[2]);
    }

    [Fact]
    public async Task A_review_in_the_report_shows_every_row_and_neutral_texts()
    {
        SeedDays();
        var data = await LoadAsync() with { Analysis = Unlocked([]), Reviews = [ReviewWithRows(6)] };

        var cut = RenderReport(data);

        var review = cut.Find(".report-review .review");
        Assert.Equal(6, review.QuerySelectorAll(".review__row").Length);
        Assert.Equal("3 days before: Oct 15 – Oct 17", review.QuerySelector(".review__head")!.TextContent);
        Assert.Null(review.QuerySelector(".review__ordinary"));
        Assert.Null(review.QuerySelector(".review__self"));
        Assert.Null(review.QuerySelector("button"));
        Assert.DoesNotContain("your", review.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_markup_holds_no_fixed_colours()
    {
        SeedDays();
        Seed(D(10, 21), new NotePayload { Text = "x" });
        var hint = Hint(Low("sleep.quality", 2));
        var data = await LoadAsync(notes: true) with { Analysis = Unlocked([hint]), Hints = [hint], Reviews = [ReviewWithRows(3)] };

        var cut = RenderReport(data);

        Assert.DoesNotMatch(FixedColour(), cut.Markup);
    }

    [Fact]
    public async Task The_German_report_speaks_in_the_first_person_or_neutrally()
    {
        SeedDays();
        var hint = Hint(Low("sleep.quality", 2));
        var data = await LoadAsync(notes: true) with { Analysis = Unlocked([hint]), Hints = [hint], Reviews = [ReviewWithRows(6)] };

        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });

        var cut = RenderReport(data, "de");

        Assert.Equal("Auszug aus meinem Tagebuch", cut.Find(".report-cover__title").TextContent);
        Assert.DoesNotMatch(SecondPerson(), cut.Find(".report").TextContent);
    }

    // A colour written into the markup (hex, rgb(), hsl(), a fill or stroke attribute) would ignore the report's tokens.
    // References to the body map's own gradients (url(#…)) are no colours.
    [GeneratedRegex(@"(?<!url\()#[0-9a-fA-F]{3,8}\b(?![\w-])|rgba?\(|hsla?\(|\s(fill|stroke)=""(?!none|url\()", RegexOptions.CultureInvariant)]
    private static partial Regex FixedColour();

    [GeneratedRegex(@"\b(du|dein\w*|dir|dich)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecondPerson();
}
