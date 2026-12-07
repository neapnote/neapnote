using Neapnote.Core.Settings;

namespace Neapnote.Core.Backup;

/// <summary>What a restore takes over from the file and what stays with the device.</summary>
public static class BackupPreferences
{
    /// <summary>
    /// The preferences come from the backup, with one exception: the disclaimer consent is never taken from a
    /// file. It stays as the device has it, so a restored backup cannot confirm the disclaimer for someone else, and
    /// a fresh device asks once. The onboarding flag does come from the backup, so a restore on a fresh device does
    /// not repeat the onboarding. A backup without readable preferences yields the defaults.
    /// </summary>
    public static BackupData ForRestore(BackupData data, AppPreferences device)
    {
        data.Settings.TryGetValue(AppSettingsService.PreferencesKey, out var json);
        var restored = (AppSettingsService.ParsePreferences(json) ?? AppPreferences.Default)
            with { DisclaimerAcceptedUtc = device.DisclaimerAcceptedUtc };

        var settings = new Dictionary<string, string>(data.Settings, StringComparer.Ordinal)
        {
            [AppSettingsService.PreferencesKey] = AppSettingsService.SerializePreferences(restored),
        };
        return data with { Settings = settings };
    }
}
