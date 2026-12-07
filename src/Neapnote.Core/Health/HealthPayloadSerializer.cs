using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neapnote.Core.Health;

/// <summary>
/// Versioned JSON of <see cref="HealthPayload"/>. <c>health_samples</c> has no version column, so the version is the
/// property <c>v</c> inside the encrypted JSON. Newer versions are rejected.
/// </summary>
public static class HealthPayloadSerializer
{
    public const int CurrentVersion = 1;

    public static byte[] Serialize(HealthPayload payload) =>
        JsonSerializer.SerializeToUtf8Bytes(StoredHealthPayload.From(payload),
            HealthJsonContext.Default.StoredHealthPayload);

    /// <exception cref="HealthPayloadFormatException">Unreadable or of an unsupported version.</exception>
    public static HealthPayload Deserialize(ReadOnlySpan<byte> utf8Json)
    {
        StoredHealthPayload? stored;
        try
        {
            stored = JsonSerializer.Deserialize(utf8Json, HealthJsonContext.Default.StoredHealthPayload);
        }
        catch (JsonException)
        {
            // The inner exception is deliberately dropped: its message may quote parts of the payload.
            throw new HealthPayloadFormatException("A health payload could not be read.");
        }

        if (stored is null)
        {
            throw new HealthPayloadFormatException("A health payload could not be read.");
        }

        if (stored.V is < 1 or > CurrentVersion)
        {
            throw new HealthPayloadFormatException($"Health payload version {stored.V} is not supported.");
        }

        return stored.ToPayload();
    }
}

/// <summary>A stored health payload could not be read. The message never contains payload content.</summary>
public sealed class HealthPayloadFormatException(string message) : Exception(message);

/// <summary>
/// The stored JSON of a <see cref="HealthPayload"/> (version <c>v</c>). Public because backups carry it as stored;
/// its JSON shape must not change without a new payload version.
/// </summary>
public sealed record StoredHealthPayload(
    int V,
    double? Value = null,
    List<StoredPoint>? Points = null,
    List<StoredStage>? Stages = null,
    int? ExerciseType = null,
    int? StartOffset = null,
    int? EndOffset = null)
{
    public static StoredHealthPayload From(HealthPayload payload) => new(
        HealthPayloadSerializer.CurrentVersion,
        payload.Value,
        payload.Points?.Select(p => new StoredPoint(p.TimeUtc, p.Value)).ToList(),
        payload.Stages?.Select(s => new StoredStage(s.StartUtc, s.EndUtc, s.Kind)).ToList(),
        payload.ExerciseType,
        payload.StartOffsetSeconds,
        payload.EndOffsetSeconds);

    public HealthPayload ToPayload() => new()
    {
        Value = Value,
        Points = Points?.Select(p => new HealthPoint(p.T.ToUniversalTime(), p.Value)).ToList(),
        Stages = Stages?.Select(s => new SleepStage(s.Start.ToUniversalTime(), s.End.ToUniversalTime(), s.Kind)).ToList(),
        ExerciseType = ExerciseType,
        StartOffsetSeconds = StartOffset,
        EndOffsetSeconds = EndOffset,
    };
}

public sealed record StoredPoint(DateTimeOffset T, double Value);

public sealed record StoredStage(DateTimeOffset Start, DateTimeOffset End, SleepStageKind Kind);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(StoredHealthPayload))]
internal sealed partial class HealthJsonContext : JsonSerializerContext;
