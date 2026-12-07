using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neapnote.Core.Health;

/// <summary>
/// Versioned JSON of a <see cref="HealthDay"/> (<c>health_days</c>). The day itself lives in the plain
/// column and the associated data, not in the JSON. Newer versions are rejected; the store then computes the day again.
/// </summary>
public static class HealthDaySerializer
{
    public const int CurrentVersion = 1;

    public static byte[] Serialize(HealthDay day) =>
        JsonSerializer.SerializeToUtf8Bytes(StoredHealthDay.From(day), HealthDayJsonContext.Default.StoredHealthDay);

    /// <exception cref="HealthPayloadFormatException">Unreadable or of an unsupported version.</exception>
    public static HealthDay Deserialize(DateOnly day, ReadOnlySpan<byte> utf8Json)
    {
        StoredHealthDay? stored;
        try
        {
            stored = JsonSerializer.Deserialize(utf8Json, HealthDayJsonContext.Default.StoredHealthDay);
        }
        catch (JsonException)
        {
            // The inner exception is deliberately dropped: its message may quote parts of the values.
            throw new HealthPayloadFormatException("A health day could not be read.");
        }

        if (stored is null)
        {
            throw new HealthPayloadFormatException("A health day could not be read.");
        }

        if (stored.V is < 1 or > CurrentVersion)
        {
            throw new HealthPayloadFormatException($"Health day version {stored.V} is not supported.");
        }

        return stored.ToDay(day);
    }
}

internal sealed record StoredHealthValue(double Value, string Origin)
{
    public static StoredHealthValue? From(HealthValue? value) => value is null ? null : new(value.Value, value.Origin);

    public static HealthValue? To(StoredHealthValue? value) => value is null ? null : new(value.Value, value.Origin);
}

/// <summary>Durations in ticks, so a round trip is exact.</summary>
internal sealed record StoredSleep(
    long AsleepTicks,
    long InBedTicks,
    Dictionary<SleepStageKind, long>? Stages,
    DateTimeOffset Start,
    DateTimeOffset End,
    string Origin);

internal sealed record StoredHealthDay(
    int V,
    StoredSleep? Sleep = null,
    StoredHealthValue? Steps = null,
    StoredHealthValue? WheelchairPushes = null,
    StoredHealthValue? ActiveMinutes = null,
    StoredHealthValue? Distance = null,
    StoredHealthValue? ElevationGained = null,
    StoredHealthValue? FloorsClimbed = null,
    StoredHealthValue? ActiveCalories = null,
    StoredHealthValue? NutritionCalories = null,
    StoredHealthValue? Hydration = null,
    StoredHealthValue? RestingHeartRate = null,
    StoredHealthValue? HrvMean = null,
    StoredHealthValue? MaxHeartRate = null)
{
    public static StoredHealthDay From(HealthDay day) => new(
        HealthDaySerializer.CurrentVersion,
        day.Sleep is { } sleep
            ? new StoredSleep(sleep.Asleep.Ticks, sleep.InBed.Ticks,
                sleep.HasStages ? sleep.Stages.ToDictionary(p => p.Key, p => p.Value.Ticks) : null,
                sleep.StartUtc, sleep.EndUtc, sleep.Origin)
            : null,
        StoredHealthValue.From(day.Steps),
        StoredHealthValue.From(day.WheelchairPushes),
        StoredHealthValue.From(day.ActiveMinutes),
        StoredHealthValue.From(day.Distance),
        StoredHealthValue.From(day.ElevationGained),
        StoredHealthValue.From(day.FloorsClimbed),
        StoredHealthValue.From(day.ActiveCalories),
        StoredHealthValue.From(day.NutritionCalories),
        StoredHealthValue.From(day.Hydration),
        StoredHealthValue.From(day.RestingHeartRate),
        StoredHealthValue.From(day.HrvMean),
        StoredHealthValue.From(day.MaxHeartRate));

    public HealthDay ToDay(DateOnly day) => new(day)
    {
        Sleep = Sleep is { } sleep
            ? new SleepSummary(TimeSpan.FromTicks(sleep.AsleepTicks), TimeSpan.FromTicks(sleep.InBedTicks),
                (sleep.Stages ?? []).ToDictionary(p => p.Key, p => TimeSpan.FromTicks(p.Value)),
                sleep.Start.ToUniversalTime(), sleep.End.ToUniversalTime(), sleep.Origin)
            : null,
        Steps = StoredHealthValue.To(Steps),
        WheelchairPushes = StoredHealthValue.To(WheelchairPushes),
        ActiveMinutes = StoredHealthValue.To(ActiveMinutes),
        Distance = StoredHealthValue.To(Distance),
        ElevationGained = StoredHealthValue.To(ElevationGained),
        FloorsClimbed = StoredHealthValue.To(FloorsClimbed),
        ActiveCalories = StoredHealthValue.To(ActiveCalories),
        NutritionCalories = StoredHealthValue.To(NutritionCalories),
        Hydration = StoredHealthValue.To(Hydration),
        RestingHeartRate = StoredHealthValue.To(RestingHeartRate),
        HrvMean = StoredHealthValue.To(HrvMean),
        MaxHeartRate = StoredHealthValue.To(MaxHeartRate),
    };
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(StoredHealthDay))]
internal sealed partial class HealthDayJsonContext : JsonSerializerContext;
