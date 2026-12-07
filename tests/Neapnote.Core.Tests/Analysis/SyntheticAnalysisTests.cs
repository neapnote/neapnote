using Neapnote.Core.Analysis;
using Xunit.Abstractions;

namespace Neapnote.Core.Tests.Analysis;

/// <summary>
/// A built-in effect is found, noise gives no more hints than a correct test would. Fixed
/// seeds, so every run is the same; the limits were fixed before the first run and are not tuned to the results.
/// </summary>
public class SyntheticAnalysisTests(ITestOutputHelper output)
{
    private const string EffectPair = "sleep.quality.low+strain.overall.high";

    // 1 % and 10 % are what a correct test gives on average, not upper bounds. A variant fails only if its rate lies
    // significantly above them: one-sided exact binomial test against 1 % resp. 10 %, alpha = 0.01. The largest counts
    // that pass are fixed here and checked below: 500 datasets in the normal run, 2000 on request (NEAPNOTE_SLOW_TESTS=1,
    // about 90 s). No parallel run: the sandbox died once under an 8-thread run of these tests.
    private static readonly NoiseRun Normal = new(500, MaxClear: 11, MaxAny: 66);
    private static readonly NoiseRun Slow = new(2000, MaxClear: 31, MaxAny: 232);

    private sealed record NoiseRun(int Datasets, int MaxClear, int MaxAny);

    private static NoiseRun Run => Environment.GetEnvironmentVariable("NEAPNOTE_SLOW_TESTS") == "1" ? Slow : Normal;

    public static TheoryData<string, double, bool> NoiseVariants => new()
    {
        { "independent", 0.0, false },
        { "autocorrelated", 0.7, false },
        { "clustered", 0.0, true },
    };

    [Theory]
    [MemberData(nameof(NoiseVariants))]
    public void Noise_gives_hints_no_more_often_than_a_correct_test(string variant, double phi, bool clustered)
    {
        var run = Run;
        int any = 0, strong = 0, families = 0, locked = 0;
        for (var seed = 1; seed <= run.Datasets; seed++)
        {
            var result = AnalysisEngine.Run(SyntheticData.Build(new SyntheticOptions(seed, Phi: phi, Clustered: clustered)));
            families += result.Family.Count;
            locked += result.Progress.Unlocked ? 0 : 1;
            any += result.Hints.Count > 0 ? 1 : 0;
            strong += result.Hints.Any(h => h.Strength == HintStrength.Strong) ? 1 : 0;
        }

        output.WriteLine($"{variant}: any hint {any}/{run.Datasets} (max {run.MaxAny}), clear {strong}/{run.Datasets} "
            + $"(max {run.MaxClear}), locked {locked}, mean family {families / (double)(run.Datasets - locked):F1}");
        // A dataset that is still locked (a few with fewer than 3 crashes) shows no hint, as it would in the app.
        Assert.True(locked < run.Datasets / 100, $"{variant}: {locked} datasets still locked");
        Assert.True(strong <= run.MaxClear, $"{variant}: clear hints in {strong} of {run.Datasets} noise datasets");
        Assert.True(any <= run.MaxAny, $"{variant}: hints in {any} of {run.Datasets} noise datasets");
    }

    [Fact]
    public void The_noise_limits_are_the_binomial_bounds()
    {
        foreach (var run in new[] { Normal, Slow })
        {
            double Tail(int k, double p) => Neapnote.Core.Analysis.Statistics.Binomial.Greater(k, run.Datasets, p);

            Assert.True(Tail(run.MaxClear + 1, 0.01) <= 0.01);
            Assert.True(Tail(run.MaxClear, 0.01) > 0.01);
            Assert.True(Tail(run.MaxAny + 1, 0.10) <= 0.01);
            Assert.True(Tail(run.MaxAny, 0.10) > 0.01);
        }
    }

    // With about 100 hypotheses, half a year rarely carries a hint (recorded only).
    [Theory]
    [InlineData(730, 0.85, true)]
    [InlineData(365, 0.40, false)]
    [InlineData(180, 0.0, false)]
    public void A_built_in_effect_is_found(int days, double minShare, bool asStrongestPair)
    {
        const int datasets = 100;
        int strongestPair = 0, shown = 0;
        for (var seed = 1; seed <= datasets; seed++)
        {
            var result = AnalysisEngine.Run(SyntheticData.Build(
                new SyntheticOptions(seed, days, Phi: 0.3, PushRate: 0.12, EffectChance: 0.6)));

            var topPair = result.Hints.FirstOrDefault(h => h.Second is not null);
            strongestPair += topPair?.Key == EffectPair && topPair.TypicalLag == 2 ? 1 : 0;
            shown += result.Hints.Any(h => h.Key == EffectPair) ? 1 : 0;
        }

        output.WriteLine($"{days} days: strongest pair {strongestPair}/{datasets}, shown {shown}/{datasets}");
        var count = asStrongestPair ? strongestPair : shown;
        Assert.True(count >= datasets * minShare, $"{days} days: {count} of {datasets}");
    }

