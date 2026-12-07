using System.Collections;
using System.Globalization;
using System.Resources;
using Bunit;
using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Ui.Analysis;
using Neapnote.Ui.Resources;
using static Neapnote.Ui.Tests.Analysis.AnalysisTestData;

namespace Neapnote.Ui.Tests.Analysis;

/// <summary>The crash review, rendered from built reviews (no engine).</summary>
public class CrashReviewViewTests : UiTestContext
{
    private static readonly DateOnly Start = new(2026, 10, 26);

    private static CrashReviewRow Number(string key, double window, double baseline, double low, double high, double axisMin,
        double axisMax, double score = 1) =>
        new(Feature(key), score, window, baseline, low, high, axisMin, axisMax, [window, window, window], 60);

    private static CrashReviewRow YesNo(string key, double?[] days, double share) =>
        new(Feature(key), 1, days.Count(d => d is 1) / (double)days.Count(d => d is not null), share, 0, 0.33, 0, 1, days, 60);

    private static CrashReview Review(IReadOnlyList<CrashReviewRow> rows, IReadOnlyList<AnalysisFeature>? news = null,
        IReadOnlyList<AnalysisFeature>? onlyCrash = null, int usable = 61) =>
        new(Start, usable, rows, news ?? [], onlyCrash ?? []);

    private IRenderedComponent<CrashReviewView> RenderReview(CrashReview review, string culture = "en") =>
        Render<CrashReviewView>(p => p.Add(v => v.Review, review).Add(v => v.Text, AnalysisTestData.Text(culture)));

