using System.Text;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Health;

public class HealthKindsTests
{
    [Fact]
    public void Keys_are_fixed()
    {
        // Persisted in health_samples.kind and in backups: this list may only grow.
        Assert.Equal(
            [
                "sleepSession", "steps", "exerciseSession", "distance", "elevationGained", "floorsClimbed",
                "activeCaloriesBurned", "wheelchairPushes", "heartRate", "restingHeartRate",
                "heartRateVariabilityRmssd", "nutrition", "hydration",
            ],
            HealthKinds.All.Select(k => k.ToKey()));
    }

    [Fact]
    public void Every_key_parses_back()
    {
        foreach (var kind in HealthKinds.All)
        {
            Assert.True(HealthKinds.TryParse(kind.ToKey(), out var parsed));
            Assert.Equal(kind, parsed);
        }

        Assert.False(HealthKinds.TryParse("SleepSession", out _));
        Assert.False(HealthKinds.TryParse(null, out _));
    }

    [Fact]
    public void Wanted_follows_enabled_modules_and_the_heart_switch()
    {
        var wanted = HealthKinds.Wanted([ModuleId.Sleep, ModuleId.Energy], heartEnabled: false);
        Assert.Equal([HealthDataKind.SleepSession], wanted);

        var withHeart = HealthKinds.Wanted([ModuleId.Hydration], heartEnabled: true);
        Assert.Equal(
            new HashSet<HealthDataKind>
            {
                HealthDataKind.Hydration, HealthDataKind.HeartRate, HealthDataKind.RestingHeartRate,
                HealthDataKind.HeartRateVariabilityRmssd,
            },
            withHeart);

        var movement = HealthKinds.Wanted([ModuleId.Movement], heartEnabled: false);
        Assert.Contains(HealthDataKind.Steps, movement);
        Assert.Contains(HealthDataKind.WheelchairPushes, movement);
        Assert.DoesNotContain(HealthDataKind.HeartRate, movement);
        Assert.DoesNotContain(HealthDataKind.Nutrition, movement);
    }

    [Fact]
    public void Every_kind_has_a_group_and_a_shape()
    {
        foreach (var kind in HealthKinds.All)
        {
            Assert.True(Enum.IsDefined(kind.GroupOf()));
            Assert.True(Enum.IsDefined(kind.ShapeOf()));
        }
    }
}

public class HealthDaysTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Fact]
    public void Sleep_counts_for_the_day_it_ends()
    {
        var day = HealthDays.DayOf(HealthDataKind.SleepSession, Utc(2026, 11, 5, 22), Utc(2026, 11, 6, 5, 30),
            3600, 3600, Berlin);

        Assert.Equal(new DateOnly(2026, 11, 6), day);
    }

    [Fact]
    public void Other_kinds_count_for_the_day_they_start()
    {
        // 23:30 local on the 5th, ends after midnight.
        var day = HealthDays.DayOf(HealthDataKind.ExerciseSession, Utc(2026, 11, 5, 22, 30), Utc(2026, 11, 5, 23, 30),
            3600, 3600, Berlin);

        Assert.Equal(new DateOnly(2026, 11, 5), day);
    }

    [Fact]
    public void The_written_offset_wins_over_the_device_zone()
    {
        // 23:30 UTC is the next day in Berlin, but the source wrote UTC-5 (travelling).
        var day = HealthDays.DayOf(HealthDataKind.Steps, Utc(2026, 11, 5, 23, 30), Utc(2026, 11, 5, 23, 45),
            -5 * 3600, -5 * 3600, Berlin);

        Assert.Equal(new DateOnly(2026, 11, 5), day);
    }

    [Fact]
    public void Without_an_offset_the_device_zone_is_used()
    {
        var day = HealthDays.DayOf(HealthDataKind.Steps, Utc(2026, 11, 5, 23, 30), Utc(2026, 11, 5, 23, 45),
            null, null, Berlin);

        Assert.Equal(new DateOnly(2026, 11, 6), day);
    }

    [Fact]
    public void An_invalid_offset_falls_back_to_the_device_zone()
    {
        var day = HealthDays.DayOf(HealthDataKind.Steps, Utc(2026, 11, 5, 23, 30), Utc(2026, 11, 5, 23, 45),
            30 * 3600, null, Berlin);

        Assert.Equal(new DateOnly(2026, 11, 6), day);
    }
}

public class HealthSampleRulesTests
{
    [Fact]
    public void Valid_samples_pass()
    {
        var start = Utc(2026, 11, 5, 8);
        Assert.Empty(HealthSampleRules.Violations(Value(HealthDataKind.Steps, 120, start)));
        Assert.Empty(HealthSampleRules.Violations(Series(HealthDataKind.HeartRate, start, values: [60, 72, 80])));
        Assert.Empty(HealthSampleRules.Violations(Sleep(start, start.AddHours(7), stages: [(0, 60, SleepStageKind.Light)])));
        Assert.Empty(HealthSampleRules.Violations(Sleep(start, start.AddHours(7))));
        Assert.Empty(HealthSampleRules.Violations(Exercise(start, TimeSpan.FromMinutes(30))));
    }

