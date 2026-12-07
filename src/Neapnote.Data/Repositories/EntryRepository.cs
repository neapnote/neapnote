using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Storage;
using Neapnote.Data.Crypto;

namespace Neapnote.Data.Repositories;

/// <summary>
/// Stores entries with an encrypted payload. Decryption happens only here.
/// </summary>
/// <param name="changes">Moved on after every write so that loaded windows of entries are read again.</param>
public sealed class EntryRepository(
    NeapnoteDatabase database,
    ILogger<EntryRepository> logger,
    EntryChanges? changes = null) : IEntryRepository
{
    private const string DayFormat = "yyyy-MM-dd";
    private const string SelectColumns =
        "SELECT id, day, module, created_utc, updated_utc, payload_version, nonce, ciphertext, tag FROM entries";

    public Task SaveAsync(Entry entry, CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => SaveCoreAsync(entry, cancellationToken), cancellationToken);

    private async Task SaveCoreAsync(Entry entry, CancellationToken cancellationToken)
    {
        var invalidFields = entry.Payload.GetInvalidFields();
        if (invalidFields.Count > 0)
        {
            logger.EntryRejected(entry.Id, invalidFields.Count);
            throw new ArgumentException(
                $"The payload has invalid fields: {string.Join(", ", invalidFields)}.", nameof(entry));
        }

        var start = Stopwatch.GetTimestamp();
        var cipher = database.Cipher;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        try
        {
            await WriteAsync(connection, cipher, entry, cancellationToken);
        }
        finally
        {
            changes?.Notify();
        }

        logger.EntrySaved(entry.Id, ElapsedMs(start));
    }

    /// <summary>Encrypts and writes (insert or replace) one entry on <paramref name="connection"/>, in its open transaction if any.</summary>
    internal static async Task WriteAsync(SqliteConnection connection, RecordCipher cipher, Entry entry,
        CancellationToken cancellationToken)
    {
        var serialized = PayloadSerializer.Serialize(entry.Payload);
        EncryptedRecord record;
        try
        {
            record = cipher.Encrypt(serialized.Utf8Json,
                AssociatedData.ForEntry(entry.Id, entry.Day, entry.Module, serialized.Version));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(serialized.Utf8Json);
        }

        await InsertAsync(connection, entry, record, serialized.Version, cancellationToken);
    }

    private static async Task InsertAsync(SqliteConnection connection, Entry entry, EncryptedRecord record, int version,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO entries (id, day, module, created_utc, updated_utc, payload_version, nonce, ciphertext, tag)
            VALUES ($id, $day, $module, $created, $updated, $version, $nonce, $ciphertext, $tag)
            ON CONFLICT (id) DO UPDATE SET
                day = excluded.day, module = excluded.module, created_utc = excluded.created_utc,
                updated_utc = excluded.updated_utc, payload_version = excluded.payload_version,
                nonce = excluded.nonce, ciphertext = excluded.ciphertext, tag = excluded.tag;
            """;
        command.Parameters.AddWithValue("$id", FormatId(entry.Id));
        command.Parameters.AddWithValue("$day", entry.Day.ToString(DayFormat, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$module", entry.Module.ToKey());
        command.Parameters.AddWithValue("$created", FormatInstant(entry.CreatedUtc));
        command.Parameters.AddWithValue("$updated", FormatInstant(entry.UpdatedUtc));
        command.Parameters.AddWithValue("$version", version);
        command.Parameters.AddWithValue("$nonce", record.Nonce);
        command.Parameters.AddWithValue("$ciphertext", record.Ciphertext);
        command.Parameters.AddWithValue("$tag", record.Tag);
        await command.ExecuteNonQueryAsync(cancellationToken);

    }

    public async Task<Entry?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        var cipher = database.Cipher;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} WHERE id = $id;";
        command.Parameters.AddWithValue("$id", FormatId(id));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        try
        {
            return ReadEntry(reader, cipher);
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            var errorType = ex.GetType().Name;
            logger.EntryUnreadable(id, errorType);
            throw RecordUnreadableException.ForEntry(id, errorType);
        }
    }

    public Task<EntryQueryResult> GetRangeAsync(DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default) =>
        QueryAsync("day BETWEEN $from AND $to", command =>
        {
            command.Parameters.AddWithValue("$from", from.ToString(DayFormat, CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$to", to.ToString(DayFormat, CultureInfo.InvariantCulture));
        }, cancellationToken);

    public Task<EntryQueryResult> GetRangeWithModuleAsync(DateOnly from, DateOnly to, ModuleId module,
        CancellationToken cancellationToken = default) =>
        QueryAsync("(day BETWEEN $from AND $to OR module = $module)", command =>
        {
            command.Parameters.AddWithValue("$from", from.ToString(DayFormat, CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$to", to.ToString(DayFormat, CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$module", module.ToKey());
        }, cancellationToken);

    public Task<EntryQueryResult> GetRangeOfModulesAsync(DateOnly from, DateOnly to,
        IReadOnlyCollection<ModuleId> modules, ModuleId always, CancellationToken cancellationToken = default)
    {
        // One parameter per module, never a composed value; sorted so that the statement text is stable.
        var keys = modules.Distinct().Order().Select(m => m.ToKey()).ToList();
        var names = keys.Select((_, i) => "$m" + i.ToString(CultureInfo.InvariantCulture)).ToList();
        var where = keys.Count == 0
            ? "module = $always"
            : $"((day BETWEEN $from AND $to AND module IN ({string.Join(", ", names)})) OR module = $always)";
        return QueryAsync(where, command =>
        {
            command.Parameters.AddWithValue("$from", from.ToString(DayFormat, CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$to", to.ToString(DayFormat, CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$always", always.ToKey());
            for (var i = 0; i < keys.Count; i++)
            {
                command.Parameters.AddWithValue(names[i], keys[i]);
            }
        }, cancellationToken);
    }

    public Task<EntryQueryResult> GetModuleAsync(ModuleId module, DateOnly? from = null, DateOnly? to = null,
        CancellationToken cancellationToken = default) =>
        QueryAsync(
            "module = $module AND ($from IS NULL OR day >= $from) AND ($to IS NULL OR day <= $to)",
            command =>
            {
                command.Parameters.AddWithValue("$module", module.ToKey());
                command.Parameters.AddWithValue("$from",
                    from is { } f ? f.ToString(DayFormat, CultureInfo.InvariantCulture) : DBNull.Value);
                command.Parameters.AddWithValue("$to",
                    to is { } t ? t.ToString(DayFormat, CultureInfo.InvariantCulture) : DBNull.Value);
            }, cancellationToken);

    private async Task<EntryQueryResult> QueryAsync(string where, Action<SqliteCommand> bind,
        CancellationToken cancellationToken)
    {
        await ThreadPoolHop.Leave();
        var start = Stopwatch.GetTimestamp();
        var cipher = database.Cipher;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} WHERE {where} ORDER BY day, created_utc, id;";
        bind(command);

        var entries = new List<Entry>();
        var skipped = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            try
            {
                entries.Add(ReadEntry(reader, cipher));
            }
            catch (Exception ex) when (IsUnreadable(ex))
            {
                // Skipped, never deleted: the record may still be recoverable.
                var storedId = reader.GetString(0);
                skipped.Add(storedId);
                logger.EntryUnreadable(Guid.TryParse(storedId, out var id) ? id : Guid.Empty,
                    ex.GetType().Name);
            }
        }

        logger.EntriesLoaded(entries.Count, skipped.Count, ElapsedMs(start));
        return new EntryQueryResult(entries, skipped);
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => DeleteCoreAsync(id, cancellationToken), cancellationToken);

    private async Task<bool> DeleteCoreAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM entries WHERE id = $id;";
        command.Parameters.AddWithValue("$id", FormatId(id));
        var deleted = await command.ExecuteNonQueryAsync(cancellationToken) > 0;
        if (deleted)
        {
            changes?.Notify();
            logger.EntryDeleted(id);
        }

        return deleted;
    }

    private static Entry ReadEntry(SqliteDataReader reader, RecordCipher cipher)
    {
        var id = Guid.ParseExact(reader.GetString(0), "D");
        var day = DateOnly.ParseExact(reader.GetString(1), DayFormat, CultureInfo.InvariantCulture);
        if (!ModuleKeys.TryParse(reader.GetString(2), out var module))
        {
            throw new FormatException("Unknown module key.");
        }

        var created = ParseInstant(reader.GetString(3));
        var updated = ParseInstant(reader.GetString(4));
        var version = reader.GetInt32(5);
        var record = new EncryptedRecord((byte[])reader[6], (byte[])reader[7], (byte[])reader[8]);

        var plaintext = cipher.Decrypt(record, AssociatedData.ForEntry(id, day, module, version));
        try
        {
            return new Entry
            {
                Id = id,
                Day = day,
                CreatedUtc = created,
                UpdatedUtc = updated,
                Payload = PayloadSerializer.Deserialize(module, version, plaintext),
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static bool IsUnreadable(Exception ex) =>
        ex is CryptographicException or PayloadFormatException or FormatException or InvalidCastException;

    private static string FormatId(Guid id) => id.ToString("D");

    private static string FormatInstant(DateTimeOffset instant) =>
        instant.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseInstant(string value) =>
        DateTimeOffset.ParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
            .ToUniversalTime();

    private static long ElapsedMs(long start) => (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
}
