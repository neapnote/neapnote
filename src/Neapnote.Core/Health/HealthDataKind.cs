using System.Diagnostics.CodeAnalysis;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Health;

/// <summary>
/// The Health Connect record types the app reads. The enum name is free to change; the persisted
/// form is <see cref="HealthKinds.ToKey"/> (<c>health_samples.kind</c>, backups) and never changes.
/// </summary>
public enum HealthDataKind
{
    SleepSession,
    Steps,
    ExerciseSession,
    Distance,
    ElevationGained,
    FloorsClimbed,
    ActiveCaloriesBurned,
    WheelchairPushes,
    HeartRate,
    RestingHeartRate,
    HeartRateVariabilityRmssd,
    Nutrition,
    Hydration,
}

/// <summary>Which part of the app a kind belongs to; it decides when the app asks for the kind's permission.</summary>
public enum HealthGroup
{
    Sleep,
    Movement,
    /// <summary>Not a module: read while the switch "read heart values" is on (<c>app.health</c>).</summary>
    Heart,
    Nutrition,
    Hydration,
}

/// <summary>What a kind's payload carries.</summary>
public enum HealthShape
{
    /// <summary>One number for the record (a count or sum over the interval, or a single measurement).</summary>
    Value,
    /// <summary>Measurements at points in time (<see cref="HealthPayload.Points"/>).</summary>
    Series,
    /// <summary>A sleep session with optional stages.</summary>
    Sleep,
    /// <summary>A training session with its type.</summary>
    Exercise,
}

public static class HealthKinds
{
    public static IReadOnlyList<HealthDataKind> All { get; } = Enum.GetValues<HealthDataKind>();

    /// <summary>The stable key stored in <c>health_samples.kind</c>.</summary>
    public static string ToKey(this HealthDataKind kind) => kind switch
    {
        HealthDataKind.SleepSession => "sleepSession",
        HealthDataKind.Steps => "steps",
        HealthDataKind.ExerciseSession => "exerciseSession",
        HealthDataKind.Distance => "distance",
        HealthDataKind.ElevationGained => "elevationGained",
        HealthDataKind.FloorsClimbed => "floorsClimbed",
        HealthDataKind.ActiveCaloriesBurned => "activeCaloriesBurned",
        HealthDataKind.WheelchairPushes => "wheelchairPushes",
        HealthDataKind.HeartRate => "heartRate",
        HealthDataKind.RestingHeartRate => "restingHeartRate",
        HealthDataKind.HeartRateVariabilityRmssd => "heartRateVariabilityRmssd",
        HealthDataKind.Nutrition => "nutrition",
        HealthDataKind.Hydration => "hydration",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static bool TryParse(string? key, [NotNullWhen(true)] out HealthDataKind? kind)
    {
        foreach (var candidate in All)
        {
            if (string.Equals(candidate.ToKey(), key, StringComparison.Ordinal))
            {
                kind = candidate;
                return true;
            }
        }

        kind = null;
        return false;
    }

    public static HealthGroup GroupOf(this HealthDataKind kind) => kind switch
    {
        HealthDataKind.SleepSession => HealthGroup.Sleep,
        HealthDataKind.HeartRate or HealthDataKind.RestingHeartRate or HealthDataKind.HeartRateVariabilityRmssd
            => HealthGroup.Heart,
        HealthDataKind.Nutrition => HealthGroup.Nutrition,
        HealthDataKind.Hydration => HealthGroup.Hydration,
        _ => HealthGroup.Movement,
    };

    public static HealthShape ShapeOf(this HealthDataKind kind) => kind switch
    {
        HealthDataKind.SleepSession => HealthShape.Sleep,
        HealthDataKind.ExerciseSession => HealthShape.Exercise,
        HealthDataKind.HeartRate => HealthShape.Series,
        _ => HealthShape.Value,
    };

    /// <summary>The module a group belongs to; <c>null</c> for <see cref="HealthGroup.Heart"/>, which has none.</summary>
    public static ModuleId? ModuleOf(this HealthGroup group) => group switch
    {
        HealthGroup.Sleep => ModuleId.Sleep,
        HealthGroup.Movement => ModuleId.Movement,
        HealthGroup.Nutrition => ModuleId.Nutrition,
        HealthGroup.Hydration => ModuleId.Hydration,
        _ => null,
    };

    /// <summary>
    /// The kinds the app may read: those of enabled modules, plus the heart kinds while
    /// <paramref name="heartEnabled"/>.
    /// </summary>
    public static IReadOnlySet<HealthDataKind> Wanted(IEnumerable<ModuleId> enabledModules, bool heartEnabled)
    {
        var modules = enabledModules.ToHashSet();
        return All
            .Where(kind => kind.GroupOf() is var group
                && (group.ModuleOf() is { } module ? modules.Contains(module) : heartEnabled))
            .ToHashSet();
    }
}
