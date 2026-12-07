using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Analysis;

/// <param name="Now">The current instant; today is its local day.</param>
/// <param name="Entries">All readable entries of the range and all crashes (also older ones reaching into it).</param>
/// <param name="HealthDays">From <c>HealthDayStore.GetRangeAsync</c> only, empty while Health Connect is off.</param>
/// <param name="EnabledModules">Modules that are switched on; others give no features and no recorded days.</param>
/// <param name="HeartEnabled">Whether heart values from Health Connect are read.</param>
public sealed record AnalysisInput(
    DateTimeOffset Now,
    TimeZoneInfo Zone,
    IReadOnlyList<Entry> Entries,
    IReadOnlyList<HealthDay> HealthDays,
    IReadOnlySet<ModuleId> EnabledModules,
    bool HeartEnabled)
{
    /// <summary>
    /// The enabled modules of the settings. Only "on" counts: order and detail level never change the analysis.
    /// </summary>
    public static IReadOnlySet<ModuleId> EnabledOf(IEnumerable<ModuleSettings> modules) =>
        modules.Where(m => m.Enabled).Select(m => m.Module).ToHashSet();
}

/// <summary>How far the data is from the point where hints may appear.</summary>
/// <param name="Crashes">
/// Crash days in the range: crashes beginning on the same day count as one, as in the test. The page shows this number.
/// </param>
public sealed record AnalysisProgress(int RecordedDays, int Crashes)
{
    public int DaysMissing => Math.Max(0, AnalysisRules.UnlockRecordedDays - RecordedDays);

    public int CrashesMissing => Math.Max(0, AnalysisRules.UnlockCrashes - Crashes);

    public bool Unlocked => DaysMissing == 0 && CrashesMissing == 0;
}

/// <summary>Descriptive comparison of a number on days L days before a crash began with the other usable days.</summary>
/// <param name="CrashDays">Usable days with a value that lay <see cref="Lag"/> days before a crash.</param>
public sealed record LagComparison(int Lag, int CrashDays, int OtherDays, double? MeanBefore, double? MeanOther,
    double? CohensD, double? MannWhitneyP);

/// <summary>Descriptive day view (Fisher over days), never used for the decision: neighbouring days are not independent.</summary>
/// <param name="DaysWith">Usable days with the condition.</param>
/// <param name="DaysWithCrash">Of those, days followed by a crash within W days.</param>
/// <param name="Lift">Rate with divided by rate without; infinite when no day without the condition was followed by a crash.</param>
public sealed record DayComparison(int DaysWith, int DaysWithCrash, int DaysWithout, int DaysWithoutCrash, double Lift, double FisherP)
{
    public double RateWith => (double)DaysWithCrash / DaysWith;

    public double RateWithout => (double)DaysWithoutCrash / DaysWithout;
}

/// <summary>
/// One tested hypothesis, counted from the crashes: before how many crashes did the condition (or
/// both conditions of a pair) hold on one of the W days before, compared with all other days on which a crash could
/// have begun. Several crashes beginning on the same day are one unit.
/// </summary>
/// <param name="CrashesWith">Crashes with the condition on one of the W usable days before (a).</param>
/// <param name="CrashesKnown">Crashes with at least one usable day with a known value in the W days before (c).</param>
/// <param name="ExpectedShare">Share of the other possible start days with the condition before, as observed (shown).</param>
/// <param name="Lift">
/// Observed share a/c divided by the tested share (<see cref="AnalysisRules.TestShare"/>: <see cref="ExpectedShare"/>,
/// but at least half a day); decides the strength with q.
/// </param>
/// <param name="P">
/// Exact binomial test against the tested share, one-sided greater: the member of the Benjamini-Hochberg family.
/// </param>
/// <param name="CrashesByLag">For lag 1–3: crashes whose nearest day with the condition lay that many days before.</param>
/// <param name="Lags">Only for a quarter of a single number: the descriptive comparison per lag.</param>
public sealed record AnalysisHint(
    AnalysisCondition First,
    AnalysisCondition? Second,
    int CrashesWith,
    int CrashesKnown,
    double ExpectedShare,
    double Lift,
    double P,
    double Q,
    IReadOnlyList<int> CrashesByLag,
    HintStrength Strength,
    DayComparison Days,
    IReadOnlyList<LagComparison> Lags)
{
    public string Key => Second is null ? First.Key : First.Key + "+" + Second.Key;

    public double ObservedShare => (double)CrashesWith / CrashesKnown;

    /// <summary>The lag (1–3) after which most of these crashes began; the shorter one on a tie.</summary>
    public int TypicalLag => Enumerable.Range(1, AnalysisRules.WindowDays).OrderByDescending(l => CrashesByLag[l - 1]).First();
}

/// <param name="UsableDays">Recorded days outside crashes and recovery with a fully known window.</param>
/// <param name="Family">Every hypothesis that was tested, in family order; the Benjamini-Hochberg family.</param>
/// <param name="Hints">The hints to show: strength above none, strongest first. Empty until unlocked.</param>
/// <param name="CrashReviews">One review per crash day in the range, latest first; also while locked.</param>
public sealed record AnalysisResult(
    AnalysisProgress Progress,
    int UsableDays,
    IReadOnlyList<AnalysisHint> Family,
    IReadOnlyList<AnalysisHint> Hints,
    IReadOnlyList<CrashReview> CrashReviews)
{
    /// <summary>
    /// The first recorded day of the range, i.e. where the evaluated data begin: later than the start of the 730 days
    /// after a shorter use. The report names it. Null without any recorded day.
    /// </summary>
    public DateOnly? FirstRecordedDay { get; init; }
}

/// <summary>Counts and durations of one run, for the log only: no values, no keys.</summary>
/// <param name="Features">Features with at least one value; 0 while locked.</param>
/// <param name="Hypotheses">Tested hypotheses (the family); 0 while locked.</param>
/// <param name="FeaturesMs">Timeline and features.</param>
/// <param name="StatisticsMs">Family, tests and ranking.</param>
/// <param name="ReviewCrashes">Crash days with a review (also those with too few days).</param>
/// <param name="ReviewMs">Review features and the crash reviews.</param>
public sealed record AnalysisStats(int Features, int Hypotheses, long FeaturesMs, long StatisticsMs, int ReviewCrashes, long ReviewMs);
