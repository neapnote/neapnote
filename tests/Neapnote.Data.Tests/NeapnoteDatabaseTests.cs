using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Storage;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests;

public sealed class NeapnoteDatabaseTests : IDisposable
{
    private readonly TempDatabaseFile _file = new();
    private readonly InMemorySecureKeyStore _keyStore = new();

    [Fact]
    public async Task First_open_creates_the_key_and_the_key_check()
    {
        using var database = Create();

        await database.OpenAsync();

        Assert.Equal(32, (await _keyStore.GetAsync(NeapnoteDatabase.DataKeyName))!.Length);
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM settings WHERE key = 'sys.keyCheck';"));
    }

    [Fact]
    public async Task Reopening_with_the_same_key_succeeds()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        using var second = Create();
        await second.OpenAsync();

        _ = second.Cipher;
    }

    [Fact]
    public async Task Another_key_is_a_key_mismatch_and_blocks_all_access()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        await _keyStore.SetAsync(NeapnoteDatabase.DataKeyName, RandomNumberGenerator.GetBytes(32));
        using var second = Create();

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => second.OpenAsync());
        Assert.Equal(KeyMismatchReason.CheckFailed, ex.Reason);
        Assert.Throws<KeyMismatchException>(() => second.Cipher);
        await Assert.ThrowsAsync<KeyMismatchException>(() => second.OpenConnectionAsync(default));
        await Assert.ThrowsAsync<KeyMismatchException>(() => second.OpenAsync());
    }

    [Fact]
    public async Task A_lost_key_is_a_key_mismatch_and_no_new_key_is_created()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        await _keyStore.RemoveAsync(NeapnoteDatabase.DataKeyName);
        using var second = Create();

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => second.OpenAsync());
        Assert.Equal(KeyMismatchReason.KeyMissing, ex.Reason);
        Assert.Null(await _keyStore.GetAsync(NeapnoteDatabase.DataKeyName));
    }

    [Fact]
    public async Task A_key_of_wrong_length_is_a_key_mismatch()
    {
        await _keyStore.SetAsync(NeapnoteDatabase.DataKeyName, new byte[16]);
        using var database = Create();

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());
        Assert.Equal(KeyMismatchReason.KeyInvalid, ex.Reason);
    }

    [Fact]
    public async Task A_missing_key_check_with_existing_records_is_a_key_mismatch()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        await ExecuteAsync("""
            DELETE FROM settings;
            INSERT INTO settings (key, nonce, ciphertext, tag) VALUES ('ui.language', x'00', x'00', x'00');
            """);
        using var second = Create();

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => second.OpenAsync());
        Assert.Equal(KeyMismatchReason.CheckMissing, ex.Reason);
    }

    [Fact]
    public async Task A_missing_key_check_in_an_empty_database_is_written()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        await ExecuteAsync("DELETE FROM settings;");
        using var second = Create();
        await second.OpenAsync();

        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM settings WHERE key = 'sys.keyCheck';"));
    }

    [Fact]
    public async Task Access_before_open_fails()
    {
        using var database = Create();

        Assert.Throws<InvalidOperationException>(() => database.Cipher);
        await Assert.ThrowsAsync<InvalidOperationException>(() => database.OpenConnectionAsync(default));
    }

    public void Dispose() => _file.Dispose();

    private NeapnoteDatabase Create() =>
        new(new NeapnoteDatabaseOptions(_file.Path), _keyStore, NullLoggerFactory.Instance);

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = await _file.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = await _file.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
