using System.Diagnostics;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;

namespace Neapnote.Core.Analysis;

/// <summary>
/// Loads what the analysis reads and runs it off the UI thread. The result is kept until an entry,
/// a health value or the day changes, or another set of modules or the heart switch applies; order and detail level
/// never count. Only the result is kept, not the decrypted entries. Core does not log; the caller handles failures and
/// logs only their type, and a failed run is not kept.
/// </summary>
public sealed class AnalysisService(
    IEntryRepository entries,
    HealthDayStore healthDays,
    HealthSettingsStore healthSettings,
    IAppSettingsService settings,
    IClock clock,
    EntryChanges entryChanges,
    HealthValueChanges healthChanges)
{
    private readonly SharedLoad<AnalysisKey, AnalysisRun> _last = new(entryChanges, healthChanges);

    public async Task<AnalysisRun> RunAsync(CancellationToken cancellationToken = default)
    {
        await settings.EnsureLoadedAsync(cancellationToken);
        var enabled = AnalysisInput.EnabledOf(settings.Current.Modules);
        var heart = (await healthSettings.LoadAsync(cancellationToken)).HeartEnabled;
        // One instant for the key and the run, so both see the same day.
        var now = clock.UtcNow;
        var key = new AnalysisKey(clock.ToLocalDay(now), AnalysisKey.MaskOf(enabled), heart);

        var loaded = false;
        var run = await _last.GetAsync(key, ct =>
        {
            loaded = true;
            return LoadAndRunAsync(now, key.Today, enabled, heart, ct);
        }, cancellationToken);
        return loaded ? run : run with { FromCache = true };
    }

    private async Task<AnalysisRun> LoadAndRunAsync(DateTimeOffset now, DateOnly today, IReadOnlySet<ModuleId> enabled, bool heart,
        CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        var first = today.AddDays(-(AnalysisRules.RangeDays - 1));
        var entriesTask = entries.GetRangeOfModulesAsync(first, today, AnalysisModules.ToLoad(enabled),
            AnalysisModules.Always, cancellationToken);
        var healthTask = healthDays.GetRangeAsync(first, today, cancellationToken);
        await Task.WhenAll(entriesTask, healthTask);
        var (loadedEntries, loadedDays) = (await entriesTask, await healthTask);
        var loadMs = (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        var input = new AnalysisInput(now, clock.LocalTimeZone, loadedEntries.Entries, loadedDays.Days,
            enabled, heart);
        var (result, stats) = await Task.Run(() =>
        {
            var r = AnalysisEngine.Run(input, out var s);
            return (r, s);
        }, cancellationToken);

        return new AnalysisRun(result, loadedEntries.SkippedIds, enabled.Contains(ModuleId.Crash),
            new AnalysisRunStats(loadedEntries.Entries.Count, loadedDays.Days.Count, stats.Features, stats.Hypotheses,
                loadMs, stats.FeaturesMs, stats.StatisticsMs, stats.ReviewCrashes, stats.ReviewMs));
    }

    /// <param name="Modules">The enabled modules as bits of <see cref="ModuleId"/>.</param>
    private readonly record struct AnalysisKey(DateOnly Today, int Modules, bool Heart)
    {
        public static int MaskOf(IEnumerable<ModuleId> modules) => modules.Aggregate(0, (mask, m) => mask | 1 << (int)m);
    }
}

/// <summary>One analysis with what the page shows besides the result.</summary>
/// <param name="SkippedIds">Stored entries of the loaded modules that could not be read, as in <see cref="EntryQueryResult"/>.</param>
/// <param name="CrashModuleEnabled">Recorded crashes count also while the module is off; the page says so.</param>
/// <param name="FromCache">The kept result of an earlier run; <see cref="Stats"/> are that run's.</param>
public sealed record AnalysisRun(
    AnalysisResult Result,
    IReadOnlyList<string> SkippedIds,
    bool CrashModuleEnabled,
    AnalysisRunStats Stats,
    bool FromCache = false)
{
    public int SkippedEntries => SkippedIds.Count;
}

/// <summary>Counts and durations of one run, for the log only.</summary>
public sealed record AnalysisRunStats(
    int Entries,
    int HealthDays,
    int Features,
    int Hypotheses,
    long LoadMs,
    long FeaturesMs,
    long StatisticsMs,
    int ReviewCrashes,
    long ReviewMs);
