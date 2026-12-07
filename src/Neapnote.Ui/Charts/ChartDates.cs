using System.Globalization;
using Neapnote.Ui.Localization;
using Neapnote.Ui.Report;

namespace Neapnote.Ui.Charts;

/// <summary>
/// The day labels of the value table and the day ruler, formatted in .NET with the app's culture: the WebView's own
/// locale data may lack a language (the browser here had none for <c>bs</c> and printed "M02 3, Tue").
/// </summary>
public static class ChartDates
{
    /// <summary>"Di. 3. Feb." / "Tue Feb 3" / "uto 3. feb".</summary>
    public static string Day(DateOnly day, CultureInfo culture) => $"{Weekdays.Short(day, culture)} {ReportDates.Short(day, culture)}";

    /// <summary>The labels of <paramref name="days"/> days from <paramref name="from"/>, joined by "|", for the ruler.</summary>
    public static string Days(DateOnly from, int days, CultureInfo culture) =>
        string.Join('|', Enumerable.Range(0, days).Select(i => Day(from.AddDays(i), culture)));
}
