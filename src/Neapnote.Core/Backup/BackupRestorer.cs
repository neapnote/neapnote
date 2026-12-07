using Neapnote.Core.Settings;

namespace Neapnote.Core.Backup;

/// <summary>
/// Restores a backup into the running app: keeps what belongs to this device, replaces the data, and makes the
/// settings caches load again. <see cref="IAppSettingsService.Changed"/> then lets the language and the reminder
/// follow the restored preferences.
/// </summary>
public sealed class BackupRestorer(IBackupService backup, IAppSettingsService settings, WallpaperImageStore wallpaper)
{
    /// <summary>
    /// Applies <see cref="BackupPreferences.ForRestore"/>, replaces everything and reloads the cached settings.
    /// </summary>
    public async Task<RestoreResult> ReplaceAsync(BackupData data, CancellationToken cancellationToken = default)
    {
        await settings.EnsureLoadedAsync(cancellationToken);
        var prepared = BackupPreferences.ForRestore(data, settings.Current.Preferences);

        var result = await backup.ReplaceAsync(prepared, cancellationToken);

        // The data is restored from here on; a failing reload must not look like a failed restore.
        await wallpaper.ReloadAsync(CancellationToken.None);
        await settings.ReloadAsync(CancellationToken.None);
        return result;
    }

    /// <summary>What merging <paramref name="data"/> into the current device would add and leave out.</summary>
    public async Task<MergePlan> PlanMergeAsync(BackupData data, CancellationToken cancellationToken = default)
    {
        await settings.EnsureLoadedAsync(cancellationToken);
        var device = await backup.ReadDeviceEntriesAsync(data.HealthSamples, cancellationToken);
        return BackupMerger.Plan(data, device, settings.Current);
    }

    /// <summary>
    /// Plans again against the current device, adds what is missing and reloads the cached settings (custom tags,
    /// picture). Preferences and modules stay with the device.
    /// </summary>
    public async Task<MergeSummary> MergeAsync(BackupData data, CancellationToken cancellationToken = default)
    {
        var plan = await PlanMergeAsync(data, cancellationToken);
        await backup.MergeAsync(plan, cancellationToken);

        await wallpaper.ReloadAsync(CancellationToken.None);
        await settings.ReloadAsync(CancellationToken.None);
        return plan.Summary;
    }
}
