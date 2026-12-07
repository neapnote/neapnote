using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Backup;
using Neapnote.Core.Health;
using Neapnote.Data.Backup;

namespace Neapnote.Data.Tests.Backup;

/// <summary>
/// A fixed v1 file with health values, written once and committed next to <c>golden-v1.neapbak</c>, which
/// stays unchanged. Raw values of every payload shape, a frozen day (a day value without raw values) and
/// <c>app.health</c>. Never regenerate it to make a test pass: a format change needs a new version and a further
/// fixture.
/// </summary>
public class GoldenHealthFileTests
{
    private const string FileName = "golden-v1-health.neapbak";
    private const string Watch = "com.example.watch";
    private const string Phone = "com.example.phone";

    private static readonly DateTimeOffset Created = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly RawDay = new(2026, 11, 8);
    private static readonly DateOnly FrozenDay = new(2024, 3, 5);

    private static string FixturePath => Path.Combine(AppContext.BaseDirectory, "Backup", "Golden", FileName);

    private static DateTimeOffset At(int hour, int minute = 0) => new(2026, 11, 8, hour, minute, 0, TimeSpan.Zero);

    [Fact]
    public async Task Golden_v1_health_file_is_still_readable_and_has_the_expected_content()
    {
        var file = await File.ReadAllBytesAsync(FixturePath);
        var backup = new BackupFile(NullLogger<BackupFile>.Instance);

        var data = BackupValidator.Validate(await backup.ReadAsync(file, GoldenFileTests.Passphrase));

        Assert.Equal(Created, data.CreatedUtc);
        Assert.Single(data.Entries);

        var health = HealthSettingsStore.ParseSettings(data.Settings[HealthSettingsStore.SettingsKey])!;
        Assert.True(health.Enabled);
        Assert.False(health.HeartEnabled);
        Assert.Equal(Phone, health.PreferredOrigins[HealthDataKind.Steps]);

        Assert.Equal(4, data.HealthSamples.Count);
        var steps = data.HealthSamples.Single(s => s.Kind == HealthDataKind.Steps);
        Assert.Equal(("golden-steps-1", RawDay, 4321.0, 3600), (steps.Id, steps.Day, steps.Payload.Value!.Value,
            steps.Payload.StartOffsetSeconds!.Value));
        var heart = data.HealthSamples.Single(s => s.Kind == HealthDataKind.HeartRate);
        Assert.Equal([61.0, 64.0, 70.0], heart.Payload.Points!.Select(p => p.Value));
        Assert.Equal(At(10, 1), heart.Payload.Points![1].TimeUtc);
        var sleep = data.HealthSamples.Single(s => s.Kind == HealthDataKind.SleepSession);
        Assert.Equal([SleepStageKind.Light, SleepStageKind.Deep, SleepStageKind.Rem, SleepStageKind.Awake],
            sleep.Payload.Stages!.Select(s => s.Kind));
        Assert.Equal(79, data.HealthSamples.Single(s => s.Kind == HealthDataKind.ExerciseSession).Payload.ExerciseType);

        var frozen = data.HealthDays.Single(d => d.Day == FrozenDay);
        Assert.Equal(new HealthValue(8765, Watch), frozen.Steps);
        Assert.Equal(new HealthValue(54, Watch), frozen.RestingHeartRate);
        Assert.Equal(TimeSpan.FromMinutes(95), frozen.Sleep!.Stages[SleepStageKind.Deep]);
        Assert.Equal(new HealthValue(4321, Phone), data.HealthDays.Single(d => d.Day == RawDay).Steps);
        Assert.Equal(2, data.Preview().HealthDayCount);
    }

