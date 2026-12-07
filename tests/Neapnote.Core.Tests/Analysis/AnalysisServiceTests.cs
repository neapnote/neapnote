using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Analysis;

public class AnalysisServiceTests
{
    private readonly FakeClock _clock = new(SyntheticData.Now);
    private readonly EntryChanges _entryChanges = new();
    private readonly HealthValueChanges _healthChanges = new();
    private readonly InMemoryEntryRepository _entries = new();
    private readonly InMemoryHealthDayRepository _days;
    private readonly HealthSettingsStore _healthSettings;
    private readonly AppSettingsService _settings;
    private readonly AnalysisService _service;
    private readonly AnalysisInput _data = SyntheticData.Build(
        new SyntheticOptions(1, 730, Phi: 0.3, PushRate: 0.12, EffectChance: 0.6));

    public AnalysisServiceTests()
    {
        var repository = new FakeSettingsRepository();
        _days = new InMemoryHealthDayRepository(_healthChanges);
        _healthSettings = new HealthSettingsStore(repository, _healthChanges);
        _settings = new AppSettingsService(repository, _clock);
        _service = new AnalysisService(_entries,
            new HealthDayStore(new InMemoryHealthSampleRepository(), _days, _healthSettings, _clock), _healthSettings,
            _settings, _clock, _entryChanges, _healthChanges);

        foreach (var entry in _data.Entries)
        {
            _entries.Entries[entry.Id] = entry;
        }

        foreach (var day in _data.HealthDays)
        {
            _days.Days[day.Day] = day;
        }

        _healthSettings.SaveAsync(HealthSettings.Defaults with { Enabled = true, HeartEnabled = true }).GetAwaiter().GetResult();
        EnableAsync(SyntheticData.Modules).GetAwaiter().GetResult();
    }

    private Task EnableAsync(IReadOnlySet<ModuleId> modules) =>
        _settings.SaveModulesAsync(ModuleSettings.CreateDefaults().Select(m => m with { Enabled = modules.Contains(m.Module) })
            .ToList());

    private static IEnumerable<(string, double)> Hints(AnalysisResult result) => result.Hints.Select(h => (h.Key, h.Q));

    [Fact]
    public async Task The_run_gives_the_result_of_the_engine_on_all_data()
    {
        var run = await _service.RunAsync();

        var direct = AnalysisEngine.Run(_data);
        Assert.True(run.Result.Progress.Unlocked);
        Assert.NotEmpty(run.Result.Hints);
        Assert.Equal(direct.Progress, run.Result.Progress);
        Assert.Equal(Hints(direct), Hints(run.Result));
        Assert.False(run.FromCache);
        Assert.True(run.CrashModuleEnabled);
        Assert.Equal(_data.HealthDays.Count, run.Stats.HealthDays);
        Assert.Equal(run.Result.Family.Count, run.Stats.Hypotheses);
    }

    [Fact]
    public async Task Only_the_modules_that_go_in_are_queried_for_the_range()
    {
        await EnableAsync(new HashSet<ModuleId> { ModuleId.Sleep, ModuleId.Pain, ModuleId.Note, ModuleId.Crash });

        await _service.RunAsync();

        var (modules, always, from, to) = _entries.LastRangeOfModules!.Value;
        Assert.Equal(new[] { ModuleId.Sleep, ModuleId.Pain }.Order(), modules.Order());
        Assert.Equal(ModuleId.Crash, always);
        Assert.Equal(new DateOnly(2026, 6, 30), to);
        Assert.Equal(to.AddDays(-(AnalysisRules.RangeDays - 1)), from);
    }

    [Fact]
    public async Task A_second_run_comes_from_the_cache()
    {
        var first = await _service.RunAsync();
        var second = await _service.RunAsync();

        Assert.Equal(1, _entries.RangeOfModulesQueries);
        Assert.Equal(1, _days.RangeReads);
        Assert.True(second.FromCache);
        Assert.Same(first.Result, second.Result);
    }

    [Fact]
    public async Task Order_and_detail_level_keep_the_cache()
    {
        await _service.RunAsync();

        await _settings.SaveModulesAsync(_settings.Current.Modules
            .Select(m => m with { Order = 100 - m.Order, DetailLevel = DetailLevel.Minimal }).ToList());
        var run = await _service.RunAsync();

        Assert.Equal(1, _entries.RangeOfModulesQueries);
        Assert.True(run.FromCache);
    }

    [Fact]
    public async Task A_changed_entry_runs_again()
    {
        await _service.RunAsync();

        _entryChanges.Notify();
        var run = await _service.RunAsync();

        Assert.Equal(2, _entries.RangeOfModulesQueries);
        Assert.False(run.FromCache);
    }

