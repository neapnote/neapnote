using System.Globalization;
using System.Text.RegularExpressions;

namespace Neapnote.Ui.Report;

/// <summary>The dates of the report in the language of the app: no weekday, so they read the same in every sentence.</summary>
public static partial class ReportDates
{
    /// <summary>"14. November 2026" / "November 14, 2026".</summary>
    public static string Long(DateOnly day, CultureInfo culture) =>
        day.ToString(WithoutWeekday(culture.DateTimeFormat.LongDatePattern), culture);

    /// <summary>"17. August" / "August 17".</summary>
    public static string MonthDay(DateOnly day, CultureInfo culture) =>
        day.ToString(culture.DateTimeFormat.MonthDayPattern, culture);

    /// <summary>"4. Okt." / "Oct 4".</summary>
    public static string Short(DateOnly day, CultureInfo culture) =>
        day.ToString(culture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal), culture);

    /// <summary>"14. Nov. 2026" / "Nov 14, 2026": the short month with the year (intros of hints and reviews).</summary>
    public static string ShortWithYear(DateOnly day, CultureInfo culture) =>
        day.ToString(WithoutWeekday(culture.DateTimeFormat.LongDatePattern).Replace("MMMM", "MMM", StringComparison.Ordinal), culture);

    /// <summary>
    /// "17.08.–14.11.2026" / "8/17–11/14/2026" / "17. 8.–14. 11. 2026.": the period in the head line of each sheet, as
    /// in the draft. The first date loses the year with what follows it ("yyyy." in bs/hr/sr), but keeps the dot after
    /// the month.
    /// </summary>
    public static string NumericPeriod(DateOnly from, DateOnly to, CultureInfo culture)
    {
        var pattern = culture.DateTimeFormat.ShortDatePattern;
        var withoutYear = YearFirst().Replace(YearLast().Replace(pattern, ""), "").TrimEnd('/', '-', ' ');
        return $"{from.ToString(withoutYear, culture)}–{to.ToString(pattern, culture)}";
    }

    [GeneratedRegex("y+[^dM]*$")]
    private static partial Regex YearLast();

    [GeneratedRegex("^y+[^dM]*")]
    private static partial Regex YearFirst();

    // "dddd, d. MMMM yyyy" and "dddd, MMMM d, yyyy" both lose their leading weekday.
    private static string WithoutWeekday(string pattern) =>
        pattern.Replace("dddd, ", "", StringComparison.Ordinal).Replace("dddd ", "", StringComparison.Ordinal);
}
