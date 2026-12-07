using System.Globalization;
using Neapnote.Core.Analysis;
using Neapnote.Core.Analysis.Statistics;

namespace Neapnote.Core.Tests.Analysis;

/// <summary>
/// The crash review computes the 3-day means once per feature over the range. The earlier computation per crash stays
/// here as the reference: both must give identical reviews, bit for bit.
/// </summary>
public class CrashReviewReferenceTests
{
    private const int W = AnalysisRules.WindowDays;

    public static TheoryData<string, double, bool> Variants => new()
    {
        { "independent", 0.0, false },
        { "autocorrelated", 0.7, false },
        { "clustered", 0.0, true },
    };

    [Theory]
    [MemberData(nameof(Variants))]
    public void Stretch_means_once_per_feature_give_the_same_reviews_as_per_crash(string variant, double phi, bool clustered)
    {
        var reviews = 0;
        for (var seed = 1; seed <= 25; seed++)
        {
            var input = SyntheticData.Build(new SyntheticOptions(seed, Phi: phi, Clustered: clustered, SymptomsAndPain: true));
            reviews += Compare(input);
        }

        Assert.True(reviews > 250, $"{variant}: only {reviews} reviews compared");
    }

    [Fact]
    public void The_same_with_the_built_in_effect_over_730_days()
    {
        var input = SyntheticData.Build(new SyntheticOptions(1, 730, Phi: 0.3, PushRate: 0.12, EffectChance: 0.6, SymptomsAndPain: true));
        Assert.True(Compare(input) > 20);
    }

    private static int Compare(AnalysisInput input)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(input.Now, input.Zone).DateTime);
        var first = today.AddDays(-(AnalysisRules.RangeDays - 1));
        var timeline = AnalysisEngine.Timeline.Build(input, first, AnalysisRules.RangeDays);
        var features = FeatureExtractor.Extract(first, AnalysisRules.RangeDays, input.Entries, input.HealthDays, input.EnabledModules,
                input.HeartEnabled)
            .Concat(FeatureExtractor.ExtractReview(first, AnalysisRules.RangeDays, input.Entries, input.EnabledModules, timeline.Recorded))
            .ToList();

        var fast = CrashReviewBuilder.Build(first, timeline.Usable, timeline.Excluded, timeline.CrashStartDays, features);
        var reference = Reference(first, timeline.Usable, timeline.Excluded, timeline.CrashStartDays, features);

        Assert.Equal(reference.Select(Describe), fast.Select(Describe));
        Assert.Contains(fast, r => r.Rows.Count > 0);
        return fast.Count;
    }

    /// <summary>Every field, doubles in round-trip form, so a single bit of difference shows.</summary>
    private static string Describe(CrashReview r)
    {
        static string D(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        var rows = r.Rows.Select(row => string.Join(";", row.Key, D(row.Score), D(row.WindowMean), D(row.BaselineMean), D(row.BandLow),
            D(row.BandHigh), D(row.AxisMin), D(row.AxisMax), string.Join(",", row.Days.Select(d => d is { } v ? D(v) : "-")),
            row.BaselineWindows));
        return $"{r.StartDay:O}|{r.UsableDays}|{string.Join(" / ", rows)}|{string.Join(",", r.New.Select(f => f.Key))}"
            + $"|{string.Join(",", r.OnlyCrashDays.Select(f => f.Key))}";
    }

    /// <summary>The computation per crash as it was before the means were shared, only the 3-day means per stretch inline.</summary>
    private static List<CrashReview> Reference(DateOnly first, IReadOnlyList<bool> usable, IReadOnlyList<bool> excluded,
        IReadOnlyList<int> starts, IReadOnlyList<FeatureValues> features)
    {
        var reviews = new List<CrashReview>(starts.Count);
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

            var stretches = Enumerable.Range(baselineFrom, Math.Max(0, baselineTo - baselineFrom - W + 2)).ToList();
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
                    var range = Enumerable.Range(baselineFrom, Math.Max(0, baselineTo - baselineFrom + 1));
                    if (!range.Any(d => values[d] > 0))
                    {
                        news.Add(feature);
                    }
                    else if (range.Any(d => values[d] > 0 && excluded[d]))
                    {
                        onlyCrash.Add(feature);
                    }

                    continue;
                }

                var means = new List<double>(stretches.Count);
                foreach (var from in stretches)
                {
                    var known = Enumerable.Range(from, W).Where(d => !excluded[d] && values[d] is not null).Select(d => values[d]!.Value).ToList();
                    if (known.Count >= AnalysisRules.ReviewMinWindowDays)
                    {
                        means.Add(Descriptive.Mean(known));
                    }
                }

                if (before.Count == 0 || means.Count < AnalysisRules.ReviewMinBaselineWindows || window.Count < AnalysisRules.ReviewMinWindowDays)
                {
                    continue;
                }

                if (CrashReviewBuilder.Compare(feature, before, means, window, days, null) is { } row)
                {
                    rows.Add((row, f));
                }
            }

            var ordered = rows.OrderByDescending(r => r.Row.Score).ThenBy(r => r.Order).Select(r => r.Row).ToList();
            reviews.Add(new CrashReview(startDay, baseline.Count, ordered, news, onlyCrash));
        }

        return reviews;
    }
}
