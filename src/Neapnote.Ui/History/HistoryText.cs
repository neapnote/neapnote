using System.Globalization;
using Microsoft.Extensions.Localization;
using Neapnote.Core.History;
using Neapnote.Ui.Charts;
using Neapnote.Ui.Health;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.History;

/// <summary>The texts of the history charts: values with units, the summary sentence, titles. Numbers use the UI culture here (texts), never in path data.</summary>
internal static class HistoryText
{
    private const string NonBreakingSpace = " ";

    /// <summary>With group separators: step counts reach thousands ("3.619" in German).</summary>
    public static string Number(double value, CultureInfo culture) => value.ToString("#,0.#", culture);

    /// <summary>The short unit after a value ("h", "km", "bpm"), or null for a plain number.</summary>
    public static string? UnitShort(SeriesUnit unit, IStringLocalizer<Strings> l) => unit switch
    {
        SeriesUnit.Hours => l["History_UnitShortHours"].Value,
        SeriesUnit.Minutes => l["History_UnitShortMinutes"].Value,
        SeriesUnit.Liters => l["History_UnitShortLiters"].Value,
        SeriesUnit.Kilometers => l["History_UnitShortKilometers"].Value,
        SeriesUnit.Meters => l["History_UnitShortMeters"].Value,
        SeriesUnit.Kilocalories => l["History_UnitShortKilocalories"].Value,
        SeriesUnit.BeatsPerMinute => l["History_UnitShortBpm"].Value,
        SeriesUnit.Milliseconds => l["History_UnitShortMilliseconds"].Value,
        _ => null,
    };

    /// <summary>A value with its unit, for example "7,5 h".</summary>
    public static string Value(double value, SeriesUnit unit, CultureInfo culture, IStringLocalizer<Strings> l) =>
        UnitShort(unit, l) is { } suffix ? $"{Number(value, culture)}{NonBreakingSpace}{suffix}" : Number(value, culture);

    /// <summary>
    /// The chart title: the label, with the unit in brackets where there is one ("Resting heart rate (bpm)"), else for a
    /// scale its range, derived from the series ("Overall (1–5)").
    /// </summary>
    public static string Title(string label, ChartSeries series, IStringLocalizer<Strings> l) =>
        UnitShort(series.Unit, l) is { } suffix ? $"{label} ({suffix})"
        : series.Axis is { } axis ? $"{label} ({axis.Min}–{axis.Max})"
        : label;

    /// <summary>"Recorded on 62 of 90 days · lowest 1 · highest 5 · average 3.1". Gaps are not part of any figure.</summary>
    public static string Summary(ChartSeries series, CultureInfo culture, IStringLocalizer<Strings> l) =>
        series.Stats is { } stats
            ? l["History_Summary", stats.Recorded, stats.Days,
                Value(stats.Min, series.Unit, culture, l), Value(stats.Max, series.Unit, culture, l),
                Value(stats.Mean, series.Unit, culture, l)].Value
            : l["History_SummaryNone", series.Days].Value;

    /// <summary>The figures of the folded details; the same values and formatting as the summary sentence.</summary>
    public static IReadOnlyList<ChartFact> Facts(ChartSeries series, CultureInfo culture, IStringLocalizer<Strings> l) =>
        series.Stats is { } stats
            ?
            [
                new(l["History_FactRecorded"].Value, l["History_FactRecordedValue", stats.Recorded, stats.Days].Value),
                new(l["History_FactLowest"].Value, Value(stats.Min, series.Unit, culture, l)),
                new(l["History_FactHighest"].Value, Value(stats.Max, series.Unit, culture, l)),
                new(l["History_FactAverage"].Value, Value(stats.Mean, series.Unit, culture, l)),
            ]
            : [];

    public static string Cell(double? value, SeriesUnit unit, CultureInfo culture, IStringLocalizer<Strings> l) =>
        value is { } v ? Value(v, unit, culture, l) : "–";

    /// <summary>The name of a Health Connect series in the ruler and the table: "Sleep (Health Connect)".</summary>
    public static string HealthLabel(ChartSeries series, IStringLocalizer<Strings> l) =>
        l["History_HealthRuler", l[series.LabelKey].Value].Value;

    /// <summary>Per day the sleep stages as one line ("Deep 1 h 20 min · REM 1 h 35 min"), or null without stages.</summary>
    public static IReadOnlyList<string>? StageNotes(ChartSeries series, IStringLocalizer<Strings> l) =>
        series.SleepStages is { } days
            // Each stage keeps its words together when the popup wraps ("Light 3 h 43 min").
            ? [.. days.Select(d => d is null
                ? ""
                : string.Join(" · ", HealthText.Stages(d, l).Select(p => p.Replace(' ', NonBreakingSpace[0]))))]
            : null;

    /// <summary>The help of a Health Connect series (long press on the title), or null.</summary>
    public static string? HealthHelp(ChartSeries series) =>
        series.LabelKey == "HistorySeries_HealthSleep" ? "HistorySeriesHelp_HealthSleep" : null;
}
