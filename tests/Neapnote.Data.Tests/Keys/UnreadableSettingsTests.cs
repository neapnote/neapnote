using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;
using Neapnote.Data.Keys;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Keys;

public sealed class UnreadableSettingsTests : IAsyncDisposable
{
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.Zero));
    private OpenDatabase? _open;

    public ValueTask DisposeAsync()
    {
        _open?.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task<(OpenDatabase Db, StorageRecovery Recovery)> StartAsync()
    {
        _open = await OpenDatabase.CreateAsync();
        var recovery = new StorageRecovery(_open.Database, new NeapnoteDatabaseOptions(_open.File.Path),
            new NoKeys(), _clock, NullLogger<StorageRecovery>.Instance);
        return (_open, recovery);
    }

    private static async Task<long> CountAsync(OpenDatabase db, string sql)
    {
        await using var connection = await db.File.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static Task CorruptAsync(OpenDatabase db, string key) =>
        // The tag, not the ciphertext: a one-byte value can already encrypt to a zero byte (1 in 256), a zero tag of 16
        // bytes practically never occurs, so decryption fails every time.
        db.ExecuteAsync("UPDATE settings SET tag = zeroblob(length(tag)) WHERE key = $key;", ("$key", key));

    [Fact]
    public async Task Only_the_unreadable_setting_is_moved_aside_and_its_defaults_apply()
    {
        var (db, recovery) = await StartAsync();
        await db.Settings.SetAsync("app.preferences", Sentinels.SettingValue);
        await db.Settings.SetAsync("app.modules", "[1]");
        await CorruptAsync(db, "app.modules");

        var moved = await recovery.SetAsideUnreadableSettingsAsync();

        Assert.Equal(1, moved);
        Assert.Null(await db.Settings.GetAsync("app.modules"));
        Assert.Equal(Sentinels.SettingValue, await db.Settings.GetAsync("app.preferences"));
        Assert.Equal(1, await CountAsync(db, "SELECT COUNT(*) FROM settings_unreadable WHERE key = 'app.modules';"));
        Assert.Equal(1, await CountAsync(db, "SELECT COUNT(*) FROM settings WHERE key = 'sys.keyCheck';"));
    }

    [Fact]
    public async Task The_moved_row_stays_encrypted_exactly_as_it_was()
    {
        var (db, recovery) = await StartAsync();
        await db.Settings.SetAsync("app.customTags", "[]");
        await CorruptAsync(db, "app.customTags");
        await using var connection = await db.File.OpenAsync();
        await using var read = connection.CreateCommand();
        read.CommandText = "SELECT hex(nonce || ciphertext || tag) FROM settings WHERE key = 'app.customTags';";
        var before = (string)(await read.ExecuteScalarAsync())!;

        await recovery.SetAsideUnreadableSettingsAsync();

        await using var readAfter = connection.CreateCommand();
        readAfter.CommandText = "SELECT hex(nonce || ciphertext || tag) FROM settings_unreadable;";
        Assert.Equal(before, (string)(await readAfter.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task Readable_settings_are_left_alone()
    {
        var (db, recovery) = await StartAsync();
        await db.Settings.SetAsync("app.preferences", "{}");

        Assert.Equal(0, await recovery.SetAsideUnreadableSettingsAsync());

        Assert.Equal("{}", await db.Settings.GetAsync("app.preferences"));
        Assert.Equal(0, await CountAsync(db, "SELECT COUNT(*) FROM settings_unreadable;"));
    }

    private static readonly string[] FourKeys = ["app.preferences", "app.modules", "app.customTags", "app.wallpaperImage"];

    private static async Task CorruptAllAsync(OpenDatabase db, IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            await db.Settings.SetAsync(key, "x");
            await CorruptAsync(db, key);
        }
    }

    [Fact]
    public async Task All_rows_of_one_run_are_kept_even_beyond_three()
    {
        var (db, recovery) = await StartAsync();
        await CorruptAllAsync(db, FourKeys);

        Assert.Equal(4, await recovery.SetAsideUnreadableSettingsAsync());

        Assert.Equal(4, await CountAsync(db, "SELECT COUNT(*) FROM settings_unreadable;"));
        Assert.Equal(1, await CountAsync(db, "SELECT COUNT(DISTINCT saved_utc) FROM settings_unreadable;"));
    }

    [Fact]
    public async Task Only_the_newest_three_sets_are_kept_whole()
    {
        var (db, recovery) = await StartAsync();
        // Run 1 moves two rows, runs 2 to 4 one row each; after run 4 the two rows of run 1 go together.
        await CorruptAllAsync(db, FourKeys[..2]);
        await recovery.SetAsideUnreadableSettingsAsync();
        foreach (var key in new[] { "app.customTags", "app.wallpaperImage", "app.preferences" })
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            await CorruptAllAsync(db, [key]);
            await recovery.SetAsideUnreadableSettingsAsync();
        }

        Assert.Equal(3, await CountAsync(db, "SELECT COUNT(*) FROM settings_unreadable;"));
        Assert.Equal(3, await CountAsync(db, "SELECT COUNT(DISTINCT saved_utc) FROM settings_unreadable;"));
        Assert.Equal(0, await CountAsync(db, "SELECT COUNT(*) FROM settings_unreadable WHERE key = 'app.modules';"));
        Assert.Equal(1, await CountAsync(db, "SELECT COUNT(*) FROM settings_unreadable WHERE key = 'app.preferences';"));
    }

    [Fact]
    public async Task Runs_at_the_same_time_count_as_one_set()
    {
        var (db, recovery) = await StartAsync();
        await CorruptAllAsync(db, FourKeys[..2]);
        await recovery.SetAsideUnreadableSettingsAsync();
        foreach (var key in FourKeys[2..])
        {
            await CorruptAllAsync(db, [key]);
            await recovery.SetAsideUnreadableSettingsAsync();
        }

        _clock.Advance(TimeSpan.FromMinutes(1));
        await CorruptAllAsync(db, [FourKeys[0]]);
        await recovery.SetAsideUnreadableSettingsAsync();

        // Four rows at the first time and one later: two sets, nothing removed.
        Assert.Equal(5, await CountAsync(db, "SELECT COUNT(*) FROM settings_unreadable;"));
    }

    private sealed class NoKeys : IRenewableKeyStore
    {
        public IReadOnlyList<string> KeyFiles => [];

        public Task PrepareNewKeyAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult<byte[]?>(null);

        public Task SetAsync(string name, byte[] value, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RemoveAsync(string name, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
