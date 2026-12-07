using Neapnote.Core.Health;

namespace Neapnote.Core.Backup;

/// <summary>
/// <param name="File">The finished <c>.neapbak</c>: encrypted, safe to hand to the share dialog.</param>
/// <param name="EntryCount">Entries in the file.</param>
/// <param name="SkippedCount">Stored records that could not be read and are therefore not in the file.</param>
/// <param name="HealthDayCount">Days with a day value or raw values from Health Connect in the file.</param>
/// <param name="RawTrimmed">
/// The size limit left out raw values younger than <see cref="BackupFormat.RawHealthMonths"/> months; their days
/// have only their day values. Rare (several sources with heart rate).
/// </param>
/// <param name="RawFromDay">The first day with raw values in the file, when <paramref name="RawTrimmed"/>.</param>
/// </summary>
public sealed record BackupExportResult(byte[] File, int EntryCount, int SkippedCount, int HealthDayCount = 0,
    bool RawTrimmed = false, DateOnly? RawFromDay = null);

/// <param name="EntriesWritten">Entries now stored.</param>
/// <param name="SettingsWritten">Settings now stored (reserved <c>sys.*</c> values are never part of it).</param>
/// <param name="HealthDays">Days with health values taken from the file; 0 when the device kept its own.</param>
public sealed record RestoreResult(int EntriesWritten, int SettingsWritten, int HealthDays = 0);

/// <param name="EntriesAdded">Entries of the file now stored next to the device's.</param>
/// <param name="SettingsWritten">Settings written (custom tags, picture); preferences and modules stay.</param>
/// <param name="HealthSamplesAdded">Raw health values of the file now stored.</param>
/// <param name="HealthDaysWritten">Day values added or filled from the file.</param>
public sealed record MergeResult(int EntriesAdded, int SettingsWritten, int HealthSamplesAdded = 0, int HealthDaysWritten = 0);

/// <summary>Export and restore of <c>.neapbak</c> files.</summary>
public interface IBackupService
{
    /// <summary>
    /// Reads all entries and the backed-up settings, encrypts them under <paramref name="passphrase"/>.
    /// <paramref name="includeWallpaper"/> adds the own background picture.
    /// </summary>
    /// <exception cref="BackupException"><see cref="BackupFailure.TooLarge"/> if the result could not be restored.</exception>
    Task<BackupExportResult> ExportAsync(string passphrase, bool includeWallpaper, CancellationToken cancellationToken = default);

    /// <summary>Decrypts and validates a file. Nothing is stored; use the result for the preview and for restoring.</summary>
    /// <exception cref="BackupException">Not a backup, too new, damaged, wrong passphrase or invalid content.</exception>
    Task<BackupData> OpenAsync(byte[] file, string passphrase, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces all entries and settings by the content of <paramref name="data"/> in one transaction: either
    /// everything is replaced or nothing changes. <c>sys.*</c> settings stay. An own picture on the device stays when
    /// the backup has none. Before anything changes, the current database is copied aside.
    /// </summary>
    /// <exception cref="BackupException">
    /// <see cref="BackupFailure.NotEnoughSpace"/> or <see cref="BackupFailure.SafetyCopyFailed"/>: nothing was changed.
    /// </exception>
    Task<RestoreResult> ReplaceAsync(BackupData data, CancellationToken cancellationToken = default);

    /// <summary>
    /// All entries on the device for planning a merge (<see cref="BackupMerger"/>): the readable ones and the id, day
    /// and module of those that cannot be read, plus whether an own picture is stored, and the health values
    /// (<see cref="DeviceHealth"/>). <paramref name="fileSamples"/> are the raw values of the file; only stored values
    /// that may be copies of them are decrypted.
    /// </summary>
    Task<DeviceEntries> ReadDeviceEntriesAsync(IReadOnlyCollection<HealthSample> fileSamples,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds the entries and settings of <paramref name="plan"/> in one transaction; nothing stored is changed or
    /// removed. Before anything changes, the current database is copied aside, as for replacing.
    /// </summary>
    /// <exception cref="BackupException">
    /// <see cref="BackupFailure.NotEnoughSpace"/> or <see cref="BackupFailure.SafetyCopyFailed"/>: nothing was changed.
    /// </exception>
    /// <exception cref="InvalidOperationException">An entry of the plan is stored by now: nothing was changed.</exception>
    Task<MergeResult> MergeAsync(MergePlan plan, CancellationToken cancellationToken = default);
}
