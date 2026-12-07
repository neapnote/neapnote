using System.Globalization;
using Microsoft.Extensions.Localization;
using Neapnote.Core.Analysis;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Analysis;

/// <summary>How the values of a number feature are shown.</summary>
public enum ValueKind
{
    /// <summary>Emoji scale 1–5: "level 1–2 of 5".</summary>
    Level,

    /// <summary>Slider 0–10: "at least 8 of 10".</summary>
    Scale,

    /// <summary>Minutes as "5 h 35 min".</summary>
    Minutes,

    /// <summary>Own fluid in ml, shown in litres.</summary>
    Milliliters,

    /// <summary>Health Connect fluid in litres (rounded to 10 ml when extracted).</summary>
    Liters,

    /// <summary>How often: "3 times".</summary>
    Times,

    /// <summary>A plain count with group separators, the unit is in the name ("few steps").</summary>
    Count,

    BeatsPerMinute,

    Milliseconds,

    Kilocalories,
}

/// <param name="Min">The lowest possible value; a lower quarter ending there shows the value alone ("0 times").</param>
/// <param name="Max">The highest possible value, if any.</param>
public sealed record ValueFormat(ValueKind Kind, double Min, double? Max);

/// <summary>
/// The thresholds of quarter features as the page shows them. Inclusive like the engine, and exact:
/// every value the engine compares is a whole number, whole ml or hundredths of a litre, so the shown text includes
/// exactly the days the engine includes. Words instead of ≤/≥: the signs are missing in the embedded fonts, and
/// "at most 5 h" reads clearly with TalkBack.
/// </summary>
public static class AnalysisThreshold
{
    private const char NonBreakingSpace = ' ';

    private static readonly ValueFormat LevelFormat = new(ValueKind.Level, 1, 5);
    private static readonly ValueFormat ScaleFormat = new(ValueKind.Scale, 0, 10);

    /// <summary>The format of every number feature by its key; yes/no features have none.</summary>
    public static IReadOnlyDictionary<string, ValueFormat> Formats { get; } = new Dictionary<string, ValueFormat>(StringComparer.Ordinal)
    {
        ["energy.overall"] = LevelFormat,
        ["energy.energy"] = ScaleFormat,
        ["energy.mood"] = ScaleFormat,
        ["sleep.quality"] = LevelFormat,
        ["sleep.durationMinutes"] = new(ValueKind.Minutes, 0, 24 * 60),
        ["sleep.awakenings"] = new(ValueKind.Times, 0, 30),
        ["strain.overall"] = ScaleFormat,
        ["strain.physical"] = ScaleFormat,
        ["strain.cognitive"] = ScaleFormat,
        ["strain.emotional"] = ScaleFormat,
        ["movement.rating"] = LevelFormat,
        // The sum of the activities of a day; no fixed upper end.
        ["movement.durationMinutes"] = new(ValueKind.Minutes, 0, null),
        ["nutrition.mealCount"] = new(ValueKind.Count, 0, 10),
        ["hydration.fluidMilliliters"] = new(ValueKind.Milliliters, 0, 10_000),
        ["hc.sleep"] = new(ValueKind.Minutes, 0, null),
        ["hc.steps"] = new(ValueKind.Count, 0, null),
        ["hc.restingHeartRate"] = new(ValueKind.BeatsPerMinute, 0, null),
        ["hc.hrv"] = new(ValueKind.Milliseconds, 0, null),
        ["hc.wheelchairPushes"] = new(ValueKind.Count, 0, null),
        ["hc.activeMinutes"] = new(ValueKind.Minutes, 0, null),
        ["hc.activeCalories"] = new(ValueKind.Kilocalories, 0, null),
        ["hc.nutritionCalories"] = new(ValueKind.Kilocalories, 0, null),
        ["hc.hydration"] = new(ValueKind.Liters, 0, null),
        ["hc.maxHeartRate"] = new(ValueKind.BeatsPerMinute, 0, null),
    };

