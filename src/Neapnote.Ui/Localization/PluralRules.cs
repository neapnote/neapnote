using System.Globalization;

namespace Neapnote.Ui.Localization;

public enum PluralCategory
{
    One,
    Few,
    Other,
}

/// <summary>
/// The plural categories of the UI languages after CLDR, for whole numbers (counts). A number with a fraction is
/// <see cref="PluralCategory.Other"/>. English, German and Spanish know one/other; Bosnian, Croatian and Serbian
/// one/few/other (1, 21, 31 … / 2–4, 22–24 … / everything else, also 11–14).
/// </summary>
public static class PluralRules
{
    /// <summary>The categories of a culture, in the order the forms are written in <c>{0:plural:…}</c>.</summary>
    public static IReadOnlyList<PluralCategory> Categories(CultureInfo culture) =>
        IsSouthSlavic(culture) ? [PluralCategory.One, PluralCategory.Few, PluralCategory.Other] : [PluralCategory.One, PluralCategory.Other];

    public static PluralCategory Category(CultureInfo culture, decimal number)
    {
        if (number != decimal.Truncate(number))
        {
            return PluralCategory.Other;
        }

        var n = decimal.Truncate(Math.Abs(number));
        if (!IsSouthSlavic(culture))
        {
            return n == 1 ? PluralCategory.One : PluralCategory.Other;
        }

        var mod10 = n % 10;
        var mod100 = n % 100;
        if (mod10 == 1 && mod100 != 11)
        {
            return PluralCategory.One;
        }

        return mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14 ? PluralCategory.Few : PluralCategory.Other;
    }

    private static bool IsSouthSlavic(CultureInfo culture) =>
        culture.TwoLetterISOLanguageName is "bs" or "hr" or "sr" or "sh";
}