    /// <summary>Every feature of the review: those of the analysis and symptoms and pain (catalog and one own tag).</summary>
    private static IReadOnlyList<AnalysisFeature> ReviewFeatures()
    {
        var day = Today.AddDays(-1);
        var at = new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        Entry Entry(ModulePayload payload) => new() { Id = Guid.NewGuid(), Day = day, CreatedUtc = at, UpdatedUtc = at, Payload = payload };
        var entries = new List<Entry>
        {
            Entry(new SymptomsPayload { Items = [.. ModuleCatalog.SymptomTags.Select(t => new SymptomItem { TagId = t.Id, Intensity = 3 }),
                new SymptomItem { TagId = OwnTagId }] }),
            Entry(new PainPayload { Regions = [new PainRegion { RegionId = "head", Intensity = 4 }] }),
        };
        var recorded = new bool[AnalysisRules.RangeDays];
        recorded[^2] = true;
        var review = FeatureExtractor.ExtractReview(First, AnalysisRules.RangeDays, entries,
            new HashSet<ModuleId> { ModuleId.Symptoms, ModuleId.Pain }, recorded).Select(f => f.Feature);
        return [.. AllFeatures(), .. review];
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Every_feature_of_the_review_has_a_name_that_starts_with_a_capital(string culture)
    {
        var text = AnalysisTestData.Text(culture);
        var features = ReviewFeatures();
        foreach (var feature in features)
        {
            var name = text.FeatureName(feature);
            Assert.False(string.IsNullOrWhiteSpace(name), feature.Key);
            Assert.DoesNotContain("_", name);
            Assert.True(char.IsUpper(name[0]), $"{feature.Key}: {name}");
        }

        Assert.Equal(culture == "en" ? "Strongest symptom" : "Stärkstes Symptom", text.FeatureName(FeatureIn("symptoms.max", features)));
        Assert.Equal(culture == "en" ? "Nausea" : "Übelkeit", text.FeatureName(FeatureIn("symptoms.items:nausea", features)));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Every_number_feature_name_key_is_used(string culture)
    {
        var resources = new ResourceManager(typeof(Strings).FullName!, typeof(Strings).Assembly);
        var keys = resources.GetResourceSet(culture == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture), true, false)!
            .Cast<DictionaryEntry>().Select(e => (string)e.Key).Where(k => k.StartsWith("AnalysisFeature_", StringComparison.Ordinal)).Order();
        var numbers = FeatureExtractor.NumberKeys.Concat(FeatureExtractor.ReviewNumberKeys)
            .Select(k => "AnalysisFeature_" + string.Concat(k.Split('.').Select(p => char.ToUpperInvariant(p[0]) + p[1..]))).Order();

        Assert.Equal(numbers, keys);
    }

    [Fact]
    public void Values_read_as_planned_with_the_direction_for_screen_readers_only()
    {
        var text = AnalysisTestData.Text("de");

        Assert.Equal("im Mittel 8,3 von 10 · sonst 4,6", text.ReviewValue(Number("strain.overall", 8.3333, 4.6, 3, 6, 0, 10)));
        Assert.Equal("im Mittel 1,3 von 5 · sonst 3,1", text.ReviewValue(Number("sleep.quality", 1.3333, 3.1, 2, 4, 1, 5)));
        Assert.Equal("im Mittel 5\u00a0h\u00a020\u00a0min · sonst 7\u00a0h\u00a05\u00a0min",
            text.ReviewValue(Number("hc.sleep", 320, 425, 380, 470, 300, 520)));
        Assert.Equal("im Mittel 4.213 · sonst 6.020", text.ReviewValue(Number("hc.steps", 4213.4, 6020.2, 5000, 7000, 3000, 9000)));
        Assert.Equal("an 2 von 3 Tagen mit Ernährungseintrag · sonst an 18\u00a0% dieser Tage", text.ReviewValue(YesNo("nutrition.tags:coffee", [1, 1, 0], 0.18)));
        Assert.Equal("unter deinem Schnitt", text.ReviewDirection(Number("sleep.quality", 1.3, 3.1, 2, 4, 1, 5)));

        var cut = RenderReview(Review([Number("strain.overall", 8.3333, 4.6, 3, 6, 0, 10)]), "de");
        Assert.Equal("im Mittel 8,3 von 10 · sonst 4,6, über deinem Schnitt", cut.Find(".review__value").TextContent);
        Assert.Equal(", über deinem Schnitt", cut.Find(".review__value .visually-hidden").TextContent);
    }

    [Theory]
    [InlineData("en", "movement.activities:walking", "on 2 of 2 days with an activity · otherwise on 61\u00a0% of those days")]
    [InlineData("de", "movement.activities:walking", "an 2 von 2 Tagen mit Aktivität · sonst an 61\u00a0% dieser Tage")]
    [InlineData("en", "nutrition.tags:coffee", "on 2 of 2 days with a food entry · otherwise on 61\u00a0% of those days")]
    [InlineData("de", "nutrition.tags:coffee", "an 2 von 2 Tagen mit Ernährungseintrag · sonst an 61\u00a0% dieser Tage")]
    [InlineData("en", "medication.items:" + OwnTagId, "on 2 of 2 days with a medication entry · otherwise on 61\u00a0% of those days")]
    [InlineData("de", "medication.items:" + OwnTagId, "an 2 von 2 Tagen mit Medikamenteneintrag · sonst an 61\u00a0% dieser Tage")]
    [InlineData("en", "hydration.fluidSufficient:no", "on 2 of 2 days · otherwise on 61\u00a0% of days")]
    [InlineData("de", "hydration.fluidSufficient:no", "an 2 von 2 Tagen · sonst an 61\u00a0% der Tage")]
    public void Yes_no_features_known_only_on_some_days_name_their_denominator(string culture, string key, string expected)
    {
        var row = YesNo(key, [1, null, 1], 0.61);

        Assert.Equal(expected, AnalysisTestData.Text(culture).ReviewValue(row));
        var cut = RenderReview(Review([row]), culture);
        Assert.Equal(expected, cut.Find(".review__value").TextContent.Trim());
    }

    [Fact]
    public void The_strip_draws_band_average_and_window_on_the_axis()
    {
        var cut = RenderReview(Review([Number("strain.overall", 8, 4, 3, 6, 0, 10)]));

        Assert.Equal("left: 30%; right: 40%", cut.Find(".strip__band").GetAttribute("style"));
        Assert.Equal("left: 40%", cut.Find(".strip__mean").GetAttribute("style"));
        Assert.Equal("left: 80%", cut.Find(".strip__dot").GetAttribute("style"));
        Assert.Equal("true", cut.Find(".strip").GetAttribute("aria-hidden"));
    }

    [Fact]
    public void Yes_no_rows_show_three_day_dots()
    {
        var cut = RenderReview(Review([YesNo("nutrition.tags:coffee", [1, null, 1], 0.18)]));

        Assert.Equal(["with", "none", "with"], cut.FindAll(".daydots i").Select(i => i.ClassName ?? ""));
        Assert.Empty(cut.FindAll(".strip"));
        Assert.Equal("on 2 of 2 days with a food entry · otherwise on 18\u00a0% of those days", cut.Find(".review__value").TextContent.Trim());
    }

    [Fact]
    public void Five_rows_then_more_and_the_new_lines_outside_the_limit()
    {
        string[] keys = ["strain.overall", "sleep.quality", "energy.overall", "strain.cognitive", "hc.sleep", "hc.steps", "hc.restingHeartRate"];
        var rows = keys.Select(k => Number(k, 5, 3, 2, 4, 0, 10)).ToList();
        var cut = RenderReview(Review(rows, news: [Feature("nutrition.tags:alcohol")], onlyCrash: [Feature("nutrition.tags:sugar")]));

        Assert.Equal(5, cut.FindAll(".review__row").Count);
        var more = cut.Find(".review__more");
        Assert.Contains("button--quiet", more.ClassName);
        Assert.Equal("More (2)", more.TextContent);
        var lines = cut.FindAll(".review__new").Select(p => p.TextContent).ToList();
        Assert.Equal(["New in these days (not logged in the 90 days before): Alcohol",
            "Otherwise only logged on crash or recovery days: Sugar"], lines);
        Assert.Equal("The 3 days before (Oct 23 – Oct 25), compared with usual:", cut.Find(".review__head").TextContent);
        Assert.StartsWith("Even in perfectly ordinary 3-day stretches", cut.Find(".review__ordinary").TextContent);
        Assert.Equal("Based on 61 days analysed", cut.Find(".review__basis").TextContent);
        Assert.Equal("This is a comparison, not a hint of a connection. Check for yourself whether it fits you.",
            cut.Find(".review__self").TextContent);

        more.Click();

        Assert.Equal(7, cut.FindAll(".review__row").Count);
        Assert.Empty(cut.FindAll(".review__more"));
    }

    [Fact]
    public void Only_new_features_still_show_the_head_and_no_rows()
    {
        var cut = RenderReview(Review([], news: [Feature("nutrition.tags:alcohol")]));

        Assert.Empty(cut.FindAll(".review__rows"));
        Assert.Single(cut.FindAll(".review__new"));
        Assert.Single(cut.FindAll(".review__head"));
    }

    [Fact]
    public void Nothing_outside_and_too_few_days_read_calmly()
    {
        var empty = RenderReview(Review([]));
        Assert.Equal("In the 3 days before (Oct 23 – Oct 25), nothing was outside your usual range.", empty.Find(".review__empty").TextContent);
        Assert.Equal("Based on 61 days analysed", empty.Find(".review__basis").TextContent);
        Assert.Empty(empty.FindAll(".review__self"));

        var few = RenderReview(Review([], usable: 9));
        Assert.Equal("There is no comparison for this crash: of the 90 comparison days before, too few can be "
            + "analysed (9, 14 are needed). Crash and recovery days do not count.", few.Find(".review__empty").TextContent);
        Assert.Empty(few.FindAll(".review__basis"));
    }

    [Fact]
    public void The_section_lists_three_crash_days_and_opens_a_review_in_place()
    {
        var items = Enumerable.Range(0, 5)
            .Select(i => new CrashReviewItem(Review([]) with { StartDay = Start.AddDays(-10 * i) },
                i == 1 ? ["Oct 16 10:00–12:00", "Oct 16 18:00–20:00"] : [$"crash {i}"], Running: i == 0))
            .ToList();
        var cut = Render<CrashReviewSection>(p => p.Add(s => s.Items, items).Add(s => s.Text, AnalysisTestData.Text("en")));

        Assert.Equal("Crash review", cut.Find("h2").TextContent);
        Assert.Equal("What was different before a crash? The 3 days before the crash are compared with the 90 days before that "
            + "(without crash and recovery days).", cut.Find(".review-section__intro").TextContent);
        var rows = cut.FindAll(".review-crash");
        Assert.Equal(3, rows.Count);
        Assert.Contains("review-crash--running", rows[0].ClassName);
        Assert.Equal(2, rows[1].QuerySelectorAll(".review-crash__labels span").Length);
        Assert.Empty(cut.FindAll(".review"));
        Assert.Equal("More crashes (2)", cut.Find(".review-more-crashes").TextContent);

        cut.FindAll(".review-crash")[1].Click();

        var open = cut.FindAll(".review-crash")[1];
        Assert.Equal("true", open.GetAttribute("aria-expanded"));
        Assert.Equal(open.GetAttribute("aria-controls"), cut.Find(".review").Id);

        cut.Find(".review-more-crashes").Click();
        Assert.Equal(5, cut.FindAll(".review-crash").Count);
    }

    private static AnalysisFeature FeatureIn(string key, IReadOnlyList<AnalysisFeature> features) => features.Single(f => f.Key == key);
}
