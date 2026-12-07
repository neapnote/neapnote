using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;
using Neapnote.Data.Crypto;
using Neapnote.Data.Keys;
using Neapnote.Data.Logging;

namespace Neapnote.Data;

/// <summary>
/// The explicit recovery paths. The unreadable database and the old key file are moved to
/// <c>unreadable/&lt;UTC time&gt;/</c> next to the database (<see cref="RecoveryArchive"/>); the newest
/// <see cref="KeepSets"/> sets stay, older ones are removed only after a newer one was set aside. Safety copies of a
/// restore do not count. The platform key is never deleted or replaced.
/// </summary>
public sealed class StorageRecovery(
    NeapnoteDatabase database,
    NeapnoteDatabaseOptions options,
    IRenewableKeyStore keys,
    IClock clock,
    ILogger<StorageRecovery> logger) : IStorageRecovery
{
    public const int KeepSets = 3;

    private static readonly string[] SettingKeys = [.. BackupFormat.SettingKeys];

    public async Task StartFreshAfterKeyMismatchAsync(CancellationToken cancellationToken = default)
    {
        if (!database.IsKeyMismatched)
        {
            throw new InvalidOperationException("The database is not in the key-mismatch state.");
        }

        // First the new key material, then the moving: if this fails nothing has changed.
        await keys.PrepareNewKeyAsync(cancellationToken);

        var archive = RecoveryArchive.Directory(options, RecoveryArchive.Kind.KeyMismatch, clock.UtcNow);
        Directory.CreateDirectory(archive);
        SqliteConnection.ClearAllPools();
        foreach (var file in DatabaseFiles().Concat(keys.KeyFiles))
        {
            if (File.Exists(file))
            {
                File.Move(file, Path.Combine(archive, Path.GetFileName(file)), overwrite: false);
            }
        }

        RecoveryArchive.Prune(options, RecoveryArchive.Kind.KeyMismatch, KeepSets, archive);
        await database.ResetAfterRecoveryAsync(cancellationToken);
        await database.OpenAsync(cancellationToken);
        logger.StartedFresh();
    }

    public async Task<int> SetAsideUnreadableSettingsAsync(CancellationToken cancellationToken = default)
    {
        var cipher = database.Cipher;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        // One time for the whole run: the rows of one run form one set, and the newest sets are kept whole.
        var saved = clock.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        var moved = 0;
        foreach (var key in SettingKeys)
        {
            var record = await SettingsTable.ReadAsync(connection, key, cancellationToken);
            if (record is null || IsReadable(cipher, record, key))
            {
                continue;
            }

            await using (var insert = connection.CreateCommand())
            {
                insert.Transaction = transaction;
                insert.CommandText = """
                    INSERT INTO settings_unreadable (key, saved_utc, nonce, ciphertext, tag)
                    VALUES ($key, $saved, $nonce, $ciphertext, $tag);
                    """;
                insert.Parameters.AddWithValue("$key", key);
                insert.Parameters.AddWithValue("$saved", saved);
                insert.Parameters.AddWithValue("$nonce", record.Nonce);
                insert.Parameters.AddWithValue("$ciphertext", record.Ciphertext);
                insert.Parameters.AddWithValue("$tag", record.Tag);
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var delete = connection.CreateCommand())
            {
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM settings WHERE key = $key;";
                delete.Parameters.AddWithValue("$key", key);
                await delete.ExecuteNonQueryAsync(cancellationToken);
            }

            moved++;
        }

        if (moved > 0)
        {
            await using var prune = connection.CreateCommand();
            prune.Transaction = transaction;
            prune.CommandText = $"""
                DELETE FROM settings_unreadable
                WHERE saved_utc NOT IN (
                    SELECT saved_utc FROM settings_unreadable GROUP BY saved_utc ORDER BY MAX(id) DESC LIMIT {KeepSets});
                """;
            await prune.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        logger.SettingsSetAside(moved);
        return moved;
    }

    private static bool IsReadable(RecordCipher cipher, EncryptedRecord record, string key)
    {
        try
        {
            CryptographicOperations.ZeroMemory(cipher.Decrypt(record, AssociatedData.ForSetting(key)));
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private IEnumerable<string> DatabaseFiles() =>
        [options.DatabasePath, options.DatabasePath + "-wal", options.DatabasePath + "-shm", options.DatabasePath + "-journal"];
}
