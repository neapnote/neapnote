using System.Diagnostics;
using Neapnote.Core.Analysis.Statistics;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Analysis;

/// <summary>
/// Looks for days after which crashes began more often. Pure and deterministic: the same input
/// always gives the same result, with no randomness, no parallelism and a fixed order everywhere.
/// </summary>
public static class AnalysisEngine
{
    private const int W = AnalysisRules.WindowDays;

    public static AnalysisResult Run(AnalysisInput input) => Run(input, out _);

    /// <summary>
    /// Like <see cref="Run(AnalysisInput)"/>, with counts and durations for the log. The result does
    /// not depend on them; Core does not log.
    /// </summary>
    public static AnalysisResult Run(AnalysisInput input, out AnalysisStats stats) => Run(input, out stats, null);

    /// <param name="compared">For the noise tests of the crash review: every compared feature with its z.</param>
    internal static AnalysisResult Run(AnalysisInput input, out AnalysisStats stats, List<ReviewComparison>? compared)
    {
        var start = Stopwatch.GetTimestamp();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(input.Now, input.Zone).DateTime);
        var days = AnalysisRules.RangeDays;
        var first = today.AddDays(-(days - 1));
        var timeline = Timeline.Build(input, first, days);
        var features = FeatureExtractor.Extract(first, days, input.Entries, input.HealthDays, input.EnabledModules,
            input.HeartEnabled);
        var featuresMs = ElapsedMs(start);

        // The crash review is there from the first crash on, also while hints are still locked.
        var reviewStart = Stopwatch.GetTimestamp();
        var reviewFeatures = features.Concat(FeatureExtractor.ExtractReview(first, days, input.Entries, input.EnabledModules,
            timeline.Recorded)).ToList();
        var reviews = CrashReviewBuilder.Build(first, timeline.Usable, timeline.Excluded, timeline.CrashStartDays, reviewFeatures,
            compared);
        var reviewMs = ElapsedMs(reviewStart);

        if (!timeline.Progress.Unlocked)
        {
            stats = new AnalysisStats(0, 0, featuresMs, 0, reviews.Count, reviewMs);
            return new AnalysisResult(timeline.Progress, timeline.UsableDays, [], [], reviews)
            {
                FirstRecordedDay = FirstRecorded(first, timeline),
            };
        }

