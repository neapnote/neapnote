using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Data.Backup;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests;

/// <summary>
/// Deleted values must not stay readable in the database files. The plaintext columns (day,
/// kind, origin, id) are the searchable part; without <c>secure_delete</c> SQLite leaves them in freed pages.
/// </summary>
public class DeletedDataTests
{
    private const string SentinelOrigin = "sentinel.origin.pkg";
    private const string SentinelSampleId = "SENTINEL-SAMPLE-7f31c2";

    private static readonly DateTimeOffset Morning = new(1999, 12, 31, 8, 0, 0, TimeSpan.Zero);
    private readonly FakeClock _clock = new(Morning);

    [Fact]
    public async Task Deleted_health_samples_are_not_left_in_the_database_files()
    {
        string directory;
        using (var db = await OpenDatabase.CreateAsync())
        {
            directory = db.File.DirectoryPath;
            await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, Samples(), [], null);
            // Positive control: the plaintext columns are on disk before deleting, so the search itself works.
            SqliteConnection.ClearAllPools();
            Assert.True(AnyFileContains(directory, SentinelOrigin));
            Assert.True(AnyFileContains(directory, SentinelSampleId));

            Assert.Equal(200, await db.HealthSamples.DeleteAllAsync());
            SqliteConnection.ClearAllPools();

            Assert.False(AnyFileContains(directory, SentinelOrigin));
            Assert.False(AnyFileContains(directory, SentinelSampleId));
        }
    }

    [Fact]
    public async Task A_deleted_entry_is_not_left_in_the_database_files()
    {
        using var db = await OpenDatabase.CreateAsync();
        var directory = db.File.DirectoryPath;
        var entry = Entry.Create(Sentinels.Day, new NotePayload { Text = "x" }, _clock);
        await db.Entries.SaveAsync(entry);
        var id = entry.Id.ToString("D");
        SqliteConnection.ClearAllPools();
        Assert.True(AnyFileContains(directory, id));

        Assert.True(await db.Entries.DeleteAsync(entry.Id));
        SqliteConnection.ClearAllPools();

        Assert.False(AnyFileContains(directory, id));
    }

    [Fact]
    public async Task Compacting_after_deleting_leaves_nothing_in_the_files_while_the_database_is_open()
    {
        using var db = await OpenDatabase.CreateAsync();
        var directory = db.File.DirectoryPath;
        // An open connection keeps the -wal file, as the running app does (other tests clear the pools).
        await using var open = await OpenReaderAsync(db);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, Samples(), [], null);
        await db.HealthSamples.DeleteAllAsync();
        // Positive control: secure_delete alone leaves the old page versions in the -wal.
        Assert.True(AnyFileContains(directory, SentinelOrigin));
        var pagesBefore = await PageCountAsync(open);

        await Compaction(db).CompactAsync();

        Assert.False(AnyFileContains(directory, SentinelOrigin));
        Assert.False(AnyFileContains(directory, SentinelSampleId));
        Assert.Equal(0, new FileInfo(db.File.Path + "-wal").Length);
        Assert.True(await PageCountAsync(open) < pagesBefore);
    }

    [Fact]
    public async Task Compacting_logs_a_failure_and_does_not_throw()
    {
        var logs = new CapturingLoggerFactory();
        using var file = new TempDatabaseFile();
        using var notOpened = new NeapnoteDatabase(new NeapnoteDatabaseOptions(file.Path), new InMemorySecureKeyStore(), logs);

        await new DatabaseCompaction(notOpened, logs.CreateLogger<DatabaseCompaction>()).CompactAsync();

        var failure = Assert.Single(logs.Logs, l => l.EventId.Id == 3021);
        Assert.Contains(nameof(InvalidOperationException), failure.StateValues.OfType<string>());
    }

    [Fact]
    public async Task The_checkpoint_at_the_start_empties_the_wal()
    {
        var logs = new CapturingLoggerFactory();
        using var db = await OpenDatabase.CreateAsync(logs);
        await using var open = await OpenReaderAsync(db);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, Samples(), [], null);
        await db.HealthSamples.DeleteAllAsync();
        Assert.True(new FileInfo(db.File.Path + "-wal").Length > 0);

        await new DatabaseCompaction(db.Database, logs.CreateLogger<DatabaseCompaction>()).CheckpointAsync();

        Assert.Equal(0, new FileInfo(db.File.Path + "-wal").Length);
        Assert.False(AnyFileContains(db.File.DirectoryPath, SentinelOrigin));
        var done = Assert.Single(logs.Logs, l => l.EventId.Id == 3022);
        Assert.Contains("True", done.StateValues);
    }

    [Fact]
    public async Task An_incomplete_checkpoint_is_logged_and_does_not_throw()
    {
        var logs = new CapturingLoggerFactory();
        using var db = await OpenDatabase.CreateAsync(logs);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, Samples(), [], null);
        // A reader inside a transaction on an older snapshot keeps TRUNCATE from finishing.
        await using var reader = await OpenReaderAsync(db);
        await using var transaction = reader.BeginTransaction(deferred: true);
        await using (var read = reader.CreateCommand())
        {
            read.CommandText = "SELECT COUNT(*) FROM health_samples;";
            await read.ExecuteScalarAsync();
        }

        await db.HealthSamples.DeleteAllAsync();

        var compaction = new DatabaseCompaction(db.Database, logs.CreateLogger<DatabaseCompaction>())
        {
            BusyTimeoutMs = 100,
        };
        await compaction.CheckpointAsync();

        var done = Assert.Single(logs.Logs, l => l.EventId.Id == 3022);
        Assert.Contains("False", done.StateValues);
    }

    [Fact]
    public async Task A_failed_checkpoint_is_logged_and_does_not_throw()
    {
        var logs = new CapturingLoggerFactory();
        using var file = new TempDatabaseFile();
        using var notOpened = new NeapnoteDatabase(new NeapnoteDatabaseOptions(file.Path), new InMemorySecureKeyStore(), logs);

        await new DatabaseCompaction(notOpened, logs.CreateLogger<DatabaseCompaction>()).CheckpointAsync();

        var failure = Assert.Single(logs.Logs, l => l.EventId.Id == 3023);
        Assert.Contains(nameof(InvalidOperationException), failure.StateValues.OfType<string>());
    }

    [Fact]
    public async Task Replacing_leaves_the_replaced_health_values_in_no_file_while_the_database_is_open()
    {
        var logs = new CapturingLoggerFactory();
        using var db = await OpenDatabase.CreateAsync(logs);
        var directory = db.File.DirectoryPath;
        await using var open = await OpenReaderAsync(db);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, Samples(), [], null);
        var service = new BackupService(db.Database, db.Entries, db.Settings, db.HealthSamples, db.HealthDays,
            new BackupFile(logs.CreateLogger<BackupFile>()),
            new RestoreSafetyCopy(db.Database, new NeapnoteDatabaseOptions(db.File.Path), _clock,
                logs.CreateLogger<RestoreSafetyCopy>()),
            _clock, logs.CreateLogger<BackupService>(), db.Changes, db.HealthChanges);
        var fromFile = new HealthSample("file-1", HealthDataKind.Steps, "com.example.file", Sentinels.Day,
            Morning, Morning.AddMinutes(1), new HealthPayload { Value = 1 });

        await service.ReplaceAsync(new BackupData(Morning, [], new Dictionary<string, string>(), [fromFile], []));

        // Only the files next to the database: the restore copy in unreadable/ keeps the old state for 7 days.
        Assert.False(AnyFileContains(directory, SentinelOrigin));
        Assert.False(AnyFileContains(directory, SentinelSampleId));
        Assert.Equal(0, new FileInfo(db.File.Path + "-wal").Length);
        Assert.Contains("True", Assert.Single(logs.Logs, l => l.EventId.Id == 3022).StateValues);
    }

    [Fact]
    public async Task Compacting_leaves_no_connection_with_temp_store_in_memory()
    {
        using var db = await OpenDatabase.CreateAsync();
        await Compaction(db).CompactAsync();

        // The pool hands out the connection the compaction used, if it kept it.
        for (var i = 0; i < 3; i++)
        {
            await using var connection = await db.Database.OpenConnectionAsync(CancellationToken.None);
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA temp_store;";
            Assert.Equal(0L, await command.ExecuteScalarAsync());
        }
    }

    [Fact]
    public async Task Every_connection_deletes_securely()
    {
        using var db = await OpenDatabase.CreateAsync();
        await using var connection = await db.Database.OpenConnectionAsync(CancellationToken.None);
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA secure_delete;";

        Assert.Equal(1L, await command.ExecuteScalarAsync());
    }

    /// <summary>Enough rows to fill several pages, the first one carrying the sentinel id.</summary>
    private static List<HealthSample> Samples() =>
    [
        .. Enumerable.Range(0, 200).Select(i => new HealthSample(
            i == 0 ? SentinelSampleId : Guid.NewGuid().ToString("D"), HealthDataKind.Steps, SentinelOrigin,
            Sentinels.Day, Morning.AddMinutes(i), Morning.AddMinutes(i + 1),
            new HealthPayload { Value = i, StartOffsetSeconds = 0, EndOffsetSeconds = 0 })),
    ];

    private static DatabaseCompaction Compaction(OpenDatabase db) =>
        new(db.Database, Microsoft.Extensions.Logging.Abstractions.NullLogger<DatabaseCompaction>.Instance);

    /// <summary>
    /// A connection that has read once: only then does it hold the -wal open, so that closing the pooled connections
    /// does not checkpoint and delete it. It holds no read transaction, so it does not block a checkpoint.
    /// </summary>
    private static async Task<SqliteConnection> OpenReaderAsync(OpenDatabase db)
    {
        var connection = await db.File.OpenAsync();
        await PageCountAsync(connection);
        return connection;
    }

    private static async Task<long> PageCountAsync(SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA page_count;";
        return (long)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Searches the database and its side files (-wal, -shm); subdirectories are not searched.</summary>
    private static bool AnyFileContains(string directory, string needle)
    {
        var bytes = Encoding.UTF8.GetBytes(needle);
        return Directory.GetFiles(directory).Any(f => File.ReadAllBytes(f).AsSpan().IndexOf(bytes) >= 0);
    }
}
