using System.Globalization;
using Microsoft.Extensions.Localization;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Reminders;

/// <summary>
/// The texts of the notification. They are resolved in the language of the stored reminder copy: in the background the
/// encrypted settings are not loaded, so the usual localizer, which follows <see cref="Localization.CultureService"/>,
/// does not know the language.
/// </summary>
public sealed record ReminderTexts(string Title, string Text, string ChannelName, string ChannelDescription)
{
    public static ReminderTexts Resolve(IStringLocalizerFactory factory, string? culture, CultureInfo systemCulture)
    {
        var localizer = factory.Create(typeof(Strings));
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = UiCultures.Resolve(culture, systemCulture);
            return new ReminderTexts(
                localizer["Reminder_NotificationTitle"],
                localizer["Reminder_NotificationText"],
                localizer["Reminder_ChannelName"],
                localizer["Reminder_ChannelDesc"]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
