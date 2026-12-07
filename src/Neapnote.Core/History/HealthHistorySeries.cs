using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Core.History;

/// <summary>
/// The series from Health Connect in the history: bars for amounts under their module,
/// lines on fixed axes for the heart values in a card of their own. Pure functions of the stored day values; a day
/// without a value is a gap, never 0. A series with no value in the period is left out.
/// </summary>
public static class HealthHistorySeries
{
    private sealed record Spec(
        ModuleId? Module,
        string LabelKey,
        SeriesKind Kind,
        SeriesUnit Unit,
        ValueRange? Axis,
        Func<HealthDay, double?> Value,
        IReadOnlyList<HealthDataKind> Kinds);

    /// <summary>Fixed axes of the heart lines; a value outside sits on the edge with its own mark.</summary>
    public static readonly ValueRange RestingHeartRateAxis = new(40, 100);

    public static readonly ValueRange HrvAxis = new(0, 150);

    public static readonly ValueRange MaxHeartRateAxis = new(60, 200);

    private static Spec Bar(ModuleId module, string labelKey, SeriesUnit unit, Func<HealthDay, double?> value,
        params HealthDataKind[] kinds) =>
        new(module, labelKey, SeriesKind.Bar, unit, null, value, kinds);

    private static Spec HeartLine(string labelKey, SeriesUnit unit, ValueRange axis, Func<HealthDay, double?> value,
        HealthDataKind kind) =>
        new(null, labelKey, SeriesKind.Line, unit, axis, value, [kind]);

    private static readonly IReadOnlyList<Spec> Specs =
    [
        Bar(ModuleId.Sleep, "HistorySeries_HealthSleep", SeriesUnit.Hours, d => d.Sleep?.Asleep.TotalHours,
            HealthDataKind.SleepSession),

        Bar(ModuleId.Movement, "HistorySeries_HealthSteps", SeriesUnit.Number, d => d.Steps?.Value, HealthDataKind.Steps),
        Bar(ModuleId.Movement, "HistorySeries_HealthPushes", SeriesUnit.Number, d => d.WheelchairPushes?.Value,
            HealthDataKind.WheelchairPushes),
        Bar(ModuleId.Movement, "HistorySeries_HealthActiveMinutes", SeriesUnit.Minutes, d => d.ActiveMinutes?.Value,
            HealthDataKind.ExerciseSession),
        Bar(ModuleId.Movement, "HistorySeries_HealthDistance", SeriesUnit.Kilometers, d => d.Distance?.Value / 1000,
            HealthDataKind.Distance),
        Bar(ModuleId.Movement, "HistorySeries_HealthElevation", SeriesUnit.Meters, d => d.ElevationGained?.Value,
            HealthDataKind.ElevationGained),
        Bar(ModuleId.Movement, "HistorySeries_HealthFloors", SeriesUnit.Number, d => d.FloorsClimbed?.Value,
            HealthDataKind.FloorsClimbed),
        Bar(ModuleId.Movement, "HistorySeries_HealthActiveCalories", SeriesUnit.Kilocalories, d => d.ActiveCalories?.Value,
            HealthDataKind.ActiveCaloriesBurned),

        Bar(ModuleId.Nutrition, "HistorySeries_HealthEnergyEaten", SeriesUnit.Kilocalories, d => d.NutritionCalories?.Value,
            HealthDataKind.Nutrition),

        Bar(ModuleId.Hydration, "HistorySeries_HealthFluid", SeriesUnit.Liters, d => d.Hydration?.Value,
            HealthDataKind.Hydration),

        HeartLine("HistorySeries_HealthRestingHeartRate", SeriesUnit.BeatsPerMinute, RestingHeartRateAxis,
            d => d.RestingHeartRate?.Value, HealthDataKind.RestingHeartRate),
        HeartLine("HistorySeries_HealthHrv", SeriesUnit.Milliseconds, HrvAxis, d => d.HrvMean?.Value,
            HealthDataKind.HeartRateVariabilityRmssd),
        HeartLine("HistorySeries_HealthMaxHeartRate", SeriesUnit.BeatsPerMinute, MaxHeartRateAxis,
            d => d.MaxHeartRate?.Value, HealthDataKind.HeartRate),
    ];

    /// <summary>Whether the history shows a value of <paramref name="kind"/>; a test keeps every kind covered.</summary>
    public static bool IsShown(HealthDataKind kind) => Specs.Any(s => s.Kinds.Contains(kind));

    /// <summary>The Health Connect series of <paramref name="module"/> in the period, in a fixed order.</summary>
    public static IReadOnlyList<ChartSeries> Of(ModuleId module, DateOnly from, DateOnly to,
        IReadOnlyDictionary<DateOnly, HealthDay> days) =>
        Build(Specs.Where(s => s.Module == module), from, to, days);

    /// <summary>The heart series (resting heart rate, HRV, highest heart rate) of the period.</summary>
    public static IReadOnlyList<ChartSeries> Heart(DateOnly from, DateOnly to, IReadOnlyDictionary<DateOnly, HealthDay> days) =>
        Build(Specs.Where(s => s.Module is null), from, to, days);

    private static List<ChartSeries> Build(IEnumerable<Spec> specs, DateOnly from, DateOnly to,
        IReadOnlyDictionary<DateOnly, HealthDay> days)
    {
        var count = to.DayNumber - from.DayNumber + 1;
        if (count <= 0 || days.Count == 0)
        {
            return [];
        }

        var dates = Enumerable.Range(0, count).Select(from.AddDays).ToList();
        return
        [
            .. specs
                .Select(spec => new ChartSeries(spec.Module, $"Health.{spec.LabelKey}", spec.LabelKey,
                    spec.Kind, spec.Unit, spec.Axis, from,
                    [.. dates.Select(d => days.TryGetValue(d, out var day) ? spec.Value(day) : null)])
                {
                    FromHealth = true,
                    SleepStages = spec.Kinds.Contains(HealthDataKind.SleepSession)
                        ? [.. dates.Select(d => days.TryGetValue(d, out var day) && day.Sleep is { HasStages: true } sleep
                            ? sleep.Stages
                            : null)]
                        : null,
                })
                .Where(s => s.Stats is not null),
        ];
    }
}