    [Fact]
    public async Task A_changed_health_value_runs_again()
    {
        await _service.RunAsync();

        await _days.WriteDaysAsync([new HealthDay(new DateOnly(2026, 6, 29)) { Steps = new HealthValue(1, "watch") }]);
        await _service.RunAsync();

        Assert.Equal(2, _days.RangeReads);
    }

    [Fact]
    public async Task Switching_a_module_runs_again()
    {
        await _service.RunAsync();

        await EnableAsync(SyntheticData.Modules.Except([ModuleId.Crash]).ToHashSet());
        var run = await _service.RunAsync();

        Assert.Equal(2, _entries.RangeOfModulesQueries);
        Assert.False(run.CrashModuleEnabled);
        // Recorded crashes keep counting while the module is off.
        Assert.True(run.Result.Progress.Unlocked);
    }

    [Fact]
    public async Task The_heart_switch_runs_again_without_heart_features()
    {
        var with = await _service.RunAsync();
        Assert.Contains(with.Result.Family, h => h.Key.StartsWith("hc.restingHeartRate", StringComparison.Ordinal));

        await _healthSettings.SaveAsync(HealthSettings.Defaults with { Enabled = true, HeartEnabled = false });
        var without = await _service.RunAsync();

        Assert.Equal(2, _entries.RangeOfModulesQueries);
        Assert.DoesNotContain(without.Result.Family, h => h.Key.Contains("HeartRate", StringComparison.Ordinal)
                                                          || h.Key.Contains("hc.hrv", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_day_runs_again()
    {
        await _service.RunAsync();

        _clock.Advance(TimeSpan.FromDays(1));
        await _service.RunAsync();

        Assert.Equal(2, _entries.RangeOfModulesQueries);
        Assert.Equal(new DateOnly(2026, 7, 1), _entries.LastRangeOfModules!.Value.To);
    }

    [Fact]
    public async Task A_restore_runs_again_with_the_restored_data()
    {
        var before = await _service.RunAsync();
        Assert.True(before.Result.Progress.Unlocked);

        // What a restore does behind the service's back: other entries, health values and settings, then both counts
        // move on (BackupService, also after a rollback) and the settings are loaded again (BackupRestorer).
        var crash = _data.Entries.First(e => e.Module == ModuleId.Crash);
        _entries.Entries.Clear();
        _entries.Entries[crash.Id] = crash;
        _days.Days.Clear();
        _entryChanges.Notify();
        _healthChanges.Notify();
        await _settings.ReloadAsync();

        var after = await _service.RunAsync();

        Assert.False(after.FromCache);
        Assert.False(after.Result.Progress.Unlocked);
        Assert.Equal(1, after.Result.Progress.Crashes);
        Assert.Equal(0, after.Stats.HealthDays);
        Assert.Equal(2, _days.RangeReads);
    }

    [Fact]
    public async Task Hiding_a_feature_is_a_display_filter_and_keeps_the_cached_result()
    {
        var before = await _service.RunAsync();
        var reads = _days.RangeReads;

        await _settings.UpdatePreferencesAsync(p => p with { HiddenAnalysisFeatures = [before.Result.Hints[0].First.Feature.Key] });
        var hidden = await _service.RunAsync();
        await _settings.UpdatePreferencesAsync(p => p with { HiddenAnalysisFeatures = [] });
        var shown = await _service.RunAsync();

        Assert.True(hidden.FromCache);
        Assert.True(shown.FromCache);
        Assert.Same(before.Result, hidden.Result);
        Assert.Same(before.Result, shown.Result);
        Assert.Equal(reads, _days.RangeReads);
    }

    [Fact]
    public async Task A_restore_of_health_values_only_runs_again()
    {
        await _service.RunAsync();

        _days.Days.Clear();
        _healthChanges.Notify();
        var after = await _service.RunAsync();

        Assert.False(after.FromCache);
        Assert.Equal(0, after.Stats.HealthDays);
    }

    [Fact]
    public async Task A_failed_run_is_not_kept()
    {
        _entries.FailWith = new InvalidOperationException("disk");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RunAsync());

        _entries.FailWith = null;
        var run = await _service.RunAsync();

        Assert.False(run.FromCache);
        Assert.True(run.Result.Progress.Unlocked);
        Assert.Equal(2, _entries.RangeOfModulesQueries);
    }

    [Fact]
    public async Task Unreadable_entries_are_passed_on()
    {
        _entries.Unreadable = 3;

        var run = await _service.RunAsync();

        Assert.Equal(3, run.SkippedEntries);
    }

    [Fact]
    public async Task Health_values_stay_out_while_health_connect_is_off()
    {
        await _healthSettings.SaveAsync(HealthSettings.Defaults with { Enabled = false });

        var run = await _service.RunAsync();

        Assert.Equal(0, run.Stats.HealthDays);
        Assert.DoesNotContain(run.Result.Family, h => h.Key.StartsWith("hc.", StringComparison.Ordinal));
    }
}
