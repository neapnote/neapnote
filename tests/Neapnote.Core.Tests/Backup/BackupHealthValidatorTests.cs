using System.Text.Json.Nodes;
using Neapnote.Core.Backup;
using Neapnote.Core.Health;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Backup;

public class BackupHealthValidatorTests
{
    private static readonly DateTimeOffset Now = Utc(2026, 11, 2, 10);
    private static readonly DateOnly Day = new(2026, 11, 1);

    private static BackupContent Content(IReadOnlyList<BackupHealthSample>? samples = null,
        IReadOnlyList<BackupHealthDay>? days = null) =>
        BackupDocument.Create(Now, "1.0", [], [], includeWallpaper: false) with
        {
            HealthSamples = samples ?? [],
            HealthDays = days,
        };

    private static BackupFailure Fail(BackupContent content) =>
        Assert.Throws<BackupException>(() => BackupValidator.Validate(content)).Failure;

    private static BackupHealthSample Steps(double value = 120, string? id = null, DateTimeOffset? start = null) =>
        BackupDocument.ToBackupSample(Value(HealthDataKind.Steps, value, start ?? Utc(2026, 11, 1, 9), id: id));

    private static HealthDay StepsDay(DateOnly day, double steps) =>
        new(day) { Steps = new HealthValue(steps, Garmin), RestingHeartRate = new HealthValue(55, Garmin) };

    [Fact]
    public void Every_shape_passes_and_arrives_typed()
    {
        HealthSample[] samples =
        [
            Value(HealthDataKind.Steps, 120, Utc(2026, 11, 1, 9)),
            Series(HealthDataKind.HeartRate, Utc(2026, 11, 1, 10), Garmin, null, 61, 64, 70),
            Sleep(Utc(2026, 10, 31, 22), Utc(2026, 11, 1, 6), Garmin, null,
                (0, 60, SleepStageKind.Light), (60, 120, SleepStageKind.Deep), (120, 180, SleepStageKind.Rem)),
            Exercise(Utc(2026, 11, 1, 17), TimeSpan.FromMinutes(40)),
        ];

        var data = BackupValidator.Validate(Content([.. samples.Select(BackupDocument.ToBackupSample)]));

        Assert.Equal(samples, data.HealthSamples);
    }

    [Fact]
    public void Day_values_pass_and_arrive_typed()
    {
        var day = StepsDay(Day, 4200) with
        {
            Sleep = new SleepSummary(TimeSpan.FromHours(7), TimeSpan.FromHours(8),
                new Dictionary<SleepStageKind, TimeSpan> { [SleepStageKind.Deep] = TimeSpan.FromHours(1) },
                Utc(2026, 10, 31, 22), Utc(2026, 11, 1, 6), Garmin),
        };

        var data = BackupValidator.Validate(Content(days: [BackupDocument.ToBackupDay(day)]));

        var restored = Assert.Single(data.HealthDays);
        Assert.Equal(HealthDaySerializer.Serialize(day), HealthDaySerializer.Serialize(restored));
    }

    [Fact]
    public void A_document_survives_json_with_samples_and_days()
    {
        var content = Content([Steps()], [BackupDocument.ToBackupDay(StepsDay(Day.AddYears(-2), 800))]);

        var data = BackupValidator.Validate(BackupDocument.Deserialize(BackupDocument.Serialize(content)));

        Assert.Single(data.HealthSamples);
        Assert.Equal(Day.AddYears(-2), Assert.Single(data.HealthDays).Day);
    }

    [Fact]
    public void Files_from_before_phase_10_have_no_days()
    {
        var json = """{"formatVersion":1,"createdUtc":"2026-11-02T10:00:00+00:00","entries":[],"healthSamples":[]}"""u8;

        var data = BackupValidator.Validate(BackupDocument.Deserialize(json));

        Assert.Empty(data.HealthDays);
        Assert.False(data.HasHealth);
    }

    [Fact]
    public void Unknown_kind_comes_from_a_newer_app()
    {
        Assert.Equal(BackupFailure.UnsupportedVersion, Fail(Content([Steps() with { Kind = "bodyTemperature" }])));
    }

    [Fact]
    public void Newer_sample_payload_comes_from_a_newer_app()
    {
        var sample = Steps();

        Assert.Equal(BackupFailure.UnsupportedVersion,
            Fail(Content([sample with { Payload = sample.Payload! with { V = 2 } }])));
    }

    [Fact]
    public void Newer_day_payload_comes_from_a_newer_app()
    {
        var day = BackupDocument.ToBackupDay(StepsDay(Day, 10));
        day.Payload!["v"] = 2;

        Assert.Equal(BackupFailure.UnsupportedVersion, Fail(Content(days: [day])));
    }

    public static TheoryData<string> InvalidSamples => new()
    {
        "day format", "day far from the times", "local start", "end before start", "no id", "id with separator",
        "no origin", "payload of another shape", "negative value", "no payload", "version 0", "null point",
    };

