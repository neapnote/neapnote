using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Storage;
using Neapnote.Data.Keys;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Keys;

public sealed class WrappedKeyStoreTests : IDisposable
{
    private const string Name = NeapnoteDatabase.DataKeyName;

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "neapnote-tests", Guid.NewGuid().ToString("N"));

    private readonly FakeKeyWrapper _wrapper = new();

    private string FilePath => Path.Combine(_directory, "keys", "datakey.v1.bin");

    private WrappedKeyStore Create() => new(FilePath, _wrapper, NullLogger<WrappedKeyStore>.Instance);

    [Fact]
    public async Task Nothing_stored_yields_null_and_creates_nothing()
    {
        Assert.Null(await Create().GetAsync(Name));

        Assert.False(File.Exists(FilePath));
        Assert.False(_wrapper.HasKey);
    }

    [Fact]
    public async Task A_stored_key_survives_a_new_store_instance()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        await Create().SetAsync(Name, key);

        Assert.Equal(key, await Create().GetAsync(Name));
        Assert.Equal(61, new FileInfo(FilePath).Length);
        Assert.False(File.ReadAllBytes(FilePath).AsSpan().IndexOf(key) >= 0);
    }

    [Fact]
    public async Task An_existing_file_is_never_overwritten()
    {
        var store = Create();
        await store.SetAsync(Name, RandomNumberGenerator.GetBytes(32));
        var before = File.ReadAllBytes(FilePath);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SetAsync(Name, RandomNumberGenerator.GetBytes(32)));

        Assert.Equal(before, File.ReadAllBytes(FilePath));
    }

    [Fact]
    public async Task A_wrapping_key_without_a_file_is_reused_not_replaced()
    {
        _wrapper.EnsureWrappingKey();
        var key = RandomNumberGenerator.GetBytes(32);

        await Create().SetAsync(Name, key);

        Assert.Equal(1, _wrapper.Creations);
        Assert.Equal(key, await Create().GetAsync(Name));
    }

    [Fact]
    public async Task A_file_without_a_wrapping_key_is_a_key_store_inconsistency_and_stays()
    {
        await Create().SetAsync(Name, RandomNumberGenerator.GetBytes(32));
        var before = File.ReadAllBytes(FilePath);
        _wrapper.LoseKey();

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => Create().GetAsync(Name));

        Assert.Equal(KeyMismatchReason.KeyStoreInconsistent, ex.Reason);
        Assert.Equal(before, File.ReadAllBytes(FilePath));
        Assert.False(_wrapper.HasKey);
    }

    [Fact]
    public async Task A_tampered_file_is_an_invalid_key_and_stays()
    {
        await Create().SetAsync(Name, RandomNumberGenerator.GetBytes(32));
        var bytes = File.ReadAllBytes(FilePath);
        bytes[20] ^= 0xFF;
        File.WriteAllBytes(FilePath, bytes);

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => Create().GetAsync(Name));

        Assert.Equal(KeyMismatchReason.KeyInvalid, ex.Reason);
        Assert.Equal(bytes, File.ReadAllBytes(FilePath));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    [InlineData(100)]
    public async Task A_file_of_the_wrong_length_is_an_invalid_key(int length)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllBytes(FilePath, new byte[length]);

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => Create().GetAsync(Name));

        Assert.Equal(KeyMismatchReason.KeyInvalid, ex.Reason);
        Assert.Equal(length, new FileInfo(FilePath).Length);
    }

    [Fact]
    public async Task A_temporary_failure_is_retried_once_and_then_succeeds()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        await Create().SetAsync(Name, key);
        _wrapper.FailNext(KeyWrapFailure.Unavailable);

        Assert.Equal(key, await Create().GetAsync(Name));
    }

    [Fact]
    public async Task A_second_temporary_failure_is_reported_and_nothing_changes()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        await Create().SetAsync(Name, key);
        var before = File.ReadAllBytes(FilePath);
        _wrapper.FailNext(KeyWrapFailure.Unavailable, KeyWrapFailure.Unavailable);

        await Assert.ThrowsAsync<KeyStoreUnavailableException>(() => Create().GetAsync(Name));

        Assert.Equal(before, File.ReadAllBytes(FilePath));
        Assert.True(_wrapper.HasKey);
        Assert.Equal(key, await Create().GetAsync(Name));
    }

    [Fact]
    public async Task A_temporary_failure_while_storing_creates_no_file()
    {
        _wrapper.FailNext(KeyWrapFailure.Unavailable, KeyWrapFailure.Unavailable);

        await Assert.ThrowsAsync<KeyStoreUnavailableException>(() =>
            Create().SetAsync(Name, RandomNumberGenerator.GetBytes(32)));

        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public async Task A_permanently_invalid_wrapping_key_is_an_invalid_key_without_retry()
    {
        await Create().SetAsync(Name, RandomNumberGenerator.GetBytes(32));
        var callsBefore = _wrapper.Calls;
        _wrapper.FailNext(KeyWrapFailure.Invalid);

        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => Create().GetAsync(Name));

        Assert.Equal(KeyMismatchReason.KeyInvalid, ex.Reason);
        Assert.Equal(1, _wrapper.Calls - callsBefore);
        Assert.True(File.Exists(FilePath));
    }

    [Fact]
    public async Task The_key_is_never_removed_and_other_names_are_rejected()
    {
        await Assert.ThrowsAsync<NotSupportedException>(() => Create().RemoveAsync(Name));
        await Assert.ThrowsAsync<ArgumentException>(() => Create().GetAsync("other"));
        await Assert.ThrowsAsync<ArgumentException>(() => Create().SetAsync("other", new byte[32]));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
