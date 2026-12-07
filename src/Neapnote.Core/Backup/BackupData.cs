using Neapnote.Core.Entries;
using Neapnote.Core.Health;

namespace Neapnote.Core.Backup;

/// <summary>What the user sees before choosing replace or merge. Counts and dates only.</summary>
/// <param name="HealthDayCount">Days with a stored day value or a raw value from Health Connect.</param>
public sealed record BackupPreview(
    DateTimeOffset CreatedUtc,
    int EntryCount,
    DateOnly? FirstDay,
    DateOnly? LastDay,
    int CrashCount,
    bool HasWallpaperImage,
    int HealthDayCount = 0);

/// <summary>A backup that passed validation: payloads are migrated to the current versions.</summary>
/// <param name="HealthSamples">Raw Health Connect values, checked like a sync checks them.</param>
/// <param name="HealthDays">Stored day values, including days without raw values.</param>
public sealed record BackupData(
    DateTimeOffset CreatedUtc,
    IReadOnlyList<Entry> Entries,
    IReadOnlyDictionary<string, string> Settings,
    IReadOnlyList<HealthSample> HealthSamples,
    IReadOnlyList<HealthDay> HealthDays)
{
    /// <summary>
    /// Whether the file says anything about Health Connect: its settings, raw values or day values. A file that does
    /// not leaves everything about Health Connect on the device when it replaces the data.
    /// </summary>
    public bool HasHealth =>
        HealthSamples.Count > 0 || HealthDays.Count > 0 || Settings.ContainsKey(HealthSettingsStore.SettingsKey);

    /// <summary>Days with a day value or a raw value.</summary>
    public int HealthDayCount() =>
        HealthDays.Select(d => d.Day).Concat(HealthSamples.Select(s => s.Day)).Distinct().Count();

    public BackupPreview Preview()
    {
        DateOnly? first = null;
        DateOnly? last = null;
        var crashes = 0;
        foreach (var entry in Entries)
        {
            if (first is null || entry.Day < first)
            {
                first = entry.Day;
            }

            if (last is null || entry.Day > last)
            {
                last = entry.Day;
            }

            if (entry.Module == Modules.ModuleId.Crash)
            {
                crashes++;
            }
        }

        return new BackupPreview(CreatedUtc, Entries.Count, first, last, crashes,
            Settings.ContainsKey(BackupFormat.WallpaperSettingKey), HealthDayCount());
    }
}
