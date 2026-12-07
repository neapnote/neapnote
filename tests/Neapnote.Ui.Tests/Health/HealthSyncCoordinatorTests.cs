using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Ui.Health;

namespace Neapnote.Ui.Tests.Health;

public class HealthSyncCoordinatorTests : UiTestContext
{
    private readonly CapturingLoggerProvider _logs = new();

    [Fact]
    public async Task Without_health_connect_nothing_runs()
    {
        await Settings.EnsureLoadedAsync();
        var coordinator = Services.GetRequiredService<HealthSyncCoordinator>();

        Assert.False(coordinator.IsSupported);
        Assert.Null(await coordinator.RunAsync());
        Assert.Empty(HealthSamples.Samples);
    }

    [Fact]
    public async Task Without_health_connect_stored_values_still_get_their_day_values()
    {
        await EnableHealthConnectAsync();
        // For example from a backup: the samples are there, Health Connect is not.
        HealthSamples.Samples.Add(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        await Settings.EnsureLoadedAsync();
        var coordinator = Services.GetRequiredService<HealthSyncCoordinator>();

        await coordinator.RunAsync();

        Assert.Equal([new DateOnly(2026, 10, 27)], HealthDays.Days.Keys);
    }

    [Fact]
    public async Task A_run_reports_while_it_computes_every_day_value_again()
    {
        await EnableHealthConnectAsync();
        HealthSamples.Samples.Add(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        await Settings.EnsureLoadedAsync();
        var coordinator = Services.GetRequiredService<HealthSyncCoordinator>();
        var preparing = new List<bool>();
        Services.GetRequiredService<HealthDayStore>().RebuildingChanged += () => preparing.Add(coordinator.IsPreparing);

        await coordinator.RunAsync();
        await coordinator.RunAsync();

        Assert.Equal([true, false], preparing);
        Assert.False(coordinator.IsRunning);
    }

    [Fact]
    public async Task A_run_reads_the_kinds_of_enabled_modules_and_logs_only_counts()
    {
        var source = new OneDaySource();
        Services.AddSingleton<IHealthDataSource>(source);
        Services.AddSingleton<ILoggerProvider>(_logs);
        await EnableHealthConnectAsync();
        await Settings.EnsureLoadedAsync();
        var coordinator = Services.GetRequiredService<HealthSyncCoordinator>();
        var completed = 0;
        coordinator.Completed += () => completed++;

        var report = await coordinator.RunAsync();

        Assert.Equal(HealthSyncOutcome.Completed, report!.Outcome);
        // Default modules (energy, sleep, strain, crash) plus the heart switch, which is on by default; steps would
        // need the movement module.
        Assert.Equal(
            [HealthDataKind.SleepSession, HealthDataKind.HeartRate, HealthDataKind.RestingHeartRate,
                HealthDataKind.HeartRateVariabilityRmssd],
            source.Read);
        Assert.Single(HealthSamples.Samples);
        Assert.Equal(1, completed);
        Assert.Same(report, coordinator.LastReport);
        Assert.Single(_logs.Entries, e => e.Message.StartsWith("Health sync Completed", StringComparison.Ordinal));
        foreach (var entry in _logs.Entries)
        {
            Assert.Null(entry.Exception);
            foreach (var text in entry.Values.Append(entry.Message).OfType<string>())
            {
                Assert.DoesNotContain(OneDaySource.Origin, text, StringComparison.Ordinal);
                Assert.DoesNotContain("2026", text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task Switched_off_nothing_runs_nothing_is_computed_and_nothing_starts()
    {
        var source = new OneDaySource();
        Services.AddSingleton<IHealthDataSource>(source);
        HealthSamples.Samples.Add(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        await Settings.EnsureLoadedAsync();
        var coordinator = Services.GetRequiredService<HealthSyncCoordinator>();
        var started = 0;
        coordinator.Started += () => started++;

        Assert.Null(await coordinator.RunAsync());
        Assert.Null(await coordinator.RunIfStaleAsync(HealthSyncCoordinator.ResumeInterval));

        Assert.Empty(source.Read);
        Assert.Empty(HealthDays.Days);
        Assert.Equal(0, started);
    }

    [Fact]
    public async Task Coming_back_runs_again_only_after_the_interval()
    {
        var source = new OneDaySource();
        Services.AddSingleton<IHealthDataSource>(source);
        await EnableHealthConnectAsync();
        await Settings.EnsureLoadedAsync();
        var coordinator = Services.GetRequiredService<HealthSyncCoordinator>();

        Assert.NotNull(await coordinator.RunIfStaleAsync(HealthSyncCoordinator.ResumeInterval));
        Clock.UtcNow += TimeSpan.FromMinutes(29);
        Assert.Null(await coordinator.RunIfStaleAsync(HealthSyncCoordinator.ResumeInterval));
        Clock.UtcNow += TimeSpan.FromMinutes(2);
        Assert.NotNull(await coordinator.RunIfStaleAsync(HealthSyncCoordinator.ResumeInterval));
        Assert.False(coordinator.IsRunning);
    }

    [Fact]
    public async Task The_heart_switch_adds_the_heart_kinds()
    {
        await Settings.EnsureLoadedAsync();
        var coordinator = Services.GetRequiredService<HealthSyncCoordinator>();

        var wanted = await coordinator.WantedKindsAsync();
        await Services.GetRequiredService<HealthSettingsStore>().SaveAsync(HealthSettings.Defaults with { HeartEnabled = false, Enabled = true });
        var withoutHeart = await coordinator.WantedKindsAsync();

        Assert.Contains(HealthDataKind.HeartRate, wanted);
        Assert.DoesNotContain(HealthDataKind.HeartRate, withoutHeart);
        Assert.Contains(HealthDataKind.SleepSession, withoutHeart);
        Assert.Equal(Settings.Current.EnabledModules.Any(m => m.Module == ModuleId.Movement),
            withoutHeart.Contains(HealthDataKind.Steps));
    }

    /// <summary>Grants everything and has one sleep session.</summary>
    private sealed class OneDaySource : IHealthDataSource
    {
        public const string Origin = "com.example.watch";

        public List<HealthDataKind> Read { get; } = [];

        public HealthAvailability Availability => HealthAvailability.Available;

        public Task<IReadOnlySet<HealthDataKind>> GetGrantedKindsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlySet<HealthDataKind>>(HealthKinds.All.ToHashSet());

        public Task<IReadOnlySet<HealthDataKind>> RequestPermissionsAsync(IReadOnlySet<HealthDataKind> kinds,
            CancellationToken cancellationToken = default) => GetGrantedKindsAsync(cancellationToken);

        public Task<string> GetChangesTokenAsync(HealthDataKind kind, CancellationToken cancellationToken = default) =>
            Task.FromResult("t");

        public Task<HealthPage> ReadAsync(HealthDataKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc,
            string? pageToken, CancellationToken cancellationToken = default)
        {
            Read.Add(kind);
            if (kind != HealthDataKind.SleepSession)
            {
                return Task.FromResult(new HealthPage([], null));
            }

            var end = toUtc.AddHours(-3);
            return Task.FromResult(new HealthPage(
            [
                new HealthSample("s1", kind, Origin, DateOnly.FromDateTime(end.UtcDateTime), end.AddHours(-7), end,
                    new HealthPayload { Stages = [] }),
            ], null));
        }

        public Task OpenSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RevokeAccessAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public string? GetSourceName(string origin) => null;

        public Task<HealthChanges> GetChangesAsync(HealthDataKind kind, string token,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new HealthChanges([], [], token, false));
    }

    [Fact]
    public async Task The_screen_stays_on_during_a_first_import_only()
    {
        var source = new FakeHealthSource();
        source.Granted.Add(HealthDataKind.Steps);
        source.Samples.Add(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        Services.AddSingleton<IHealthDataSource>(source);
        await EnableHealthConnectAsync();
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == ModuleId.Movement }).ToList());
        var coordinator = Services.GetRequiredService<HealthSyncCoordinator>();
        var activeWhileWriting = new List<int>();
        HealthSamples.OnApply = () => activeWhileWriting.Add(ScreenAwake.Active);

        await coordinator.RunAsync();
        var afterFirst = ScreenAwake.Requests;
        await coordinator.RunAsync();

        Assert.Equal(1, afterFirst);
        Assert.Equal(1, ScreenAwake.Requests);
        Assert.Equal(1, activeWhileWriting[0]);
        Assert.Equal(0, ScreenAwake.Active);
    }

    [Fact]
    public async Task The_screen_is_released_after_a_failed_first_import()
    {
        var source = new FakeHealthSource();
        source.Granted.Add(HealthDataKind.Steps);
        source.Samples.Add(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        Services.AddSingleton<IHealthDataSource>(source);
        await EnableHealthConnectAsync();
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == ModuleId.Movement }).ToList());
        HealthSamples.OnApply = () => throw new IOException();

        await Services.GetRequiredService<HealthSyncCoordinator>().RunAsync();

        Assert.Equal(1, ScreenAwake.Requests);
        Assert.Equal(0, ScreenAwake.Active);
    }
}
