using System.Globalization;
using System.Text.RegularExpressions;
using Neapnote.Core.Analysis;
using Neapnote.Core.Analysis.Statistics;

namespace Neapnote.Core.Tests.Analysis;

/// <summary>
/// docs/STATISTICS.de.md and .en.md mark their figures (<c>&lt;!--v:name--&gt;0,04&lt;!--/v--&gt;</c>); each is computed
/// again with the code of the analysis. Measured values are not marked; the document names their source.
/// </summary>
public partial class StatisticsDocTests
{
    [GeneratedRegex("<!--v:([a-z0-9.]+)-->(.*?)<!--/v-->")]
    private static partial Regex Marked();

    private static string Text(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    private static string Percent(double share) => Text(share * 100, "0");

    /// <summary>Every marked name with its value, English decimal point; German writes a comma instead.</summary>
    private static Dictionary<string, string> Expected()
    {
        var bh = BenjaminiHochberg.Adjust([0.0005, 0.008, 0.02, 0.03, 1, 1, 1, 1, 1, 1]);
        var limits = AnalysisRules.Strengths;
        double AnyDay(double share) => 1 - Math.Pow(1 - share, AnalysisRules.WindowDays);
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["window"] = Text(AnalysisRules.WindowDays, "0"),
            ["after"] = Text(AnalysisRules.AfterCrashDays, "0"),
            ["range"] = Text(AnalysisRules.RangeDays, "0"),
            ["unlock.days"] = Text(AnalysisRules.UnlockRecordedDays, "0"),
            ["unlock.crashes"] = Text(AnalysisRules.UnlockCrashes, "0"),
            ["floor"] = Text(AnalysisRules.MinExpectedHits, "0.#"),
            ["min.crashes"] = Text(AnalysisRules.MinAffectedCrashes, "0"),
            ["min.known"] = Text(AnalysisRules.MinKnownDays, "0"),
            ["min.side"] = Text(AnalysisRules.MinDaysPerSide, "0"),
            ["min.pair"] = Text(AnalysisRules.MinPairDays, "0"),
            ["distinct"] = Text(AnalysisRules.MinDistinctValues, "0"),
            ["quarter.min"] = Percent(AnalysisRules.QuarterShareMin),
            ["quarter.max"] = Percent(AnalysisRules.QuarterShareMax),
            ["pairs.candidates"] = Text(AnalysisRules.PairCandidates, "0"),
            ["pairs.max"] = Text(AnalysisRules.PairCandidates * (AnalysisRules.PairCandidates - 1) / 2, "0"),
            ["max.tests"] = Text(AnalysisRules.MaxHypotheses, "0"),
            ["q.clear"] = Text(limits[0].MaxQ, "F2"),
            ["lift.clear"] = Text(limits[0].MinLift, "0.##"),
            ["q.medium.max"] = Text(limits[1].MaxQ, "F2"),
            ["lift.medium.min"] = Text(limits[1].MinLift, "0.##"),
            ["q.weak"] = Text(limits[2].MaxQ, "F2"),
            ["lift.weak"] = Text(limits[2].MinLift, "0.##"),
            ["quarter.aim"] = Percent(AnalysisRules.QuarterShare),
            ["checks"] = Text(AnalysisExample.Checks, "0"),
            ["coffee"] = Percent(AnalysisExample.FrequentDayShare),
            ["hint.a"] = Text(AnalysisExample.Hint.CrashesWith, "0"),
            ["hint.c"] = Text(AnalysisExample.Hint.Crashes, "0"),
            ["hint.share"] = Percent(AnalysisExample.Hint.Expected),
            ["nohint.a"] = Text(AnalysisExample.NoHint.CrashesWith, "0"),
            ["nohint.c"] = Text(AnalysisExample.NoHint.Crashes, "0"),
            ["nohint.share"] = Percent(AnalysisExample.NoHint.Expected),
            ["hint.p"] = Text(AnalysisExample.Hint.P, "F5"),
            ["hint.q"] = Text(AnalysisExample.Hint.Q, "F3"),
            ["hint.lift"] = Text(AnalysisExample.Hint.Lift, "0.##"),
            ["hint.expected"] = Text(AnalysisExample.Hint.ExpectedCrashes, "0.##"),
            ["nohint.p"] = Text(AnalysisExample.NoHint.P, "F4"),
            ["nohint.q"] = Text(AnalysisExample.NoHint.Q, "0.##"),
            ["nohint.lift"] = Text(AnalysisExample.NoHint.Lift, "F2"),
            ["four.p"] = Text(Binomial.Greater(4, 10, 0.3), "F2"),
            ["three.p"] = Text(Binomial.Greater(3, 3, 0.25), "F3"),
            ["bh.1"] = Text(bh[0], "F3"),
            ["bh.2"] = Text(bh[1], "F3"),
            ["bh.3"] = Text(bh[2], "F3"),
            ["bh.4"] = Text(bh[3], "F3"),
            ["frequent.expected"] = Percent(AnalysisExample.Frequent.Expected),
            ["frequent.lift"] = Text(AnalysisExample.Frequent.Lift, "F2"),
            ["quarter.low"] = Percent(AnyDay(AnalysisRules.QuarterShareMin)),
            ["quarter.high"] = Percent(AnyDay(AnalysisRules.QuarterShare)),
            ["rare.days"] = Percent(1 - Math.Pow(1 - AnalysisExample.Hint.Expected, 1.0 / AnalysisRules.WindowDays)),
            ["fisher.hits"] = Text(AnalysisExample.DaysWith.Hits, "0"),
            ["fisher.days"] = Text(AnalysisExample.DaysWith.Days, "0"),
            ["fisher.otherhits"] = Text(AnalysisExample.DaysWithout.Hits, "0"),
            ["fisher.otherdays"] = Text(AnalysisExample.DaysWithout.Days, "0"),
            ["fisher.p"] = Text(FisherExact.Greater(AnalysisExample.DaysWith.Hits, AnalysisExample.DaysWith.Days,
                AnalysisExample.DaysWithout.Hits, AnalysisExample.DaysWithout.Days), "F3"),
            ["mw.p"] = Text(MannWhitney.Test([5, 5.5, 6], [6.5, 7, 7.5, 8])!.Value.P, "F3"),
            ["review.base"] = Text(AnalysisRules.ReviewBaselineDays, "0"),
            ["review.min"] = Text(AnalysisRules.ReviewMinUsableDays, "0"),
            ["review.window"] = Text(AnalysisRules.ReviewMinWindowDays, "0"),
            ["review.windows"] = Text(AnalysisRules.ReviewMinBaselineWindows, "0"),
            ["review.number"] = Percent(AnalysisRules.ReviewNumberMaxShare),
            ["review.yesno"] = Percent(AnalysisRules.ReviewYesNoMaxShare),
        };
    }

    [Theory]
    [InlineData("de", ",")]
    [InlineData("en", ".")]
    public void Marked_figures_are_what_the_code_computes(string language, string point)
    {
        var text = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", $"STATISTICS.{language}.md"));
        var expected = Expected();
        var marked = Marked().Matches(text).Select(m => (Name: m.Groups[1].Value, Value: m.Groups[2].Value)).ToList();

        // Exactly these names, so an unknown one fails; the other test compares how often.
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), marked.Select(m => m.Name).Distinct().Order(StringComparer.Ordinal));
        Assert.All(marked, m => Assert.Equal((m.Name, expected[m.Name].Replace(".", point)), m));
        Assert.Equal(text.Split("<!--v:").Length - 1, marked.Count);
    }

    [Fact]
    public void Both_languages_mark_the_same_figures_equally_often()
    {
        static List<(string, int)> Counts(string language) => Marked()
            .Matches(File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", $"STATISTICS.{language}.md")))
            .GroupBy(m => m.Groups[1].Value)
            .Select(g => (g.Key, g.Count()))
            .OrderBy(c => c.Key, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(Counts("de"), Counts("en"));
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new FileNotFoundException("Neapnote.slnx");
    }
}
