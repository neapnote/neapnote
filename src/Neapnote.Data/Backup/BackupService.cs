using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;
using Neapnote.Data.Crypto;
using Neapnote.Data.Repositories;

namespace Neapnote.Data.Backup;

/// <summary>
/// Export and restore. Restoring first copies the current database aside
/// (<see cref="RestoreSafetyCopy"/>), then replaces entries and settings in one SQLite transaction with the
/// device's DataKey; <c>sys.*</c> rows and <c>health_samples</c> are not touched.
/// </summary>
public sealed class BackupService(
    NeapnoteDatabase database,
    IEntryRepository entries,
    ISettingsRepository settings,
    IHealthSampleRepository healthSamples,
    IHealthDayRepository healthDays,
    BackupFile files,
    RestoreSafetyCopy safetyCopy,
    IClock clock,
    ILogger<BackupService> logger,
    EntryChanges? changes = null,
    HealthValueChanges? healthChanges = null) : IBackupService
{
    /// <summary>
    /// Runs inside the transaction of a replace or merge, after the last write and before the commit. Tests copy the
    /// database files there to show what is left when the process ends at that moment.
    /// </summary>
    internal Func<Task> BeforeCommit { get; init; } = () => Task.CompletedTask;

    public async Task<BackupExportResult> ExportAsync(
        string passphrase, bool includeWallpaper, CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        if (!PassphraseRules.IsAcceptable(passphrase))
        {
            throw new ArgumentException("The passphrase is too short.", nameof(passphrase));
        }

        var collected = new List<Entry>();
        var skipped = 0;
        foreach (var module in Enum.GetValues<ModuleId>())
        {
            var result = await entries.GetModuleAsync(module, cancellationToken: cancellationToken);
            collected.AddRange(result.Entries);
            skipped += result.SkippedCount;
        }

        var values = new List<KeyValuePair<string, string>>();
        foreach (var key in BackupFormat.SettingKeys)
        {
            if (key == BackupFormat.WallpaperSettingKey && !includeWallpaper)
            {
                continue;
            }

            try
            {
                if (await settings.GetAsync(key, cancellationToken) is { } value)
                {
                    values.Add(new(key, value));
                }
            }
            catch (RecordUnreadableException)
            {
                skipped++;
            }
        }

        // Every day value, raw values of the last 12 months; kept values also while Health Connect
        // is switched off.
        var days = await healthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue, cancellationToken);
        var rawFrom = clock.Today().AddMonths(-BackupFormat.RawHealthMonths);
        var raw = await healthSamples.GetRangeAsync(rawFrom, DateOnly.MaxValue, null, cancellationToken);
        skipped += days.SkippedCount + raw.SkippedCount;

        var (file, kept, trimmed) = await WriteFittingAsync(collected, values, includeWallpaper, raw.Samples, days.Days,
            passphrase, cancellationToken);
        var healthDayCount = days.Days.Select(d => d.Day).Concat(kept.Select(s => s.Day)).Distinct().Count();
        logger.Exported(collected.Count, skipped);
        logger.ExportedHealth(kept.Count, days.Days.Count, trimmed);
        return new BackupExportResult(file, collected.Count, skipped, healthDayCount, trimmed,
            trimmed && kept.Count > 0 ? kept.Min(s => s.Day) : null);
    }

    /// <summary>
    /// Writes the file. Should the raw health values make it too large (several sources with heart rate), whole days
    /// of them are left out, oldest first, until it fits; their day values stay. Health values never make the export
    /// fail: only entries and settings alone can be too large. The limits are checked before the key is derived, so a
    /// further attempt costs only the compression.
    /// </summary>
    private async Task<(byte[] File, IReadOnlyList<HealthSample> Kept, bool Trimmed)> WriteFittingAsync(
        IReadOnlyList<Entry> collected, List<KeyValuePair<string, string>> values, bool includeWallpaper,
        IReadOnlyList<HealthSample> raw, IReadOnlyList<HealthDay> days, string passphrase,
        CancellationToken cancellationToken)
    {
        BackupContent Content(IReadOnlyList<HealthSample> samples) =>
            BackupDocument.Create(clock.UtcNow, AppVersion, collected, values, includeWallpaper, samples, days);

        var kept = raw;
        if (raw.Count > BackupFormat.MaxHealthSamples)
        {
            kept = KeepFrom(raw, BackupHealthBudget.KeepFrom(raw, _ => 0, long.MaxValue, BackupFormat.MaxHealthSamples));
        }

        var measured = false;
        while (true)
        {
            try
            {
                var file = await files.WriteAsync(Content(kept), passphrase, cancellationToken);
                return (file, kept, kept.Count < raw.Count);
            }
            catch (BackupException ex) when (ex.Failure == BackupFailure.TooLarge && kept.Count > 0)
            {
                DateOnly? keepFrom;
                if (!measured)
                {
                    // The rest of the document, then as many days of raw values as fit next to it.
                    using var counter = new BoundedStream(Stream.Null, long.MaxValue);
                    BackupDocument.Serialize(Content([]), counter);
                    var budget = files.MaxPlainBytes - counter.Count - RawBudgetReserve;
                    keepFrom = BackupHealthBudget.KeepFrom(kept, BackupDocument.SizeOf, budget, BackupFormat.MaxHealthSamples);
                    measured = true;
                }
                else
                {
                    // Still too large (the compressed file): halve what is left.
                    keepFrom = BackupHealthBudget.NewerHalf(kept);
                }

                kept = KeepFrom(kept, keepFrom);
                logger.ExportTrimmedHealth(kept.Count);
            }
        }
    }

    /// <summary>
    /// Room left beside the measured raw values. Each sample is measured exactly (with its comma) and the rest of the
    /// document too, so this only covers small differences such as the creation time's digits.
    /// </summary>
    internal const long RawBudgetReserve = 4096;

    private static List<HealthSample> KeepFrom(IReadOnlyList<HealthSample> samples, DateOnly? day) =>
        day is { } from ? [.. samples.Where(s => s.Day >= from)] : [];

    public async Task<BackupData> OpenAsync(byte[] file, string passphrase, CancellationToken cancellationToken = default) =>
        BackupValidator.Validate(await files.ReadAsync(file, passphrase, cancellationToken));

    public Task<RestoreResult> ReplaceAsync(BackupData data, CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => ReplaceCoreAsync(data, cancellationToken), cancellationToken);

    private async Task<RestoreResult> ReplaceCoreAsync(BackupData data, CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        var cipher = database.Cipher;
        var values = data.Settings
            .Where(s => !s.Key.StartsWith(NeapnoteDatabase.ReservedSettingPrefix, StringComparison.Ordinal))
            .ToList();
        var keepWallpaper = !data.Settings.ContainsKey(BackupFormat.WallpaperSettingKey);
        // A file that says nothing about Health Connect (an older file, or Health Connect never used there)
        // leaves everything about it on the device, like a file without a picture leaves the picture.
        var replaceHealth = data.HasHealth;
        var healthValuesIn = data.HealthSamples.Count > 0 || data.HealthDays.Count > 0;

        // Nothing is replaced unless the current state was copied aside first, with room for what comes in.
        await safetyCopy.CreateAsync(
            ExpectedGrowth(data.Entries.Count, data.HealthSamples.Count, data.HealthDays.Count), cancellationToken);

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        var phases = new ReplaceClock(cipher);
        try
        {
            await ExecuteAsync(connection, transaction, "DELETE FROM entries;", cancellationToken);
            await ExecuteAsync(connection, transaction, $"""
                DELETE FROM settings WHERE substr(key, 1, 4) <> 'sys.'
                {(keepWallpaper ? "AND key <> 'app.wallpaperImage'" : "")}
                {(replaceHealth ? "" : "AND key <> 'app.health' AND substr(key, 1, 3) <> 'hc.'")};
                """, cancellationToken);
            phases.Delete();

            foreach (var entry in data.Entries)
            {
                await EntryRepository.WriteAsync(connection, cipher, entry, cancellationToken);
            }

            phases.Entries();
            foreach (var (key, value) in values)
            {
                await WriteSettingAsync(connection, cipher, key, value, cancellationToken);
            }

            phases.Settings();
            if (replaceHealth)
            {
                await ExecuteAsync(connection, transaction, "DELETE FROM health_samples;", cancellationToken);
                await ExecuteAsync(connection, transaction, "DELETE FROM health_days;", cancellationToken);
                phases.Delete();
                await HealthSampleRepository.InsertNewAsync(connection, cipher, data.HealthSamples, cancellationToken);
                phases.Samples();
                await HealthDayRepository.WriteDaysAsync(connection, cipher, data.HealthDays, cancellationToken);
                phases.Days();
                if (healthValuesIn)
                {
                    // No tokens (they belong to the other phone's Health Connect); every kind's first import only adds,
                    // so values this Health Connect does not know stay.
                    var state = HealthSyncState.Empty with { AdditiveKinds = HealthKinds.All.ToHashSet() };
                    await WriteSettingAsync(connection, cipher, HealthSettingsStore.SyncStateKey,
                        HealthSettingsStore.SerializeSyncState(state), cancellationToken);
                    phases.Settings();
                }
            }

            await BeforeCommit();
            await transaction.CommitAsync(cancellationToken);
            phases.Commit();
        }
        catch (Exception ex)
        {
            // Disposing the transaction without a commit rolls everything back.
            logger.ReplaceFailed(ex.GetType().Name);
            throw;
        }
        finally
        {
            // Also after a rollback: a stale window is worse than reading once more.
            changes?.Notify();
            healthChanges?.Notify();
        }

        phases.Log(logger);
        await CheckpointAfterReplaceAsync(connection, cancellationToken);
        logger.Replaced(data.Entries.Count, values.Count, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        if (replaceHealth)
        {
            logger.ReplacedHealth(data.HealthSamples.Count, data.HealthDays.Count);
        }

        return new RestoreResult(data.Entries.Count, values.Count, replaceHealth ? data.HealthDayCount() : 0);
    }

    /// <summary>
    /// Where the time of a replace goes: each call adds the time since the previous call to its
    /// phase. Only durations, nothing about the data.
    /// </summary>
    private sealed class ReplaceClock(RecordCipher cipher)
    {
        private readonly EncryptTimes _encryptAtStart = cipher.EncryptTime;
        private long _last = Stopwatch.GetTimestamp();
        private long _delete, _entries, _settings, _samples, _days, _commit;

        public void Delete() => _delete += Lap();

        public void Entries() => _entries += Lap();

        public void Settings() => _settings += Lap();

        public void Samples() => _samples += Lap();

        public void Days() => _days += Lap();

        public void Commit() => _commit += Lap();

        public void Log(ILogger logger)
        {
            var encrypt = cipher.EncryptTime - _encryptAtStart;
            logger.ReplacePhases(Ms(_delete), Ms(_entries), Ms(_settings), Ms(_samples), Ms(_days), Ms(_commit),
                encrypt.NonceMs, encrypt.RentMs, encrypt.EncryptMs);
        }

        private long Lap()
        {
            var now = Stopwatch.GetTimestamp();
            var elapsed = now - _last;
            _last = now;
            return elapsed;
        }

        private static long Ms(long ticks) => (long)Stopwatch.GetElapsedTime(0, ticks).TotalMilliseconds;
    }

    /// <summary>
    /// Empties the -wal after replacing, so the old rows' page versions do not stay there. No
    /// <c>VACUUM</c> here: <c>secure_delete</c> already overwrote the freed pages. A failure is
    /// only logged; the data has been replaced.
    /// </summary>
    private async Task CheckpointAfterReplaceAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            var complete = await NeapnoteDatabase.CheckpointAsync(connection, cancellationToken);
            logger.Checkpointed(complete, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        catch (Exception ex)
        {
            logger.CheckpointFailed(ex.GetType().Name);
        }
    }

    public async Task<DeviceEntries> ReadDeviceEntriesAsync(IReadOnlyCollection<HealthSample> fileSamples,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSamples);
        await ThreadPoolHop.Leave();
        var readable = new List<Entry>();
        foreach (var module in Enum.GetValues<ModuleId>())
        {
            readable.AddRange((await entries.GetModuleAsync(module, cancellationToken: cancellationToken)).Entries);
        }

        var readableIds = readable.Select(e => e.Id).ToHashSet();
        var unreadable = new List<StoredEntryKey>();
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id, day, module FROM entries;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                // Rows whose plaintext columns cannot be parsed cannot collide with anything either.
                if (Guid.TryParse(reader.GetString(0), out var id) && !readableIds.Contains(id)
                    && DateOnly.TryParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var day)
                    && ModuleKeys.TryParse(reader.GetString(2), out var module))
                {
                    unreadable.Add(new StoredEntryKey(id, day, module));
                }
            }
        }

        await using var picture = connection.CreateCommand();
        picture.CommandText = "SELECT EXISTS (SELECT 1 FROM settings WHERE key = $key);";
        picture.Parameters.AddWithValue("$key", BackupFormat.WallpaperSettingKey);
        var hasPicture = Convert.ToInt64(await picture.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) == 1;

        return new DeviceEntries(readable, unreadable, hasPicture) { Health = await ReadDeviceHealthAsync(connection, fileSamples, cancellationToken) };
    }

    /// <summary>
    /// Raw values by their plain columns (unreadable rows too), the possible copies of <paramref name="fileSamples"/>
    /// decrypted, day values readable or not.
    /// </summary>
    private async Task<DeviceHealth> ReadDeviceHealthAsync(SqliteConnection connection,
        IReadOnlyCollection<HealthSample> fileSamples, CancellationToken cancellationToken)
    {
        var fileIds = fileSamples.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var others = new List<(string Id, string Day, HealthDataKind Kind, string Origin, DateTimeOffset Start, DateTimeOffset End)>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id, day, kind, origin, start_utc, end_utc FROM health_samples;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetString(0);
                ids.Add(id);
                if (!fileIds.Contains(id) && HealthKinds.TryParse(reader.GetString(2), out var kind)
                    && TryParseInstant(reader.GetString(4), out var start) && TryParseInstant(reader.GetString(5), out var end))
                {
                    others.Add((id, reader.GetString(1), kind.Value, reader.GetString(3), start, end));
                }
            }
        }

        // Only places of file values that are not stored by ID can hold a copy; merging the same backup again
        // decrypts nothing.
        var places = fileSamples.Where(s => !ids.Contains(s.Id))
            .Select(s => (s.Kind, s.Origin, s.StartUtc.ToUniversalTime()))
            .ToHashSet();
        var copies = new List<DeviceSampleCopy>();
        if (places.Count > 0)
        {
            var cipher = database.Cipher;
            await using var read = connection.CreateCommand();
            read.CommandText = "SELECT nonce, ciphertext, tag FROM health_samples WHERE id = $id;";
            var idParameter = read.Parameters.Add("$id", SqliteType.Text);
            foreach (var row in others.Where(r => places.Contains((r.Kind, r.Origin, r.Start))))
            {
                idParameter.Value = row.Id;
                HealthPayload? payload = null;
                await using (var reader = await read.ExecuteReaderAsync(cancellationToken))
                {
                    if (await reader.ReadAsync(cancellationToken)
                        && DateOnly.TryParseExact(row.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out var day))
                    {
                        payload = HealthSampleRepository.ReadPayloadOrNull(cipher, row.Id, day, row.Kind, row.Origin,
                            row.Start, new EncryptedRecord((byte[])reader[0], (byte[])reader[1], (byte[])reader[2]));
                    }
                }

                copies.Add(new DeviceSampleCopy(row.Kind, row.Origin, row.Start, row.End, payload));
            }
        }

        var readable = (await healthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue, cancellationToken)).Days
            .ToDictionary(d => d.Day);
        var unreadableDays = new HashSet<DateOnly>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT day FROM health_days;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (DateOnly.TryParseExact(reader.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var day) && !readable.ContainsKey(day))
                {
                    unreadableDays.Add(day);
                }
            }
        }

        return new DeviceHealth(ids, copies, readable, unreadableDays);
    }

    private static bool TryParseInstant(string value, out DateTimeOffset instant)
    {
        if (DateTimeOffset.TryParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            instant = parsed.ToUniversalTime();
            return true;
        }

        instant = default;
        return false;
    }

    public Task<MergeResult> MergeAsync(MergePlan plan, CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => MergeCoreAsync(plan, cancellationToken), cancellationToken);

    private async Task<MergeResult> MergeCoreAsync(MergePlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var start = Stopwatch.GetTimestamp();
        var cipher = database.Cipher;
        var values = plan.Settings
            .Where(s => BackupFormat.MergeSettingKeys.Contains(s.Key))
            .ToList();

        await safetyCopy.CreateAsync(
            ExpectedGrowth(plan.Entries.Count, plan.HealthSamples.Count, plan.HealthDays.Count), cancellationToken);

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            foreach (var entry in plan.Entries)
            {
                // The plan only adds: an id stored in the meantime must not be overwritten.
                if (await ExistsAsync(connection, transaction, entry.Id, cancellationToken))
                {
                    throw new InvalidOperationException("An entry of the merge is already stored.");
                }

                await EntryRepository.WriteAsync(connection, cipher, entry, cancellationToken);
            }

            foreach (var (key, value) in values)
            {
                await WriteSettingAsync(connection, cipher, key, value, cancellationToken);
            }

            if (plan.HealthSamples.Count > 0 || plan.HealthDays.Count > 0)
            {
                await MergeHealthAsync(connection, transaction, plan, cancellationToken);
            }

            await BeforeCommit();
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.MergeFailed(ex.GetType().Name);
            throw;
        }
        finally
        {
            // Also after a rollback: a stale window is worse than reading once more.
            changes?.Notify();
            healthChanges?.Notify();
        }

        logger.Merged(plan.Entries.Count, values.Count, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        logger.MergedHealth(plan.HealthSamples.Count, plan.HealthDays.Count);
        return new MergeResult(plan.Entries.Count, values.Count, plan.HealthSamples.Count, plan.HealthDays.Count);
    }

    /// <summary>
    /// Adds the planned raw values and writes the planned day values. Kinds without a token get the "additive" mark,
    /// so their first import does not remove what came from the file; tokens stay. The day basis goes, so the next
    /// run computes every covered field again with the added raw values.
    /// </summary>
    private async Task MergeHealthAsync(SqliteConnection connection, SqliteTransaction transaction, MergePlan plan,
        CancellationToken cancellationToken)
    {
        var cipher = database.Cipher;
        try
        {
            await HealthSampleRepository.InsertNewAsync(connection, cipher, plan.HealthSamples, cancellationToken);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            // SQLITE_CONSTRAINT: an ID was stored in the meantime. The plan only adds.
            throw new InvalidOperationException("A health value of the merge is already stored.");
        }

        await HealthDayRepository.WriteDaysAsync(connection, cipher, plan.HealthDays, cancellationToken);

        HealthSyncState state;
        try
        {
            state = await ReadSettingAsync(connection, cipher, HealthSettingsStore.SyncStateKey, cancellationToken)
                is { } json ? HealthSettingsStore.ParseSyncState(json) ?? HealthSyncState.Empty : HealthSyncState.Empty;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            // Unreadable counts as empty, as everywhere: no tokens, so every kind is marked.
            state = HealthSyncState.Empty;
        }

        var marked = state.AdditiveKinds.Concat(HealthKinds.All.Where(k => !state.Tokens.ContainsKey(k))).ToHashSet();
        await WriteSettingAsync(connection, cipher, HealthSettingsStore.SyncStateKey,
            HealthSettingsStore.SerializeSyncState(state with { AdditiveKinds = marked }), cancellationToken);
        await SettingsTable.DeleteAsync(connection, HealthSettingsStore.DayBasisKey, cancellationToken);
    }

    private static async Task<string?> ReadSettingAsync(SqliteConnection connection, RecordCipher cipher, string key,
        CancellationToken cancellationToken)
    {
        if (await SettingsTable.ReadAsync(connection, key, cancellationToken) is not { } record)
        {
            return null;
        }

        var plaintext = cipher.Decrypt(record, AssociatedData.ForSetting(key));
        try
        {
            return System.Text.Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static async Task<bool> ExistsAsync(SqliteConnection connection, SqliteTransaction transaction, Guid id,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM entries WHERE id = $id);";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) == 1;
    }

    private static async Task WriteSettingAsync(SqliteConnection connection, RecordCipher cipher, string key, string value,
        CancellationToken cancellationToken)
    {
        var plaintext = System.Text.Encoding.UTF8.GetBytes(value);
        try
        {
            await SettingsTable.WriteAsync(connection, key,
                cipher.Encrypt(plaintext, AssociatedData.ForSetting(key)), cancellationToken);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>
    /// About how much the database grows by a restore, generously: measured were ~480 bytes per raw health value
    /// (139 MiB for 303 000), entries and day values are small.
    /// </summary>
    internal static long ExpectedGrowth(int entries, int samples, int days) =>
        entries * 2048L + samples * 512L + days * 1024L;

    private static string? AppVersion => typeof(BackupService).Assembly.GetName().Version?.ToString();

    private static async Task ExecuteAsync(SqliteConnection connection, SqliteTransaction transaction, string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
