namespace Neapnote.Core.Analysis;

/// <summary>
/// The fixed rules of the analysis. None of them is a setting: anything one could turn until a hint
/// appears would undo the multiple-testing correction.
/// </summary>
public static class AnalysisRules
{
    /// <summary>A crash counts for day t when it begins in (t, t + W].</summary>
    public const int WindowDays = 3;

    /// <summary>Days after a crash's last day that are not used as days before a crash (recovery).</summary>
    public const int AfterCrashDays = 2;

    /// <summary>The analysis looks at this many days up to and including today.</summary>
    public const int RangeDays = 730;

    public const int UnlockRecordedDays = 28;

    public const int UnlockCrashes = 3;

    /// <summary>A hint needs this many crashes (distinct start days) with the condition in the days before.</summary>
    public const int MinAffectedCrashes = 3;

    /// <summary>Usable days on which the feature is known, before a test is made at all.</summary>
    public const int MinKnownDays = 14;

    /// <summary>Usable days with and without the feature, each.</summary>
    public const int MinDaysPerSide = 5;

    /// <summary>Usable days on which both features of a pair occur together.</summary>
    public const int MinPairDays = 7;

    /// <summary>A number needs this many different values before it is cut at a quarter.</summary>
    public const int MinDistinctValues = 4;

    /// <summary>The share of days a quarter cut aims at, and the range it must stay in (ties on short scales).</summary>
    public const double QuarterShare = 0.25;

    public const double QuarterShareMin = 0.15;

    public const double QuarterShareMax = 0.50;

    /// <summary>How many conditions pairs are built from (K), at most K·(K−1)/2 pairs.</summary>
    public const int PairCandidates = 12;

    /// <summary>A yes/no feature is a pair candidate only if it occurs on this share of its known days.</summary>
    public const double PairShareMin = 0.15;

    public const double PairShareMax = 0.85;

    /// <summary>
    /// The test assumes at least this many of the other possible start days with the condition before. Without it a
    /// condition seen only before crashes would get an expected share of 0, so p = 0 and an infinite lift.
    /// </summary>
    public const double MinExpectedHits = 0.5;

    /// <summary>
    /// The share the test and the lift compare with: <paramref name="with"/> of <paramref name="all"/> other possible
    /// start days, at least <see cref="MinExpectedHits"/> of them; 1 without any, so that no hint can arise.
    /// </summary>
    public static double TestShare(int with, int all) => all == 0 ? 1 : Math.Max(with, MinExpectedHits) / all;

    /// <summary>Upper bound of the Benjamini-Hochberg family; later hypotheses (pairs last) are dropped first.</summary>
    public const int MaxHypotheses = 200;

    /// <summary>Crash review: the personal average comes from the usable days of this many days before the window.</summary>
    public const int ReviewBaselineDays = 90;

    /// <summary>Crash review: fewer usable days in the baseline give no review.</summary>
    public const int ReviewMinUsableDays = 14;

    /// <summary>Crash review: days with a value in a 3-day window (before the crash and in the baseline), so one day alone never shows.</summary>
    public const int ReviewMinWindowDays = 2;

    /// <summary>Crash review: 3-day windows of the baseline a feature needs before its usual range is drawn.</summary>
    public const int ReviewMinBaselineWindows = 10;

    /// <summary>
    /// Crash review: a number shows when at most this share of the baseline windows had a mean at least as high (or at
    /// most as low, the side of the window before the crash), ties included.
    /// </summary>
    public const double ReviewNumberMaxShare = 0.05;

    /// <summary>Crash review: the strip draws the middle 90 % of the 3-day means of the baseline as the usual range.</summary>
    public const double ReviewBandLow = 0.05;

    public const double ReviewBandHigh = 0.95;

    /// <summary>
    /// Crash review: a yes/no feature shows when at most this share of the baseline windows had a share at least as
    /// high as the window before the crash (empirical, one-sided, only "more often").
    /// </summary>
    public const double ReviewYesNoMaxShare = 0.10;

    /// <summary>
    /// Crash review: a window mean must lie at least this far from the average, per number feature: one step of a
    /// scale, otherwise a difference one notices in a day. Without it a feature that hardly varies would show tiny
    /// differences. Units as extracted: minutes, ml (own fluid), litres (Health Connect fluid), counts.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, double> ReviewSpreadFloors = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["energy.overall"] = 1,
        ["energy.energy"] = 1,
        ["energy.mood"] = 1,
        ["sleep.quality"] = 1,
        ["sleep.durationMinutes"] = 30,
        ["sleep.awakenings"] = 1,
        ["strain.overall"] = 1,
        ["strain.physical"] = 1,
        ["strain.cognitive"] = 1,
        ["strain.emotional"] = 1,
        ["movement.rating"] = 1,
        ["movement.durationMinutes"] = 15,
        ["nutrition.mealCount"] = 1,
        ["hydration.fluidMilliliters"] = 250,
        ["hc.sleep"] = 30,
        ["hc.steps"] = 1000,
        ["hc.restingHeartRate"] = 3,
        ["hc.hrv"] = 5,
        ["hc.wheelchairPushes"] = 100,
        ["hc.activeMinutes"] = 15,
        ["hc.activeCalories"] = 100,
        ["hc.nutritionCalories"] = 200,
        ["hc.hydration"] = 0.25,
        ["hc.maxHeartRate"] = 10,
        ["symptoms.max"] = 1,
        ["pain.max"] = 1,
        ["pain.count"] = 1,
    };

    /// <summary>Crash review: number features with a fixed scale; the strip uses it as its axis.</summary>
    public static readonly IReadOnlyDictionary<string, (double Min, double Max)> ReviewScales = new Dictionary<string, (double, double)>(StringComparer.Ordinal)
    {
        ["energy.overall"] = (1, 5),
        ["energy.energy"] = (0, 10),
        ["energy.mood"] = (0, 10),
        ["sleep.quality"] = (1, 5),
        ["strain.overall"] = (0, 10),
        ["strain.physical"] = (0, 10),
        ["strain.cognitive"] = (0, 10),
        ["strain.emotional"] = (0, 10),
        ["movement.rating"] = (1, 5),
        ["symptoms.max"] = (0, 10),
        ["pain.max"] = (0, 10),
    };

    public static readonly IReadOnlyList<(HintStrength Strength, double MaxQ, double MinLift)> Strengths =
    [
        (HintStrength.Strong, 0.01, 2.0),
        (HintStrength.Medium, 0.05, 1.5),
        (HintStrength.Weak, 0.10, 1.25),
    ];

    /// <summary>The highest strength whose q and lift limits are both met, otherwise <see cref="HintStrength.None"/>.</summary>
    public static HintStrength StrengthOf(double q, double lift)
    {
        foreach (var (strength, maxQ, minLift) in Strengths)
        {
            if (q <= maxQ && lift >= minLift)
            {
                return strength;
            }
        }

        return HintStrength.None;
    }
}

public enum HintStrength
{
    None,
    Weak,
    Medium,
    Strong,
}
