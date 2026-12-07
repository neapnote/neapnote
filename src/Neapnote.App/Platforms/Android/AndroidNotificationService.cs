using Android.Content;
using Android.Content.PM;
using Neapnote.Core.Platform;
using Neapnote.Core.Reminders;
using AndroidSettings = Android.Provider.Settings;
using Application = Android.App.Application;

namespace Neapnote.App;

/// <summary>The daily reminder on Android.</summary>
internal sealed class AndroidNotificationService : INotificationService
{
    private static Context Context => Application.Context;

    public bool IsAvailable => true;

    public event Action? PermissionMayHaveChanged;

    /// <summary>Called on resume: the person may come back from the system settings.</summary>
    public void RaisePermissionMayHaveChanged() => PermissionMayHaveChanged?.Invoke();

    public Task<bool> IsPermissionGrantedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(ReminderNotifier.CanNotify(Context));

    public async Task<bool> RequestPermissionAsync(CancellationToken cancellationToken = default)
    {
        // Below Android 13 there is no dialog: notifications are allowed unless turned off in the system.
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.PostNotifications>);
        }

        return ReminderNotifier.CanNotify(Context);
    }

    public Task OpenSystemSettingsAsync(CancellationToken cancellationToken = default)
    {
        var intent = new Intent(AndroidSettings.ActionAppNotificationSettings)
            .PutExtra(AndroidSettings.ExtraAppPackage, Context.PackageName)
            .AddFlags(ActivityFlags.NewTask);
        Context.StartActivity(intent);
        return Task.CompletedTask;
    }

    public Task ApplyReminderAsync(ReminderConfig config, DateOnly? notBeforeDay = null, CancellationToken cancellationToken = default) => Task.Run(
        () =>
        {
            // The copy first: everything after it can be repeated from it, and the next start overwrites all of it.
            ReminderStore.Write(Context, config);
            SetRescheduleReceiverEnabled(config.Enabled);
            if (config.Enabled)
            {
                ReminderNotifier.EnsureChannel(Context, config);
            }
            else
            {
                ReminderNotifier.Dismiss(Context);
            }

            ReminderPlanner.Plan(Context, config, notBeforeDay);

            // A recorded day needs no reminder, so one already shown goes away. After planning, because the alarm
            // replaced there could otherwise still fire in between and show it again.
            if (config.Enabled && notBeforeDay is not null)
            {
                ReminderNotifier.Dismiss(Context);
            }
        },
        cancellationToken);

    private static void SetRescheduleReceiverEnabled(bool enabled) =>
        Context.PackageManager!.SetComponentEnabledSetting(
            new ComponentName(Context, Java.Lang.Class.FromType(typeof(ReminderRescheduleReceiver))),
            enabled ? ComponentEnabledState.Enabled : ComponentEnabledState.Disabled,
            ComponentEnableOption.DontKillApp);
}
