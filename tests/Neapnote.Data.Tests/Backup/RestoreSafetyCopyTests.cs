using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Data.Backup;
using Neapnote.Data.Repositories;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Backup;

/// <summary>The copy of the current database before a restore replaces it.</summary>
public sealed class RestoreSafetyCopyTests : IDisposable
{
    private const string Passphrase = "correct-horse-battery-staple";
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 10, 1);

    private readonly CapturingLoggerFactory _logs = new();
    private readonly FakeClock _clock = new(Now);
    private readonly List<OpenDatabase> _databases = [];

    public void Dispose()
    {
        foreach (var db in _databases)
        {
            db.Dispose();
        }
    }

    private static string ArchiveRoot(OpenDatabase db) => Path.Combine(db.File.DirectoryPath, "unreadable");

    private async Task<OpenDatabase> CreateWithNoteAsync(string text)
    {
        var db = await OpenDatabase.CreateAsync(_logs);
        _databases.Add(db);
        await db.Entries.SaveAsync(Entry.Create(Day, new NotePayload { Text = text }, _clock));
        return db;
    }

    private BackupService Service(OpenDatabase db, RestoreSafetyCopy? copy = null) =>
        new(db.Database, db.Entries, db.Settings, db.HealthSamples, db.HealthDays, new BackupFile(_logs.CreateLogger<BackupFile>()),
            copy ?? Copy(db), _clock, _logs.CreateLogger<BackupService>());

    private RestoreSafetyCopy Copy(OpenDatabase db) =>
        new(db.Database, new NeapnoteDatabaseOptions(db.File.Path), _clock, _logs.CreateLogger<RestoreSafetyCopy>());

    private async Task<BackupData> BackupOfAsync(string text)
    {
        var source = await CreateWithNoteAsync(text);
        var service = Service(source);
        return await service.OpenAsync((await service.ExportAsync(Passphrase, false)).File, Passphrase);
    }

    private static async Task<string> NoteTextAsync(EntryRepository entries) =>
        Assert.IsType<NotePayload>(Assert.Single((await entries.GetRangeAsync(Day, Day)).Entries).Payload).Text!;

    [Fact]
    public async Task Replace_first_copies_the_old_data_aside_readable_with_the_device_key()
    {
        var data = await BackupOfAsync("from the file");
        var target = await CreateWithNoteAsync("on the device");

        await Service(target).ReplaceAsync(data);

        Assert.Equal("from the file", await NoteTextAsync(target.Entries));
        var copy = Path.Combine(ArchiveRoot(target), "20261103T100000000Z-restore", "neapnote.db");
        Assert.True(File.Exists(copy));
        using var archived = new NeapnoteDatabase(new NeapnoteDatabaseOptions(copy), target.Keys, _logs);
        await archived.OpenAsync();
        Assert.Equal("on the device", await NoteTextAsync(new EntryRepository(archived, _logs.CreateLogger<EntryRepository>())));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Only_the_newest_copy_stays_and_key_mismatch_archives_are_never_touched()
    {
        var data = await BackupOfAsync("from the file");
        var target = await CreateWithNoteAsync("on the device");
        var mismatchArchives = new[] { "20200101T000000000Z", "20200102T000000000Z", "20200103T000000000Z" };
        foreach (var name in mismatchArchives)
        {
            Directory.CreateDirectory(Path.Combine(ArchiveRoot(target), name));
        }

        for (var i = 0; i < 5; i++)
        {
            await Service(target).ReplaceAsync(data);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        var sets = Directory.GetDirectories(ArchiveRoot(target)).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(
            [.. mismatchArchives, "20261103T100400000Z-restore"],
            sets);
    }

    [Fact]
    public async Task Too_little_free_storage_stops_before_anything_changes()
    {
        var data = await BackupOfAsync("from the file");
        var target = await CreateWithNoteAsync("on the device");
        var copy = new RestoreSafetyCopy(target.Database, new NeapnoteDatabaseOptions(target.File.Path), _clock,
            _logs.CreateLogger<RestoreSafetyCopy>())
        {
            FreeSpace = _ => RestoreSafetyCopy.ReserveBytes,
        };

        var failure = await Assert.ThrowsAsync<BackupException>(() => Service(target, copy).ReplaceAsync(data));

        Assert.Equal(BackupFailure.NotEnoughSpace, failure.Failure);
        Assert.Equal("on the device", await NoteTextAsync(target.Entries));
        Assert.Empty(Directory.GetDirectories(ArchiveRoot(target)));
    }

    [Fact]
    public async Task A_failure_while_copying_removes_the_partial_copy_and_changes_nothing()
    {
        var data = await BackupOfAsync("from the file");
        var target = await CreateWithNoteAsync("on the device");
        var copy = new RestoreSafetyCopy(target.Database, new NeapnoteDatabaseOptions(target.File.Path), _clock,
            _logs.CreateLogger<RestoreSafetyCopy>())
        {
            Copy = async (_, path, _) =>
            {
                await File.WriteAllBytesAsync(path, new byte[100]);
                throw new IOException("disk full");
            },
        };

        var failure = await Assert.ThrowsAsync<BackupException>(() => Service(target, copy).ReplaceAsync(data));

        Assert.Equal(BackupFailure.SafetyCopyFailed, failure.Failure);
        Assert.Equal("on the device", await NoteTextAsync(target.Entries));
        Assert.Empty(Directory.GetDirectories(ArchiveRoot(target)));
    }

    private static async Task<long> DatabaseBytesAsync(OpenDatabase db)
    {
        await using var connection = await db.File.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT (SELECT page_count FROM pragma_page_count) * (SELECT page_size FROM pragma_page_size);";
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private List<string?> Sets(OpenDatabase db) =>
        [.. Directory.GetDirectories(ArchiveRoot(db)).Select(Path.GetFileName).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task A_copy_lives_seven_days_and_key_mismatch_archives_stay()
    {
        var target = await CreateWithNoteAsync("on the device");
        var copies = Copy(target);
        await copies.CreateAsync();
        Directory.CreateDirectory(Path.Combine(ArchiveRoot(target), "20200101T000000000Z"));

        _clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal(0, await copies.DeleteExpiredAsync());
        Assert.True(await copies.ExistsAsync());

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(1, await copies.DeleteExpiredAsync());

        Assert.False(await copies.ExistsAsync());
        Assert.Equal(["20200101T000000000Z"], Sets(target));
    }

    [Fact]
    public async Task A_copy_with_a_name_the_app_did_not_write_counts_as_expired()
    {
        var target = await CreateWithNoteAsync("on the device");
        Directory.CreateDirectory(Path.Combine(ArchiveRoot(target), "garbage-restore"));

        Assert.Equal(1, await Copy(target).DeleteExpiredAsync());
    }

    [Fact]
    public async Task Deleting_all_removes_the_restore_copies_only()
    {
        var target = await CreateWithNoteAsync("on the device");
        var copies = Copy(target);
        await copies.CreateAsync();
        Directory.CreateDirectory(Path.Combine(ArchiveRoot(target), "20200101T000000000Z"));

        Assert.Equal(1, await copies.DeleteAllAsync());

        Assert.Equal(["20200101T000000000Z"], Sets(target));
        Assert.Equal(0, await copies.DeleteAllAsync());
    }

    [Fact]
    public async Task The_space_check_counts_what_the_restore_adds_and_names_what_is_missing()
    {
        var target = await CreateWithNoteAsync("on the device");
        var size = await DatabaseBytesAsync(target);
        var copy = new RestoreSafetyCopy(target.Database, new NeapnoteDatabaseOptions(target.File.Path), _clock,
            _logs.CreateLogger<RestoreSafetyCopy>())
        {
            // Room for the copy, not for 100 MB coming in.
            FreeSpace = _ => size + RestoreSafetyCopy.ReserveBytes,
        };

        var failure = await Assert.ThrowsAsync<BackupException>(() => copy.CreateAsync(100_000_000));

        Assert.Equal(BackupFailure.NotEnoughSpace, failure.Failure);
        Assert.Equal(100_000_000, failure.MissingBytes);
        Assert.Empty(Directory.GetDirectories(ArchiveRoot(target)));
    }

    [Fact]
    public async Task The_older_copy_goes_first_when_only_that_makes_room()
    {
        var target = await CreateWithNoteAsync("on the device");
        await Copy(target).CreateAsync();
        var older = Directory.GetDirectories(ArchiveRoot(target)).Single();
        var olderBytes = Neapnote.Data.RecoveryArchive.SizeOf(older);
        Directory.CreateDirectory(Path.Combine(ArchiveRoot(target), "20200101T000000000Z"));
        var needed = await DatabaseBytesAsync(target) + RestoreSafetyCopy.ReserveBytes;
        _clock.Advance(TimeSpan.FromMinutes(1));
        var copy = new RestoreSafetyCopy(target.Database, new NeapnoteDatabaseOptions(target.File.Path), _clock,
            _logs.CreateLogger<RestoreSafetyCopy>())
        {
            FreeSpace = _ => needed - olderBytes,
        };

        await copy.CreateAsync();

        Assert.Equal(["20200101T000000000Z", "20261103T100100000Z-restore"], Sets(target));
    }

    [Fact]
    public async Task Without_room_even_after_removing_the_older_copy_it_stays()
    {
        var target = await CreateWithNoteAsync("on the device");
        await Copy(target).CreateAsync();
        var copy = new RestoreSafetyCopy(target.Database, new NeapnoteDatabaseOptions(target.File.Path), _clock,
            _logs.CreateLogger<RestoreSafetyCopy>())
        {
            FreeSpace = _ => 0,
        };

        await Assert.ThrowsAsync<BackupException>(() => copy.CreateAsync());

        Assert.Equal(["20261103T100000000Z-restore"], Sets(target));
    }

    [Fact]
    public async Task A_second_copy_at_the_same_moment_replaces_the_first()
    {
        var target = await CreateWithNoteAsync("on the device");
        var copies = Copy(target);

        await copies.CreateAsync();
        await copies.CreateAsync();

        Assert.Equal(["20261103T100000000Z-restore"], Sets(target));
    }
}
