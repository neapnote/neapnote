namespace Neapnote.Core.Health;

/// <summary>
/// Checks a sample before it is stored or taken from a backup. The result names only rule violations, never values.
/// </summary>
public static class HealthSampleRules
{
    public const int MaxIdLength = 128;
    public const int MaxOriginLength = 255;
    public const int MaxPoints = 100_000;
    public const int MaxStages = 2_000;

    /// <summary>A record longer than this is rejected; Health Connect sessions are far shorter.</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromDays(7);

    /// <summary>Upper bound for any value; generous, it only keeps nonsense out.</summary>
    public const double MaxValue = 10_000_000;

    private const int MaxOffsetSeconds = 18 * 3600;

    public static bool IsValidOffset(int seconds) => Math.Abs(seconds) <= MaxOffsetSeconds && seconds % 60 == 0;

    /// <summary>The names of the violated rules; empty when the sample is valid.</summary>
    public static IReadOnlyList<string> Violations(HealthSample sample)
    {
        var violations = new List<string>();
        // '|' separates the parts of the associated data.
        if (string.IsNullOrWhiteSpace(sample.Id) || sample.Id.Length > MaxIdLength || sample.Id.Contains('|'))
        {
            violations.Add("id");
        }

        if (string.IsNullOrWhiteSpace(sample.Origin) || sample.Origin.Length > MaxOriginLength
            || sample.Origin.Contains('|'))
        {
            violations.Add("origin");
        }

        if (!Enum.IsDefined(sample.Kind))
        {
            violations.Add("kind");
            return violations;
        }

        if (sample.StartUtc.Offset != TimeSpan.Zero || sample.EndUtc.Offset != TimeSpan.Zero
            || sample.EndUtc < sample.StartUtc || sample.EndUtc - sample.StartUtc > MaxDuration)
        {
            violations.Add("time");
        }

        var payload = sample.Payload;
        if (payload.StartOffsetSeconds is { } so && !IsValidOffset(so)
            || payload.EndOffsetSeconds is { } eo && !IsValidOffset(eo))
        {
            violations.Add("offset");
        }

        var shape = sample.Kind.ShapeOf();
        var valueOk = shape == HealthShape.Value ? payload.Value is { } v && IsValidValue(v) : payload.Value is null;
        var pointsOk = shape == HealthShape.Series
            ? payload.Points is { Count: <= MaxPoints } points && points.All(p => IsValidValue(p.Value)
                && p.TimeUtc.Offset == TimeSpan.Zero && p.TimeUtc >= sample.StartUtc && p.TimeUtc <= sample.EndUtc)
            : payload.Points is null;
        var stagesOk = shape == HealthShape.Sleep
            ? payload.Stages is null or { Count: <= MaxStages } && (payload.Stages ?? []).All(s => Enum.IsDefined(s.Kind)
                && s.StartUtc.Offset == TimeSpan.Zero && s.EndUtc.Offset == TimeSpan.Zero
                && s.StartUtc <= s.EndUtc && s.StartUtc >= sample.StartUtc && s.EndUtc <= sample.EndUtc)
            : payload.Stages is null;
        var exerciseOk = shape == HealthShape.Exercise ? payload.ExerciseType is >= 0 : payload.ExerciseType is null;
        if (!(valueOk && pointsOk && stagesOk && exerciseOk))
        {
            violations.Add("payload");
        }

        return violations;
    }

    private static bool IsValidValue(double value) => double.IsFinite(value) && value is >= 0 and <= MaxValue;
}