    [Fact]
    public void Golden_health_file_header_is_container_v1_pbkdf2_with_100000_iterations()
    {
        var file = File.ReadAllBytes(FixturePath);

        Assert.Equal("NPBK"u8.ToArray(), file[..4]);
        Assert.Equal(1, file[4]);
        Assert.Equal(1, file[5]);
        Assert.Equal(100_000, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(6)));
    }

    /// <summary>
    /// Run once with <c>NEAPNOTE_WRITE_GOLDEN_HEALTH=&lt;path&gt;</c> to create the fixture. Does nothing otherwise.
    /// </summary>
    [Fact]
    public async Task Fixture_generator()
    {
        var target = Environment.GetEnvironmentVariable("NEAPNOTE_WRITE_GOLDEN_HEALTH");
        if (string.IsNullOrEmpty(target))
        {
            return;
        }

        HealthSample[] samples =
        [
            new("golden-steps-1", HealthDataKind.Steps, Phone, RawDay, At(9), At(9, 30),
                new HealthPayload { Value = 4321, StartOffsetSeconds = 3600, EndOffsetSeconds = 3600 }),
            new("golden-heart-1", HealthDataKind.HeartRate, Watch, RawDay, At(10), At(10, 2), new HealthPayload
            {
                Points = [new HealthPoint(At(10), 61), new HealthPoint(At(10, 1), 64), new HealthPoint(At(10, 2), 70)],
                StartOffsetSeconds = 3600,
                EndOffsetSeconds = 3600,
            }),
            new("golden-sleep-1", HealthDataKind.SleepSession, Watch, RawDay, At(0), At(6), new HealthPayload
            {
                Stages =
                [
                    new SleepStage(At(0), At(2), SleepStageKind.Light),
                    new SleepStage(At(2), At(3), SleepStageKind.Deep),
                    new SleepStage(At(3), At(5), SleepStageKind.Rem),
                    new SleepStage(At(5), At(6), SleepStageKind.Awake),
                ],
                StartOffsetSeconds = 3600,
                EndOffsetSeconds = 3600,
            }),
            new("golden-exercise-1", HealthDataKind.ExerciseSession, Watch, RawDay, At(17), At(17, 40),
                new HealthPayload { ExerciseType = 79 }),
        ];
        HealthDay[] days =
        [
            new(FrozenDay)
            {
                Sleep = new SleepSummary(TimeSpan.FromHours(7), TimeSpan.FromHours(7.5),
                    new Dictionary<SleepStageKind, TimeSpan> { [SleepStageKind.Deep] = TimeSpan.FromMinutes(95) },
                    new DateTimeOffset(2024, 3, 4, 22, 30, 0, TimeSpan.Zero), new DateTimeOffset(2024, 3, 5, 6, 0, 0, TimeSpan.Zero), Watch),
                Steps = new HealthValue(8765, Watch),
                RestingHeartRate = new HealthValue(54, Watch),
            },
            new(RawDay) { Steps = new HealthValue(4321, Phone), ActiveMinutes = new HealthValue(40, Watch) },
        ];
        var health = HealthSettings.Defaults with
        {
            Enabled = true,
            HeartEnabled = false,
            PreferredOrigins = new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = Phone },
        };
        var content = new BackupContent(
            BackupFormat.DocumentVersion,
            "golden-health",
            Created,
            [
                new BackupEntry(Guid.Parse("44444444-4444-4444-8444-444444444444"), "2026-11-08", "note",
                    Created.AddDays(-1), Created.AddDays(-1), 1, JsonNode.Parse("""{"text":"golden"}""")),
            ],
            new Dictionary<string, string>
            {
                ["app.preferences"] = """{"culture":"de","theme":"dark"}""",
                [HealthSettingsStore.SettingsKey] = HealthSettingsStore.SerializeSettings(health),
            },
            [.. samples.Select(BackupDocument.ToBackupSample)],
            [.. days.Select(BackupDocument.ToBackupDay)]);

        var backup = new BackupFile(NullLogger<BackupFile>.Instance);
        var file = await backup.WriteAsync(content, GoldenFileTests.Passphrase, 100_000, CancellationToken.None);
        await File.WriteAllBytesAsync(target, file);
    }
}
