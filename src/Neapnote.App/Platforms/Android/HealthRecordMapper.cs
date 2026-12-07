using System.Runtime.Versioning;
using Android.Health.Connect.DataTypes;
using Neapnote.Core.Health;
using HealthRecord = Android.Health.Connect.DataTypes.Record;
using JavaInstant = Java.Time.Instant;

namespace Neapnote.App;

/// <summary>
/// Turns platform records into <see cref="HealthSample"/>s. Free text (titles, notes, meal
/// names) is never read. Every Java object is disposed as soon as it is read: thousands of live peers (heart rate every
/// two minutes) kept the garbage collector busy and made the app sluggish on the test device.
/// </summary>
[SupportedOSPlatform("android34.0")]
internal static class HealthRecordMapper
{
    /// <summary>Maps and disposes every record; records of another type than <paramref name="only"/> are skipped.</summary>
    public static List<HealthSample> ToSamples(HealthDataKind kind, System.Collections.IEnumerable records,
        Java.Lang.Class? only = null)
    {
        var samples = new List<HealthSample>();
        foreach (var record in records.OfType<HealthRecord>())
        {
            using (record)
            {
                if ((only is null || only.IsInstance(record)) && ToSample(kind, record) is { } sample)
                {
                    samples.Add(sample);
                }
            }
        }

        return samples;
    }

    /// <summary>Returns <c>null</c> for a record of another type or without the required value.</summary>
    private static HealthSample? ToSample(HealthDataKind kind, HealthRecord record)
    {
        string? id, origin;
        using (var metadata = record.Metadata)
        using (var dataOrigin = metadata.DataOrigin)
        {
            (id, origin) = (metadata.Id, dataOrigin.PackageName);
        }

        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(origin))
        {
            return null;
        }

        DateTimeOffset start, end;
        int? startOffset, endOffset;
        switch (record)
        {
            case IntervalRecord interval:
                (start, end) = (ToUtc(interval.StartTime), ToUtc(interval.EndTime));
                (startOffset, endOffset) = (Offset(interval.StartZoneOffset), Offset(interval.EndZoneOffset));
                break;
            case InstantRecord instant:
                start = end = ToUtc(instant.Time);
                startOffset = endOffset = Offset(instant.ZoneOffset);
                break;
            default:
                return null;
        }

        HealthPayload? payload = (kind, record) switch
        {
            (HealthDataKind.SleepSession, SleepSessionRecord sleep) => new HealthPayload { Stages = Stages(sleep) },
            (HealthDataKind.Steps, StepsRecord steps) => Value(steps.Count),
            (HealthDataKind.ExerciseSession, ExerciseSessionRecord exercise) =>
                new HealthPayload { ExerciseType = (int)exercise.ExerciseType },
            (HealthDataKind.Distance, DistanceRecord distance) => Meters(distance.Distance),
            (HealthDataKind.ElevationGained, ElevationGainedRecord elevation) => Meters(elevation.Elevation),
            (HealthDataKind.FloorsClimbed, FloorsClimbedRecord floors) => Value(floors.Floors),
            (HealthDataKind.ActiveCaloriesBurned, ActiveCaloriesBurnedRecord calories) => Kilocalories(calories.Energy),
            (HealthDataKind.WheelchairPushes, WheelchairPushesRecord pushes) => Value(pushes.Count),
            (HealthDataKind.HeartRate, HeartRateRecord heartRate) => new HealthPayload { Points = Points(heartRate) },
            (HealthDataKind.RestingHeartRate, RestingHeartRateRecord resting) => Value(resting.BeatsPerMinute),
            (HealthDataKind.HeartRateVariabilityRmssd, HeartRateVariabilityRmssdRecord hrv) =>
                Value(hrv.HeartRateVariabilityMillis),
            (HealthDataKind.Nutrition, NutritionRecord nutrition) =>
                nutrition.Energy is { } energy ? Kilocalories(energy) : null,
            (HealthDataKind.Hydration, HydrationRecord hydration) => Liters(hydration.Volume),
            _ => null,
        };
        if (payload is null)
        {
            return null;
        }

        payload = payload with { StartOffsetSeconds = startOffset, EndOffsetSeconds = endOffset };
        var day = HealthDays.DayOf(kind, start, end, startOffset, endOffset, TimeZoneInfo.Local);
        return new HealthSample(id, kind, origin, day, start, end, payload);
    }

    private static HealthPayload Value(double value) => new() { Value = value };

    private static HealthPayload Meters(Android.Health.Connect.DataTypes.Units.Length length)
    {
        using (length)
        {
            return Value(length.InMeters);
        }
    }

    /// <summary>The platform Energy unit is the small calorie; the app stores kcal.</summary>
    private static HealthPayload Kilocalories(Android.Health.Connect.DataTypes.Units.Energy energy)
    {
        using (energy)
        {
            return Value(energy.InCalories / 1000);
        }
    }

    private static HealthPayload Liters(Android.Health.Connect.DataTypes.Units.Volume volume)
    {
        using (volume)
        {
            return Value(volume.InLiters);
        }
    }

    private static List<SleepStage> Stages(SleepSessionRecord sleep)
    {
        var stages = new List<SleepStage>();
        foreach (var stage in sleep.Stages)
        {
            using (stage)
            {
                stages.Add(new SleepStage(ToUtc(stage.StartTime), ToUtc(stage.EndTime), StageKind((int)stage.Type)));
            }
        }

        return stages;
    }

    private static List<HealthPoint> Points(HeartRateRecord heartRate)
    {
        var points = new List<HealthPoint>();
        foreach (var sample in heartRate.Samples)
        {
            using (sample)
            {
                points.Add(new HealthPoint(ToUtc(sample.Time), sample.BeatsPerMinute));
            }
        }

        return points;
    }

    private static DateTimeOffset ToUtc(JavaInstant instant)
    {
        using (instant)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(instant.ToEpochMilli());
        }
    }

    private static int? Offset(Java.Time.ZoneOffset? offset)
    {
        if (offset is null)
        {
            return null;
        }

        using (offset)
        {
            return offset.TotalSeconds;
        }
    }

    /// <summary>Health Connect stage constants (<c>SleepSessionRecord.StageType</c>).</summary>
    private static SleepStageKind StageKind(int type) => type switch
    {
        1 => SleepStageKind.Awake,
        2 => SleepStageKind.Sleeping,
        3 => SleepStageKind.OutOfBed,
        4 => SleepStageKind.Light,
        5 => SleepStageKind.Deep,
        6 => SleepStageKind.Rem,
        7 => SleepStageKind.AwakeInBed,
        _ => SleepStageKind.Unknown,
    };
}
