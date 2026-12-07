using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Storage;
using Neapnote.Data.Keys;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Keys;

/// <summary>The states of the key: file, wrapping key and records together.</summary>
public sealed class WrappedKeyStoreDatabaseTests : IDisposable
{
    private readonly TempDatabaseFile _db = new();
    private readonly FakeKeyWrapper _wrapper = new();

    private string KeyFile => Path.Combine(_db.DirectoryPath, "keys", "datakey.v1.bin");

    private NeapnoteDatabase Create() => new(
        new NeapnoteDatabaseOptions(_db.Path),
        new WrappedKeyStore(KeyFile, _wrapper, NullLogger<WrappedKeyStore>.Instance),
        NullLoggerFactory.Instance);

    [Fact]
    public async Task First_start_creates_the_key_and_the_next_start_verifies_it()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        using var second = Create();
        await second.OpenAsync();

        Assert.True(File.Exists(KeyFile));
        Assert.Equal(1, _wrapper.Creations);
    }

    [Fact]
    public async Task An_interrupted_first_start_without_records_continues_with_the_existing_wrapping_key()
    {
        _wrapper.EnsureWrappingKey();

        using var database = Create();
        await database.OpenAsync();

        Assert.Equal(1, _wrapper.Creations);
        Assert.True(File.Exists(KeyFile));
    }

    [Fact]
    public async Task An_interrupted_first_start_after_the_file_but_before_the_key_check_continues()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        await using (var connection = await _db.OpenAsync())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "DELETE FROM settings;";
            await command.ExecuteNonQueryAsync();
        }

        using var second = Create();
        await second.OpenAsync();
    }

    [Fact]
    public async Task A_wrapping_key_without_a_file_but_with_records_is_a_mismatch_and_creates_no_file()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        File.Delete(KeyFile);
        using var second = Create();

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => second.OpenAsync());

        Assert.Equal(KeyMismatchReason.KeyMissing, ex.Reason);
        Assert.False(File.Exists(KeyFile));
        Assert.Equal(1, _wrapper.Creations);
    }

    [Fact]
    public async Task A_file_without_a_wrapping_key_is_a_mismatch_even_for_an_empty_database()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        _wrapper.LoseKey();
        using var second = Create();

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => second.OpenAsync());

        Assert.Equal(KeyMismatchReason.KeyStoreInconsistent, ex.Reason);
        Assert.False(_wrapper.HasKey);
        Assert.True(File.Exists(KeyFile));
    }

    [Fact]
    public async Task Neither_file_nor_key_but_records_is_a_mismatch_and_no_new_key_appears()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        File.Delete(KeyFile);
        var fresh = new FakeKeyWrapper();
        using var second = new NeapnoteDatabase(
            new NeapnoteDatabaseOptions(_db.Path),
            new WrappedKeyStore(KeyFile, fresh, NullLogger<WrappedKeyStore>.Instance),
            NullLoggerFactory.Instance);

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => second.OpenAsync());

        Assert.Equal(KeyMismatchReason.KeyMissing, ex.Reason);
        Assert.False(fresh.HasKey);
        Assert.False(File.Exists(KeyFile));
    }

    [Fact]
    public async Task A_temporary_key_store_failure_does_not_block_a_later_open()
    {
        using (var first = Create())
        {
            await first.OpenAsync();
        }

        _wrapper.FailNext(KeyWrapFailure.Unavailable, KeyWrapFailure.Unavailable);
        using var second = Create();

        await Assert.ThrowsAsync<KeyStoreUnavailableException>(() => second.OpenAsync());
        await second.OpenAsync();
    }

    public void Dispose() => _db.Dispose();
}
