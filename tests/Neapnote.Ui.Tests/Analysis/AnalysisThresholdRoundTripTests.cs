using System.Globalization;
using System.Text.RegularExpressions;
using Neapnote.Core.Analysis;
using Neapnote.Ui.Analysis;
using static Neapnote.Ui.Tests.Analysis.AnalysisTestData;

namespace Neapnote.Ui.Tests.Analysis;

/// <summary>
/// For every number feature and every value it can take (Health Connect values rounded
/// as the extractor rounds them), the shown threshold read back gives exactly the days the engine includes.
/// </summary>
public partial class AnalysisThresholdRoundTripTests
{
    private sealed record Shown(double From, double To);

    /// <summary>Every value the engine can compare for this feature.</summary>
    private static IEnumerable<double> Values(string key, ValueFormat format) => format.Kind switch
    {
        ValueKind.Level => Range(1, 5),
        ValueKind.Scale => Range(0, 10),
        ValueKind.Minutes => Range(0, format.Max is { } max ? (int)max : 2000),
        ValueKind.Times => Range(0, 30),
        ValueKind.Milliliters => Range(0, 10_000),
        ValueKind.Liters => Range(0, 600).Select(i => FeatureExtractorRounding(i / 100.0)),
        ValueKind.Count when key == "nutrition.mealCount" => Range(0, 10),
        ValueKind.Count => Range(0, 40_000),
        ValueKind.BeatsPerMinute => Range(0, 250),
        ValueKind.Milliseconds => Range(0, 300),
        ValueKind.Kilocalories => Range(0, 6000),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    private static double FeatureExtractorRounding(double litres) =>
        (double)Math.Round((decimal)litres, 2, MidpointRounding.AwayFromZero);

    private static IEnumerable<double> Range(int from, int to) => Enumerable.Range(from, to - from + 1).Select(i => (double)i);

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var key in AnalysisThreshold.Formats.Keys)
        {
            data.Add(key, "en");
            data.Add(key, "de");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_shown_threshold_includes_exactly_the_values_the_engine_includes(string key, string culture)
    {
        var l = new FixedLocalizer(culture);
        var format = AnalysisThreshold.Formats[key];
        var feature = Feature(key);
        var values = Values(key, format).ToList();
        var lowest = format.Min;
        var highest = format.Max ?? double.PositiveInfinity;

        foreach (var t in values)
        {
            foreach (var cut in new[] { ConditionCut.Low, ConditionCut.High })
            {
                var text = AnalysisThreshold.Format(new AnalysisCondition(feature, cut, t), l.Culture, l)!;
                Assert.DoesNotContain('≤', text);
                Assert.DoesNotContain('≥', text);

                var shown = Read(text, format, l.Culture);
                // The engine: lower quarter v <= t, upper quarter v >= t, over the possible values.
                var (from, to) = cut == ConditionCut.Low ? (lowest, t) : (t, highest);
                Assert.True(shown == new Shown(from, to), $"{key} {cut} {t}: \"{text}\" read as {shown}");
            }
        }
    }

    /// <summary>Reads the text back into the range of values it includes.</summary>
    private static Shown Read(string text, ValueFormat format, CultureInfo culture)
    {
        text = text.Replace(' ', ' ');
        var highest = format.Max ?? double.PositiveInfinity;
        if (format.Kind == ValueKind.Level)
        {
            var match = LevelPattern().Match(text);
            Assert.True(match.Success, text);
            var from = double.Parse(match.Groups[1].Value, culture);
            var to = match.Groups[2].Success ? double.Parse(match.Groups[2].Value, culture) : from;
            Assert.Equal(format.Max, double.Parse(match.Groups[3].Value, culture));
            return new Shown(from, to);
        }

        if (AtMost().Match(text) is { Success: true } most)
        {
            return new Shown(format.Min, Number(most.Groups[1].Value, format, culture));
        }

        if (AtLeast().Match(text) is { Success: true } least)
        {
            return new Shown(Number(least.Groups[1].Value, format, culture), highest);
        }

        var value = Number(text, format, culture);
        return new Shown(value, value);
    }

    private static double Number(string text, ValueFormat format, CultureInfo culture)
    {
        switch (format.Kind)
        {
            case ValueKind.Minutes:
                var duration = DurationPattern().Match(text);
                Assert.True(duration.Success, text);
                return (duration.Groups[1].Success ? int.Parse(duration.Groups[1].Value, culture) * 60 : 0)
                       + (duration.Groups[2].Success ? int.Parse(duration.Groups[2].Value, culture) : 0);
            case ValueKind.Scale:
                var scale = ScalePattern().Match(text);
                Assert.True(scale.Success, text);
                Assert.Equal(format.Max, double.Parse(scale.Groups[2].Value, culture));
                return double.Parse(scale.Groups[1].Value, culture);
            default:
                var number = NumberPattern().Match(text);
                Assert.True(number.Success, text);
                var value = double.Parse(number.Value, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, culture);
                return format.Kind == ValueKind.Milliliters ? Math.Round(value * 1000) : value;
        }
    }

    [GeneratedRegex(@"^(?:höchstens|at most) (.+)$")]
    private static partial Regex AtMost();

    [GeneratedRegex(@"^(?:mindestens|at least) (.+)$")]
    private static partial Regex AtLeast();

    [GeneratedRegex(@"^(?:Stufe|level) (\d+)(?:–(\d+))? (?:von|of) (\d+)$")]
    private static partial Regex LevelPattern();

    [GeneratedRegex(@"^(\d+) (?:von|of) (\d+)$")]
    private static partial Regex ScalePattern();

    [GeneratedRegex(@"^(?:(\d+) h)?(?: ?(\d+) min)?$")]
    private static partial Regex DurationPattern();

    [GeneratedRegex(@"^[\d.,]+")]
    private static partial Regex NumberPattern();
}
