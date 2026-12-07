using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Data.Backup;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Backup;

/// <summary>
/// "Backup with health values onto a new phone" end to end, with real databases, encryption, backup
/// file and sync; only Health Connect is faked. Phone A exports; phone B starts fresh, its Health Connect knows only
/// the last two days (a new phone), and the first sync must not remove what came from the backup.
/// </summary>
public sealed class HealthRestoreEndToEndTests : IDisposable
{
    private const string Passphrase = "correct-horse-battery-staple";
    private const string Watch = "com.example.watch";
    private static readonly DateTimeOffset Now = new(2026, 11, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 9);
    private static readonly IReadOnlySet<HealthDataKind> StepsOnly = new HashSet<HealthDataKind> { HealthDataKind.Steps };

    private readonly CapturingLoggerFactory _logs = new();
    private readonly FakeClock _clock = new(Now);
    private readonly List<Phone> _phones = [];

    public void Dispose()
    {
        foreach (var phone in _phones)
        {
            phone.Db.Dispose();
        }
    }

    private static HealthSample Steps(DateOnly day, double value, int hour = 9, string? id = null)
    {
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero);
        return new HealthSample(id ?? $"a-{day:yyyyMMdd}-{hour}", HealthDataKind.Steps, Watch, day, start,
            start.AddMinutes(30), new HealthPayload { Value = value });
    }

    /// <summary>One phone: its database, backup service, day store and sync against its own Health Connect.</summary>
    private sealed record Phone(OpenDatabase Db, BackupService Backup, HealthSettingsStore Store, HealthDayStore Days,
        HealthSyncService Sync, HealthConnect Hc);

    private async Task<Phone> PhoneAsync()
    {
        var db = await OpenDatabase.CreateAsync(_logs);
        var store = new HealthSettingsStore(db.Settings);
        var days = new HealthDayStore(db.HealthSamples, db.HealthDays, store, _clock);
        var hc = new HealthConnect();
        var backup = new BackupService(db.Database, db.Entries, db.Settings, db.HealthSamples, db.HealthDays,
            new BackupFile(_logs.CreateLogger<BackupFile>()),
            new RestoreSafetyCopy(db.Database, new NeapnoteDatabaseOptions(db.File.Path), _clock, _logs.CreateLogger<RestoreSafetyCopy>()),
            _clock, _logs.CreateLogger<BackupService>(), db.Changes, db.HealthChanges);
        var phone = new Phone(db, backup, store, days, new HealthSyncService(hc, db.HealthSamples, store, _clock, days), hc);
        _phones.Add(phone);
        return phone;
    }

    /// <summary>Phone A: 60 days of steps synced from Health Connect, plus a day from long ago with only its day value.</summary>
    private async Task<byte[]> ExportFromPhoneAAsync()
    {
        var a = await PhoneAsync();
        await a.Store.SaveAsync(HealthSettings.Defaults with { Enabled = true });
        // 60 days stored over time; Health Connect still has the last 30 (its window for a first import).
        var stored = Enumerable.Range(0, 60).Select(i => Steps(Today.AddDays(-i), 1000 + Today.AddDays(-i).Day)).ToList();
        await a.Db.HealthSamples.ApplyAsync(HealthDataKind.Steps, stored, [], null);
        foreach (var sample in stored.Where(s => s.Day > Today.AddDays(-30)))
        {
            a.Hc.Add(sample);
        }

        a.Hc.Granted.Add(HealthDataKind.Steps);
        await a.Sync.SyncAsync(StepsOnly);
        // A value older than the 30-day window (synced long ago) and a frozen day from a backup of an older phone.
        await a.Db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(Today.AddDays(-200), 2222)], [], null);
        await a.Db.HealthDays.WriteDaysAsync([new HealthDay(Today.AddDays(-500)) { Steps = new HealthValue(5555, Watch) }]);
        await a.Days.EnsureCurrentAsync();
        return (await a.Backup.ExportAsync(Passphrase, includeWallpaper: false)).File;
    }

    private static async Task<IReadOnlyList<HealthDay>> DaysOfAsync(Phone phone) =>
        (await phone.Db.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue)).Days;

    private static async Task<double?> StepsOnAsync(Phone phone, DateOnly day) =>
        (await DaysOfAsync(phone)).SingleOrDefault(d => d.Day == day)?.Steps?.Value;

    [Fact]
    public async Task A_new_phone_keeps_every_value_of_the_backup_through_its_first_syncs()
    {
        var file = await ExportFromPhoneAAsync();
        var b = await PhoneAsync();
        // Phone B's Health Connect knows only the last two days; one record arrives again under a new ID.
        b.Hc.Add(Steps(Today, 1009, id: "b-today"));
        b.Hc.Add(Steps(Today.AddDays(-1), 777, hour: 15, id: "b-new"));

        await b.Backup.ReplaceAsync(await b.Backup.OpenAsync(file, Passphrase));

        // Restored, before any access is granted: everything is there.
        Assert.Equal(61, (await b.Db.HealthSamples.GetAllAsync()).Samples.Count);
        Assert.Equal(5555, await StepsOnAsync(b, Today.AddDays(-500)));
        Assert.True((await b.Store.LoadAsync()).Enabled);

        // A run without access (the user allows it later) keeps everything and keeps the mark.
        await b.Sync.SyncAsync(StepsOnly);
        Assert.Contains(HealthDataKind.Steps, (await b.Store.LoadSyncStateAsync()).AdditiveKinds);

        // Access granted: the first import only adds.
        b.Hc.Granted.Add(HealthDataKind.Steps);
        await b.Sync.SyncAsync(StepsOnly);
        await b.Days.EnsureCurrentAsync();

        var samples = (await b.Db.HealthSamples.GetAllAsync()).Samples;
        Assert.Equal(62, samples.Count);
        Assert.Contains(samples, s => s.Id == "b-today");
        Assert.DoesNotContain(samples, s => s.Id == $"a-{Today:yyyyMMdd}-9");
        Assert.Equal(1000 + Today.AddDays(-40).Day, await StepsOnAsync(b, Today.AddDays(-40)));
        Assert.Equal(1000 + Today.AddDays(-1).Day + 777, await StepsOnAsync(b, Today.AddDays(-1)));
        Assert.Equal(2222, await StepsOnAsync(b, Today.AddDays(-200)));
        Assert.Equal(5555, await StepsOnAsync(b, Today.AddDays(-500)));
        // Steps lost its mark; kinds not read (other modules) keep theirs until their own first import.
        Assert.DoesNotContain(HealthDataKind.Steps, (await b.Store.LoadSyncStateAsync()).AdditiveKinds);

        // With a token, deletions in Health Connect arrive again.
        b.Hc.Delete("b-new");
        await b.Sync.SyncAsync(StepsOnly);
        Assert.Equal(1000 + Today.AddDays(-1).Day, await StepsOnAsync(b, Today.AddDays(-1)));
    }

    [Fact]
    public async Task Records_with_the_same_start_survive_a_restore_and_the_first_import()
    {
        // Two equal records and two different ones, each pair at one start (one entry per item of a meal).
        var a = await PhoneAsync();
        await a.Store.SaveAsync(HealthSettings.Defaults with { Enabled = true });
        HealthSample[] meal =
        [
            Steps(Today.AddDays(-2), 300, 18, "a-x1"), Steps(Today.AddDays(-2), 300, 18, "a-x2"),
            Steps(Today.AddDays(-3), 100, 18, "a-y1"), Steps(Today.AddDays(-3), 200, 18, "a-y2"),
        ];
        await a.Db.HealthSamples.ApplyAsync(HealthDataKind.Steps, meal, [], null);
        var file = (await a.Backup.ExportAsync(Passphrase, includeWallpaper: false)).File;

        var b = await PhoneAsync();
        foreach (var sample in meal)
        {
            b.Hc.Add(sample with { Id = "b" + sample.Id[1..] });
        }

        await b.Backup.ReplaceAsync(await b.Backup.OpenAsync(file, Passphrase));
        Assert.Equal(4, (await b.Db.HealthSamples.GetAllAsync()).Samples.Count);
        b.Hc.Granted.Add(HealthDataKind.Steps);
        await b.Sync.SyncAsync(StepsOnly);
        await b.Days.EnsureCurrentAsync();

        Assert.Equal(["b-x1", "b-x2", "b-y1", "b-y2"],
            (await b.Db.HealthSamples.GetAllAsync()).Samples.Select(s => s.Id).Order());
        Assert.Equal(600, await StepsOnAsync(b, Today.AddDays(-2)));
        Assert.Equal(300, await StepsOnAsync(b, Today.AddDays(-3)));
    }

    [Fact]
    public async Task Replacing_again_on_a_phone_with_tokens_keeps_the_values_health_connect_does_not_know()
    {
        var file = await ExportFromPhoneAAsync();
        var b = await PhoneAsync();
        b.Hc.Granted.Add(HealthDataKind.Steps);
        await b.Backup.ReplaceAsync(await b.Backup.OpenAsync(file, Passphrase));
        await b.Sync.SyncAsync(StepsOnly);
        Assert.NotEmpty((await b.Store.LoadSyncStateAsync()).Tokens);

        await b.Backup.ReplaceAsync(await b.Backup.OpenAsync(file, Passphrase));
        await b.Sync.SyncAsync(StepsOnly);
        await b.Days.EnsureCurrentAsync();

        Assert.Equal(61, (await b.Db.HealthSamples.GetAllAsync()).Samples.Count);
        Assert.Equal(1000 + Today.AddDays(-10).Day, await StepsOnAsync(b, Today.AddDays(-10)));
    }

    [Fact]
    public async Task Merging_the_same_backup_twice_adds_nothing_twice()
    {
        var file = await ExportFromPhoneAAsync();
        var b = await PhoneAsync();
        await b.Backup.ReplaceAsync(await b.Backup.OpenAsync(file, Passphrase));
        await b.Days.EnsureCurrentAsync();
        var samplesBefore = (await b.Db.HealthSamples.GetAllAsync()).Samples.Count;
        var daysBefore = (await DaysOfAsync(b)).Select(d => (d.Day, d.Steps?.Value)).ToList();

        var data = await b.Backup.OpenAsync(file, Passphrase);
        var plan = BackupMerger.Plan(data, await b.Backup.ReadDeviceEntriesAsync(data.HealthSamples), AppSettings.CreateDefaults());
        await b.Backup.MergeAsync(plan);
        await b.Days.EnsureCurrentAsync();

        Assert.Empty(plan.HealthSamples);
        Assert.Equal(0, plan.Summary.HealthDaysAdded);
        Assert.Equal(samplesBefore, (await b.Db.HealthSamples.GetAllAsync()).Samples.Count);
        Assert.Equal(daysBefore, (await DaysOfAsync(b)).Select(d => (d.Day, d.Steps?.Value)).ToList());
    }

    /// <summary>A minimal Health Connect: records, one token per kind, a changes log.</summary>
    private sealed class HealthConnect : IHealthDataSource
    {
        private readonly List<HealthSample> _records = [];
        private readonly List<(int Seq, HealthSample? Upsert, string? Deleted)> _log = [];

        public HashSet<HealthDataKind> Granted { get; } = [];

        public HealthAvailability Availability => HealthAvailability.Available;

        public void Add(HealthSample sample)
        {
            _records.RemoveAll(r => r.Id == sample.Id);
            _records.Add(sample);
            _log.Add((_log.Count + 1, sample, null));
        }

        public void Delete(string id)
        {
            _records.RemoveAll(r => r.Id == id);
            _log.Add((_log.Count + 1, null, id));
        }

        public Task<IReadOnlySet<HealthDataKind>> GetGrantedKindsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlySet<HealthDataKind>>(Granted.ToHashSet());

        public Task<IReadOnlySet<HealthDataKind>> RequestPermissionsAsync(IReadOnlySet<HealthDataKind> kinds,
            CancellationToken cancellationToken = default) => GetGrantedKindsAsync(cancellationToken);

        public Task<string> GetChangesTokenAsync(HealthDataKind kind, CancellationToken cancellationToken = default) =>
            Task.FromResult(_log.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));

        public Task<HealthPage> ReadAsync(HealthDataKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc,
            string? pageToken, CancellationToken cancellationToken = default) =>
            Task.FromResult(new HealthPage(
                [.. _records.Where(r => r.Kind == kind && r.StartUtc >= fromUtc && r.StartUtc < toUtc)], null));

        public Task<HealthChanges> GetChangesAsync(HealthDataKind kind, string token,
            CancellationToken cancellationToken = default)
        {
            var from = int.Parse(token, System.Globalization.CultureInfo.InvariantCulture);
            var changes = _log.Where(l => l.Seq > from).ToList();
            return Task.FromResult(new HealthChanges(
                [.. changes.Select(c => c.Upsert).OfType<HealthSample>()],
                [.. changes.Select(c => c.Deleted).OfType<string>()],
                _log.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), false));
        }

        public Task OpenSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RevokeAccessAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public string? GetSourceName(string origin) => null;
    }
}