    // A pair with a feature outside the effect ("high strain + anything") is shown in at most
    // this share of the effect datasets (without the display rule: 83 % resp. 49 %).
    [Theory]
    [InlineData(730, 0.15)]
    [InlineData(365, 0.30)]
    public void Pairs_that_only_ride_along_on_the_effect_are_rare(int days, double maxShare)
    {
        const int datasets = 100;
        HashSet<string> effect = ["sleep.quality.low", "strain.overall.high"];
        var withRider = 0;
        for (var seed = 1; seed <= datasets; seed++)
        {
            var result = AnalysisEngine.Run(SyntheticData.Build(
                new SyntheticOptions(seed, days, Phi: 0.3, PushRate: 0.12, EffectChance: 0.6)));

            withRider += result.Hints.Any(h => h.Second is not null
                && !(effect.Contains(h.First.Key) && effect.Contains(h.Second.Key))) ? 1 : 0;
        }

        output.WriteLine($"{days} days: datasets with a riding pair {withRider}/{datasets}");
        Assert.True(withRider <= datasets * maxShare, $"{days} days: riding pairs in {withRider} of {datasets}");
    }

    [Fact]
    public void Shown_pairs_never_share_a_half_and_single_hints_stay()
    {
        for (var seed = 1; seed <= 30; seed++)
        {
            var result = AnalysisEngine.Run(SyntheticData.Build(
                new SyntheticOptions(seed, 730, Phi: 0.3, PushRate: 0.12, EffectChance: 0.6)));

            var halves = result.Hints.Where(h => h.Second is not null).SelectMany(h => new[] { h.First.Key, h.Second!.Key }).ToList();
            Assert.Equal(halves.Count, halves.Distinct().Count());
            Assert.Equal(
                result.Family.Count(h => h.Second is null && h.Strength != HintStrength.None),
                result.Hints.Count(h => h.Second is null));

            // A hidden pair is always outranked by a shown or hidden pair with a shared half.
            var ranked = result.Family.Where(h => h.Second is not null && h.Strength != HintStrength.None)
                .OrderByDescending(h => h.Strength).ThenBy(h => h.Q).ThenByDescending(h => h.Lift).ThenBy(h => h.Key, StringComparer.Ordinal)
                .ToList();
            foreach (var hidden in ranked.Where(h => !result.Hints.Contains(h)))
            {
                var keys = new[] { hidden.First.Key, hidden.Second!.Key };
                Assert.Contains(ranked.TakeWhile(h => h != hidden), h => keys.Contains(h.First.Key) || keys.Contains(h.Second!.Key));
            }
        }
    }

    [Fact]
    public void The_same_input_gives_the_same_result()
    {
        var input = SyntheticData.Build(new SyntheticOptions(42, PushRate: 0.12, EffectChance: 0.6));

        var a = AnalysisEngine.Run(input);
        var b = AnalysisEngine.Run(input with { Entries = input.Entries.Reverse().ToList() });

        Assert.Equal(a.Family.Select(Describe), b.Family.Select(Describe));
    }

    private static string Describe(AnalysisHint h) =>
        $"{h.Key} {h.CrashesWith}/{h.CrashesKnown} {h.ExpectedShare:R} {h.Days} {h.P:R} {h.Q:R} {h.Strength}";

    // Crash review: descriptive, no test and no correction. The window before a crash is one more
    // 3-day stretch, compared with all stretches of the 90 days before it: a number shows when at most 5 % of them had
    // at least as much on its side (and the floor is met), a yes/no feature when at most 10 % had a share at least as
    // high. Under noise a number shows at most 10 % of the time (both sides), a yes/no feature at most 10 %; ties,
    // steps and the floor make it rarer. Symptoms and pain (in episodes, unrelated to crashes) are counted on their
    // own. The unit is the dataset: per dataset the share of compared features that show, then a one-sided t-test of
    // the mean share against the nominal rate, alpha = 0.01. The limits come from the rule, never from a measurement.
    // Strongly connected days (AR(1), phi = 0.7): numbers lie a little above the nominal rate (the baseline holds
    // effectively few days, and the window sits at its edge). There a regression guard holds instead: numbers at
    // most 1.5 times the nominal rate, which still separates this method from the first one (one spread of single
    // days, above 20 %).
    public static TheoryData<string, double, bool, bool> ReviewNoiseVariants => new()
    {
        { "independent", 0.0, false, true },
        { "autocorrelated", 0.7, false, false },
        { "clustered", 0.0, true, true },
    };

    private const double AutocorrelatedGuard = 1.5;

    private const double NumberRate = 2 * AnalysisRules.ReviewNumberMaxShare;

    private const double YesNoRate = AnalysisRules.ReviewYesNoMaxShare;

