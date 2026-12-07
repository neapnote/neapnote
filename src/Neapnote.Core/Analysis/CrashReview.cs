using Neapnote.Core.Analysis.Statistics;

namespace Neapnote.Core.Analysis;

/// <summary>
/// One feature that stood out in the days before a crash, compared with the personal usual range.
/// Purely descriptive: no test, no correction, never a hint.
/// </summary>
/// <param name="Score">The order of rows: how far the share of baseline windows with at least as much stays below its limit
/// (5 % per side for numbers, 10 % for yes/no), relative to that limit.</param>
/// <param name="WindowMean">Mean of the window days with a value; for yes/no the share of days with it.</param>
/// <param name="BaselineMean">Mean of the usable baseline days with a value; for yes/no the share of days with it.</param>
/// <param name="BandLow">5th percentile of the means of all 3-day windows of the baseline: the usual range of the strip.</param>
/// <param name="BandHigh">95th percentile of those window means.</param>
/// <param name="AxisMin">Numbers: the start of the strip axis (the scale, otherwise the smallest value or band end).</param>
/// <param name="AxisMax">Numbers: the end of the strip axis.</param>
/// <param name="Days">The three window days, oldest first: yes/no (1/0) or the number; null without a value.</param>
/// <param name="BaselineWindows">3-day windows of the baseline the band comes from.</param>
public sealed record CrashReviewRow(
    AnalysisFeature Feature,
    double Score,
    double WindowMean,
    double BaselineMean,
    double BandLow,
    double BandHigh,
    double AxisMin,
    double AxisMax,
    IReadOnlyList<double?> Days,
    int BaselineWindows)
{
    public string Key => Feature.Key;

    /// <summary>Window days with a value.</summary>
    public int DaysKnown => Days.Count(d => d is not null);

    /// <summary>Yes/no: window days with the feature.</summary>
    public int DaysWith => Days.Count(d => d is 1);
}

/// <summary>
/// The review of one crash unit (crashes beginning on the same day are one): the features of the
/// <see cref="AnalysisRules.WindowDays"/> days before its first day that differ from the personal average of the
/// <see cref="AnalysisRules.ReviewBaselineDays"/> days before them.
/// </summary>
/// <param name="StartDay">The local day the crash began.</param>
/// <param name="UsableDays">Usable days in the baseline; below <see cref="AnalysisRules.ReviewMinUsableDays"/> no review.</param>
/// <param name="Rows">The features that stood out, farthest outside their band first.</param>
/// <param name="New">
/// Yes/no features that occurred in the window but on no day of the 90 days before it, crash and recovery days
/// included. They are not compared (no z against 0 %), have no row limit and no order by size.
/// </param>
/// <param name="OnlyCrashDays">
/// Yes/no features that occurred in the window and in the 90 days before it only on crash or recovery days (which the
/// baseline leaves out). Not compared either, shown like <see cref="New"/>.
/// </param>
public sealed record CrashReview(
    DateOnly StartDay,
    int UsableDays,
    IReadOnlyList<CrashReviewRow> Rows,
    IReadOnlyList<AnalysisFeature> New,
    IReadOnlyList<AnalysisFeature> OnlyCrashDays)
{
    public DateOnly WindowFirst => StartDay.AddDays(-AnalysisRules.WindowDays);

    public DateOnly WindowLast => StartDay.AddDays(-1);

    public bool TooFewDays => UsableDays < AnalysisRules.ReviewMinUsableDays;

    /// <summary>Anything to show besides the head: rows, new features or features seen only on crash days.</summary>
    public bool HasLines => Rows.Count > 0 || New.Count > 0 || OnlyCrashDays.Count > 0;
}

/// <summary>One compared feature of a review, shown or not; only for the noise tests.</summary>
internal sealed record ReviewComparison(string Key, bool Continuous, bool Shown);

/// <summary>Builds the crash reviews from the features of the analysis range (pure, deterministic).</summary>
internal static class CrashReviewBuilder
{
    private const int W = AnalysisRules.WindowDays;

