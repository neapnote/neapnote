namespace Neapnote.Core.Health;

/// <summary>
/// Which field of a <see cref="HealthDay"/> each kind feeds: exactly one each way (test
/// <c>Every_kind_feeds_exactly_one_field_and_every_field_one_kind</c>). Lets the day store compute the fields of the
/// kinds that have raw values and leave the others frozen.
/// </summary>
public static class HealthDayFields
{
    /// <summary><paramref name="target"/> with the field of <paramref name="kind"/> taken from <paramref name="source"/>.</summary>
    public static HealthDay WithFieldOf(this HealthDay target, HealthDay source, HealthDataKind kind) => kind switch
    {
        HealthDataKind.SleepSession => target with { Sleep = source.Sleep },
        HealthDataKind.Steps => target with { Steps = source.Steps },
        HealthDataKind.WheelchairPushes => target with { WheelchairPushes = source.WheelchairPushes },
        HealthDataKind.ExerciseSession => target with { ActiveMinutes = source.ActiveMinutes },
        HealthDataKind.Distance => target with { Distance = source.Distance },
        HealthDataKind.ElevationGained => target with { ElevationGained = source.ElevationGained },
        HealthDataKind.FloorsClimbed => target with { FloorsClimbed = source.FloorsClimbed },
        HealthDataKind.ActiveCaloriesBurned => target with { ActiveCalories = source.ActiveCalories },
        HealthDataKind.Nutrition => target with { NutritionCalories = source.NutritionCalories },
        HealthDataKind.Hydration => target with { Hydration = source.Hydration },
        HealthDataKind.RestingHeartRate => target with { RestingHeartRate = source.RestingHeartRate },
        HealthDataKind.HeartRateVariabilityRmssd => target with { HrvMean = source.HrvMean },
        HealthDataKind.HeartRate => target with { MaxHeartRate = source.MaxHeartRate },
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Whether <paramref name="day"/> has a value in the field of <paramref name="kind"/>.</summary>
    public static bool HasField(this HealthDay day, HealthDataKind kind) =>
        !new HealthDay(day.Day).WithFieldOf(day, kind).IsEmpty;

    /// <summary>
    /// The days whose field of a kind a raw value of that kind on <paramref name="day"/> feeds: the day itself, and for
    /// a training also the next day (active minutes are split at midnight; the aggregator reads one day back).
    /// </summary>
    public static IEnumerable<(DateOnly Day, HealthDataKind Kind)> Reach(DateOnly day, HealthDataKind kind)
    {
        yield return (day, kind);
        if (kind == HealthDataKind.ExerciseSession)
        {
            yield return (day.AddDays(1), kind);
        }
    }
}
