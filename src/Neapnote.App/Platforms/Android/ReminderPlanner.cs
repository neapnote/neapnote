using Android.App;
using Android.Content;
using Neapnote.Core.Platform;
using Neapnote.Core.Reminders;

namespace Neapnote.App;

/// <summary>
/// Plans the two alarms of the reminder: a windowed one that comes at most ten minutes late, and an idle fallback.
/// Every call replaces both previous ones.
/// </summary>
internal static class ReminderPlanner
{
    // The fallback keeps the request code of the former single alarm, so an alarm planned before an update stays valid.
    private const int FallbackRequestCode = 1;
    private const int WindowRequestCode = 2;

    // The shortest window Android grants without the exact-alarm permission. Without a window it picks one itself,
    // up to an hour for an alarm planned a day ahead, and delivers near its end.
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    // Later than the end of the window: when the windowed alarm fires, the fallback is not yet due and the new plan
    // replaces it, so a normal day wakes the app once.
    private static readonly TimeSpan FallbackDelay = TimeSpan.FromMinutes(15);

    /// <param name="notBeforeDay">Skips the reminders of earlier local days; only the app passes it, receivers plan without.</param>
    public static void Plan(Context context, ReminderConfig config, DateOnly? notBeforeDay = null)
    {
        var alarms = (AlarmManager)context.GetSystemService(Context.AlarmService)!;
        var window = Pending(context, WindowRequestCode);
        var fallback = Pending(context, FallbackRequestCode);

        if (!config.Enabled)
        {
            alarms.Cancel(window);
            alarms.Cancel(fallback);
            return;
        }

        // A running process keeps the old zone otherwise.
        TimeZoneInfo.ClearCachedData();
        IClock clock = new SystemClock();
        var next = ReminderSchedule.NextOccurrence(clock.UtcNow, config.Time, clock.LocalTimeZone, notBeforeDay);

        // Neither needs the exact-alarm permission. The windowed alarm waits in Doze until the next maintenance
        // window; the fallback may fire while idle, but Android places it within up to an hour.
        alarms.SetWindow(AlarmType.RtcWakeup, next.ToUnixTimeMilliseconds(), (long)Window.TotalMilliseconds, window);
        alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, (next + FallbackDelay).ToUnixTimeMilliseconds(), fallback);
    }

    private static PendingIntent Pending(Context context, int requestCode) =>
        PendingIntent.GetBroadcast(
            context,
            requestCode,
            new Intent(context, typeof(ReminderAlarmReceiver)),
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
}