    [Theory]
    [MemberData(nameof(InvalidSamples))]
    public void Invalid_sample_is_rejected(string what)
    {
        var good = Steps();
        var series = BackupDocument.ToBackupSample(Series(HealthDataKind.HeartRate, Utc(2026, 11, 1, 10), Garmin, null, 61));
        var bad = what switch
        {
            "day format" => good with { Day = "2026-11-1" },
            "day far from the times" => good with { Day = "2026-11-05" },
            "local start" => good with { StartUtc = good.StartUtc.ToOffset(TimeSpan.FromHours(1)) },
            "end before start" => good with { EndUtc = good.StartUtc.AddMinutes(-1) },
            "no id" => good with { Id = null },
            "id with separator" => good with { Id = "a|b" },
            "no origin" => good with { Origin = null },
            "payload of another shape" => good with { Payload = series.Payload },
            "negative value" => good with { Payload = good.Payload! with { Value = -1 } },
            "no payload" => good with { Payload = null },
            "version 0" => good with { Payload = good.Payload! with { V = 0 } },
            "null point" => series with { Payload = series.Payload! with { Points = [null!] } },
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };

        Assert.Equal(BackupFailure.InvalidContent, Fail(Content([bad])));
    }

    [Fact]
    public void Duplicate_ids_are_rejected()
    {
        Assert.Equal(BackupFailure.InvalidContent,
            Fail(Content([Steps(id: "same"), Steps(id: "same", start: Utc(2026, 11, 1, 11))])));
    }

    [Fact]
    public void Two_samples_with_the_same_start_are_valid()
    {
        // One app may write several records with the same start (one per item of a meal), even equal ones.
        Assert.Equal(2, BackupValidator.Validate(Content([Steps(id: "a"), Steps(id: "b")])).HealthSamples.Count);
    }

    [Fact]
    public void Same_start_of_another_kind_is_fine()
    {
        var steps = Steps();
        var distance = BackupDocument.ToBackupSample(Value(HealthDataKind.Distance, 80, steps.StartUtc));

        Assert.Equal(2, BackupValidator.Validate(Content([steps, distance])).HealthSamples.Count);
    }

    [Fact]
    public void Raw_values_older_than_twelve_months_are_valid()
    {
        var old = Steps(start: Now.AddYears(-3));

        Assert.Single(BackupValidator.Validate(Content([old])).HealthSamples);
    }

    public static TheoryData<string> InvalidDays => new() { "day format", "duplicate", "no payload", "no version", "array" };

    [Theory]
    [MemberData(nameof(InvalidDays))]
    public void Invalid_day_is_rejected(string what)
    {
        var good = BackupDocument.ToBackupDay(StepsDay(Day, 10));
        BackupHealthDay[] days = what switch
        {
            "day format" => [good with { Day = "01.11.2026" }],
            "duplicate" => [good, BackupDocument.ToBackupDay(StepsDay(Day, 20))],
            "no payload" => [good with { Payload = null }],
            "no version" => [good with { Payload = JsonNode.Parse("""{"steps":{"value":1,"origin":"x"}}""") }],
            "array" => [good with { Payload = JsonNode.Parse("[1]") }],
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };

        Assert.Equal(BackupFailure.InvalidContent, Fail(Content(days: days)));
    }

    [Fact]
    public void Null_elements_are_invalid_content()
    {
        Assert.Equal(BackupFailure.InvalidContent, Fail(Content([null!])));
        Assert.Equal(BackupFailure.InvalidContent, Fail(Content(days: [null!])));
        Assert.Equal(BackupFailure.InvalidContent,
            Fail(BackupDocument.Create(Now, "1.0", [], [], false) with { Entries = [null!] }));
    }

    [Fact]
    public void Too_many_days_are_too_large()
    {
        var day = BackupDocument.ToBackupDay(StepsDay(Day, 1));
        var days = Enumerable.Repeat(day, BackupFormat.MaxHealthDays + 1).ToList();

        Assert.Equal(BackupFailure.TooLarge, Fail(Content(days: days)));
    }

    [Fact]
    public void Preview_counts_days_with_a_day_value_or_a_raw_value()
    {
        var data = BackupValidator.Validate(Content(
            [Steps(), Steps(start: Utc(2026, 11, 1, 11)), Steps(start: Utc(2026, 10, 30, 9))],
            [BackupDocument.ToBackupDay(StepsDay(Day, 10)), BackupDocument.ToBackupDay(StepsDay(Day.AddYears(-1), 10))]));

        Assert.Equal(3, data.Preview().HealthDayCount);
        Assert.True(data.HasHealth);
    }

    [Fact]
    public void Health_settings_alone_count_as_health()
    {
        var content = Content() with
        {
            Settings = new Dictionary<string, string> { [HealthSettingsStore.SettingsKey] = "{}" },
        };

        // app.health joins the allowlist with the export; until then the validator drops it.
        Assert.Equal(BackupFormat.SettingKeys.Contains(HealthSettingsStore.SettingsKey),
            BackupValidator.Validate(content).HasHealth);
    }

    [Fact]
    public void Failures_never_quote_content()
    {
        var sample = Steps() with { Origin = "SENTINEL|ORIGIN", Day = "SENTINEL-DAY" };

        var ex = Assert.Throws<BackupException>(() => BackupValidator.Validate(Content([sample])));

        Assert.DoesNotContain("SENTINEL", ex.Message);
    }
}
