using Neapnote.Core.Settings;

namespace Neapnote.Core.Reminders;

/// <summary>
/// Everything the background part of the reminder knows. It is stored in plain text outside the encrypted settings,
/// so it must never hold anything else, and nothing about entries.
/// </summary>
/// <param name="Culture">The chosen language, or <c>null</c> to follow the device.</param>
public sealed record ReminderConfig(bool Enabled, TimeOnly Time, string? Culture)
{
    /// <summary>The version of the stored form.</summary>
    public const int StoredVersion = 1;

    public static ReminderConfig Off { get; } = new(false, AppPreferences.DefaultReminderTime, null);

    public static ReminderConfig From(AppPreferences preferences) =>
        new(preferences.ReminderEnabled, preferences.EffectiveReminderTime, preferences.Culture);

    /// <summary>Reads the stored form. Anything unexpected counts as off: no reminder rather than a wrong one.</summary>
    public static ReminderConfig FromStored(int version, bool enabled, int hour, int minute, string? culture) =>
        version == StoredVersion && hour is >= 0 and <= 23 && minute is >= 0 and <= 59
            ? new ReminderConfig(enabled, new TimeOnly(hour, minute), string.IsNullOrWhiteSpace(culture) ? null : culture)
            : Off;
}