    /// <param name="first">The first day of the range; index 0 of every array.</param>
    /// <param name="usable">Usable days: only they form the baseline.</param>
    /// <param name="excluded">Crash days and the recovery days after them: never a day "before" a crash.</param>
    /// <param name="starts">Distinct start indices of the crashes in the range.</param>
    /// <param name="features">Analysis and review features in their fixed order.</param>
    /// <param name="compared">For the noise tests: every compared feature (continuous?, z), shown or not.</param>
    /// <returns>One review per start day, the latest first. The baseline is shorter for crashes near the range start.</returns>
    public static IReadOnlyList<CrashReview> Build(DateOnly first, IReadOnlyList<bool> usable, IReadOnlyList<bool> excluded,
        IReadOnlyList<int> starts, IReadOnlyList<FeatureValues> features, List<ReviewComparison>? compared = null)
    {
        var reviews = new List<CrashReview>(starts.Count);
        // The 3-day stretches do not depend on the crash: their means are computed once per feature over the range.
        var stretchMeans = features.Select(f => StretchMeans(f.Values, excluded)).ToArray();
        foreach (var start in starts.OrderDescending())
        {
            var baselineFrom = Math.Max(0, start - W - AnalysisRules.ReviewBaselineDays);
            var baselineTo = start - W - 1;
            var baseline = Enumerable.Range(baselineFrom, Math.Max(0, baselineTo - baselineFrom + 1)).Where(d => usable[d]).ToList();
            var startDay = first.AddDays(start);
            if (baseline.Count < AnalysisRules.ReviewMinUsableDays)
            {
                reviews.Add(new CrashReview(startDay, baseline.Count, [], [], []));
                continue;
            }

            // Every 3-day stretch of the 90 days, by the same rule as the window before the crash.
            var (stretchFrom, stretchCount) = (baselineFrom, Math.Max(0, baselineTo - baselineFrom - W + 2));
            var rows = new List<(CrashReviewRow Row, int Order)>();
            var news = new List<AnalysisFeature>();
            var onlyCrash = new List<AnalysisFeature>();
            for (var f = 0; f < features.Count; f++)
            {
                var (feature, values) = (features[f].Feature, features[f].Values);
                var days = new double?[W];
                for (var k = 0; k < W; k++)
                {
                    var d = start - W + k;
                    days[k] = d >= 0 && !excluded[d] ? values[d] : null;
                }

                var before = baseline.Where(d => values[d] is not null).Select(d => values[d]!.Value).ToList();
                var window = days.Where(v => v is not null).Select(v => v!.Value).ToList();

                if (!feature.Continuous && window.Any(v => v > 0) && before.All(v => v == 0))
                {
                    // Never compared against 0 %: either new, or seen only on days the baseline leaves out.
                    var range = Enumerable.Range(baselineFrom, Math.Max(0, baselineTo - baselineFrom + 1));
                    if (!range.Any(d => values[d] > 0))
                    {
                        news.Add(feature);
                    }
                    else if (range.Any(d => values[d] > 0 && excluded[d]))
                    {
                        onlyCrash.Add(feature);
                    }

                    // Otherwise it occurred only on recorded days whose following window is unknown: no line at all.
                    continue;
                }

                var means = new List<double>(stretchCount);
                var all = stretchMeans[f];
                for (var t = stretchFrom; t < stretchFrom + stretchCount; t++)
                {
                    if (!double.IsNaN(all[t]))
                    {
                        means.Add(all[t]);
                    }
                }

                if (before.Count == 0 || means.Count < AnalysisRules.ReviewMinBaselineWindows || window.Count < AnalysisRules.ReviewMinWindowDays)
                {
                    continue;
                }

                if (Compare(feature, before, means, window, days, compared) is { } row)
                {
                    rows.Add((row, f));
                }
            }

            var ordered = rows.OrderByDescending(r => r.Row.Score).ThenBy(r => r.Order).Select(r => r.Row).ToList();
            reviews.Add(new CrashReview(startDay, baseline.Count, ordered, news, onlyCrash));
        }

        return reviews;
    }

