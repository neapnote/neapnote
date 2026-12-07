using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Entries;
using Neapnote.Core.Storage;
using Neapnote.Data.Keys;
using Neapnote.Data.Repositories;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Keys;

/// <summary>The explicit way out of a key mismatch: nothing deleted, new wrapping key generation.</summary>
public sealed class StorageRecoveryTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly TempDatabaseFile _db = new();
    private readonly FakeKeyWrapper _wrapper = new();
    private readonly FakeClock _clock = new(Start);
    private readonly CapturingLoggerFactory _logs = new();

    private string KeyFile => Path.Combine(_db.DirectoryPath, "keys", "datakey.v1.bin");

    private string ArchiveRoot => Path.Combine(_db.DirectoryPath, "unreadable");

    public void Dispose() => _db.Dispose();

    private WrappedKeyStore NewKeyStore() => new(KeyFile, _wrapper, NullLogger<WrappedKeyStore>.Instance);

    private NeapnoteDatabase NewDatabase(WrappedKeyStore keys) =>
        new(new NeapnoteDatabaseOptions(_db.Path), keys, _logs);

    private StorageRecovery NewRecovery(NeapnoteDatabase database, WrappedKeyStore keys) =>
        new(database, new NeapnoteDatabaseOptions(_db.Path), keys, _clock, _logs.CreateLogger<StorageRecovery>());

    private async Task<(NeapnoteDatabase Database, WrappedKeyStore Keys, EntryRepository Entries)> StartWithDataAsync()
    {
        var keys = NewKeyStore();
        var database = NewDatabase(keys);
        await database.OpenAsync();
        var entries = new EntryRepository(database, _logs.CreateLogger<EntryRepository>());
        await entries.SaveAsync(Entry.Create(Sentinels.Day, new NotePayload { Text = Sentinels.NoteText }, _clock));
        database.Dispose();
        return (database, keys, entries);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = await _db.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
        SqliteConnection.ClearAllPools();
    }

    private async Task BreakAsync(KeyMismatchReason reason)
    {
        switch (reason)
        {
            case KeyMismatchReason.KeyMissing:
                File.Delete(KeyFile);
                break;
            case KeyMismatchReason.KeyInvalid:
                await File.WriteAllBytesAsync(KeyFile, new byte[10]);
                break;
            case KeyMismatchReason.CheckFailed:
                await ExecuteAsync("UPDATE settings SET tag = zeroblob(length(tag)) WHERE key = 'sys.keyCheck';");
                break;
            case KeyMismatchReason.CheckMissing:
                await ExecuteAsync("DELETE FROM settings WHERE key = 'sys.keyCheck';");
                break;
            case KeyMismatchReason.KeyStoreInconsistent:
                _wrapper.LoseKey();
                break;
        }
    }

    public static TheoryData<KeyMismatchReason> Reasons() =>
        new(Enum.GetValues<KeyMismatchReason>());

    [Theory]
    [MemberData(nameof(Reasons))]
    public async Task Every_mismatch_reason_has_a_way_out_that_keeps_the_old_data_aside(KeyMismatchReason reason)
    {
        await StartWithDataAsync();
        var oldDatabaseBytes = await File.ReadAllBytesAsync(_db.Path);
        var oldKeyFile = await File.ReadAllBytesAsync(KeyFile);
        await BreakAsync(reason);
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        var thrown = await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());
        Assert.Equal(reason, thrown.Reason);

        await NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync();

        // The app runs again, with an empty database and a new key.
        var entries = new EntryRepository(database, _logs.CreateLogger<EntryRepository>());
        Assert.Empty((await entries.GetRangeAsync(Sentinels.Day, Sentinels.Day)).Entries);
        await entries.SaveAsync(Entry.Create(Sentinels.Day, new NotePayload { Text = "new" }, _clock));
        // The old database and key file were moved, byte for byte, not deleted.
        var set = Assert.Single(Directory.GetDirectories(ArchiveRoot));
        Assert.Equal(oldDatabaseBytes.Length > 0, File.Exists(Path.Combine(set, "neapnote.db")));
        if (reason != KeyMismatchReason.KeyMissing && reason != KeyMismatchReason.KeyInvalid)
        {
            Assert.Equal(oldKeyFile, await File.ReadAllBytesAsync(Path.Combine(set, "datakey.v1.bin")));
        }

        // The key file now names generation 2, and a restart opens normally.
        Assert.Equal(2, DataKeyFile.Read(await File.ReadAllBytesAsync(KeyFile))!.Generation);
        using var restarted = NewDatabase(NewKeyStore());
        await restarted.OpenAsync();
    }

    [Fact]
    public async Task The_old_wrapping_key_is_never_recreated_or_removed()
    {
        await StartWithDataAsync();
        await BreakAsync(KeyMismatchReason.KeyMissing);
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());

        await NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync();

        Assert.Equal([1, 2], _wrapper.CreatedGenerations);
        Assert.Equal([1, 2], _wrapper.Generations);
        Assert.Empty(_wrapper.RecreatedGenerations);
    }

    [Fact]
    public async Task A_second_recovery_uses_the_next_generation_and_the_first_stays()
    {
        await StartWithDataAsync();
        await BreakAsync(KeyMismatchReason.KeyMissing);
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());
        await NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync();
        database.Dispose();
        _clock.Advance(TimeSpan.FromMinutes(1));

        File.Delete(KeyFile);
        var keys2 = NewKeyStore();
        using var database2 = NewDatabase(keys2);
        await Assert.ThrowsAsync<KeyMismatchException>(() => database2.OpenAsync());
        await NewRecovery(database2, keys2).StartFreshAfterKeyMismatchAsync();

        Assert.Equal([1, 2, 3], _wrapper.CreatedGenerations);
        Assert.Equal(3, DataKeyFile.Read(await File.ReadAllBytesAsync(KeyFile))!.Generation);
        Assert.Equal(2, Directory.GetDirectories(ArchiveRoot).Length);
    }

    [Fact]
    public async Task Only_the_newest_three_sets_are_kept()
    {
        await StartWithDataAsync();
        for (var i = 0; i < 5; i++)
        {
            await BreakAsync(KeyMismatchReason.KeyMissing);
            var keys = NewKeyStore();
            using var database = NewDatabase(keys);
            await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());
            _clock.Advance(TimeSpan.FromMinutes(1));
            await NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync();
            // Make the next round a mismatch again: records exist, the key file goes missing.
            await new EntryRepository(database, _logs.CreateLogger<EntryRepository>())
                .SaveAsync(Entry.Create(Sentinels.Day, new NotePayload { Text = "x" }, _clock));
        }

        var sets = Directory.GetDirectories(ArchiveRoot).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(StorageRecovery.KeepSets, sets.Count);
        Assert.Equal(sets.Order(), sets);
        Assert.Equal("20261102T100500000Z", sets[^1]); // the newest one is never the one that gets pruned
    }

    [Fact]
    public async Task Restore_copies_neither_count_nor_get_removed_by_a_recovery()
    {
        await StartWithDataAsync();
        var restoreCopies = new[] { "20200101T000000000Z-restore", "20200102T000000000Z-restore" };
        foreach (var name in restoreCopies)
        {
            Directory.CreateDirectory(Path.Combine(ArchiveRoot, name));
        }

        for (var i = 0; i < 4; i++)
        {
            await BreakAsync(KeyMismatchReason.KeyMissing);
            var keys = NewKeyStore();
            using var database = NewDatabase(keys);
            await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());
            _clock.Advance(TimeSpan.FromMinutes(1));
            await NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync();
            await new EntryRepository(database, _logs.CreateLogger<EntryRepository>())
                .SaveAsync(Entry.Create(Sentinels.Day, new NotePayload { Text = "x" }, _clock));
        }

        var sets = Directory.GetDirectories(ArchiveRoot).Select(Path.GetFileName).ToList();
        Assert.Equal(StorageRecovery.KeepSets, sets.Count(s => !s!.EndsWith("-restore", StringComparison.Ordinal)));
        Assert.All(restoreCopies, name => Assert.Contains(name, sets));
    }

    [Fact]
    public async Task Moving_settings_aside_is_not_possible_while_the_key_does_not_fit()
    {
        await StartWithDataAsync();
        await BreakAsync(KeyMismatchReason.CheckFailed);
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());

        await Assert.ThrowsAsync<KeyMismatchException>(() => NewRecovery(database, keys).SetAsideUnreadableSettingsAsync());
    }

    [Fact]
    public async Task Recovery_is_refused_while_there_is_no_mismatch_and_changes_nothing()
    {
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        await database.OpenAsync();
        var before = _wrapper.CreatedGenerations.ToList();

        await Assert.ThrowsAsync<InvalidOperationException>(() => NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync());

        Assert.True(File.Exists(_db.Path));
        Assert.True(File.Exists(KeyFile));
        Assert.False(Directory.Exists(ArchiveRoot));
        Assert.Equal(before, _wrapper.CreatedGenerations);
    }

    [Fact]
    public async Task A_key_store_that_does_not_answer_changes_nothing()
    {
        await StartWithDataAsync();
        await BreakAsync(KeyMismatchReason.KeyMissing);
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());
        _wrapper.FailNext(KeyWrapFailure.Unavailable, KeyWrapFailure.Unavailable);

        await Assert.ThrowsAsync<KeyStoreUnavailableException>(() => NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync());

        Assert.True(File.Exists(_db.Path));
        Assert.False(Directory.Exists(ArchiveRoot));
        Assert.Equal([1], _wrapper.CreatedGenerations);
    }

    [Fact]
    public async Task A_temporary_key_store_error_at_open_is_not_a_mismatch_and_offers_no_reset()
    {
        await StartWithDataAsync();
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        _wrapper.FailNext(KeyWrapFailure.Unavailable, KeyWrapFailure.Unavailable);

        await Assert.ThrowsAsync<KeyStoreUnavailableException>(() => database.OpenAsync());

        Assert.False(database.IsKeyMismatched);
        await Assert.ThrowsAsync<InvalidOperationException>(() => NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync());
    }

    [Fact]
    public async Task An_interrupted_recovery_continues_with_the_newest_wrapping_key()
    {
        await StartWithDataAsync();
        await BreakAsync(KeyMismatchReason.KeyMissing);
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());
        // The recovery got as far as the new wrapping key and the moving, then the app stopped.
        await keys.PrepareNewKeyAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_db.Path);

        using var restarted = NewDatabase(NewKeyStore());
        await restarted.OpenAsync();

        Assert.Equal(2, DataKeyFile.Read(await File.ReadAllBytesAsync(KeyFile))!.Generation);
        Assert.Equal([1, 2], _wrapper.CreatedGenerations);
        Assert.Empty(_wrapper.RecreatedGenerations);
    }

    [Fact]
    public async Task Setup_continues_with_an_existing_wrapping_key_by_using_it_only()
    {
        // First start interrupted between the wrapping key and the key file.
        _wrapper.EnsureWrappingKey();

        using var database = NewDatabase(NewKeyStore());
        await database.OpenAsync();

        Assert.Equal([1], _wrapper.CreatedGenerations);
        Assert.Equal([1], _wrapper.Generations);
        Assert.Empty(_wrapper.RecreatedGenerations);
        Assert.Equal(1, DataKeyFile.Read(await File.ReadAllBytesAsync(KeyFile))!.Generation);
    }

    [Fact]
    public async Task A_changed_generation_in_the_key_file_is_detected()
    {
        await StartWithDataAsync();
        await BreakAsync(KeyMismatchReason.KeyMissing);
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());
        await NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync();
        database.Dispose();
        _wrapper.EnsureWrappingKey(3); // a wrapping key exists, but the file must not be able to point to it
        var bytes = await File.ReadAllBytesAsync(KeyFile);
        bytes[2] = 3;
        await File.WriteAllBytesAsync(KeyFile, bytes);

        using var tampered = NewDatabase(NewKeyStore());
        var ex = await Assert.ThrowsAsync<KeyMismatchException>(() => tampered.OpenAsync());

        Assert.Equal(KeyMismatchReason.KeyInvalid, ex.Reason);
    }

    [Fact]
    public async Task Logs_contain_no_health_data()
    {
        await StartWithDataAsync();
        await BreakAsync(KeyMismatchReason.KeyMissing);
        var keys = NewKeyStore();
        using var database = NewDatabase(keys);
        await Assert.ThrowsAsync<KeyMismatchException>(() => database.OpenAsync());

        await NewRecovery(database, keys).StartFreshAfterKeyMismatchAsync();

        Assert.NotEmpty(_logs.Logs);
        Assert.All(_logs.Logs, log =>
        {
            Assert.Null(log.Exception);
            Assert.All(Sentinels.All, s => Assert.DoesNotContain(s, log.Message));
        });
    }
}