    [Fact]
    public void Wrong_shape_is_rejected()
    {
        var start = Utc(2026, 11, 5, 8);
        var steps = Value(HealthDataKind.Steps, 120, start);

        Assert.Contains("payload", HealthSampleRules.Violations(steps with { Payload = new HealthPayload() }));
        Assert.Contains("payload", HealthSampleRules.Violations(steps with { Kind = HealthDataKind.HeartRate }));
        Assert.Contains("payload", HealthSampleRules.Violations(steps with
        {
            Payload = steps.Payload with { ExerciseType = 3 },
        }));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1)]
    [InlineData(20_000_000)]
    public void Nonsense_values_are_rejected(double value)
    {
        Assert.Contains("payload",
            HealthSampleRules.Violations(Value(HealthDataKind.Steps, value, Utc(2026, 11, 5, 8))));
    }

    [Fact]
    public void Times_must_be_utc_ordered_and_short_enough()
    {
        var sample = Value(HealthDataKind.Steps, 10, Utc(2026, 11, 5, 8));

        Assert.Contains("time", HealthSampleRules.Violations(sample with { EndUtc = sample.StartUtc.AddMinutes(-1) }));
        Assert.Contains("time", HealthSampleRules.Violations(sample with { EndUtc = sample.StartUtc.AddDays(8) }));
        Assert.Contains("time", HealthSampleRules.Violations(sample with
        {
            StartUtc = sample.StartUtc.ToOffset(TimeSpan.FromHours(1)),
        }));
    }

    [Fact]
    public void Stages_and_points_stay_inside_the_record()
    {
        var start = Utc(2026, 11, 5, 22);
        var sleep = Sleep(start, start.AddHours(2), stages: [(0, 180, SleepStageKind.Deep)]);
        Assert.Contains("payload", HealthSampleRules.Violations(sleep));

        var hr = Series(HealthDataKind.HeartRate, start, values: [60]);
        var outside = hr with { Payload = new HealthPayload { Points = [new HealthPoint(start.AddHours(-1), 60)] } };
        Assert.Contains("payload", HealthSampleRules.Violations(outside));
    }

    [Fact]
    public void Id_and_origin_are_required()
    {
        var sample = Value(HealthDataKind.Steps, 10, Utc(2026, 11, 5, 8));

        Assert.Contains("id", HealthSampleRules.Violations(sample with { Id = " " }));
        Assert.Contains("id", HealthSampleRules.Violations(sample with { Id = new string('a', 129) }));
        Assert.Contains("id", HealthSampleRules.Violations(sample with { Id = "a|b" }));
        Assert.Contains("origin", HealthSampleRules.Violations(sample with { Origin = "" }));
        Assert.Contains("origin", HealthSampleRules.Violations(sample with { Origin = "a|b" }));
    }

    [Fact]
    public void Offsets_must_be_whole_minutes_within_18_hours()
    {
        var sample = Value(HealthDataKind.Steps, 10, Utc(2026, 11, 5, 8));

        Assert.Contains("offset", HealthSampleRules.Violations(sample with
        {
            Payload = sample.Payload with { StartOffsetSeconds = 30 },
        }));
        Assert.Contains("offset", HealthSampleRules.Violations(sample with
        {
            Payload = sample.Payload with { EndOffsetSeconds = 19 * 3600 },
        }));
        Assert.Empty(HealthSampleRules.Violations(sample with
        {
            Payload = sample.Payload with { StartOffsetSeconds = 5 * 3600 + 30 * 60, EndOffsetSeconds = -3600 },
        }));
    }
}

public class HealthPayloadSerializerTests
{
    [Fact]
    public void Payloads_round_trip()
    {
        var start = Utc(2026, 11, 5, 22);
        HealthPayload[] payloads =
        [
            new() { Value = 3619, StartOffsetSeconds = 3600, EndOffsetSeconds = 3600 },
            new() { Points = [new HealthPoint(start, 61.5), new HealthPoint(start.AddMinutes(2), 64)] },
            new() { Stages = [new SleepStage(start, start.AddHours(1), SleepStageKind.Rem)] },
            new() { Stages = [] },
            new() { ExerciseType = 79 },
        ];

        foreach (var payload in payloads)
        {
            Assert.Equal(payload, HealthPayloadSerializer.Deserialize(HealthPayloadSerializer.Serialize(payload)));
        }
    }

    [Fact]
    public void The_version_is_part_of_the_json_and_missing_values_are_left_out()
    {
        var json = Encoding.UTF8.GetString(HealthPayloadSerializer.Serialize(new HealthPayload { Value = 5 }));

        Assert.Equal("""{"v":1,"value":5}""", json);
    }

    [Fact]
    public void Stages_are_stored_by_name()
    {
        var start = Utc(2026, 11, 5, 22);
        var json = Encoding.UTF8.GetString(HealthPayloadSerializer.Serialize(new HealthPayload
        {
            Stages = [new SleepStage(start, start.AddHours(1), SleepStageKind.AwakeInBed)],
        }));

        Assert.Contains("\"kind\":\"AwakeInBed\"", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"v":2,"value":5}""")]
    [InlineData("""{"v":0,"value":5}""")]
    [InlineData("""{"value":5}""")]
    [InlineData("""not json SENTINEL""")]
    [InlineData("""null""")]
    public void Unreadable_or_newer_payloads_are_rejected_without_content(string json)
    {
        var ex = Assert.Throws<HealthPayloadFormatException>(
            () => HealthPayloadSerializer.Deserialize(Encoding.UTF8.GetBytes(json)));

        Assert.DoesNotContain("SENTINEL", ex.Message, StringComparison.Ordinal);
        Assert.Null(ex.InnerException);
    }

    [Fact]
    public void Unknown_properties_are_ignored()
    {
        var payload = HealthPayloadSerializer.Deserialize("""{"v":1,"value":5,"future":true}"""u8);

        Assert.Equal(5, payload.Value);
    }
}
