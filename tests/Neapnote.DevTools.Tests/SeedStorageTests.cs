using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Data;
using Neapnote.Data.Repositories;
using Neapnote.DevTools.Seed;

namespace Neapnote.DevTools.Tests;

/// <summary>The seed against the real encrypted storage: the repository validates every payload it saves.</summary>
public class SeedStorageTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "neapnote-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task The_whole_seed_is_stored_and_read_back()
    {
        Directory.CreateDirectory(_directory);
        var clock = new FakeClock(new DateTimeOffset(2026, 10, 31, 10, 0, 0, TimeSpan.Zero),
            TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
        using var database = new NeapnoteDatabase(
            new NeapnoteDatabaseOptions(Path.Combine(_directory, "neapnote.db")), new MemoryKeyStore(), NullLoggerFactory.Instance);
        await database.OpenAsync();
        var entries = new EntryRepository(database, NullLogger<EntryRepository>.Instance);
        var settings = new AppSettingsService(new SettingsRepository(database, NullLogger<SettingsRepository>.Instance), clock);
        var writer = new SeedWriter(entries, settings, clock);

        var result = await writer.WriteAsync(120, 1, replaceExisting: false, enableAllModules: true);
        var (readable, unreadable) = await writer.CountAsync();

        Assert.Equal(result.Written, readable);
        Assert.Equal(0, unreadable);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class MemoryKeyStore : ISecureKeyStore
    {
        private readonly Dictionary<string, byte[]> _values = [];

        public Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default) =>
            Task.FromResult(_values.TryGetValue(name, out var value) ? value.ToArray() : null);

        public Task SetAsync(string name, byte[] value, CancellationToken cancellationToken = default)
        {
            _values[name] = value.ToArray();
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string name, CancellationToken cancellationToken = default)
        {
            _values.Remove(name);
            return Task.CompletedTask;
        }
    }
}
