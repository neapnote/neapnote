using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;
using Neapnote.Data.Crypto;
using Neapnote.Data.Schema;

namespace Neapnote.Data;

public sealed record NeapnoteDatabaseOptions(string DatabasePath);

/// <summary>
/// The encrypted database. <see cref="OpenAsync"/> migrates the schema and loads or creates the data key; until it
/// has succeeded, repositories cannot read or write anything. A key mismatch keeps the database closed for good.
/// </summary>
public sealed class NeapnoteDatabase(
    NeapnoteDatabaseOptions options,
    ISecureKeyStore keyStore,
    ILoggerFactory loggerFactory) : IDatabaseOpener, IDisposable
{
    public const string DataKeyName = "neapnote.dataKey.v1";
    internal const string KeyCheckSetting = "sys.keyCheck";
    internal const string ReservedSettingPrefix = "sys.";

    /// <summary>How long a checkpoint waits for readers before it gives up (incomplete, logged).</summary>
    internal const int CheckpointBusyTimeoutMs = 5000;

    private readonly ILogger _logger = loggerFactory.CreateLogger<NeapnoteDatabase>();
    private readonly SemaphoreSlim _openLock = new(1, 1);
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = options.DatabasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
    }.ToString();

    private string UnpooledConnectionString => new SqliteConnectionStringBuilder(_connectionString)
    {
        Pooling = false,
    }.ToString();

    private readonly Lock _writeOrder = new();
    private Task _lastWrite = Task.CompletedTask;
    private RecordCipher? _cipher;
    private KeyMismatchReason? _mismatch;
    private KeyMismatchReason? _keyStoreMismatch;

    private static ReadOnlySpan<byte> KeyCheckPlaintext => "neapnote key check v1"u8;

    public async Task OpenAsync(CancellationToken cancellationToken = default)
    {
        await ThreadPoolHop.Leave();
        await _openLock.WaitAsync(cancellationToken);
        try
        {
            if (_cipher is not null)
            {
                return;
            }

            ThrowIfMismatched();
            await using var connection = await OpenConnectionCoreAsync(cancellationToken);
            await UseWriteAheadLogAsync(connection, cancellationToken);
            await new MigrationRunner(loggerFactory.CreateLogger<MigrationRunner>()).RunAsync(connection, cancellationToken);
            try
            {
                _cipher = await LoadOrCreateKeyAsync(connection, cancellationToken);
                _keyStoreMismatch = null;
            }
            catch (KeyMismatchException ex)
            {
                // A mismatch reported by the key store itself is not latched (a retry may succeed, e.g. when the
                // platform key is back), but the recovery must know that the open failed because of it.
                _keyStoreMismatch = ex.Reason;
                throw;
            }
        }
        finally
        {
            _openLock.Release();
        }
    }

    /// <summary>Whether opening failed with a key mismatch and the database is therefore closed.</summary>
    internal bool IsKeyMismatched => _mismatch is not null || _keyStoreMismatch is not null;

    /// <summary>
    /// Forgets a key mismatch so that <see cref="OpenAsync"/> starts over. Only the explicit recovery calls this,
    /// after it moved the unreadable database and the key files aside.
    /// </summary>
    internal async Task ResetAfterRecoveryAsync(CancellationToken cancellationToken)
    {
        await _openLock.WaitAsync(cancellationToken);
        try
        {
            _cipher?.Dispose();
            _cipher = null;
            _mismatch = null;
            _keyStoreMismatch = null;
        }
        finally
        {
            _openLock.Release();
        }
    }

    internal RecordCipher Cipher
    {
        get
        {
            ThrowIfMismatched();
            return _cipher ?? throw new InvalidOperationException("The database has not been opened.");
        }
    }

    /// <summary>A new connection to the opened database. Throws if opening failed or has not happened yet.</summary>
    internal Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        _ = Cipher;
        return OpenConnectionCoreAsync(cancellationToken);
    }

    /// <summary>
    /// Like <see cref="OpenConnectionAsync"/>, but not from the pool and really closed on dispose: for settings that must
    /// not stay on a pooled connection (<c>temp_store</c> for <c>VACUUM</c>).
    /// </summary>
    internal Task<SqliteConnection> OpenUnpooledConnectionAsync(CancellationToken cancellationToken)
    {
        _ = Cipher;
        return OpenConnectionCoreAsync(cancellationToken, UnpooledConnectionString);
    }

    public void Dispose()
    {
        _cipher?.Dispose();
        _openLock.Dispose();
    }

    /// <summary>
    /// Runs <paramref name="write"/> on the thread pool after every write called before it has finished, so writes land
    /// in the order they were called. Reads do not queue. A failed write does not stop the next one.
    /// </summary>
    internal Task<T> RunWriteAsync<T>(Func<Task<T>> write, CancellationToken cancellationToken)
    {
        lock (_writeOrder)
        {
            var task = RunAfterAsync(_lastWrite, write, cancellationToken);
            _lastWrite = task.ContinueWith(static _ => { }, CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return task;
        }
    }

    internal Task RunWriteAsync(Func<Task> write, CancellationToken cancellationToken) =>
        RunWriteAsync(async () =>
        {
            await write();
            return true;
        }, cancellationToken);

    private static async Task<T> RunAfterAsync<T>(Task previous, Func<Task<T>> write,
        CancellationToken cancellationToken)
    {
        await previous.ConfigureAwait(false);
        await ThreadPoolHop.Leave();
        cancellationToken.ThrowIfCancellationRequested();
        return await write();
    }

    /// <summary>
    /// Write-ahead logging: reading never waits for a writer, so a long health import cannot freeze
    /// the pages. The mode is stored in the file; setting it again is a no-op.
    /// </summary>
    private static async Task UseWriteAheadLogAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = WAL;";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// <c>wal_checkpoint(TRUNCATE)</c>: copies the -wal into the database and empties it, so old page versions of
    /// deleted or replaced rows do not stay there. Waits up to five seconds for readers; returns
    /// whether the checkpoint was complete (false: a reader kept it from finishing, the next one catches up).
    /// </summary>
    internal static async Task<bool> CheckpointAsync(SqliteConnection connection, CancellationToken cancellationToken,
        int busyTimeoutMs = CheckpointBusyTimeoutMs)
    {
        await using (var timeout = connection.CreateCommand())
        {
            // A statement of its own: in one command, the reader would see the row of busy_timeout instead.
            timeout.CommandText = $"PRAGMA busy_timeout = {busyTimeoutMs};";
            await timeout.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        // One row: busy (1 when a reader or writer kept it from finishing), frames in the log, frames checkpointed.
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) && reader.GetInt64(0) == 0;
    }

    /// <summary>
    /// Opens a connection with <c>secure_delete</c> on: SQLite then overwrites freed content, so a
    /// deleted row's plaintext columns (day, kind, origin, id) do not stay readable in the file. The setting is per
    /// connection and not stored in the file, so every connection sets it.
    /// </summary>
    private async Task<SqliteConnection> OpenConnectionCoreAsync(CancellationToken cancellationToken,
        string? connectionString = null)
    {
        var connection = new SqliteConnection(connectionString ?? _connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA secure_delete = ON;";
            await command.ExecuteNonQueryAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task<RecordCipher> LoadOrCreateKeyAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var key = await keyStore.GetAsync(DataKeyName, cancellationToken);
        var check = await SettingsTable.ReadAsync(connection, KeyCheckSetting, cancellationToken);

        if (key is null)
        {
            if (check is not null || await HasEncryptedRowsAsync(connection, cancellationToken))
            {
                throw Mismatch(KeyMismatchReason.KeyMissing);
            }

            key = RandomNumberGenerator.GetBytes(RecordCipher.KeySize);
            await keyStore.SetAsync(DataKeyName, key, cancellationToken);
            var created = CreateCipher(key);
            await WriteKeyCheckAsync(connection, created, cancellationToken);
            _logger.DataKeyCreated();
            return created;
        }

        if (key.Length != RecordCipher.KeySize)
        {
            CryptographicOperations.ZeroMemory(key);
            throw Mismatch(KeyMismatchReason.KeyInvalid);
        }

        var cipher = CreateCipher(key);
        if (check is null)
        {
            if (await HasEncryptedRowsAsync(connection, cancellationToken))
            {
                cipher.Dispose();
                throw Mismatch(KeyMismatchReason.CheckMissing);
            }

            // The key was stored, but the app stopped before the check was written.
            await WriteKeyCheckAsync(connection, cipher, cancellationToken);
            _logger.KeyCheckWritten();
            return cipher;
        }

        try
        {
            var plaintext = cipher.Decrypt(check, AssociatedData.ForSetting(KeyCheckSetting));
            if (!plaintext.AsSpan().SequenceEqual(KeyCheckPlaintext))
            {
                throw new CryptographicException("Unexpected key check content.");
            }
        }
        catch (CryptographicException)
        {
            cipher.Dispose();
            throw Mismatch(KeyMismatchReason.CheckFailed);
        }

        _logger.DataKeyVerified();
        return cipher;
    }

    private static RecordCipher CreateCipher(byte[] key)
    {
        var cipher = new RecordCipher(key);
        CryptographicOperations.ZeroMemory(key);
        return cipher;
    }

    private static Task WriteKeyCheckAsync(SqliteConnection connection, RecordCipher cipher,
        CancellationToken cancellationToken) =>
        SettingsTable.WriteAsync(connection, KeyCheckSetting,
            cipher.Encrypt(KeyCheckPlaintext, AssociatedData.ForSetting(KeyCheckSetting)), cancellationToken);

    private static async Task<bool> HasEncryptedRowsAsync(SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (SELECT 1 FROM settings)
                OR EXISTS (SELECT 1 FROM entries)
                OR EXISTS (SELECT 1 FROM health_samples)
                OR EXISTS (SELECT 1 FROM health_days);
            """;
        return (long)(await command.ExecuteScalarAsync(cancellationToken))! != 0;
    }

    private KeyMismatchException Mismatch(KeyMismatchReason reason)
    {
        _mismatch = reason;
        _logger.KeyMismatch(reason);
        return new KeyMismatchException(reason);
    }

    private void ThrowIfMismatched()
    {
        if (_mismatch is { } reason)
        {
            throw new KeyMismatchException(reason);
        }
    }
}
