using System.Globalization;
using Neapnote.Core.History;
using Neapnote.Ui.Report;
using Neapnote.Ui.Tests.Analysis;

namespace Neapnote.Ui.Tests.Report;

/// <summary>The numbers of the report, the same in every margin column.</summary>
public class ReportFormatTests
{
    private static readonly FixedLocalizer De = new("de");
    private static readonly FixedLocalizer En = new("en");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

    [Theory]
    [InlineData(7.8333, "7 h 50 min")]
    [InlineData(8, "8 h")]
    [InlineData(0.75, "45 min")]
    [InlineData(7.999, "8 h")]
    public void Durations_are_hours_and_whole_minutes(double hours, string expected)
    {
        Assert.Equal(expected, ReportFormat.Duration(hours, De).Replace(' ', ' '));
    }

    [Theory]
    [InlineData(SeriesUnit.Number, 3, false, "3")]
    [InlineData(SeriesUnit.Number, 3, true, "3,0")]
    [InlineData(SeriesUnit.Number, 2.94, true, "2,9")]
    [InlineData(SeriesUnit.Minutes, 42.5, false, "43 min")]
    [InlineData(SeriesUnit.Minutes, 42.4, true, "42 min")]
    [InlineData(SeriesUnit.Liters, 2, false, "2,0 l")]
    [InlineData(SeriesUnit.Liters, 1.84, true, "1,8 l")]
    [InlineData(SeriesUnit.Hours, 7.5, true, "7 h 30 min")]
    [InlineData(SeriesUnit.BeatsPerMinute, 61.25, true, "61,3 bpm")]
    [InlineData(SeriesUnit.Number, 5231.44, true, "5.231,4")]
    public void Values_and_means_follow_the_report_rules(SeriesUnit unit, double value, bool mean, string expected)
    {
        var text = mean ? ReportFormat.Mean(value, unit, German, De) : ReportFormat.Value(value, unit, German, De);

        Assert.Equal(expected, text.Replace(' ', ' '));
    }

    [Fact]
    public void Minutes_read_min_in_both_languages_also_in_the_title()
    {
        var series = new ChartSeries(null, "k", "l", SeriesKind.Bar, SeriesUnit.Minutes, null, new DateOnly(2026, 10, 1), [30.0]);

        Assert.Equal("Zeit in Bewegung (min)", ReportFormat.Title("Zeit in Bewegung", series, De));
        Assert.Equal("30 min", ReportFormat.Value(30, SeriesUnit.Minutes, English, En).Replace(' ', ' '));
    }
}
