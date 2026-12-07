using Neapnote.Core.Storage;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Repositories;

public sealed class SettingsRepositoryTests : IAsyncLifetime
{
    private OpenDatabase _db = null!;

    public async Task InitializeAsync() => _db = await OpenDatabase.CreateAsync();

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Roundtrip_returns_the_value()
    {
        await _db.Settings.SetAsync("ui.language", "de");
        await _db.Settings.SetAsync("ui.language", "en");

        Assert.Equal("en", await _db.Settings.GetAsync("ui.language"));
        Assert.Null(await _db.Settings.GetAsync("ui.theme"));
    }

    [Fact]
    public async Task Remove_deletes_the_value()
    {
        await _db.Settings.SetAsync("ui.language", "de");

        Assert.True(await _db.Settings.RemoveAsync("ui.language"));
        Assert.Null(await _db.Settings.GetAsync("ui.language"));
    }

    [Fact]
    public async Task Values_swapped_between_keys_are_unreadable()
    {
        await _db.Settings.SetAsync("a", "1");
        await _db.Settings.SetAsync("b", "2");

        await _db.ExecuteAsync("""
            UPDATE settings SET (nonce, ciphertext, tag) =
                (SELECT nonce, ciphertext, tag FROM settings WHERE key = 'b')
            WHERE key = 'a';
            """);

        var ex = await Assert.ThrowsAsync<RecordUnreadableException>(() => _db.Settings.GetAsync("a"));
        Assert.Null(ex.InnerException);
    }

    [Fact]
    public async Task Reserved_keys_are_rejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _db.Settings.GetAsync("sys.keyCheck"));
        await Assert.ThrowsAsync<ArgumentException>(() => _db.Settings.SetAsync("sys.keyCheck", "x"));
        await Assert.ThrowsAsync<ArgumentException>(() => _db.Settings.RemoveAsync("sys.keyCheck"));
    }
}
