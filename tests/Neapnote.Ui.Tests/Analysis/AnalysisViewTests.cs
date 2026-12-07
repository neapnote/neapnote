using Bunit;
using Neapnote.Core.Analysis;
using Neapnote.Core.Settings;
using Neapnote.Ui.Analysis;
using static Neapnote.Ui.Tests.Analysis.AnalysisTestData;

namespace Neapnote.Ui.Tests.Analysis;

/// <summary>The states after the unlock, rendered from built results (no engine).</summary>
public class AnalysisViewTests : UiTestContext
{
    private static readonly AnalysisProgress Unlocked = new(200, 12);

    private static AnalysisRun RunOf(IReadOnlyList<AnalysisHint> hints, int skipped = 0, bool crashModule = true,
        AnalysisProgress? progress = null) =>
        new(new AnalysisResult(progress ?? Unlocked, 512, hints, hints, []),
            [.. Enumerable.Range(0, skipped).Select(i => $"unreadable-{i}")], crashModule,
            new AnalysisRunStats(0, 0, 0, 0, 0, 0, 0, 0, 0));

    private IRenderedComponent<AnalysisView> RenderView(AnalysisRun run) =>
        Render<AnalysisView>(p => p.Add(v => v.Run, run).Add(v => v.Text, AnalysisTestData.Text("en")));

    private static AnalysisHint WithLags() => Hint(High("strain.overall", 8), a: 10, c: 14, p: 0.28, strength: HintStrength.Medium,
        days: new DayComparison(118, 16, 394, 28, 2, 0.01),
        lags: [new(1, 10, 300, 6.1, 4.8, 0.5, 0.2), new(2, 10, 300, 7.4, 4.8, 1.1, 0.01), new(3, 10, 300, 5.2, 4.8, 0.2, 0.5)]);

    private static List<AnalysisHint> Five() =>
    [
        Hint(Low("sleep.quality", 2), High("strain.overall", 8), a: 9, c: 14, p: 0.06, strength: HintStrength.Strong),
        WithLags(),
        Hint(Low("hc.sleep", 335), a: 6, c: 13, p: 0.21, strength: HintStrength.Weak),
        Hint(Present("nutrition.tags:alcohol"), strength: HintStrength.Weak),
        Hint(High("hc.restingHeartRate", 68), strength: HintStrength.Weak),
    ];

    [Fact]
    public void Three_hints_are_open_and_the_rest_waits_behind_more_hints()
    {
        var cut = RenderView(RunOf(Five()));

        Assert.Equal(3, cut.FindAll(".hint").Count);
        var more = cut.Find(".analysis-more");
        Assert.Equal("More hints (2)", more.TextContent.Trim());
        Assert.StartsWith("Things you log very often, such as coffee, can hardly stand out here", cut.Find(".analysis-footnote").TextContent);

        more.Click();

        Assert.Equal(5, cut.FindAll(".hint").Count);
        Assert.Empty(cut.FindAll(".analysis-more"));
    }

    [Fact]
    public void A_card_shows_title_strength_dots_observation_basis_and_self_check()
    {
        var cut = RenderView(RunOf([Five()[0]]));
        var card = cut.Find(".hint");

        Assert.Equal("Possible connection: low sleep quality and high exertion on the same day", card.QuerySelector("h2")!.TextContent);
        Assert.Equal("clear", card.QuerySelector(".strength")!.TextContent.Trim());
        Assert.Equal(3, card.QuerySelectorAll(".strength__bars i.on").Length);
        Assert.Equal(14, card.QuerySelectorAll(".hint__dots li").Length);
        Assert.Equal(9, card.QuerySelectorAll(".hint__dots li.with").Length);
        Assert.StartsWith("Before 9 of 14 crashes, the 3 days before included low sleep quality", card.QuerySelector(".hint__observation")!.TextContent);
        Assert.Equal("512 days analysed, 14 crashes · Strength: clear", card.QuerySelector(".hint__basis")!.TextContent);
        Assert.Equal("Check for yourself whether this fits you, and feel free to discuss it with your doctor.",
            card.QuerySelector(".hint__self")!.TextContent);
        Assert.Empty(cut.FindAll(".analysis-more"));
    }

