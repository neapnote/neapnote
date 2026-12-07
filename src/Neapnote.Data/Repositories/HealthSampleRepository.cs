using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Health;
using Neapnote.Core.Storage;
using Neapnote.Data.Crypto;

namespace Neapnote.Data.Repositories;

/// <summary>
/// Health Connect records with an encrypted payload. Day, kind, origin, the times and whether a row came from a
/// backup stay in plain columns for the index and deduplication; everything else is encrypted.
/// </summary>
/// <param name="changes">Moved on after every write so that loaded day values are read again.</param>
public sealed class HealthSampleRepository(
    NeapnoteDatabase database,
    ILogger<HealthSampleRepository> logger,
    HealthValueChanges? changes = null) : IHealthSampleRepository
{
    private const string DayFormat = "yyyy-MM-dd";
    private const string SelectColumns =
        "SELECT id, day, kind, origin, start_utc, end_utc, nonce, ciphertext, tag FROM health_samples";

    public Task<HealthSampleQueryResult> GetRangeAsync(DateOnly from, DateOnly to,
        IReadOnlyCollection<HealthDataKind>? kinds = null, CancellationToken cancellationToken = default)
    {
        // The kind is a plain column: rows of other kinds are never decrypted (heart rate has hundreds a day).
        var keys = kinds?.Select(k => k.ToKey()).Distinct().ToList();
        var kindFilter = keys is null
            ? ""
            : $" AND kind IN ({string.Join(", ", keys.Select((_, i) => $"$kind{i}"))})";
        return QueryAsync("WHERE day BETWEEN $from AND $to" + kindFilter, command =>
        {
            command.Parameters.AddWithValue("$from", FormatDay(from));
            command.Parameters.AddWithValue("$to", FormatDay(to));
            for (var i = 0; i < (keys?.Count ?? 0); i++)
            {
                command.Parameters.AddWithValue($"$kind{i}", keys![i]);
            }
        }, cancellationToken);
    }

    public Task<HealthSampleQueryResult> GetAllAsync(CancellationToken cancellationToken = default) =>
        QueryAsync("", _ => { }, cancellationToken);

    public Task<HealthApplyResult> ApplyAsync(HealthDataKind kind, IReadOnlyList<HealthSample> upserts,
        IReadOnlyCollection<string> deletedIds, DateTimeOffset? replaceFromUtc,
        CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => ApplyCoreAsync(kind, upserts, deletedIds, replaceFromUtc, cancellationToken), cancellationToken);

    private async Task<HealthApplyResult> ApplyCoreAsync(HealthDataKind kind, IReadOnlyList<HealthSample> upserts,
        IReadOnlyCollection<string> deletedIds, DateTimeOffset? replaceFromUtc, CancellationToken cancellationToken)
    {
        HealthApplyResult result;
        try
        {
            result = await ApplyInTransactionAsync(kind, upserts, deletedIds, replaceFromUtc, cancellationToken);
        }
        catch
        {
            // Rolled back, but a shown window is better read once more than trusted.
            changes?.Notify();
            throw;
        }

        // A sync without new values (the usual case) leaves the shown values alone.
        if (result.Written > 0 || result.Deleted > 0)
        {
            changes?.Notify();
        }

        return result;
    }

    private async Task<HealthApplyResult> ApplyInTransactionAsync(HealthDataKind kind,
        IReadOnlyList<HealthSample> upserts, IReadOnlyCollection<string> deletedIds, DateTimeOffset? replaceFromUtc,
        CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        var valid = upserts.Where(s => s.Kind == kind && HealthSampleRules.Violations(s).Count == 0).ToList();
        var rejected = upserts.Count - valid.Count;

        var cipher = database.Cipher;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        var deleted = 0;
        var changedDays = new HashSet<DateOnly>();
        if (replaceFromUtc is { } from)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM health_samples WHERE kind = $kind AND start_utc >= $from RETURNING day;";
            command.Parameters.AddWithValue("$kind", kind.ToKey());
            command.Parameters.AddWithValue("$from", FormatInstant(from));
            deleted += await DeleteReturningDaysAsync(command, changedDays, cancellationToken);
        }

        foreach (var id in deletedIds)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM health_samples WHERE id = $id AND kind = $kind RETURNING day;";
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$kind", kind.ToKey());
            deleted += await DeleteReturningDaysAsync(command, changedDays, cancellationToken);
        }

        foreach (var sample in valid)
        {
            deleted += await WriteAsync(connection, cipher, sample, changedDays, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        logger.HealthSamplesApplied(kind, valid.Count, deleted, rejected, ElapsedMs(start));
        return new HealthApplyResult(valid.Count, deleted, rejected, changedDays);
    }

    /// <summary>Runs a <c>DELETE … RETURNING day</c>, collects the days and returns the number of removed rows.</summary>
    private static async Task<int> DeleteReturningDaysAsync(SqliteCommand command, HashSet<DateOnly> days,
        CancellationToken cancellationToken)
    {
        var count = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            days.Add(ParseDay(reader.GetString(0)));
            count++;
        }

        return count;
    }

    /// <summary>
    /// Encrypts and writes one sample read from Health Connect on <paramref name="connection"/>, in its open
    /// transaction if any. A stored row with the same ID is replaced. A new ID also replaces one copy written from a
    /// backup with the same kind, origin, start, end and content: after a restore the same record comes back under a
    /// new ID. Returns the number of replaced rows that had another ID; the days of the sample and of every replaced
    /// row go into <paramref name="changedDays"/>.
    /// </summary>
    internal static async Task<int> WriteAsync(SqliteConnection connection, RecordCipher cipher, HealthSample sample,
        HashSet<DateOnly> changedDays, CancellationToken cancellationToken)
    {
        // A row with the same ID may move to another day (an edited record); its old day changes too.
        var known = false;
        await using (var previous = connection.CreateCommand())
        {
            previous.CommandText = "SELECT day FROM health_samples WHERE id = $id;";
            previous.Parameters.AddWithValue("$id", sample.Id);
            if (await previous.ExecuteScalarAsync(cancellationToken) is string previousDay)
            {
                changedDays.Add(ParseDay(previousDay));
                known = true;
            }
        }

        changedDays.Add(sample.Day);
        var json = HealthPayloadSerializer.Serialize(sample.Payload);
        EncryptedRecord record;
        try
        {
            record = cipher.Encrypt(json, AssociatedData.ForHealthSample(sample.Id, sample.Day, sample.Kind,
                sample.Origin, sample.StartUtc));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
        }

        // An update of a known record takes no copy: a second copy with the same content belongs to its own record.
        var removed = known ? 0 : await ReplaceBackupCopyAsync(connection, cipher, sample, changedDays, cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO health_samples (id, day, kind, origin, start_utc, end_utc, from_backup, nonce, ciphertext, tag)
            VALUES ($id, $day, $kind, $origin, $start, $end, 0, $nonce, $ciphertext, $tag)
            ON CONFLICT (id) DO UPDATE SET
                day = excluded.day, kind = excluded.kind, origin = excluded.origin, start_utc = excluded.start_utc,
                end_utc = excluded.end_utc, from_backup = 0, nonce = excluded.nonce, ciphertext = excluded.ciphertext,
                tag = excluded.tag;
            """;
        command.Parameters.AddWithValue("$id", sample.Id);
        command.Parameters.AddWithValue("$day", FormatDay(sample.Day));
        command.Parameters.AddWithValue("$kind", sample.Kind.ToKey());
        command.Parameters.AddWithValue("$origin", sample.Origin);
        command.Parameters.AddWithValue("$start", FormatInstant(sample.StartUtc));
        command.Parameters.AddWithValue("$end", FormatInstant(sample.EndUtc));
        command.Parameters.AddWithValue("$nonce", record.Nonce);
        command.Parameters.AddWithValue("$ciphertext", record.Ciphertext);
        command.Parameters.AddWithValue("$tag", record.Tag);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return removed;
    }

    /// <summary>
    /// Deletes the first readable row written from a backup that holds the same record as <paramref name="sample"/>
    /// under another ID: same kind, origin, start and end, and equal content after decrypting. Unreadable rows stay.
    /// Returns 1 if a row was deleted, otherwise 0.
    /// </summary>
    private static async Task<int> ReplaceBackupCopyAsync(SqliteConnection connection, RecordCipher cipher,
        HealthSample sample, HashSet<DateOnly> changedDays, CancellationToken cancellationToken)
    {
        var candidates = new List<(string Id, string Day, EncryptedRecord Record)>();
        await using (var select = connection.CreateCommand())
        {
            select.CommandText = """
                SELECT id, day, nonce, ciphertext, tag FROM health_samples
                WHERE kind = $kind AND origin = $origin AND start_utc = $start AND end_utc = $end AND from_backup = 1
                    AND id <> $id
                ORDER BY id;
                """;
            select.Parameters.AddWithValue("$kind", sample.Kind.ToKey());
            select.Parameters.AddWithValue("$origin", sample.Origin);
            select.Parameters.AddWithValue("$start", FormatInstant(sample.StartUtc));
            select.Parameters.AddWithValue("$end", FormatInstant(sample.EndUtc));
            select.Parameters.AddWithValue("$id", sample.Id);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                candidates.Add((reader.GetString(0), reader.GetString(1),
                    new EncryptedRecord((byte[])reader[2], (byte[])reader[3], (byte[])reader[4])));
            }
        }

        foreach (var (id, day, record) in candidates)
        {
            var payload = ReadPayloadOrNull(cipher, id, ParseDay(day), sample.Kind, sample.Origin, sample.StartUtc, record);
            if (payload is null || !payload.Equals(sample.Payload))
            {
                continue;
            }

            await using var delete = connection.CreateCommand();
            delete.CommandText = "DELETE FROM health_samples WHERE id = $id RETURNING day;";
            delete.Parameters.AddWithValue("$id", id);
            return await DeleteReturningDaysAsync(delete, changedDays, cancellationToken);
        }

        return 0;
    }

    /// <summary>The content of a stored row, or <c>null</c> when it cannot be read.</summary>
    internal static HealthPayload? ReadPayloadOrNull(RecordCipher cipher, string id, DateOnly day, HealthDataKind kind,
        string origin, DateTimeOffset startUtc, EncryptedRecord record)
    {
        byte[] plaintext;
        try
        {
            plaintext = cipher.Decrypt(record, AssociatedData.ForHealthSample(id, day, kind, origin, startUtc));
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return null;
        }

        try
        {
            return HealthPayloadSerializer.Deserialize(plaintext);
        }
        catch (HealthPayloadFormatException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>
    /// Inserts <paramref name="samples"/> into a table that holds none of them (a restore after emptying it), in the
    /// open transaction of <paramref name="connection"/>: one prepared statement, no lookups. The rows are marked as
    /// written from a backup. The caller guarantees unique IDs (<c>BackupValidator</c>); a collision fails and rolls
    /// the transaction back.
    /// </summary>
    internal static async Task<int> InsertNewAsync(SqliteConnection connection, RecordCipher cipher,
        IEnumerable<HealthSample> samples, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO health_samples (id, day, kind, origin, start_utc, end_utc, from_backup, nonce, ciphertext, tag)
            VALUES ($id, $day, $kind, $origin, $start, $end, 1, $nonce, $ciphertext, $tag);
            """;
        var id = command.Parameters.Add("$id", SqliteType.Text);
        var day = command.Parameters.Add("$day", SqliteType.Text);
        var kind = command.Parameters.Add("$kind", SqliteType.Text);
        var origin = command.Parameters.Add("$origin", SqliteType.Text);
        var start = command.Parameters.Add("$start", SqliteType.Text);
        var end = command.Parameters.Add("$end", SqliteType.Text);
        var nonce = command.Parameters.Add("$nonce", SqliteType.Blob);
        var ciphertext = command.Parameters.Add("$ciphertext", SqliteType.Blob);
        var tag = command.Parameters.Add("$tag", SqliteType.Blob);
        var count = 0;
        foreach (var sample in samples)
        {
            var json = HealthPayloadSerializer.Serialize(sample.Payload);
            EncryptedRecord record;
            try
            {
                record = cipher.Encrypt(json, AssociatedData.ForHealthSample(sample.Id, sample.Day, sample.Kind,
                    sample.Origin, sample.StartUtc));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(json);
            }

            id.Value = sample.Id;
            day.Value = FormatDay(sample.Day);
            kind.Value = sample.Kind.ToKey();
            origin.Value = sample.Origin;
            start.Value = FormatInstant(sample.StartUtc);
            end.Value = FormatInstant(sample.EndUtc);
            nonce.Value = record.Nonce;
            ciphertext.Value = record.Ciphertext;
            tag.Value = record.Tag;
            await command.ExecuteNonQueryAsync(cancellationToken);
            count++;
        }

        return count;
    }

    public async Task<IReadOnlyDictionary<string, int>> GetOriginDaysAsync(HealthDataKind kind,
        CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT origin, COUNT(DISTINCT day) FROM health_samples WHERE kind = $kind GROUP BY origin;
            """;
        command.Parameters.AddWithValue("$kind", kind.ToKey());
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result[reader.GetString(0)] = reader.GetInt32(1);
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<HealthDataKind, IReadOnlyDictionary<string, int>>> GetAllOriginDaysAsync(
        CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT kind, origin, COUNT(DISTINCT day) FROM health_samples GROUP BY kind, origin;
            """;
        var result = new Dictionary<HealthDataKind, Dictionary<string, int>>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            // Kinds of a newer version are left out, like their rows when reading.
            if (HealthKinds.TryParse(reader.GetString(0), out var kind))
            {
                if (!result.TryGetValue(kind.Value, out var origins))
                {
                    result[kind.Value] = origins = new Dictionary<string, int>(StringComparer.Ordinal);
                }

                origins[reader.GetString(1)] = reader.GetInt32(2);
            }
        }

        return result.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, int>)p.Value);
    }

    public async Task<IReadOnlyList<(DateOnly Day, HealthDataKind Kind)>> GetCoverageAsync(DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT DISTINCT day, kind FROM health_samples WHERE day BETWEEN $from AND $to;";
        command.Parameters.AddWithValue("$from", FormatDay(from));
        command.Parameters.AddWithValue("$to", FormatDay(to));
        var result = new List<(DateOnly, HealthDataKind)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            // Rows of a kind this version does not know cannot be computed anyway.
            if (HealthKinds.TryParse(reader.GetString(1), out var kind)
                && DateOnly.TryParseExact(reader.GetString(0), DayFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var day))
            {
                result.Add((day, kind.Value));
            }
        }

        return result;
    }

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => DeleteAllCoreAsync(cancellationToken), cancellationToken);

    private async Task<int> DeleteAllCoreAsync(CancellationToken cancellationToken)
    {
        int count;
        try
        {
            await using var connection = await database.OpenConnectionAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM health_samples;";
            count = await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch
        {
            changes?.Notify();
            throw;
        }

        logger.HealthSamplesDeletedAll(count);
        if (count > 0)
        {
            changes?.Notify();
        }

        return count;
    }

    private async Task<HealthSampleQueryResult> QueryAsync(string where, Action<SqliteCommand> bind,
        CancellationToken cancellationToken)
    {
        await ThreadPoolHop.Leave();
        var start = Stopwatch.GetTimestamp();
        var cipher = database.Cipher;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} {where} ORDER BY start_utc, id;";
        bind(command);

        var samples = new List<HealthSample>();
        var skipped = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            try
            {
                samples.Add(ReadSample(reader, cipher));
            }
            catch (Exception ex) when (IsUnreadable(ex))
            {
                // Skipped, never deleted: the record may still be recoverable.
                skipped++;
                logger.HealthSampleUnreadable(ex.GetType().Name);
            }
        }

        logger.HealthSamplesLoaded(samples.Count, skipped, ElapsedMs(start));
        return new HealthSampleQueryResult(samples, skipped);
    }

    private static HealthSample ReadSample(SqliteDataReader reader, RecordCipher cipher)
    {
        var id = reader.GetString(0);
        var day = ParseDay(reader.GetString(1));
        if (!HealthKinds.TryParse(reader.GetString(2), out var kind))
        {
            throw new FormatException("Unknown health kind.");
        }

        var origin = reader.GetString(3);
        var startUtc = ParseInstant(reader.GetString(4));
        var endUtc = ParseInstant(reader.GetString(5));
        var record = new EncryptedRecord((byte[])reader[6], (byte[])reader[7], (byte[])reader[8]);
        var plaintext = cipher.Decrypt(record,
            AssociatedData.ForHealthSample(id, day, kind.Value, origin, startUtc));
        try
        {
            return new HealthSample(id, kind.Value, origin, day, startUtc, endUtc,
                HealthPayloadSerializer.Deserialize(plaintext));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static bool IsUnreadable(Exception ex) =>
        ex is CryptographicException or HealthPayloadFormatException or FormatException or InvalidCastException;

    internal static string FormatDay(DateOnly day) => day.ToString(DayFormat, CultureInfo.InvariantCulture);

    internal static DateOnly ParseDay(string value) => DateOnly.ParseExact(value, DayFormat, CultureInfo.InvariantCulture);

    internal static string FormatInstant(DateTimeOffset instant) =>
        instant.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseInstant(string value) =>
        DateTimeOffset.ParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
            .ToUniversalTime();

    private static long ElapsedMs(long start) => (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
}
