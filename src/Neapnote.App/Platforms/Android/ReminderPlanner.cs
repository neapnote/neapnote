using Android.App;
using Android.Content;
using Neapnote.Core.Platform;
using Neapnote.Core.Reminders;

namespace Neapnote.App;

/// <summary>Plans the one alarm of the reminder. Every call replaces the previous one.</summary>
internal static class ReminderPlanner
{
    private const int RequestCode = 1;

    /// <param name="notBeforeDay">Skips the reminders of earlier local days; only the app passes it, receivers plan without.</param>
    public static void Plan(Context context, ReminderConfig config, DateOnly? notBeforeDay = null)
    {
        var alarms = (AlarmManager)context.GetSystemService(Context.AlarmService)!;
        var intent = new Intent(context, typeof(ReminderAlarmReceiver));
        var pending = PendingIntent.GetBroadcast(
            context, RequestCode, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;

        if (!config.Enabled)
        {
            alarms.Cancel(pending);
            return;
        }

        // A running process keeps the old zone otherwise.
        TimeZoneInfo.ClearCachedData();
        IClock clock = new SystemClock();
        var next = ReminderSchedule.NextOccurrence(clock.UtcNow, config.Time, clock.LocalTimeZone, notBeforeDay);

        // Inexact on purpose: a reminder may move a little in Doze and needs no exact-alarm permission.
        alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, next.ToUnixTimeMilliseconds(), pending);
    }
}
