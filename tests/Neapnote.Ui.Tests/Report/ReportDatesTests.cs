using System.Globalization;
using Neapnote.Ui.Report;

namespace Neapnote.Ui.Tests.Report;

/// <summary>The dates of the report in both languages.</summary>
public class ReportDatesTests
{
    private static readonly DateOnly From = new(2026, 8, 17);
    private static readonly DateOnly To = new(2026, 11, 14);

    [Theory]
    [InlineData("de", "17.08.–14.11.2026")]
    [InlineData("en", "8/17–11/14/2026")]
    [InlineData("es", "17/8–14/11/2026")]
    [InlineData("bs", "17. 8.–14. 11. 2026.")]
    [InlineData("hr", "17. 08.–14. 11. 2026.")]
    [InlineData("sv", "08-17–2026-11-14")]
    public void The_sheet_head_names_the_period_in_digits(string culture, string expected)
    {
        Assert.Equal(expected, ReportDates.NumericPeriod(From, To, CultureInfo.GetCultureInfo(culture)));
    }

    [Theory]
    [InlineData("de", "14. November 2026", "17. August", "17. Aug.", "14. Nov. 2026")]
    [InlineData("en", "November 14, 2026", "August 17", "Aug 17", "Nov 14, 2026")]
    [InlineData("es", "14 de noviembre de 2026", "17 de agosto", "17 de ago", "14 de nov de 2026")]
    [InlineData("bs", "14. novembar 2026.", "17. august", "17. aug", "14. nov 2026.")]
    public void Long_and_short_dates_carry_no_weekday(string culture, string longDate, string monthDay, string shortDate, string shortWithYear)
    {
        var info = CultureInfo.GetCultureInfo(culture);

        Assert.Equal(longDate, ReportDates.Long(To, info));
        Assert.Equal(monthDay, ReportDates.MonthDay(From, info));
        Assert.Equal(shortDate, ReportDates.Short(From, info));
        Assert.Equal(shortWithYear, ReportDates.ShortWithYear(To, info));
    }

    [Theory]
    [InlineData("de", "Nov. 2024")]
    [InlineData("en", "Nov 2024")]
    public void The_basis_of_a_hint_names_months_as_in_a_date(string culture, string expected)
    {
        Assert.Equal(expected, Neapnote.Ui.Tests.Analysis.AnalysisTestData.Text(culture).MonthYear(new DateOnly(2024, 11, 15)));
    }

    [Theory]
    [InlineData("sleep.quality", "Sleep quality (1–5)")]
    [InlineData("strain.overall", "Exertion (0–10)")]
    [InlineData("movement.durationMinutes", "Time spent moving (min)")]
    [InlineData("hydration.fluidMilliliters", "Fluid intake (ml)")]
    [InlineData("hc.restingHeartRate", "Resting heart rate (bpm)")]
    [InlineData("sleep.awakenings", "Times woken up")]
    [InlineData("nutrition.tags:alcohol", "Alcohol")]
    public void A_csv_column_names_the_unit_of_its_raw_values(string key, string expected)
    {
        Assert.Equal(expected, Neapnote.Ui.Tests.Analysis.AnalysisTestData.Text("en").CsvHeader(Neapnote.Ui.Tests.Analysis.AnalysisTestData.Feature(key)));
    }
}