        var statistics = Stopwatch.GetTimestamp();
        var family = Family(features, timeline);
        var tested = Test(family, timeline);
        var ranked = tested.Where(h => h.Strength != HintStrength.None)
            .OrderByDescending(h => h.Strength)
            .ThenBy(h => h.Q)
            .ThenByDescending(h => h.Lift)
            .ThenBy(h => h.Key, StringComparer.Ordinal);
        var result = new AnalysisResult(timeline.Progress, timeline.UsableDays, tested, WithoutRidingPairs(ranked), reviews)
        {
            FirstRecordedDay = FirstRecorded(first, timeline),
        };
        stats = new AnalysisStats(features.Count, tested.Count, featuresMs, ElapsedMs(statistics), reviews.Count, reviewMs);
        return result;
    }

    private static long ElapsedMs(long start) => (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;

    /// <summary>
    /// Display rule after Benjamini-Hochberg: a pair is shown only if no better ranked pair contains
    /// one of its halves. A strong single feature otherwise drags many pairs along ("high strain + anything"). Single
    /// hints and the family stay as they are; if two real effects share a half, at most the stronger pair appears.
    /// </summary>
    private static List<AnalysisHint> WithoutRidingPairs(IEnumerable<AnalysisHint> ranked)
    {
        var inPairs = new HashSet<string>(StringComparer.Ordinal);
        var shown = new List<AnalysisHint>();
        foreach (var hint in ranked)
        {
            if (hint.Second is null)
            {
                shown.Add(hint);
                continue;
            }

            // Both halves count as taken, also when this pair itself is not shown.
            var free = inPairs.Add(hint.First.Key) & inPairs.Add(hint.Second.Key);
            if (free)
            {
                shown.Add(hint);
            }
        }

        return shown;
    }

    /// <summary>A hypothesis before testing: the condition per day (null outside usable days or where unknown).</summary>
    private sealed record Candidate(AnalysisCondition First, AnalysisCondition? Second, bool?[] Holds, FeatureValues? Number);

    /// <summary>
    /// The family in fixed order: single conditions (numbers cut at both quarters, then yes/no), then pairs. Every
    /// selection here depends on the data only (counts of days), never on whether crashes followed.
    /// </summary>
    private static List<Candidate> Family(IReadOnlyList<FeatureValues> features, Timeline timeline)
    {
        var singles = new List<Candidate>();
        foreach (var feature in features)
        {
            foreach (var condition in Conditions(feature, timeline))
            {
                var holds = Holds(feature, condition, timeline);
                if (Enough(holds, AnalysisRules.MinDaysPerSide))
                {
                    singles.Add(new Candidate(condition, null, holds, feature.Feature.Continuous ? feature : null));
                }
            }
        }

        var pairs = new List<Candidate>();
        var pool = PairPool(singles);
        for (var i = 0; i < pool.Count; i++)
        {
            for (var j = i + 1; j < pool.Count; j++)
            {
                var (a, b) = (pool[i], pool[j]);
                if (a.First.Feature.Key == b.First.Feature.Key || a.First.Feature.Construct == b.First.Feature.Construct)
                {
                    continue;
                }

                var holds = new bool?[timeline.Days];
                for (var d = 0; d < holds.Length; d++)
                {
                    holds[d] = a.Holds[d] is { } x && b.Holds[d] is { } y ? x && y : null;
                }

                if (Enough(holds, AnalysisRules.MinPairDays))
                {
                    pairs.Add(new Candidate(a.First, b.First, holds, null));
                }
            }
        }

        return singles.Concat(pairs).Take(AnalysisRules.MaxHypotheses).ToList();
    }

    /// <summary>
    /// The K conditions pairs are built from, in fixed order: lead numbers of the modules (catalog order), lead
    /// numbers of Health Connect, the other numbers, then yes/no features occurring on 15–85 % of their known days.
    /// </summary>
    private static List<Candidate> PairPool(List<Candidate> singles)
    {
        int Group(Candidate c) => c.First.Feature switch
        {
            { Continuous: true, Lead: true, Origin: FeatureOrigin.Entry } => 0,
            { Continuous: true, Lead: true } => 1,
            { Continuous: true, Origin: FeatureOrigin.Entry } => 2,
            { Continuous: true } => 3,
            _ => 4,
        };

        bool Fits(Candidate c)
        {
            if (c.First.Feature.Continuous)
            {
                return true;
            }

            var known = c.Holds.Count(h => h is not null);
            var share = (double)c.Holds.Count(h => h == true) / known;
            return share >= AnalysisRules.PairShareMin && share <= AnalysisRules.PairShareMax;
        }

        return singles
            .Select((c, index) => (c, index))
            .Where(x => Fits(x.c))
            .OrderBy(x => Group(x.c))
            .ThenBy(x => x.index)
            .Select(x => x.c)
            .Take(AnalysisRules.PairCandidates)
            .ToList();
    }

    private static IEnumerable<AnalysisCondition> Conditions(FeatureValues feature, Timeline timeline)
    {
        if (!feature.Feature.Continuous)
        {
            yield return new AnalysisCondition(feature.Feature, ConditionCut.Present, null);
            yield break;
        }

        var known = new List<double>();
        for (var d = 0; d < timeline.Days; d++)
        {
            if (timeline.Usable[d] && feature.Values[d] is { } v)
            {
                known.Add(v);
            }
        }

        if (known.Count < AnalysisRules.MinKnownDays || known.Distinct().Count() < AnalysisRules.MinDistinctValues)
        {
            yield break;
        }

        if (QuarterCut(known, low: true) is { } low)
        {
            yield return new AnalysisCondition(feature.Feature, ConditionCut.Low, low);
        }

        if (QuarterCut(known, low: false) is { } high)
        {
            yield return new AnalysisCondition(feature.Feature, ConditionCut.High, high);
        }
    }

    /// <summary>
    /// The value whose share of days at or below it (resp. at or above) is closest to a quarter, within 15–50 %; on a
    /// tie the smaller share. Short scales have many equal values, so a plain quartile could cover most days.
    /// </summary>
    internal static double? QuarterCut(IReadOnlyList<double> values, bool low)
    {
        double? best = null;
        var bestDistance = double.MaxValue;
        var bestShare = double.MaxValue;
        foreach (var candidate in values.Distinct().Order())
        {
            var share = (double)values.Count(v => low ? v <= candidate : v >= candidate) / values.Count;
            if (share < AnalysisRules.QuarterShareMin || share > AnalysisRules.QuarterShareMax)
            {
                continue;
            }

            var distance = Math.Abs(share - AnalysisRules.QuarterShare);
            if (distance < bestDistance - 1e-12 || (Math.Abs(distance - bestDistance) <= 1e-12 && share < bestShare))
            {
                (best, bestDistance, bestShare) = (candidate, distance, share);
            }
        }

        return best;
    }

    private static bool?[] Holds(FeatureValues feature, AnalysisCondition condition, Timeline timeline)
    {
        var holds = new bool?[timeline.Days];
        for (var d = 0; d < holds.Length; d++)
        {
            if (!timeline.Usable[d] || feature.Values[d] is not { } v)
            {
                continue;
            }

            holds[d] = condition.Cut switch
            {
                ConditionCut.Low => v <= condition.Threshold,
                ConditionCut.High => v >= condition.Threshold,
                _ => v >= 0.5,
            };
        }

        return holds;
    }

    private static bool Enough(bool?[] holds, int minWith)
    {
        int known = 0, with = 0;
        foreach (var h in holds)
        {
            if (h is { } x)
            {
                known++;
                with += x ? 1 : 0;
            }
        }

        return known >= AnalysisRules.MinKnownDays && with >= minWith && known - with >= AnalysisRules.MinDaysPerSide;
    }

    private static List<AnalysisHint> Test(List<Candidate> family, Timeline timeline)
    {
        var measured = family.Select(c => Measure(c, timeline)).ToList();
        var q = BenjaminiHochberg.Adjust(measured.Select(m => m.P).ToList());
        return measured
            .Select((m, i) => m with
            {
                Q = q[i],
                Strength = m.CrashesWith >= AnalysisRules.MinAffectedCrashes ? AnalysisRules.StrengthOf(q[i], m.Lift) : HintStrength.None,
            })
            .ToList();
    }

    private static AnalysisHint Measure(Candidate c, Timeline t)
    {
        int with = 0, withCrash = 0, without = 0, withoutCrash = 0;
        for (var d = 0; d < t.Days; d++)
        {
            if (c.Holds[d] is not { } holds)
            {
                continue;
            }

            if (holds)
            {
                with++;
                withCrash += t.CrashFollows[d] ? 1 : 0;
            }
            else
            {
                without++;
                withoutCrash += t.CrashFollows[d] ? 1 : 0;
            }
        }

        // The test counts crashes, not days: neighbouring days share their values, a crash is one unit.
        var byLag = new int[W];
        int crashesKnown = 0, crashesWith = 0;
        foreach (var start in t.CrashStartDays)
        {
            if (Before(c.Holds, start) is not { } exposed)
            {
                continue;
            }

            crashesKnown++;
            if (exposed)
            {
                crashesWith++;
                byLag[NearestLag(c.Holds, start) - 1]++;
            }
        }

        // Expected share: of all other days on which a crash could have begun, how many had the condition before.
        int anchors = 0, anchorsWith = 0;
        for (var d = 0; d < t.Days; d++)
        {
            if (!t.InCrash[d] && Before(c.Holds, d) is { } exposed)
            {
                anchors++;
                anchorsWith += exposed ? 1 : 0;
            }
        }

        var expected = anchors == 0 ? 0 : (double)anchorsWith / anchors;
        var tested = AnalysisRules.TestShare(anchorsWith, anchors);
        var lift = crashesWith == 0 ? 0 : (double)crashesWith / crashesKnown / tested;
        var p = Binomial.Greater(crashesWith, crashesKnown, tested);

        var dayLift = withCrash == 0 ? 0
            : withoutCrash == 0 ? double.PositiveInfinity
            : (double)withCrash / with / ((double)withoutCrash / without);

        return new AnalysisHint(c.First, c.Second, crashesWith, crashesKnown, expected, lift, p, Q: 1, byLag,
            HintStrength.None, new DayComparison(with, withCrash, without, withoutCrash, dayLift,
                FisherExact.Greater(withCrash, with, withoutCrash, without)),
            c.Number is { } number ? Lags(number, t) : []);
    }

    /// <summary>Whether the condition held on one of the W days before <paramref name="day"/>; null if none is known.</summary>
    private static bool? Before(bool?[] holds, int day)
    {
        bool? result = null;
        for (var lag = 1; lag <= W && day - lag >= 0; lag++)
        {
            if (holds[day - lag] is { } h)
            {
                result = (result ?? false) || h;
            }
        }

        return result;
    }

    private static int NearestLag(bool?[] holds, int day)
    {
        for (var lag = 1; lag <= W; lag++)
        {
            if (holds[day - lag] == true)
            {
                return lag;
            }
        }

        throw new InvalidOperationException("The condition did not hold before the day.");
    }

    private static List<LagComparison> Lags(FeatureValues number, Timeline t)
    {
        var result = new List<LagComparison>();
        var starts = t.CrashStartDays.ToHashSet();
        for (var lag = 1; lag <= W; lag++)
        {
            var before = new List<double>();
            var other = new List<double>();
            for (var d = 0; d < t.Days; d++)
            {
                if (t.Usable[d] && number.Values[d] is { } v)
                {
                    (starts.Contains(d + lag) ? before : other).Add(v);
                }
            }

            result.Add(new LagComparison(lag, before.Count, other.Count,
                before.Count > 0 ? Descriptive.Mean(before) : null,
                other.Count > 0 ? Descriptive.Mean(other) : null,
                Descriptive.CohensD(before, other),
                MannWhitney.Test(before, other)?.P));
        }

        return result;
    }

    private static DateOnly? FirstRecorded(DateOnly first, Timeline timeline) =>
        Array.IndexOf(timeline.Recorded, true) is var index and >= 0 ? first.AddDays(index) : null;

    /// <summary>Recorded, excluded and usable days and the crash beginnings, by index into the range.</summary>
    internal sealed class Timeline
    {
        public required int Days { get; init; }

        public required bool[] Usable { get; init; }

        /// <summary>Days with a non-empty own entry of an enabled module other than crash and note.</summary>
        public required bool[] Recorded { get; init; }

        /// <summary>Crash days and the recovery days after them.</summary>
        public required bool[] Excluded { get; init; }

        /// <summary>The day is part of a crash; no crash can begin there.</summary>
        public required bool[] InCrash { get; init; }

        /// <summary>A crash begins within (d, d + W].</summary>
        public required bool[] CrashFollows { get; init; }

        /// <summary>Distinct days on which crashes began, ascending.</summary>
        public required IReadOnlyList<int> CrashStartDays { get; init; }

        public required AnalysisProgress Progress { get; init; }

        public int UsableDays => Usable.Count(u => u);

        public static Timeline Build(AnalysisInput input, DateOnly first, int days)
        {
            var todayIndex = days - 1;
            var recorded = new bool[days];
            foreach (var (_, list) in FeatureExtractor.LatestPerDay(first, days, input.Entries, input.EnabledModules))
            {
                foreach (var (index, _) in list)
                {
                    recorded[index] = true;
                }
            }

            var excluded = new bool[days];
            var inCrash = new bool[days];
            var starts = new SortedSet<int>();
            foreach (var entry in input.Entries)
            {
                if (entry.Payload is not CrashPayload { StartUtc: not null } crash)
                {
                    continue;
                }

                var span = CrashSpans.Of(crash, input.Now, input.Zone);
                var startIndex = span.FirstDay.DayNumber - first.DayNumber;
                if (startIndex >= 0 && startIndex <= todayIndex)
                {
                    starts.Add(startIndex);
                }

                // The crash itself and the recovery after it: what happens there follows the crash.
                var from = Math.Max(0, startIndex);
                var to = Math.Min(todayIndex, span.LastDay.DayNumber - first.DayNumber + AnalysisRules.AfterCrashDays);
                var last = Math.Min(todayIndex, span.LastDay.DayNumber - first.DayNumber);
                for (var d = from; d <= to; d++)
                {
                    excluded[d] = true;
                    inCrash[d] |= d <= last;
                }
            }

            var follows = new bool[days];
            foreach (var start in starts)
            {
                for (var d = Math.Max(0, start - W); d < start; d++)
                {
                    follows[d] = true;
                }
            }

            var usable = new bool[days];
            for (var d = 0; d + W <= todayIndex; d++)
            {
                // Without any record in the window and without a crash, nobody knows whether one began.
                var windowKnown = follows[d];
                for (var k = 1; k <= W && !windowKnown; k++)
                {
                    windowKnown = recorded[d + k];
                }

                usable[d] = recorded[d] && !excluded[d] && windowKnown;
            }

            return new Timeline
            {
                Days = days,
                Usable = usable,
                Recorded = recorded,
                Excluded = excluded,
                InCrash = inCrash,
                CrashFollows = follows,
                CrashStartDays = starts.ToList(),
                // Crashes beginning on the same day are one unit, for the unlock as for the test.
                Progress = new AnalysisProgress(recorded.Count(r => r), starts.Count),
            };
        }
    }
}
