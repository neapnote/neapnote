namespace Neapnote.Core.Health;

/// <summary>
/// One Health Connect record as stored in <c>health_samples</c>.
/// </summary>
/// <param name="Id">The record ID from Health Connect; deletions in the changes log refer to it.</param>
/// <param name="Origin">Package name of the app that wrote the record (Health Connect <c>DataOrigin</c>).</param>
/// <param name="Day">The local day the record counts for (<see cref="HealthDays.DayOf"/>).</param>
public sealed record HealthSample(
    string Id,
    HealthDataKind Kind,
    string Origin,
    DateOnly Day,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    HealthPayload Payload);

/// <summary>
/// The encrypted part of a sample. Which members are set depends on <see cref="HealthKinds.ShapeOf"/>; see
/// <see cref="HealthSampleRules"/>. Units: metres, kcal, litres, bpm, ms.
/// </summary>
public sealed record HealthPayload
{
    /// <summary>The record's number for <see cref="HealthShape.Value"/> kinds.</summary>
    public double? Value { get; init; }

    /// <summary>Measurements for <see cref="HealthShape.Series"/> kinds.</summary>
    public IReadOnlyList<HealthPoint>? Points { get; init; }

    /// <summary>Sleep stages; may be empty when the source writes only the session.</summary>
    public IReadOnlyList<SleepStage>? Stages { get; init; }

    /// <summary>Health Connect exercise type constant (<c>ExerciseSessionType</c>).</summary>
    public int? ExerciseType { get; init; }

    /// <summary>Zone offset at the start as written by the source, in seconds; <c>null</c> when unknown.</summary>
    public int? StartOffsetSeconds { get; init; }

    /// <summary>Zone offset at the end as written by the source, in seconds; <c>null</c> when unknown.</summary>
    public int? EndOffsetSeconds { get; init; }

    public bool Equals(HealthPayload? other) =>
        other is not null
        && Value.Equals(other.Value)
        && SequenceEqual(Points, other.Points)
        && SequenceEqual(Stages, other.Stages)
        && ExerciseType == other.ExerciseType
        && StartOffsetSeconds == other.StartOffsetSeconds
        && EndOffsetSeconds == other.EndOffsetSeconds;

    public override int GetHashCode() =>
        HashCode.Combine(Value, Points?.Count, Stages?.Count, ExerciseType, StartOffsetSeconds, EndOffsetSeconds);

    private static bool SequenceEqual<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b) =>
        a is null ? b is null : b is not null && a.SequenceEqual(b);
}

public sealed record HealthPoint(DateTimeOffset TimeUtc, double Value);

public sealed record SleepStage(DateTimeOffset StartUtc, DateTimeOffset EndUtc, SleepStageKind Kind);

/// <summary>Sleep stages as Health Connect defines them. Stored by name; names never change.</summary>
public enum SleepStageKind
{
    Unknown,
    Awake,
    Sleeping,
    OutOfBed,
    Light,
    Deep,
    Rem,
    AwakeInBed,
}
