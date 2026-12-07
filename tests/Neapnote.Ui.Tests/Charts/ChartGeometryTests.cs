using System.Globalization;
using Neapnote.Core.CheckIn;
using Neapnote.Core.History;
using Neapnote.Ui.Charts;

namespace Neapnote.Ui.Tests.Charts;

public class ChartGeometryTests
{
    private static readonly DateOnly From = new(2026, 10, 1);

    [Fact]
    public void A_line_does_not_connect_over_a_gap()
    {
        var path = ChartGeometry.LinePath([1, 2, null, 4, 5], 1, 5);

        Assert.Equal(2, path.Count(c => c == 'M'));
        Assert.Equal("M5 96 L15 73 M35 27 L45 4", path);
    }

    [Fact]
    public void A_single_value_between_gaps_is_a_zero_length_stretch()
    {
        var path = ChartGeometry.LinePath([null, 3, null], 1, 5);

        Assert.Equal("M15 50 L15 50", path);
    }

    [Fact]
    public void Only_gaps_give_an_empty_path()
    {
        Assert.Equal("", ChartGeometry.LinePath([null, null], 1, 5));
        Assert.Equal("", ChartGeometry.PointsPath([null], 1, 5));
    }

    [Fact]
    public void The_fixed_axis_puts_the_lowest_value_at_the_bottom_and_the_highest_at_the_top()
    {
        Assert.Equal(ChartGeometry.Bottom, ChartGeometry.Y(1, 1, 5));
        Assert.Equal(ChartGeometry.Top, ChartGeometry.Y(5, 1, 5));
        Assert.Equal(50, ChartGeometry.Y(3, 1, 5));
    }

    [Fact]
    public void A_true_zero_gets_a_baseline_stroke_and_a_gap_draws_nothing()
    {
        var bars = ChartGeometry.Bars([0, null, 2], 4);

        Assert.Equal("M1.5 96H8.5", bars.Zero);
        Assert.DoesNotContain("M11.5", bars.Fill); // the gap in the middle
        Assert.Equal("M21.5 96V50H28.5V96Z", bars.Fill);
    }

    [Fact]
    public void A_tiny_positive_value_keeps_a_visible_bar()
    {
        var bars = ChartGeometry.Bars([0.01], 100);

        Assert.Equal("M1.5 96V94H8.5V96Z", bars.Fill);
    }

    [Theory]
    [InlineData(0, true, 2)]
    [InlineData(0, false, 1)]
    [InlineData(1, true, 2)]
    [InlineData(3, true, 4)]
    [InlineData(5, true, 6)]
    [InlineData(7.5, false, 8)]
    [InlineData(9.5, false, 10)]
    [InlineData(26, true, 40)]
    [InlineData(0.55, false, 0.6)]
    public void The_bar_axis_gets_a_round_limit(double max, bool whole, double expected)
    {
        Assert.Equal(expected, ChartGeometry.NiceMax(max, whole), 6);
    }

    [Fact]
    public void Ticks_are_lowest_middle_and_highest()
    {
        var ticks = ChartGeometry.Ticks(1, 5);

        Assert.Equal([1, 3, 5], ticks.Select(t => t.Value));
        Assert.Equal([96, 50, 4], ticks.Select(t => t.Y));
    }

    [Fact]
    public void Crash_stretches_are_clipped_to_the_period_and_merged_where_they_touch()
    {
        CrashSpan Span(int firstDay, int lastDay) => new(From.AddDays(firstDay), From.AddDays(lastDay), false);

        var bands = ChartGeometry.Bands([Span(-5, 1), Span(2, 3), Span(6, 6), Span(5, 8), Span(20, 25)], From, 10);

        // Days 0-3 (clipped from -5, touching 2-3) and 5-8 (6 inside 5-8); 20-25 lies after the period.
        Assert.Equal([new ChartBand(0, 40), new ChartBand(50, 40)], bands);
    }

    [Fact]
    public void A_crash_over_a_clock_change_is_as_wide_as_any_other_day()
    {
        // 2026-10-25 has 25 hours in Berlin (00:00 to 00:00 local is 22:00 to 23:00 UTC the next day); positions come
        // from day numbers, so that day is one slot, not 25/24 of one.
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var start = new DateTimeOffset(2026, 10, 24, 22, 0, 0, TimeSpan.Zero);
        var crash = new Neapnote.Core.Entries.CrashPayload { StartUtc = start, EndUtc = start.AddHours(25) };
        var span = CrashSpans.Of(crash, start.AddDays(5), berlin);

        var bands = ChartGeometry.Bands([span], new DateOnly(2026, 10, 22), 7);

        Assert.Equal(new ChartBand(30, 10), Assert.Single(bands));
    }

    [Fact]
    public void Numbers_are_written_with_a_point_under_a_german_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            var path = ChartGeometry.LinePath([1.5, 2.25], 1, 5);

            Assert.DoesNotContain(',', path);
            Assert.Contains("M5 ", path);
            Assert.Equal("1.5", ChartGeometry.Number(1.5));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_marker_path_has_one_dot_per_marked_day()
    {
        var path = ChartGeometry.MarkerPath([Mark.None, Mark.Yes, Mark.No, Mark.Yes], Mark.Yes);

        Assert.Equal("M15 50L15 50 M35 50L35 50", path);
        Assert.Equal("M25 50L25 50", ChartGeometry.MarkerPath([Mark.None, Mark.Yes, Mark.No, Mark.Yes], Mark.No));
    }

    [Fact]
    public void Values_outside_a_fixed_axis_sit_on_the_edge_and_get_a_mark()
    {
        IReadOnlyList<double?> values = [38, null, 70, 120];

        Assert.Equal([40, null, 70, 100], ChartGeometry.Clamp(values, 40, 100));
        Assert.True(ChartGeometry.HasOutside(values, 40, 100));
        Assert.False(ChartGeometry.HasOutside([40, 100, null], 40, 100));
        Assert.Equal("M5 96L5 96 M35 4L35 4", ChartGeometry.OutsidePath(values, 40, 100));
    }
}
