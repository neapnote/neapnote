using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Ui.Components;
using Neapnote.Ui.Crash;
using Neapnote.Ui.Health;
using Neapnote.Ui.History;
using Neapnote.Ui.Tour;

namespace Neapnote.Ui.Backup;

/// <summary>
/// Restores a backup within the running app. Both save waiting autosaves first, before the safety
/// copy is made. Replacing also closes their sessions, so that nothing typed lands on the restored data afterwards;
/// merging keeps them open (the device's data stays, and what is typed belongs to it). Afterwards every state of this
/// session that refers to the old data is forgotten and the app goes to Today, which shows a short notice once.
/// </summary>
public sealed class RestoreCoordinator(
    PendingSaves pending,
    BackupRestorer restorer,
    CrashState crash,
    HistorySession history,
    TagPickerSession tagPickers,
    TourState tour,
    RestoreNotice notice,
    IHapticsService haptics,
    IAppSettingsService settings,
    NavigationManager navigation,
    HealthSyncCoordinator healthSync,
    IScreenAwake screenAwake,
    ILogger<RestoreCoordinator> logger)
{
    /// <exception cref="BackupException">The safety copy failed or there is not enough room; nothing was changed.</exception>
    public async Task<RestoreResult> ReplaceAsync(BackupData data, CancellationToken cancellationToken = default)
    {
        // Before the safety copy (made inside the replace): what was typed must be in it. A failed save does not stop
        // the restore; the data is replaced anyway.
        foreach (var errorType in await pending.FlushAndCloseAllAsync())
        {
            RestoreLog.FlushBeforeRestoreFailed(logger, errorType);
        }

        RestoreResult result;
        // No sync while the values and the sync state are replaced; one run afterwards computes the days and syncs.
        // The screen stays on (a year of values takes about 1.5 minutes on a phone), released also after a failure.
        using (screenAwake.KeepOn())
        await using (await healthSync.SuspendAsync())
        {
            result = await restorer.ReplaceAsync(data, cancellationToken);
        }

        notice.Set(result);
        await FinishAsync();
        return result;
    }

    /// <summary>Saves waiting autosaves, then plans the merge, for the preview.</summary>
    public async Task<MergePlan> PlanMergeAsync(BackupData data, CancellationToken cancellationToken = default)
    {
        await pending.FlushAllAsync();
        return await restorer.PlanMergeAsync(data, cancellationToken);
    }

    /// <exception cref="BackupException">The safety copy failed or there is not enough room; nothing was changed.</exception>
    public async Task<MergeSummary> MergeAsync(BackupData data, CancellationToken cancellationToken = default)
    {
        await pending.FlushAllAsync();
        MergeSummary summary;
        using (screenAwake.KeepOn())
        await using (await healthSync.SuspendAsync())
        {
            summary = await restorer.MergeAsync(data, cancellationToken);
        }

        notice.Set(summary);
        await FinishAsync();
        return summary;
    }

    /// <summary>
    /// The data is already replaced or merged: a failing step here must not make the page report "nothing changed",
    /// and must not skip the steps after it. Each one runs on its own; going to Today always happens.
    /// </summary>
    private async Task FinishAsync()
    {
        Run("history", history.Reset);
        Run("tagPickers", tagPickers.Reset);
        Run("tour", tour.End);
        try
        {
            await crash.ResetAsync();
        }
        catch (Exception ex)
        {
            RestoreLog.AfterRestoreFailed(logger, "crash", ex.GetType().Name);
        }

        if (settings.Current.Preferences.HapticsEnabled)
        {
            Run("haptics", () => haptics.Perform(HapticKind.Confirm));
        }

        navigation.NavigateTo("", replace: true);
    }

    private void Run(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            RestoreLog.AfterRestoreFailed(logger, step, ex.GetType().Name);
        }
    }
}
