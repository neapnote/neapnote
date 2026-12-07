using System.Diagnostics;
using Neapnote.Core.Entries;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests;

/// <summary>A long health import must not keep the pages from reading (seen on the test device: 7 s frozen).</summary>
public sealed class ConcurrencyTests : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2026, 10, 1);
    private OpenDatabase _db = null!;

    public async Task InitializeAsync() => _db = await OpenDatabase.CreateAsync();

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task The_database_uses_write_ahead_logging()
    {
        await using var connection = await _db.File.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode;";

        Assert.Equal("wal", (string)(await command.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task Reading_entries_does_not_wait_for_an_open_write_transaction()
    {
        await using var writer = await _db.File.OpenAsync();
        await using (var create = writer.CreateCommand())
        {
            create.CommandText = "CREATE TABLE scratch (b BLOB);";
            await create.ExecuteNonQueryAsync();
        }

        await using var transaction = writer.BeginTransaction();
        await using (var insert = writer.CreateCommand())
        {
            // About 4 MB, more than SQLite's page cache, like the first import of 30 days of heart rate.
            insert.CommandText = "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 13000) " +
                                 "INSERT INTO scratch SELECT randomblob(300) FROM n;";
            await insert.ExecuteNonQueryAsync();
        }

        var read = _db.Entries.GetRangeAsync(Day, Day);

        var result = await read.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Empty(result.Entries);
        await transaction.RollbackAsync();
    }

    /// <summary>Holds the write lock like the health import does until the returned transaction ends.</summary>
    private async Task<Microsoft.Data.Sqlite.SqliteConnection> HoldWriteLockAsync()
    {
        var writer = await _db.File.OpenAsync();
        await using var begin = writer.CreateCommand();
        begin.CommandText = "BEGIN IMMEDIATE;";
        await begin.ExecuteNonQueryAsync();
        return writer;
    }

    private static async Task ReleaseAsync(Microsoft.Data.Sqlite.SqliteConnection writer)
    {
        await using (var rollback = writer.CreateCommand())
        {
            rollback.CommandText = "ROLLBACK;";
            await rollback.ExecuteNonQueryAsync();
        }

        await writer.DisposeAsync();
    }

    [Fact]
    public async Task Saving_while_another_write_runs_does_not_block_the_caller()
    {
        var writer = await HoldWriteLockAsync();
        var entry = Entry.Create(Day, new EnergyPayload { Overall = 3 }, new FakeClock(DateTimeOffset.UnixEpoch));

        var started = Stopwatch.GetTimestamp();
        var save = _db.Entries.SaveAsync(entry);
        var returnedAfter = Stopwatch.GetElapsedTime(started);

        Assert.True(returnedAfter < TimeSpan.FromSeconds(1), $"The call blocked for {returnedAfter}.");
        Assert.False(save.IsCompleted);
        await ReleaseAsync(writer);
        await save.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotNull(await _db.Entries.GetAsync(entry.Id));
    }

    [Fact]
    public async Task Saving_a_setting_while_another_write_runs_does_not_block_the_caller()
    {
        var writer = await HoldWriteLockAsync();

        var started = Stopwatch.GetTimestamp();
        var save = _db.Settings.SetAsync("app.preferences", "{}");
        var returnedAfter = Stopwatch.GetElapsedTime(started);

        Assert.True(returnedAfter < TimeSpan.FromSeconds(1), $"The call blocked for {returnedAfter}.");
        await ReleaseAsync(writer);
        await save.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Writes_of_the_same_value_land_in_the_order_they_were_called()
    {
        for (var round = 0; round < 20; round++)
        {
            var writer = await HoldWriteLockAsync();
            var older = _db.Settings.SetAsync("app.health", $"older {round}");
            var newer = _db.Settings.SetAsync("app.health", $"newer {round}");
            await ReleaseAsync(writer);
            await Task.WhenAll(older, newer).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal($"newer {round}", await _db.Settings.GetAsync("app.health"));
        }
    }

    [Fact]
    public async Task A_later_write_waits_until_the_earlier_one_is_done()
    {
        var gate = new TaskCompletionSource();
        var order = new List<int>();

        var first = _db.Database.RunWriteAsync(async () =>
        {
            await gate.Task;
            lock (order)
            {
                order.Add(1);
            }

            return 1;
        }, CancellationToken.None);
        var second = _db.Database.RunWriteAsync(() =>
        {
            lock (order)
            {
                order.Add(2);
            }

            return Task.FromResult(2);
        }, CancellationToken.None);

        await Task.Delay(200);
        Assert.Empty(order);
        gate.SetResult();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal([1, 2], order);
    }

    [Fact]
    public async Task A_failed_write_does_not_stop_the_next_one()
    {
        var failed = _db.Database.RunWriteAsync<int>(
            () => Task.FromException<int>(new InvalidOperationException()), CancellationToken.None);
        var next = _db.Database.RunWriteAsync(() => Task.FromResult(2), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => failed);
        Assert.Equal(2, await next.WaitAsync(TimeSpan.FromSeconds(10)));
    }
}
