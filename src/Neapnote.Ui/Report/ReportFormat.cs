using System.Globalization;
using Microsoft.Extensions.Localization;
using Neapnote.Core.History;
using Neapnote.Ui.History;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Report;

/// <summary>
/// The numbers of the report, formatted the same way everywhere: a mean always with one
/// decimal, other values of scales and counts as they are (whole numbers stay whole), durations as "7 h 50 min" (whole
/// hours without "0 min"), minutes whole, litres with one decimal. The app keeps its own formatting.
/// </summary>
public static class ReportFormat
{
    private const char NonBreakingSpace = ' ';

    /// <summary>The lowest or highest value of a series.</summary>
    public static string Value(double value, SeriesUnit unit, CultureInfo culture, IStringLocalizer<Strings> l) =>
        Format(value, unit, mean: false, culture, l);

    /// <summary>The mean of a series.</summary>
    public static string Mean(double value, SeriesUnit unit, CultureInfo culture, IStringLocalizer<Strings> l) =>
        Format(value, unit, mean: true, culture, l);

    /// <summary>A mean without unit, e.g. on the cover ("2,9") or in the pain table.</summary>
    public static string Mean(double value, CultureInfo culture) => value.ToString("#,0.0", culture);

    /// <summary>
    /// The chart title with the unit of its values ("Time in movement (min)", "Sleep (h)") or, for a scale, its range
    /// ("Overall (1–5)").
    /// </summary>
    public static string Title(string label, ChartSeries series, IStringLocalizer<Strings> l) =>
        series.Unit == SeriesUnit.Minutes ? $"{label} ({Minutes(l)})" : HistoryText.Title(label, series, l);

    /// <summary>"7 h 50 min", "8 h", "45 min": the duration rounded to whole minutes.</summary>
    public static string Duration(double hours, IStringLocalizer<Strings> l)
    {
        var total = (int)Math.Round(hours * 60, MidpointRounding.AwayFromZero);
        var (h, m) = (total / 60, total % 60);
        var hourUnit = l["History_UnitShortHours"].Value;
        return (h, m) switch
        {
            (0, _) => $"{m}{NonBreakingSpace}{Minutes(l)}",
            (_, 0) => $"{h}{NonBreakingSpace}{hourUnit}",
            _ => $"{h}{NonBreakingSpace}{hourUnit}{NonBreakingSpace}{m}{NonBreakingSpace}{Minutes(l)}",
        };
    }

    private static string Format(double value, SeriesUnit unit, bool mean, CultureInfo culture, IStringLocalizer<Strings> l) =>
        unit switch
        {
            SeriesUnit.Hours => Duration(value, l),
            SeriesUnit.Minutes => $"{Math.Round(value, MidpointRounding.AwayFromZero).ToString("#,0", culture)}{NonBreakingSpace}{Minutes(l)}",
            SeriesUnit.Liters => WithUnit(value.ToString("#,0.0", culture), unit, l),
            _ => WithUnit(value.ToString(mean ? "#,0.0" : "#,0.#", culture), unit, l),
        };

    private static string WithUnit(string number, SeriesUnit unit, IStringLocalizer<Strings> l) =>
        HistoryText.UnitShort(unit, l) is { } suffix ? $"{number}{NonBreakingSpace}{suffix}" : number;

    // The report writes minutes as "min" in every language; the app's German short form is "Min.".
    private static string Minutes(IStringLocalizer<Strings> l) => l["Report_UnitMinutes"].Value;
}
