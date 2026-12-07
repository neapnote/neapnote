using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.DevTools.Seed;

/// <summary>
/// Sample data with a known effect for the analysis: poor sleep and high strain on the
/// same day, followed by a crash two days later. Built only through <see cref="SeedOptions.Modifiers"/>; the values of
/// all other days stay as the generator made them.
/// </summary>
public static class SeedEffects
{
    /// <summary>The analysis needs crashes over a long time; with half a year a hint rarely appears.</summary>
    public const int AnalysisDays = 730;

    /// <summary>Share of crashes with the pattern two days before.</summary>
    public const double PatternBeforeCrash = 0.8;

    /// <summary>Share of the other days that get the pattern anyway, without a crash following.</summary>
    public const double PatternElsewhere = 0.04;

    public static SeedOptions AnalysisEffect(DateTimeOffset now, TimeZoneInfo zone, int seed = 1) =>
        new(now, zone, AnalysisDays, seed, [PoorSleepAndHighStrainBeforeCrashes(seed)], SpreadCrashes: true);

    /// <summary>
    /// Sets sleep quality 1 and strain 9–10 two days before most crashes and on a few other days. Adds the entries if
    /// the day had none, so gaps in the plan do not hide the effect.
    /// </summary>
    public static Func<SeedDay, SeedDay> PoorSleepAndHighStrainBeforeCrashes(int seed) => day =>
    {
        var r = new Random(unchecked(seed * 7_919 + day.Day.DayNumber));
        var beforeCrash = day.CrashStarts.Contains(day.Day.AddDays(2));
        var draw = r.NextDouble();
        var strain = 9 + r.Next(2);
        if (!(beforeCrash ? draw < PatternBeforeCrash : draw < PatternElsewhere))
        {
            return day;
        }

        var payloads = day.Payloads.ToDictionary();
        payloads[ModuleId.Sleep] = payloads.GetValueOrDefault(ModuleId.Sleep) is SleepPayload sleep
            ? sleep with { Quality = 1 }
            : new SleepPayload { Quality = 1 };
        payloads[ModuleId.Strain] = payloads.GetValueOrDefault(ModuleId.Strain) is StrainPayload s
            ? s with { Overall = strain }
            : new StrainPayload { Overall = strain };
        return day with { Payloads = payloads };
    };
}
