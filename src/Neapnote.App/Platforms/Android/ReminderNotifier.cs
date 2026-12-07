using System.Globalization;
using Android.App;
using Android.Content;
using AndroidX.Core.App;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Neapnote.Core.Reminders;
using Neapnote.Ui.Reminders;

namespace Neapnote.App;

/// <summary>The silent notification of the reminder. The text is always the same and holds no data.</summary>
internal static class ReminderNotifier
{
    private const string ChannelId = "daily_reminder";
    private const int NotificationId = 1;

    /// <summary>Whether a notification would appear: permission, notifications of the app, and the channel.</summary>
    public static bool CanNotify(Context context)
    {
        if (!NotificationManagerCompat.From(context)!.AreNotificationsEnabled())
        {
            return false;
        }

        var channel = ((NotificationManager)context.GetSystemService(Context.NotificationService)!).GetNotificationChannel(ChannelId);
        return channel is null || channel.Importance != NotificationImportance.None;
    }

    /// <summary>Creates the channel or, after a language change, renames it. Android keeps what the person set for it.</summary>
    public static void EnsureChannel(Context context, ReminderConfig config)
    {
        var texts = Texts(config);
        var channel = new NotificationChannel(ChannelId, texts.ChannelName, NotificationImportance.Low)
        {
            Description = texts.ChannelDescription,
        };
        channel.SetSound(null, null);
        channel.EnableVibration(false);
        ((NotificationManager)context.GetSystemService(Context.NotificationService)!).CreateNotificationChannel(channel);
    }

    public static void Show(Context context, ReminderConfig config)
    {
        EnsureChannel(context, config);
        var texts = Texts(config);

        var open = new Intent(context, typeof(MainActivity));
        var pending = PendingIntent.GetActivity(
            context, 0, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var notification = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_reminder)!
            .SetContentTitle(texts.Title)!
            .SetContentText(texts.Text)!
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(texts.Text))!
            .SetContentIntent(pending)!
            .SetAutoCancel(true)!
            .SetSilent(true)!
            .Build()!;
        NotificationManagerCompat.From(context)!.Notify(NotificationId, notification);
    }

    public static void Dismiss(Context context) => NotificationManagerCompat.From(context)!.Cancel(NotificationId);

    private static ReminderTexts Texts(ReminderConfig config)
    {
        var factory = IPlatformApplication.Current!.Services.GetRequiredService<IStringLocalizerFactory>();
        return ReminderTexts.Resolve(factory, config.Culture, CultureInfo.CurrentUICulture);
    }
}
