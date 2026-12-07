using Neapnote.Core.Health;

namespace Neapnote.Core.Tests.Health;

/// <summary>Valid samples for tests; one per shape plus helpers.</summary>
internal static class HealthSamples
{
    public const string Garmin = "com.garmin.android.apps.connectmobile";
    public const string Other = "com.example.tracker";

    public static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    public static HealthSample Value(HealthDataKind kind, double value, DateTimeOffset start, TimeSpan? length = null,
        string origin = Garmin, string? id = null, DateOnly? day = null) =>
        new(id ?? Guid.NewGuid().ToString("D"), kind, origin, day ?? DateOnly.FromDateTime(start.UtcDateTime),
            start, start + (length ?? TimeSpan.FromMinutes(15)), new HealthPayload { Value = value });

    public static HealthSample Series(HealthDataKind kind, DateTimeOffset start, string origin = Garmin,
        DateOnly? day = null, params double[] values) =>
        new(Guid.NewGuid().ToString("D"), kind, origin, day ?? DateOnly.FromDateTime(start.UtcDateTime), start,
            start + TimeSpan.FromMinutes(values.Length),
            new HealthPayload
            {
                Points = values.Select((v, i) => new HealthPoint(start + TimeSpan.FromMinutes(i), v)).ToList(),
            });

    public static HealthSample Sleep(DateTimeOffset start, DateTimeOffset end, string origin = Garmin,
        DateOnly? day = null, params (int FromMinute, int ToMinute, SleepStageKind Kind)[] stages) =>
        new(Guid.NewGuid().ToString("D"), HealthDataKind.SleepSession, origin,
            day ?? DateOnly.FromDateTime(end.UtcDateTime), start, end,
            new HealthPayload
            {
                Stages = stages
                    .Select(s => new SleepStage(start.AddMinutes(s.FromMinute), start.AddMinutes(s.ToMinute), s.Kind))
                    .ToList(),
            });

    public static HealthSample Exercise(DateTimeOffset start, TimeSpan length, string origin = Garmin,
        DateOnly? day = null, int type = 79) =>
        new(Guid.NewGuid().ToString("D"), HealthDataKind.ExerciseSession, origin,
            day ?? DateOnly.FromDateTime(start.UtcDateTime), start, start + length,
            new HealthPayload { ExerciseType = type });
}
