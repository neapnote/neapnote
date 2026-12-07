using System.Globalization;
using Neapnote.Ui.Charts;

namespace Neapnote.Ui.Tests.Charts;

public class ChartDatesTests
{
    [Theory]
    [InlineData("en", "Tue Feb 3")]
    [InlineData("de", "Di. 3. Feb.")]
    [InlineData("es", "mar 3 de feb")]
    [InlineData("bs", "uto 3. feb")]
    public void A_day_label_follows_the_culture_not_the_browser(string culture, string expected)
    {
        Assert.Equal(expected, ChartDates.Day(new DateOnly(2026, 2, 3), CultureInfo.GetCultureInfo(culture)));
    }

    [Fact]
    public void The_ruler_gets_one_label_per_day()
    {
        var labels = ChartDates.Days(new DateOnly(2026, 2, 27), 3, CultureInfo.GetCultureInfo("bs")).Split('|');

        Assert.Equal(["pet 27. feb", "sub 28. feb", "ned 1. mar"], labels);
    }
}
