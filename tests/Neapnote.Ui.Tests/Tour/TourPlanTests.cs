using Neapnote.Core.Modules;
using Neapnote.Ui.Tour;

namespace Neapnote.Ui.Tests.Tour;

public class TourPlanTests
{
    private static readonly ModuleId[] Suggested = [ModuleId.Energy, ModuleId.Sleep, ModuleId.Strain, ModuleId.Crash];

    [Fact]
    public void The_short_tour_has_five_steps_and_the_detailed_one_eleven()
    {
        Assert.Equal(5, TourPlan.For(TourKind.Short, Suggested).Count);
        Assert.Equal(11, TourPlan.For(TourKind.Detailed, Suggested).Count);
    }

    [Fact]
    public void Only_the_detailed_tour_shows_the_settings_in_the_order_of_the_hub()
    {
        Assert.Equal(["settings-modules"], SettingsTargets(TourKind.Short, healthConnect: true));
        Assert.Equal(["settings-modules", "settings-report", "settings-appearance"], SettingsTargets(TourKind.Detailed, healthConnect: false));
        Assert.Equal(["settings-modules", "settings-report", "settings-health", "settings-appearance"],
            SettingsTargets(TourKind.Detailed, healthConnect: true));
        Assert.Equal(12, TourPlan.For(TourKind.Detailed, Suggested, healthConnect: true).Count);
    }

    [Fact]
    public void The_report_step_points_at_its_row_and_comes_only_in_the_detailed_tour()
    {
        var step = new TourStep("settings", "[data-tour=\"settings-report\"]", "Settings_Report", "Tour_ReportText");

        Assert.Contains(step, TourPlan.For(TourKind.Detailed, Suggested));
        Assert.DoesNotContain(step, TourPlan.For(TourKind.Short, Suggested));
    }

    private static IEnumerable<string> SettingsTargets(TourKind kind, bool healthConnect) =>
        TourPlan.For(kind, Suggested, healthConnect).Where(s => s.Route == "settings").Select(s => s.Target.Split('"')[1]);

    [Theory]
    [InlineData(TourKind.Short, 4)]
    [InlineData(TourKind.Detailed, 10)]
    public void Without_the_crash_card_its_step_is_left_out(TourKind kind, int count)
    {
        var steps = TourPlan.For(kind, [ModuleId.Energy]);

        Assert.Equal(count, steps.Count);
        Assert.DoesNotContain(steps, s => s.TitleKey == "Tour_CrashTitle");
    }

    [Theory]
    [InlineData(TourKind.Short, 3)]
    [InlineData(TourKind.Detailed, 8)]
    public void Without_cards_only_the_steps_about_other_things_remain(TourKind kind, int count)
    {
        var steps = TourPlan.For(kind, []);

        Assert.Equal(count, steps.Count);
        Assert.DoesNotContain(steps, s => s.Target.Contains("card-", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(TourKind.Short, "Tour_ModulesTitle")]
    [InlineData(TourKind.Detailed, "Settings_Appearance")]
    public void Every_tour_begins_with_the_four_areas_and_ends_in_the_settings(TourKind kind, string last)
    {
        var steps = TourPlan.For(kind, Suggested);

        Assert.Equal("Tour_AreasTitle", steps[0].TitleKey);
        Assert.Equal(last, steps[^1].TitleKey);
    }

    [Fact]
    public void The_explanation_step_highlights_the_whole_card_header()
    {
        var step = TourPlan.For(TourKind.Detailed, Suggested).Single(s => s.TitleKey == "Tour_HelpTitle");

        Assert.EndsWith(".card__header", step.Target, StringComparison.Ordinal);
    }

    [Fact]
    public void The_chart_step_highlights_only_the_compact_period_choice()
    {
        var step = TourPlan.For(TourKind.Detailed, Suggested).Single(s => s.TitleKey == "Tour_ChartsTitle");

        Assert.Contains("history-range", step.Target, StringComparison.Ordinal);
    }

    [Fact]
    public void The_card_step_points_at_the_first_card_that_is_not_the_crash_card()
    {
        var steps = TourPlan.For(TourKind.Short, [ModuleId.Crash, ModuleId.Sleep, ModuleId.Energy]);

        Assert.Contains(TourPlan.CardMarker(ModuleId.Sleep), steps[1].Target, StringComparison.Ordinal);
    }
}