    [Fact]
    public void Details_are_folded_and_show_the_descriptive_figures_without_a_p_value()
    {
        var cut = RenderView(RunOf([WithLags()]));
        var toggle = cut.Find(".hint__toggle");

        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Empty(cut.FindAll(".hint__details"));

        toggle.Click();

        Assert.Equal("true", cut.Find(".hint__toggle").GetAttribute("aria-expanded"));
        var details = cut.Find(".hint__details");
        Assert.Contains("118 days included high exertion (at least 8 of 10). In 16 cases a crash began within 3 days after (14",
            details.TextContent.Replace(' ', ' '));
        Assert.Contains("The crash usually began 2 days later.", details.TextContent);
        Assert.Equal("Descriptive only, not the basis of the hint", details.QuerySelector("h3")!.TextContent);
        var rows = details.QuerySelectorAll("tbody tr");
        Assert.Equal(3, rows.Length);
        Assert.Equal(["2 days before", "7.4", "4.8", "1.1"], rows[1].Children.Select(c => c.TextContent));
        // Mann-Whitney p stays out: neither its value nor a "p" column.
        Assert.DoesNotContain("0.01", details.TextContent);
        Assert.DoesNotContain(details.QuerySelectorAll("th"), th => th.TextContent.Trim() == "p");
    }

    [Fact]
    public void Details_of_a_yes_no_hint_have_no_lag_table()
    {
        var cut = RenderView(RunOf([Hint(Present("nutrition.tags:alcohol"))]));

        cut.Find(".hint__toggle").Click();

        Assert.Empty(cut.FindAll(".lag-table"));
    }

    [Fact]
    public void Empty_after_the_unlock_says_that_frequent_features_can_hardly_stand_out()
    {
        var cut = RenderView(RunOf([]));

        Assert.Equal(["Nothing stands out so far.", "Hints often appear only after many months.",
                "Things you log very often, such as coffee, can hardly stand out here: they come up in almost any 3 days in a "
                + "row, also without a crash. A missing hint about them means nothing."],
            cut.FindAll(".analysis-empty p").Select(p => p.TextContent));
        Assert.Empty(cut.FindAll(".analysis-footnote"));
    }

    [Theory]
    [InlineData(1, "1 entry could not be read.")]
    [InlineData(3, "3 entries could not be read.")]
    public void Unreadable_entries_get_a_quiet_line(int skipped, string text)
    {
        var cut = RenderView(RunOf(Five(), skipped: skipped));

        Assert.Equal(text, cut.Find(".analysis-note[role=status]").TextContent.Trim());
    }

    [Fact]
    public void The_crash_module_line_also_stands_above_hints()
    {
        var off = RenderView(RunOf(Five(), crashModule: false));
        var on = RenderView(RunOf(Five()));

        Assert.Contains("It is switched off.", off.Find(".analysis-note").TextContent);
        Assert.Empty(on.FindAll(".analysis-note"));
    }

    [Fact]
    public void The_crash_review_follows_the_hints_and_shows_while_locked()
    {
        var item = new CrashReviewItem(new CrashReview(new DateOnly(2026, 10, 26), 61, [], [], []), ["Oct 26 10:00–12:00"], false);
        var locked = Render<AnalysisView>(p => p.Add(v => v.Run, RunOf([], progress: new AnalysisProgress(10, 1)))
            .Add(v => v.Text, AnalysisTestData.Text("en")).Add(v => v.Reviews, [item]));

        Assert.Single(locked.FindAll(".analysis-lock"));
        Assert.Single(locked.FindAll(".review-section"));

        var none = RenderView(RunOf(Five()));
        Assert.Empty(none.FindAll(".review-section"));
    }
}