    /// <summary>The threshold in words ("at most 5 h 35 min"), or null for a yes/no condition.</summary>
    public static string? Format(AnalysisCondition condition, CultureInfo culture, IStringLocalizer<Strings> l)
    {
        if (condition is not { Threshold: { } t, Cut: ConditionCut.Low or ConditionCut.High })
        {
            return null;
        }

        var format = Formats.GetValueOrDefault(condition.Feature.Key) ?? new ValueFormat(ValueKind.Count, double.MinValue, null);
        var low = condition.Cut == ConditionCut.Low;
        if (format.Kind == ValueKind.Level)
        {
            var (from, to) = low ? (format.Min, t) : (t, format.Max!.Value);
            return from == to
                ? l["Analysis_Level", Number(from, culture), Number(format.Max!.Value, culture)].Value
                : l["Analysis_LevelRange", Number(from, culture), Number(to, culture), Number(format.Max!.Value, culture)].Value;
        }

        var value = Value(t, format, culture, l);
        // At the end of the range the condition means that one value: "(0 times)", never "at most 0 times".
        if ((low && t <= format.Min) || (!low && format.Max is { } max && t >= max))
        {
            return value;
        }

        return l[low ? "Analysis_AtMost" : "Analysis_AtLeast", value].Value;
    }

    /// <summary>A value of the feature with its unit ("5 h 35 min", "1,25 l", "68 bpm", "8 of 10").</summary>
    public static string Value(double value, ValueFormat format, CultureInfo culture, IStringLocalizer<Strings> l) =>
        format.Kind switch
        {
            ValueKind.Level => l["Analysis_Level", Number(value, culture), Number(format.Max!.Value, culture)].Value,
            ValueKind.Scale => l["Analysis_OfScale", Number(value, culture), Number(format.Max!.Value, culture)].Value,
            ValueKind.Minutes => Duration(value, l),
            ValueKind.Milliliters => Unit(l["Volume_Liters", Litres(value / 1000, culture)].Value),
            ValueKind.Liters => Unit(l["Volume_Liters", Litres(value, culture)].Value),
            ValueKind.Times => Unit(l[value == 1 ? "Analysis_TimesOne" : "Analysis_TimesOther", Number(value, culture)].Value),
            ValueKind.BeatsPerMinute => WithUnit(value, "History_UnitShortBpm", culture, l),
            ValueKind.Milliseconds => WithUnit(value, "History_UnitShortMilliseconds", culture, l),
            ValueKind.Kilocalories => WithUnit(value, "History_UnitShortKilocalories", culture, l),
            _ => Number(value, culture),
        };

    /// <summary>Whole numbers with group separators ("2.400"); a non-whole value keeps one decimal (means).</summary>
    public static string Number(double value, CultureInfo culture) => value.ToString("#,0.#", culture);

    /// <summary>Up to three decimals without trailing zeros: whole ml stay exact ("1,25", "1,234", "2").</summary>
    private static string Litres(double litres, CultureInfo culture) => litres.ToString("0.###", culture);

    private static string Duration(double minutes, IStringLocalizer<Strings> l)
    {
        var whole = (int)Math.Round(minutes, MidpointRounding.AwayFromZero);
        var text = whole < 60 ? l["Duration_Minutes", whole].Value
            : whole % 60 == 0 ? l["Duration_Hours", whole / 60].Value
            : l["Duration_HoursMinutes", whole / 60, whole % 60].Value;
        return Unit(text);
    }

    private static string WithUnit(double value, string unitKey, CultureInfo culture, IStringLocalizer<Strings> l) =>
        $"{Number(value, culture)}{NonBreakingSpace}{l[unitKey].Value}";

    /// <summary>Number and unit stay on one line ("5 h 35 min" broke after "5").</summary>
    private static string Unit(string text) => text.Replace(' ', NonBreakingSpace);
}