    /// <summary>
    /// The mean of the 3-day stretch starting on each day (NaN with fewer than 2 days with a value, crash and recovery
    /// days left out). Summed in day order and divided like <see cref="Descriptive.Mean"/>, so every mean is bit for
    /// bit the one the per-crash computation gave (ties in p̂ depend on it).
    /// </summary>
    internal static double[] StretchMeans(IReadOnlyList<double?> values, IReadOnlyList<bool> excluded)
    {
        var means = new double[values.Count];
        for (var t = 0; t < values.Count; t++)
        {
            var (sum, count) = (0.0, 0);
            for (var d = t; d < t + W && d < values.Count; d++)
            {
                if (!excluded[d] && values[d] is { } v)
                {
                    sum += v;
                    count++;
                }
            }

            means[t] = count >= AnalysisRules.ReviewMinWindowDays ? sum / count : double.NaN;
        }

        return means;
    }

    /// <summary>
    /// One rule for every feature, "at least this much to see": the window before the crash is one more 3-day stretch,
    /// compared with all stretches of the baseline. Numbers, on either side: at most 5 % of the stretches had a mean at
    /// least as high (or at most as low), and the mean lies at least the floor of the feature from the average. Yes/no,
    /// only "more often" ("on 0 of 3 days" would read like advice): at most 10 % had a share at least as high. Counting
    /// ties as "as high" keeps steps (scales 1–5, shares of a third, days without symptoms) from showing too often,
    /// which a percentile band could not.
    /// </summary>
    internal static CrashReviewRow? Compare(AnalysisFeature feature, List<double> before, List<double> means, List<double> window,
        double?[] days, List<ReviewComparison>? compared)
    {
        var mean = Descriptive.Mean(before);
        var windowMean = Descriptive.Mean(window);
        means.Sort();
        var (low, high) = (Quantile(means, AnalysisRules.ReviewBandLow), Quantile(means, AnalysisRules.ReviewBandHigh));
        // Small tolerance: means of the same values are equal even when computed from other days.
        var atLeast = means.Count(m => m >= windowMean - 1e-9) / (double)means.Count;
        var atMost = means.Count(m => m <= windowMean + 1e-9) / (double)means.Count;
        bool shown;
        double score;
        if (feature.Continuous)
        {
            var side = windowMean > mean ? atLeast : atMost;
            var floor = AnalysisRules.ReviewSpreadFloors.GetValueOrDefault(feature.Key, 1);
            shown = side <= AnalysisRules.ReviewNumberMaxShare && Math.Abs(windowMean - mean) >= floor;
            score = (AnalysisRules.ReviewNumberMaxShare - side) / AnalysisRules.ReviewNumberMaxShare;
        }
        else
        {
            shown = windowMean > mean && atLeast <= AnalysisRules.ReviewYesNoMaxShare;
            score = (AnalysisRules.ReviewYesNoMaxShare - atLeast) / AnalysisRules.ReviewYesNoMaxShare;
        }

        compared?.Add(new ReviewComparison(feature.Key, feature.Continuous, shown));
        if (!shown)
        {
            return null;
        }

        var (axisMin, axisMax) = AnalysisRules.ReviewScales.TryGetValue(feature.Key, out var scale)
            ? scale
            : (Math.Min(Math.Min(before.Min(), window.Min()), low), Math.Max(Math.Max(before.Max(), window.Max()), high));
        return new CrashReviewRow(feature, score, windowMean, mean, low, high, axisMin, axisMax, days, means.Count);
    }

    /// <summary>
    /// The p-quantile at rank p·(n + 1) between the closest values (type 6), clamped to the smallest and largest value.
    /// A new stretch that behaves like the others lies below it with probability p; the common type 7 (rank
    /// 1 + p·(n − 1)) puts the 5 % and 95 % marks too far in, so with ~90 stretches 12 % instead of 10 % fell outside.
    /// </summary>
    internal static double Quantile(IReadOnlyList<double> sorted, double p)
    {
        var rank = p * (sorted.Count + 1); // 1-based
        if (rank <= 1)
        {
            return sorted[0];
        }

        if (rank >= sorted.Count)
        {
            return sorted[^1];
        }

        var lower = (int)Math.Floor(rank);
        return sorted[lower - 1] + (rank - lower) * (sorted[lower] - sorted[lower - 1]);
    }
}
