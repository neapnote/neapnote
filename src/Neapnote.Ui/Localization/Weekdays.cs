using System.Globalization;

namespace Neapnote.Ui.Localization;

/// <summary>The short weekday inside a line of text (value table, day ruler, crash list).</summary>
public static class Weekdays
{
    /// <summary>
    /// "Di." / "Tue" / "mar" / "uto". .NET gives the German short form without the usual dot (depending on the locale
    /// data also with it), so German always gets exactly one; the other languages stay as they are.
    /// </summary>
    public static string Short(DateOnly day, CultureInfo culture)
    {
        var name = day.ToString("ddd", culture);
        return culture.TwoLetterISOLanguageName == "de" ? name.TrimEnd('.') + "." : name;
    }
}
