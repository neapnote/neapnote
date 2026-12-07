using Neapnote.Core.Analysis.Statistics;

namespace Neapnote.Core.Analysis;

/// <summary>
/// The made-up examples of "How the analysis works". Only the inputs are written down; every figure
/// is computed with the code that decides about real hints, so the page and the documents cannot drift from it.
/// </summary>
/// <param name="CrashesWith">Crashes with the feature in the days before.</param>
/// <param name="Crashes">All crashes compared.</param>
/// <param name="Expected">Share of the other possible start days with the feature in the days before.</param>
public sealed record AnalysisExample(int CrashesWith, int Crashes, double Expected)
{
    /// <summary>How many conditions the example assumes to be tested (a realistic choice of modules gives about 100).</summary>
    public const int Checks = 100;

    /// <summary>Share of days with coffee in the example of a frequent feature.</summary>
    public const double FrequentDayShare = 0.6;

    /// <summary>Fisher's test: days with the feature that a crash followed, of all days with it.</summary>
    public static (int Hits, int Days) DaysWith { get; } = (9, 30);

    /// <summary>Fisher's test: days without the feature that a crash followed, of all days without it.</summary>
    public static (int Hits, int Days) DaysWithout { get; } = (11, 90);

    /// <summary>A rare feature that stands out.</summary>
    public static AnalysisExample Hint { get; } = new(9, 12, 0.25);

    /// <summary>More than twice as often, and still no hint among 100 checks.</summary>
    public static AnalysisExample NoHint { get; } = new(7, 10, 0.30);

    /// <summary>A feature on most days: it occurs in almost any window, with independent days.</summary>
    public static AnalysisExample Frequent { get; } =
        new(10, 10, 1 - Math.Pow(1 - FrequentDayShare, AnalysisRules.WindowDays));

    public double Share => (double)CrashesWith / Crashes;

    public double ExpectedCrashes => Crashes * Expected;

    public double Lift => Share / Expected;

    public double P => Binomial.Greater(CrashesWith, Crashes, Expected);

    /// <summary>q if this is the most striking of the checks and nothing else stands out.</summary>
    public double Q => BenjaminiHochberg.Adjust([P, .. Enumerable.Repeat(1.0, Checks - 1)])[0];

    /// <summary>As the engine decides: enough crashes with the feature, then q and lift.</summary>
    public HintStrength Strength =>
        CrashesWith < AnalysisRules.MinAffectedCrashes ? HintStrength.None : AnalysisRules.StrengthOf(Q, Lift);
}
