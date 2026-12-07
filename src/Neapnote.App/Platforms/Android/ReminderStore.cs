using Android.Content;
using Neapnote.Core.Reminders;

namespace Neapnote.App;

/// <summary>
/// The plain-text copy for the background receivers. It holds exactly the fields of
/// <see cref="ReminderConfig"/> and never anything about entries; <c>AppPreferences</c> stays authoritative.
/// </summary>
internal static class ReminderStore
{
    private const string FileName = "reminder_schedule";
    private const string VersionKey = "version";
    private const string EnabledKey = "enabled";
    private const string HourKey = "hour";
    private const string MinuteKey = "minute";
    private const string CultureKey = "culture";

    public static ReminderConfig Read(Context context)
    {
        var preferences = context.GetSharedPreferences(FileName, FileCreationMode.Private)!;
        return ReminderConfig.FromStored(
            preferences.GetInt(VersionKey, 0),
            preferences.GetBoolean(EnabledKey, false),
            preferences.GetInt(HourKey, -1),
            preferences.GetInt(MinuteKey, -1),
            preferences.GetString(CultureKey, null));
    }

    /// <summary>Synchronous: the process may end right after this, and the alarm that follows relies on the copy.</summary>
    public static void Write(Context context, ReminderConfig config)
    {
        var editor = context.GetSharedPreferences(FileName, FileCreationMode.Private)!.Edit()!;
        editor.Clear();
        editor.PutInt(VersionKey, ReminderConfig.StoredVersion);
        editor.PutBoolean(EnabledKey, config.Enabled);
        editor.PutInt(HourKey, config.Time.Hour);
        editor.PutInt(MinuteKey, config.Time.Minute);
        if (config.Culture is { } culture)
        {
            editor.PutString(CultureKey, culture);
        }

        if (!editor.Commit())
        {
            throw new IOException("The reminder copy could not be written.");
        }
    }
}
