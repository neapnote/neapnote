using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Health;
using Neapnote.Core.Storage;
using Neapnote.Data.Crypto;

namespace Neapnote.Data.Repositories;

/// <summary>
/// Day values computed from the samples (<c>health_days</c>): the day in plain text, the values
/// encrypted. Derived data: an unreadable row is skipped and counted, and the next computation of its day replaces it.
/// </summary>
/// <param name="changes">Moved on after every write so that loaded day values are read again.</param>
public sealed class HealthDayRepository(
    NeapnoteDatabase database,
    ILogger<HealthDayRepository> logger,
    HealthValueChanges? changes = null) : IHealthDayRepository
{
    public async Task<HealthDayQueryResult> GetRangeAsync(DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        var start = Stopwatch.GetTimestamp();
        var cipher = database.Cipher;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT day, nonce, ciphertext, tag FROM health_days WHERE day BETWEEN $from AND $to ORDER BY day;
            """;
        command.Parameters.AddWithValue("$from", HealthSampleRepository.FormatDay(from));
        command.Parameters.AddWithValue("$to", HealthSampleRepository.FormatDay(to));

        var days = new List<HealthDay>();
        var skipped = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            try
            {
                days.Add(Read(reader, cipher));
            }
            catch (Exception ex) when (ex is CryptographicException or HealthPayloadFormatException or FormatException
                or InvalidCastException)
            {
                skipped++;
                logger.HealthDayUnreadable(ex.GetType().Name);
            }
        }

        logger.HealthDaysLoaded(days.Count, skipped, ElapsedMs(start));
        return new HealthDayQueryResult(days, skipped);
    }

    public Task WriteDaysAsync(IReadOnlyList<HealthDay> days, CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(async () =>
        {
            var start = Stopwatch.GetTimestamp();
            try
            {
                await using var connection = await database.OpenConnectionAsync(cancellationToken);
                await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
                var (removed, written) = await WriteDaysAsync(connection, database.Cipher, days, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                logger.HealthDaysReplaced(removed, written, ElapsedMs(start));
            }
            finally
            {
                changes?.Notify();
            }
        }, cancellationToken);

    /// <summary>
    /// Writes <paramref name="days"/> on <paramref name="connection"/>, in its open transaction if any: each day over
    /// its stored row, an empty day removes the row. Returns the rows removed and written.
    /// </summary>
    internal static async Task<(int Removed, int Written)> WriteDaysAsync(SqliteConnection connection, RecordCipher cipher,
        IReadOnlyList<HealthDay> days, CancellationToken cancellationToken)
    {
        var removed = 0;
        var written = 0;
        foreach (var day in days)
        {
            if (day.IsEmpty)
            {
                await using var delete = connection.CreateCommand();
                delete.CommandText = "DELETE FROM health_days WHERE day = $day;";
                delete.Parameters.AddWithValue("$day", HealthSampleRepository.FormatDay(day.Day));
                removed += await delete.ExecuteNonQueryAsync(cancellationToken);
                continue;
            }

            var json = HealthDaySerializer.Serialize(day);
            EncryptedRecord record;
            try
            {
                record = cipher.Encrypt(json, AssociatedData.ForHealthDay(day.Day));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(json);
            }

            await using var insert = connection.CreateCommand();
            insert.CommandText = """
                INSERT OR REPLACE INTO health_days (day, nonce, ciphertext, tag) VALUES ($day, $nonce, $ciphertext, $tag);
                """;
            insert.Parameters.AddWithValue("$day", HealthSampleRepository.FormatDay(day.Day));
            insert.Parameters.AddWithValue("$nonce", record.Nonce);
            insert.Parameters.AddWithValue("$ciphertext", record.Ciphertext);
            insert.Parameters.AddWithValue("$tag", record.Tag);
            await insert.ExecuteNonQueryAsync(cancellationToken);
            written++;
        }

        return (removed, written);
    }

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(async () =>
        {
            try
            {
                await using var connection = await database.OpenConnectionAsync(cancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = "DELETE FROM health_days;";
                var count = await command.ExecuteNonQueryAsync(cancellationToken);
                logger.HealthDaysDeletedAll(count);
                return count;
            }
            finally
            {
                changes?.Notify();
            }
        }, cancellationToken);

    private static HealthDay Read(SqliteDataReader reader, RecordCipher cipher)
    {
        var day = HealthSampleRepository.ParseDay(reader.GetString(0));
        var record = new EncryptedRecord((byte[])reader[1], (byte[])reader[2], (byte[])reader[3]);
        var plaintext = cipher.Decrypt(record, AssociatedData.ForHealthDay(day));
        try
        {
            return HealthDaySerializer.Deserialize(day, plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static long ElapsedMs(long start) => (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
}
