using Android.Content;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Neapnote.App;

/// <summary>
/// Both receivers read only the plain-text copy; they never open the database and decrypt nothing. They work briefly
/// and synchronously, and a failure must not crash the app in the background. The fixed Java names keep planned
/// alarms valid across updates.
/// </summary>
[BroadcastReceiver(Name = "app.neapnote.ReminderAlarmReceiver", Exported = false)]
internal sealed class ReminderAlarmReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
        {
            return;
        }

        var logger = ReminderHostLog.Create();
        try
        {
            var config = ReminderStore.Read(context);
            if (!config.Enabled)
            {
                return;
            }

            // The next day comes first: it must not depend on whether showing this one works.
            ReminderPlanner.Plan(context, config);
            if (ReminderNotifier.CanNotify(context))
            {
                ReminderNotifier.Show(context, config);
            }
            else
            {
                ReminderHostLog.NotShown(logger);
            }
        }
        catch (Exception ex)
        {
            ReminderHostLog.ReceiverFailed(logger, ex.GetType().Name);
        }
    }
}

/// <summary>
/// Android forgets alarms on a restart, and a planned moment no longer fits after a change of zone or clock.
/// Off in the manifest and enabled only while the reminder is on, so that it starts no process otherwise.
/// </summary>
[BroadcastReceiver(Name = "app.neapnote.ReminderRescheduleReceiver", Exported = false, Enabled = false)]
[Android.App.IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced, Intent.ActionTimezoneChanged, Intent.ActionTimeChanged])]
internal sealed class ReminderRescheduleReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
        {
            return;
        }

        try
        {
            // Plans ahead only: a reminder missed while the device was off is not made up for.
            var config = ReminderStore.Read(context);
            if (config.Enabled)
            {
                ReminderPlanner.Plan(context, config);
            }
        }
        catch (Exception ex)
        {
            ReminderHostLog.ReceiverFailed(ReminderHostLog.Create(), ex.GetType().Name);
        }
    }
}

/// <summary>Only events and error types: time and language of the reminder are settings values.</summary>
internal static partial class ReminderHostLog
{
    public static ILogger Create() =>
        IPlatformApplication.Current?.Services.GetService<ILoggerFactory>()?.CreateLogger("Neapnote.App.Reminder")
        ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    [LoggerMessage(EventId = 4102, Level = LogLevel.Warning, Message = "A reminder receiver failed with {ErrorType}.")]
    public static partial void ReceiverFailed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 4103, Level = LogLevel.Debug, Message = "The reminder was not shown: notifications are off.")]
    public static partial void NotShown(ILogger logger);
}
