using Microsoft.Extensions.Localization;
using Neapnote.Core.Health;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Health;

/// <summary>Texts of Health Connect values shared by the cards of "Today" and the history.</summary>
internal static class HealthText
{
    /// <summary>Deep, REM, light and awake, in that order, each only when the night has it ("Tief 1 h 20 min").</summary>
    public static IReadOnlyList<string> Stages(IReadOnlyDictionary<SleepStageKind, TimeSpan> stages,
        IStringLocalizer<Strings> l)
    {
        TimeSpan Of(params SleepStageKind[] kinds) =>
            kinds.Aggregate(TimeSpan.Zero, (sum, k) => sum + stages.GetValueOrDefault(k));

        (string Key, TimeSpan Time)[] parts =
        [
            ("Health_StageDeep", Of(SleepStageKind.Deep)),
            ("Health_StageRem", Of(SleepStageKind.Rem)),
            ("Health_StageLight", Of(SleepStageKind.Light)),
            ("Health_StageAwake", Of(SleepStageKind.Awake, SleepStageKind.AwakeInBed)),
        ];
        return
        [
            .. parts
                .Where(p => Minutes(p.Time) > 0)
                .Select(p => l[p.Key, Span(p.Time, l)].Value),
        ];
    }

    /// <summary>Like the slider, but "27 min" instead of "0 h 27 min" below an hour.</summary>
    public static string Span(TimeSpan span, IStringLocalizer<Strings> l) =>
        Minutes(span) < 60 ? l["Duration_Minutes", Minutes(span)].Value : Duration(Minutes(span), l);

    private static string Duration(int minutes, IStringLocalizer<Strings> l) =>
        minutes % 60 == 0
            ? l["Duration_Hours", minutes / 60].Value
            : l["Duration_HoursMinutes", minutes / 60, minutes % 60].Value;

    private static int Minutes(TimeSpan span) => (int)Math.Round(span.TotalMinutes);
}
