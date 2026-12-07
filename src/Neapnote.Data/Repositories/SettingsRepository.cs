using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Storage;
using Neapnote.Data.Crypto;

namespace Neapnote.Data.Repositories;

/// <summary>Encrypted key-value settings. Neither keys nor values are logged.</summary>
public sealed class SettingsRepository(NeapnoteDatabase database, ILogger<SettingsRepository> logger)
    : ISettingsRepository
{
    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        EnsureUserKey(key);
        var cipher = database.Cipher;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        var record = await SettingsTable.ReadAsync(connection, key, cancellationToken);
        if (record is null)
        {
            return null;
        }

        byte[] plaintext;
        try
        {
            plaintext = cipher.Decrypt(record, AssociatedData.ForSetting(key));
        }
        catch (CryptographicException ex)
        {
            var errorType = ex.GetType().Name;
            logger.SettingUnreadable(errorType);
            throw RecordUnreadableException.ForSetting(errorType);
        }

        try
        {
            return Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => SetCoreAsync(key, value, cancellationToken), cancellationToken);

    private async Task SetCoreAsync(string key, string value, CancellationToken cancellationToken)
    {
        EnsureUserKey(key);
        var start = Stopwatch.GetTimestamp();
        var cipher = database.Cipher;
        var plaintext = Encoding.UTF8.GetBytes(value);
        EncryptedRecord record;
        try
        {
            record = cipher.Encrypt(plaintext, AssociatedData.ForSetting(key));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await SettingsTable.WriteAsync(connection, key, record, cancellationToken);
        logger.SettingSaved((long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default) =>
        database.RunWriteAsync(() => RemoveCoreAsync(key, cancellationToken), cancellationToken);

    private async Task<bool> RemoveCoreAsync(string key, CancellationToken cancellationToken)
    {
        EnsureUserKey(key);
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        return await SettingsTable.DeleteAsync(connection, key, cancellationToken);
    }

    private static void EnsureUserKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.StartsWith(NeapnoteDatabase.ReservedSettingPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException("Setting keys starting with 'sys.' are reserved.", nameof(key));
        }
    }
}
