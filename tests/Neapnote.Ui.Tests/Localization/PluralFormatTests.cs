using System.Globalization;
using Neapnote.Ui.Localization;

namespace Neapnote.Ui.Tests.Localization;

public class PluralFormatTests
{
    private static readonly CultureInfo Bosnian = CultureInfo.GetCultureInfo("bs");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de");

    [Theory]
    [InlineData(0, PluralCategory.Other)]
    [InlineData(1, PluralCategory.One)]
    [InlineData(2, PluralCategory.Few)]
    [InlineData(4, PluralCategory.Few)]
    [InlineData(5, PluralCategory.Other)]
    [InlineData(11, PluralCategory.Other)]
    [InlineData(12, PluralCategory.Other)]
    [InlineData(14, PluralCategory.Other)]
    [InlineData(21, PluralCategory.One)]
    [InlineData(22, PluralCategory.Few)]
    [InlineData(25, PluralCategory.Other)]
    [InlineData(101, PluralCategory.One)]
    [InlineData(111, PluralCategory.Other)]
    [InlineData(112, PluralCategory.Other)]
    [InlineData(124, PluralCategory.Few)]
    public void Bosnian_counts_have_three_forms(int n, PluralCategory expected)
    {
        Assert.Equal(expected, PluralRules.Category(Bosnian, n));
    }

    [Theory]
    [InlineData("en", 1, PluralCategory.One)]
    [InlineData("en", 0, PluralCategory.Other)]
    [InlineData("de", 21, PluralCategory.Other)]
    [InlineData("es", 1, PluralCategory.One)]
    [InlineData("es", 2, PluralCategory.Other)]
    public void Other_languages_know_one_and_other(string culture, int n, PluralCategory expected)
    {
        Assert.Equal(expected, PluralRules.Category(CultureInfo.GetCultureInfo(culture), n));
    }

    [Fact]
    public void A_fraction_is_other()
    {
        Assert.Equal(PluralCategory.Other, PluralRules.Category(Bosnian, 1.5m));
        Assert.Equal(PluralCategory.Other, PluralRules.Category(German, 1.5m));
    }

    [Theory]
    [InlineData(1, "1 dan")]
    [InlineData(3, "3 dana")]
    [InlineData(21, "21 dan")]
    [InlineData(25, "25 dana")]
    public void The_form_follows_the_count(int n, string expected)
    {
        Assert.Equal(expected, PluralFormat.Format(Bosnian, "{0:plural:# dan|# dana|# dana}", n));
    }

    [Fact]
    public void A_preformatted_number_keeps_its_text_and_still_chooses_the_form()
    {
        Assert.Equal("1.231 korak", PluralFormat.Format(Bosnian, "{0:plural:# korak|# koraka|# koraka}", "1.231"));
        Assert.Equal("1.234 koraka", PluralFormat.Format(Bosnian, "{0:plural:# korak|# koraka|# koraka}", "1.234"));
    }

    [Fact]
    public void A_double_is_printed_in_the_culture()
    {
        Assert.Equal("1,5 litara", PluralFormat.Format(Bosnian, "{0:plural:# litar|# litra|# litara}", 1.5));
    }

    [Theory]
    [InlineData("an {0} von {1} Tagen", "an 3 von 7 Tagen")]
    [InlineData("{0:0.0} l", "1,5 l")]
    [InlineData("{0:N0} Schritte", "1.234 Schritte")]
    [InlineData("Kein Platzhalter", "Kein Platzhalter")]
    public void Values_without_plural_format_as_before(string format, string expected)
    {
        object[] arguments = format.StartsWith("an", StringComparison.Ordinal) ? [3, 7] : [format.Contains('N') ? 1234.5 : 1.5];

        Assert.Equal(string.Format(German, format, arguments), PluralFormat.Format(German, format, arguments));
        Assert.Equal(expected, PluralFormat.Format(German, format, arguments));
    }

    [Theory]
    [InlineData("{0:plural:# dan|# dana}")]
    [InlineData("{0:plural:# dan|# dana|# dana|# dana}")]
    [InlineData("{0:plural:# dan||# dana}")]
    [InlineData("{0:plural:}")]
    public void A_broken_plural_part_throws_instead_of_printing_odd_text(string format)
    {
        Assert.Throws<FormatException>(() => PluralFormat.Format(Bosnian, format, 3));
    }

    [Fact]
    public void An_argument_that_is_no_number_takes_the_last_form_instead_of_breaking_the_page()
    {
        Assert.Equal("5 h 35 min dana", PluralFormat.Format(Bosnian, "{0:plural:# dan|# dana|# dana}", "5 h 35 min"));
        Assert.Equal("x Tage", PluralFormat.Format(German, "{0:plural:# Tag|# Tage}", "x"));
    }

    [Fact]
    public void The_resource_check_rejects_a_wrong_number_of_forms()
    {
        Assert.Throws<FormatException>(() => PluralFormat.Forms("# Tag|# Tage", Bosnian));
        Assert.Equal(["# Tag", "# Tage"], PluralFormat.Forms("# Tag|# Tage", German));
    }
}
