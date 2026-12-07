using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Data.Backup;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Backup;

/// <summary>Health values in the export: every day value, raw values of the last 12 months.</summary>
public sealed class BackupHealthExportTests : IDisposable
{
    private const string Passphrase = "correct-horse-battery-staple";
    private const string Origin = "sentinel.origin.watch";
    private const double SentinelValue = 876543.21;
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 2);

    private readonly CapturingLoggerFactory _logs = new();
    private readonly List<OpenDatabase> _databases = [];
    private readonly FakeClock _clock = new(Now);

    public void Dispose()
    {
        foreach (var db in _databases)
        {
            db.Dispose();
        }
    }

    private async Task<(OpenDatabase Db, BackupService Service)> CreateAsync(int? maxPlainBytes = null)
    {
        var db = await OpenDatabase.CreateAsync(_logs);
        _databases.Add(db);
        var files = new BackupFile(_logs.CreateLogger<BackupFile>())
        {
            MaxPlainBytes = maxPlainBytes ?? BackupFormat.MaxDecompressedBytes,
        };
        var copy = new RestoreSafetyCopy(db.Database, new NeapnoteDatabaseOptions(db.File.Path), _clock,
            _logs.CreateLogger<RestoreSafetyCopy>());
        return (db, new BackupService(db.Database, db.Entries, db.Settings, db.HealthSamples, db.HealthDays, files, copy,
            _clock, _logs.CreateLogger<BackupService>(), db.Changes));
    }

    private static HealthSample Steps(DateOnly day, int hour = 9, double value = 100, string? id = null)
    {
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero);
        return new HealthSample(id ?? Guid.NewGuid().ToString("D"), HealthDataKind.Steps, Origin, day, start,
            start.AddMinutes(15), new HealthPayload { Value = value });
    }

    private static HealthDay Day(DateOnly day) => new(day) { Steps = new HealthValue(SentinelValue, Origin) };

    private static async Task<BackupData> ReadAsync(BackupService service, BackupExportResult export) =>
        await service.OpenAsync(export.File, Passphrase);

    [Fact]
    public async Task Every_day_value_and_the_raw_values_of_the_last_twelve_months_are_exported()
    {
        var (db, service) = await CreateAsync();
        var firstRawDay = Today.AddMonths(-12);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps,
            [Steps(firstRawDay.AddDays(-1)), Steps(firstRawDay), Steps(Today)], [], null);
        await db.HealthDays.WriteDaysAsync([Day(Today.AddYears(-3)), Day(firstRawDay.AddDays(-1)), Day(Today)]);

        var export = await service.ExportAsync(Passphrase, includeWallpaper: false);
        var data = await ReadAsync(service, export);

        Assert.Equal([firstRawDay, Today], data.HealthSamples.Select(s => s.Day).Order());
        Assert.Equal([Today.AddYears(-3), firstRawDay.AddDays(-1), Today], data.HealthDays.Select(d => d.Day));
        Assert.Equal(4, export.HealthDayCount);
        Assert.False(export.RawTrimmed);
        Assert.Null(export.RawFromDay);
    }

    [Fact]
    public async Task Health_settings_go_along_the_sync_state_never()
    {
        var (db, service) = await CreateAsync();
        var store = new HealthSettingsStore(db.Settings);
        await store.SaveAsync(HealthSettings.Defaults with { Enabled = true });
        await store.SaveSyncStateAsync(new HealthSyncState(
            new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = "token" }, Now));
        await store.SaveDayBasisAsync(new HealthDayBasis(1, new Dictionary<HealthDataKind, string>()));

        var data = await ReadAsync(service, await service.ExportAsync(Passphrase, includeWallpaper: false));

        Assert.Equal([HealthSettingsStore.SettingsKey], data.Settings.Keys);
        Assert.True(HealthSettingsStore.ParseSettings(data.Settings[HealthSettingsStore.SettingsKey])!.Enabled);
    }

    [Fact]
    public async Task Kept_values_are_exported_while_health_connect_is_off()
    {
        var (db, service) = await CreateAsync();
        await new HealthSettingsStore(db.Settings).SaveAsync(HealthSettings.Defaults with { Enabled = false });
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(Today)], [], null);
        await db.HealthDays.WriteDaysAsync([Day(Today)]);

        var data = await ReadAsync(service, await service.ExportAsync(Passphrase, includeWallpaper: false));

        Assert.Single(data.HealthSamples);
        Assert.Single(data.HealthDays);
    }

    [Fact]
    public async Task Too_many_raw_values_leave_out_the_oldest_days_but_never_fail()
    {
        // Measure the document without raw values, then allow room for about three of ten days.
        var (probeDb, probe) = await CreateAsync();
        await SeedTenDaysAsync(probeDb);
        var full = await ReadAsync(probe, await probe.ExportAsync(Passphrase, includeWallpaper: false));
        var perDay = BackupDocument.SizeOf(full.HealthSamples[0]) * 20;
        var withoutRaw = BackupDocument.Serialize(BackupDocument.Create(Now, "x", [], [], false, [], full.HealthDays)).Length;
        var (db, service) = await CreateAsync((int)(withoutRaw + BackupService.RawBudgetReserve + perDay * 3.5));
        await SeedTenDaysAsync(db);

        var export = await service.ExportAsync(Passphrase, includeWallpaper: false);
        var data = await ReadAsync(service, export);

        var rawDays = data.HealthSamples.Select(s => s.Day).Distinct().Order().ToList();
        Assert.Equal([Today.AddDays(-2), Today.AddDays(-1), Today], rawDays);
        Assert.Equal(60, data.HealthSamples.Count);
        Assert.Equal(10, data.HealthDays.Count);
        Assert.True(export.RawTrimmed);
        Assert.Equal(Today.AddDays(-2), export.RawFromDay);
        Assert.Equal(10, export.HealthDayCount);
    }

    private static async Task SeedTenDaysAsync(OpenDatabase db)
    {
        var samples = Enumerable.Range(0, 10)
            .SelectMany(d => Enumerable.Range(0, 20).Select(h => Steps(Today.AddDays(-d), 0, h)
                with { StartUtc = new DateTimeOffset(Today.AddDays(-d).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddMinutes(h * 30) }))
            .Select(s => s with { EndUtc = s.StartUtc.AddMinutes(15) })
            .ToList();
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, samples, [], null);
        await db.HealthDays.WriteDaysAsync([.. Enumerable.Range(0, 10).Select(d => Day(Today.AddDays(-d)))]);
    }

    [Fact]
    public async Task Without_room_even_for_one_day_only_the_day_values_are_exported()
    {
        var withoutRaw = BackupDocument.Serialize(BackupDocument.Create(Now, "x", [], [], false, [], [Day(Today)])).Length;
        var (db, service) = await CreateAsync(withoutRaw + 100);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(Today)], [], null);
        await db.HealthDays.WriteDaysAsync([Day(Today)]);

        var export = await service.ExportAsync(Passphrase, includeWallpaper: false);

        Assert.True(export.RawTrimmed);
        Assert.Null(export.RawFromDay);
        Assert.Empty((await ReadAsync(service, export)).HealthSamples);
    }

    [Fact]
    public async Task Entries_alone_too_large_still_fail()
    {
        var (db, service) = await CreateAsync(200);
        await db.Entries.SaveAsync(Entry.Create(Today, new NotePayload { Text = new string('a', 500) }, _clock));
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(Today)], [], null);

        var ex = await Assert.ThrowsAsync<BackupException>(() => service.ExportAsync(Passphrase, includeWallpaper: false));

        Assert.Equal(BackupFailure.TooLarge, ex.Failure);
    }

    [Fact]
    public async Task Unreadable_health_rows_are_left_out_and_counted()
    {
        var (db, service) = await CreateAsync();
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(Today), Steps(Today, 10)], [], null);
        await db.HealthDays.WriteDaysAsync([Day(Today), Day(Today.AddDays(-1))]);
        // Rows moved to another day no longer match their associated data.
        await db.ExecuteAsync("UPDATE health_samples SET day = '2026-10-30' WHERE start_utc LIKE '%T10:%';");
        await db.ExecuteAsync("UPDATE health_days SET day = '2026-10-20' WHERE day = '2026-11-01';");

        var export = await service.ExportAsync(Passphrase, includeWallpaper: false);

        Assert.Equal(2, export.SkippedCount);
    }

    [Fact]
    public async Task Logs_hold_counts_only()
    {
        var (db, service) = await CreateAsync();
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(Today, value: SentinelValue)], [], null);
        await db.HealthDays.WriteDaysAsync([Day(Today)]);

        await ReadAsync(service, await service.ExportAsync(Passphrase, includeWallpaper: false));

        Assert.All(_logs.Logs, log =>
        {
            var text = log.Message + string.Join("|", log.StateValues);
            Assert.DoesNotContain("sentinel", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("876543", text);
            Assert.DoesNotContain("2026-11-02", text);
            Assert.Null(log.Exception);
        });
        Assert.Contains(_logs.Logs, l => l.EventId.Id == Neapnote.Data.Logging.LogEvents.Backup + 13);
    }
}