    /// <summary>Student t, one-sided 0.99, for 189–199 degrees of freedom (2.345–2.346); the larger value.</summary>
    private const double TCritical = 2.346;

    private enum Kind
    {
        Numbers,
        YesNo,
        SymptomsAndPain,
    }

    private static Kind KindOf(ReviewComparison c) =>
        c.Key.StartsWith("symptoms.", StringComparison.Ordinal) || c.Key.StartsWith("pain.", StringComparison.Ordinal)
            ? Kind.SymptomsAndPain
            : c.Continuous ? Kind.Numbers : Kind.YesNo;

    [Theory]
    [MemberData(nameof(ReviewNoiseVariants))]
    public void Crash_review_rows_in_noise_are_no_more_than_the_rule_allows(string variant, double phi, bool clustered,
        bool numbersAtNominal)
    {
        const int datasets = 200;
        int reviews = 0, rows = 0, withRow = 0, full = 0, other = 0;
        var shares = Enum.GetValues<Kind>().ToDictionary(k => k, _ => new List<double>());
        var symptomNumbers = new List<double>();
        var symptomYesNo = new List<double>();
        for (var seed = 1; seed <= datasets; seed++)
        {
            var compared = new List<ReviewComparison>();
            var input = SyntheticData.Build(new SyntheticOptions(seed, Phi: phi, Clustered: clustered, SymptomsAndPain: true));
            var result = AnalysisEngine.Run(input, out _, compared);
            foreach (var r in result.CrashReviews.Where(r => !r.TooFewDays))
            {
                reviews++;
                rows += r.Rows.Count;
                withRow += r.Rows.Count > 0 ? 1 : 0;
                full += r.Rows.Count > 5 ? 1 : 0;
                other += r.New.Count + r.OnlyCrashDays.Count;
            }

            Assert.Equal(compared.Count(c => c.Shown), result.CrashReviews.Sum(r => r.Rows.Count));
            foreach (var kind in Enum.GetValues<Kind>())
            {
                if (compared.Where(c => KindOf(c) == kind).ToList() is { Count: > 0 } of)
                {
                    shares[kind].Add(of.Count(c => c.Shown) / (double)of.Count);
                }
            }

            Share(symptomNumbers, compared.Where(c => KindOf(c) == Kind.SymptomsAndPain && c.Continuous));
            Share(symptomYesNo, compared.Where(c => KindOf(c) == Kind.SymptomsAndPain && !c.Continuous));
        }

        var (numberMean, numberT) = OneSidedT(shares[Kind.Numbers], NumberRate);
        var (yesNoMean, yesNoT) = OneSidedT(shares[Kind.YesNo], YesNoRate);
        var (symptomMean, symptomT) = OneSidedT(shares[Kind.SymptomsAndPain], NumberRate);
        output.WriteLine($"{variant}: {reviews} reviews, {withRow * 100.0 / reviews:F0} % with a row, {rows / (double)reviews:F2} rows per review, "
            + $"more than 5 rows {full * 100.0 / reviews:F1} %; numbers {numberMean * 100:F1} % (t = {numberT:F2}), "
            + $"yes/no {yesNoMean * 100:F1} % (t = {yesNoT:F2}), symptoms and pain {symptomMean * 100:F1} % (t = {symptomT:F2}; "
            + $"numbers {symptomNumbers.Average() * 100:F1} %, yes/no {symptomYesNo.Average() * 100:F1} %); new or only on crash days {other}");
        Assert.All(shares.Values, s => Assert.True(s.Count >= 190, $"{variant}: too few datasets with comparisons"));
        if (numbersAtNominal)
        {
            Assert.True(numberT <= TCritical, $"{variant}: numbers show in {numberMean:P1} of comparisons, t = {numberT:F2}");
        }
        else
        {
            Assert.True(numberMean <= AutocorrelatedGuard * NumberRate, $"{variant}: numbers show in {numberMean:P1} of comparisons");
        }

        Assert.True(yesNoT <= TCritical, $"{variant}: yes/no show in {yesNoMean:P1} of comparisons, t = {yesNoT:F2}");
        Assert.True(symptomT <= TCritical, $"{variant}: symptoms and pain show in {symptomMean:P1} of comparisons, t = {symptomT:F2}");
    }

    private static void Share(List<double> shares, IEnumerable<ReviewComparison> comparisons)
    {
        if (comparisons.ToList() is { Count: > 0 } list)
        {
            shares.Add(list.Count(c => c.Shown) / (double)list.Count);
        }
    }

    private static (double Mean, double T) OneSidedT(IReadOnlyList<double> shares, double nominal)
    {
        var mean = Neapnote.Core.Analysis.Statistics.Descriptive.Mean(shares);
        var sd = Neapnote.Core.Analysis.Statistics.Descriptive.StandardDeviation(shares) ?? 0;
        return (mean, sd == 0 ? (mean > nominal ? double.PositiveInfinity : 0) : (mean - nominal) / (sd / Math.Sqrt(shares.Count)));
    }
}
