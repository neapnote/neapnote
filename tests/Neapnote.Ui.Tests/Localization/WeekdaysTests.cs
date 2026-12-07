using System.Globalization;
using Neapnote.Ui.Localization;

namespace Neapnote.Ui.Tests.Localization;

public class WeekdaysTests
{
    private static readonly DateOnly Monday = new(2026, 2, 2);

    [Theory]
    [InlineData("en", "Mon Tue Wed Thu Fri Sat Sun")]
    [InlineData("de", "Mo. Di. Mi. Do. Fr. Sa. So.")]
    [InlineData("es", "lun mar mié jue vie sáb dom")]
    [InlineData("bs", "pon uto sri čet pet sub ned")]
    public void Only_german_gets_a_dot(string culture, string expected)
    {
        var days = Enumerable.Range(0, 7).Select(i => Weekdays.Short(Monday.AddDays(i), CultureInfo.GetCultureInfo(culture)));

        Assert.Equal(expected, string.Join(' ', days));
    }

    [Fact]
    public void A_dot_in_the_locale_data_is_not_doubled()
    {
        var culture = (CultureInfo)CultureInfo.GetCultureInfo("de").Clone();
        culture.DateTimeFormat.AbbreviatedDayNames = ["So.", "Mo.", "Di.", "Mi.", "Do.", "Fr.", "Sa."];

        Assert.Equal("Mo.", Weekdays.Short(Monday, culture));
    }
}
