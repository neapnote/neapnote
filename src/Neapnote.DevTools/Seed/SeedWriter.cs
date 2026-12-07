using Neapnote.Core.CheckIn;
using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;

namespace Neapnote.DevTools.Seed;

public enum SeedOutcome
{
    Written,

    /// <summary>Entries exist and replacing was not confirmed; nothing was changed.</summary>
    ExistingData,
}

public enum SeedPhase
{
    Deleting,
    Tags,
    Writing,
    Modules,
}

/// <summary>Where the writer is; <see cref="Done"/> of <see cref="Total"/> counts entries in the phases that have many.</summary>
public readonly record struct SeedProgress(SeedPhase Phase, int Done, int Total);

/// <param name="Written">Entries stored.</param>
/// <param name="Deleted">Entries removed before.</param>
/// <param name="Unreadable">Stored entries that cannot be read; they are never touched.</param>
/// <param name="HealthDaysWritten">Health Connect day rows written or completed.</param>
/// <param name="HealthEnabled">Whether Health Connect is on; while off, the written values stay hidden.</param>
public sealed record SeedResult(SeedOutcome Outcome, int Written, int Deleted, int Unreadable, int HealthDaysWritten = 0,
    bool HealthEnabled = true);

/// <summary>
/// Stores sample data through the normal repositories, so it is encrypted and validated like real entries. It never
/// mixes into existing data: with entries present it only writes after the caller confirmed replacing them.
/// Health Connect day values (<see cref="SeedHealth"/>) go straight into <c>health_days</c>, without raw values, so a
/// recomputation leaves them as they are. They never cover a (day, kind) with raw values and never
/// overwrite a stored value; "Delete read values" removes them. The writer switches nothing on.
/// </summary>
public sealed class SeedWriter(
    IEntryRepository entries,
    IAppSettingsService settings,
    IClock clock,
    IHealthDayRepository? healthDays = null,
    IHealthSampleRepository? healthSamples = null,
    HealthSettingsStore? healthSettings = null)
{
    private const int Step = 20;

    private static readonly DateOnly Last = new(9999, 12, 31);

    /// <summary>The number of readable and unreadable entries.</summary>
    public async Task<(int Readable, int Unreadable)> CountAsync(CancellationToken cancellationToken = default)
    {
        var all = await entries.GetRangeAsync(CheckInDay.Earliest, Last, cancellationToken);
        return (all.Entries.Count, all.SkippedCount);
    }

    /// <param name="analysisEffect">
    /// Writes <see cref="SeedEffects.AnalysisDays"/> days with a known effect for the analysis instead of
    /// <paramref name="days"/> plain days.
    /// </param>
    public async Task<SeedResult> WriteAsync(
        int days, int seed, bool replaceExisting, bool enableAllModules, IProgress<SeedProgress>? progress = null,
        CancellationToken cancellationToken = default, bool analysisEffect = false)
    {
        var existing = await entries.GetRangeAsync(CheckInDay.Earliest, Last, cancellationToken);
        if (existing.Entries.Count > 0 && !replaceExisting)
        {
            return new SeedResult(SeedOutcome.ExistingData, 0, 0, existing.SkippedCount);
        }

        var deleted = 0;
        foreach (var entry in existing.Entries)
        {
            if (deleted % Step == 0)
            {
                progress?.Report(new SeedProgress(SeedPhase.Deleting, deleted, existing.Entries.Count));
            }

            if (await entries.DeleteAsync(entry.Id, cancellationToken))
            {
                deleted++;
            }
        }

        progress?.Report(new SeedProgress(SeedPhase.Tags, 0, 0));
        await settings.EnsureLoadedAsync(cancellationToken);
        var tagIds = await EnsureTagsAsync(cancellationToken);
        var options = analysisEffect
            ? SeedEffects.AnalysisEffect(clock.UtcNow, clock.LocalTimeZone, seed)
            : new SeedOptions(clock.UtcNow, clock.LocalTimeZone, days, seed);
        var plan = SeedGenerator.Generate(options, tagIds);
        for (var i = 0; i < plan.Entries.Count; i++)
        {
            if (i % Step == 0)
            {
                progress?.Report(new SeedProgress(SeedPhase.Writing, i, plan.Entries.Count));
            }

            await entries.SaveAsync(plan.Entries[i], cancellationToken);
        }

        if (enableAllModules)
        {
            progress?.Report(new SeedProgress(SeedPhase.Modules, 0, 0));
            await settings.SaveModulesAsync(
                [.. settings.Current.Modules.Select(m => m with { Enabled = true })], cancellationToken);
        }

        var health = await WriteHealthDaysAsync(SeedHealth.Generate(options, plan.Entries), cancellationToken);
        var healthEnabled = healthSettings is null || await healthSettings.IsEnabledAsync(cancellationToken);
        return new SeedResult(SeedOutcome.Written, plan.Entries.Count, deleted, existing.SkippedCount, health, healthEnabled);
    }

    /// <summary>Completes the stored day values with the generated ones; returns the rows written.</summary>
    private async Task<int> WriteHealthDaysAsync(IReadOnlyList<HealthDay> generated, CancellationToken cancellationToken)
    {
        if (healthDays is null || healthSamples is null || generated.Count == 0)
        {
            return 0;
        }

        var (from, to) = (generated[0].Day, generated[^1].Day);
        var stored = (await healthDays.GetRangeAsync(from, to, cancellationToken)).Days.ToDictionary(d => d.Day);
        var covered = (await healthSamples.GetCoverageAsync(from, to, cancellationToken)).ToHashSet();
        var write = new List<HealthDay>();
        foreach (var day in generated)
        {
            var current = stored.GetValueOrDefault(day.Day) ?? new HealthDay(day.Day);
            var merged = current;
            foreach (var kind in HealthKinds.All.Where(k => day.HasField(k) && !current.HasField(k) && !covered.Contains((day.Day, k))))
            {
                merged = merged.WithFieldOf(day, kind);
            }

            if (merged != current)
            {
                write.Add(merged);
            }
        }

        if (write.Count > 0)
        {
            // The repository reports the change (HealthValueChanges), so open pages read the values again.
            await healthDays.WriteDaysAsync(write, cancellationToken);
        }

        return write.Count;
    }

    /// <summary>Creates the sample tags (or finds them by name) and sets their hidden state; returns the ids by name.</summary>
    private async Task<Dictionary<string, string>> EnsureTagsAsync(CancellationToken cancellationToken)
    {
        var ids = new Dictionary<string, string>();
        foreach (var tag in SeedTags.Custom)
        {
            var existing = settings.Current.CustomTagsFor(tag.Module, tag.FieldKey)
                .FirstOrDefault(t => string.Equals(t.Label, tag.Name, StringComparison.OrdinalIgnoreCase));
            var id = existing?.Id
                ?? (await settings.AddCustomTagAsync(tag.Module, tag.FieldKey, tag.Name, [], cancellationToken: cancellationToken)).Tag!.Id;
            ids[tag.Name] = id;
            if (existing is null || existing.Hidden != tag.Hidden)
            {
                await settings.SetTagHiddenAsync(tag.Module, tag.FieldKey, id, tag.Hidden, cancellationToken);
            }
        }

        foreach (var hidden in SeedTags.HiddenCatalog)
        {
            await settings.SetTagHiddenAsync(hidden.Module, hidden.FieldKey, hidden.TagId, true, cancellationToken);
        }

        return ids;
    }
}
