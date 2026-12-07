using System.Text;
using Microsoft.Data.Sqlite;
using Neapnote.Core.Health;
using Neapnote.Data.Repositories;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Repositories;

public class HealthSampleRepositoryTests
{
    private const string Garmin = "com.garmin.android.apps.connectmobile";
    private const string Other = "com.example.tracker";

    /// <summary>An unusual value that must never show up in plain text.</summary>
    private const double SentinelValue = 987654.321;

    private static readonly DateOnly Day = new(2026, 11, 5);
    private static readonly DateTimeOffset Morning = new(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);

    private static HealthSample Steps(double count, DateTimeOffset start, string origin = Garmin, string? id = null,
        DateOnly? day = null) =>
        new(id ?? Guid.NewGuid().ToString("D"), HealthDataKind.Steps, origin, day ?? Day, start,
            start.AddMinutes(15), new HealthPayload { Value = count, StartOffsetSeconds = 3600, EndOffsetSeconds = 3600 });

    private static HealthSample Sleep(DateTimeOffset start, DateTimeOffset end) =>
        new(Guid.NewGuid().ToString("D"), HealthDataKind.SleepSession, Garmin, DateOnly.FromDateTime(end.UtcDateTime),
            start, end, new HealthPayload
            {
                Stages =
                [
                    new SleepStage(start, start.AddHours(1), SleepStageKind.Light),
                    new SleepStage(start.AddHours(1), end, SleepStageKind.Deep),
                ],
            });

    /// <summary>Writes samples the way a restore does.</summary>
    private static async Task InsertFromBackupAsync(OpenDatabase db, params HealthSample[] samples)
    {
        await using var connection = await db.Database.OpenConnectionAsync(default);
        await HealthSampleRepository.InsertNewAsync(connection, db.Database.Cipher, samples, default);
    }

    [Fact]
    public async Task Samples_round_trip()
    {
        using var db = await OpenDatabase.CreateAsync();
        var steps = Steps(120, Morning);
        var sleep = Sleep(Morning.AddHours(-9), Morning.AddHours(-2));

        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [steps], [], null);
        await db.HealthSamples.ApplyAsync(HealthDataKind.SleepSession, [sleep], [], null);
        var result = await db.HealthSamples.GetRangeAsync(Day, Day);

        Assert.Equal(0, result.SkippedCount);
        Assert.Equal([sleep, steps], result.Samples);
    }

    [Fact]
    public async Task Range_filters_by_day()
    {
        using var db = await OpenDatabase.CreateAsync();
        var before = Steps(1, Morning.AddDays(-1), day: Day.AddDays(-1));
        var inside = Steps(2, Morning);
        var after = Steps(3, Morning.AddDays(1), day: Day.AddDays(1));
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [before, inside, after], [], null);

        Assert.Equal([inside], (await db.HealthSamples.GetRangeAsync(Day, Day)).Samples);
        Assert.Equal(3, (await db.HealthSamples.GetAllAsync()).Samples.Count);
    }

    [Fact]
    public async Task Range_can_be_limited_to_kinds()
    {
        using var db = await OpenDatabase.CreateAsync();
        var steps = Steps(120, Morning);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [steps], [], null);
        await db.HealthSamples.ApplyAsync(HealthDataKind.SleepSession, [Sleep(Morning.AddHours(-9), Morning.AddHours(-2))], [], null);

        var result = await db.HealthSamples.GetRangeAsync(Day, Day, [HealthDataKind.Steps]);

        Assert.Equal([steps], result.Samples);
    }

    [Fact]
    public async Task Applying_and_deleting_report_a_change_of_the_health_values()
    {
        using var db = await OpenDatabase.CreateAsync();
        var before = db.HealthChanges.Version;

        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(1, Morning)], [], null);
        var afterApply = db.HealthChanges.Version;
        await db.HealthSamples.DeleteAllAsync();

        Assert.NotEqual(before, afterApply);
        Assert.NotEqual(afterApply, db.HealthChanges.Version);
    }

    [Fact]
    public async Task A_sync_without_new_values_reports_no_change()
    {
        using var db = await OpenDatabase.CreateAsync();
        var before = db.HealthChanges.Version;

        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [], [], null);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [], ["unknown-id"], null);
        await db.HealthSamples.DeleteAllAsync();

        Assert.Equal(before, db.HealthChanges.Version);
    }

    [Fact]
    public async Task The_same_id_is_updated()
    {
        using var db = await OpenDatabase.CreateAsync();
        var steps = Steps(120, Morning);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [steps], [], null);

        var changed = steps with { Payload = steps.Payload with { Value = 150 } };
        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [changed], [], null);

        Assert.Equal(new(1, 0, 0), result with { ChangedDays = null });
        Assert.Equal([changed], (await db.HealthSamples.GetAllAsync()).Samples);
    }

    [Fact]
    public async Task Two_records_with_the_same_start_are_both_kept()
    {
        using var db = await OpenDatabase.CreateAsync();
        var bread = Steps(120, Morning);
        var butter = Steps(130, Morning);

        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [bread], [], null);
        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [butter], [], null);

        Assert.Equal(new(1, 0, 0), result with { ChangedDays = null });
        Assert.Equal([bread, butter], (await db.HealthSamples.GetAllAsync()).Samples.OrderBy(s => s.Payload.Value));
    }

    [Fact]
    public async Task Two_equal_records_from_health_connect_are_both_kept()
    {
        using var db = await OpenDatabase.CreateAsync();
        var first = Steps(120, Morning);
        var twin = first with { Id = Guid.NewGuid().ToString("D") };

        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [first], [], null);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [twin], [], null);

        Assert.Equal(2, (await db.HealthSamples.GetAllAsync()).Samples.Count);
    }

    [Fact]
    public async Task The_same_record_under_a_new_id_replaces_its_backup_copy()
    {
        using var db = await OpenDatabase.CreateAsync();
        var copy = Steps(120, Morning);
        await InsertFromBackupAsync(db, copy);

        var synced = copy with { Id = Guid.NewGuid().ToString("D") };
        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [synced], [], null);

        Assert.Equal(new(1, 1, 0), result with { ChangedDays = null });
        Assert.Equal([synced], (await db.HealthSamples.GetAllAsync()).Samples);
    }

    [Fact]
    public async Task A_backup_copy_on_another_day_is_replaced_and_both_days_change()
    {
        using var db = await OpenDatabase.CreateAsync();
        var copy = Steps(120, Morning, day: Day.AddDays(-1));
        await InsertFromBackupAsync(db, copy);

        var synced = copy with { Id = Guid.NewGuid().ToString("D"), Day = Day };
        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [synced], [], null);

        Assert.Equal([Day.AddDays(-1), Day], result.ChangedDays!.Order());
        Assert.Equal([synced], (await db.HealthSamples.GetAllAsync()).Samples);
    }

    [Fact]
    public async Task A_backup_copy_with_another_end_or_content_stays()
    {
        using var db = await OpenDatabase.CreateAsync();
        var copy = Steps(120, Morning);
        await InsertFromBackupAsync(db, copy);

        var otherEnd = copy with { Id = Guid.NewGuid().ToString("D"), EndUtc = copy.EndUtc.AddMinutes(1) };
        var otherValue = copy with { Id = Guid.NewGuid().ToString("D"), Payload = copy.Payload with { Value = 121 } };
        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [otherEnd, otherValue], [], null);

        Assert.Equal(0, result.Deleted);
        Assert.Equal(3, (await db.HealthSamples.GetAllAsync()).Samples.Count);
    }

    [Fact]
    public async Task Each_new_record_replaces_one_backup_copy()
    {
        using var db = await OpenDatabase.CreateAsync();
        var first = Steps(120, Morning);
        await InsertFromBackupAsync(db, first, first with { Id = Guid.NewGuid().ToString("D") });

        var a = first with { Id = Guid.NewGuid().ToString("D") };
        var b = first with { Id = Guid.NewGuid().ToString("D") };
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [a], [], null);
        // An update of a known record leaves the second copy for its own record.
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [a], [], null);
        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [b], [], null);

        Assert.Equal(1, result.Deleted);
        Assert.Equal(new[] { a.Id, b.Id }.Order(), (await db.HealthSamples.GetAllAsync()).Samples.Select(s => s.Id).Order());
    }

    [Fact]
    public async Task A_record_read_again_is_no_backup_copy_any_more()
    {
        using var db = await OpenDatabase.CreateAsync();
        var copy = Steps(120, Morning);
        await InsertFromBackupAsync(db, copy);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [copy], [], null);

        var twin = copy with { Id = Guid.NewGuid().ToString("D") };
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [twin], [], null);

        Assert.Equal(2, (await db.HealthSamples.GetAllAsync()).Samples.Count);
    }

    [Fact]
    public async Task An_unreadable_backup_copy_stays()
    {
        using var db = await OpenDatabase.CreateAsync();
        var copy = Steps(120, Morning);
        await InsertFromBackupAsync(db, copy);
        await db.ExecuteAsync("UPDATE health_samples SET tag = zeroblob(16);");

        var synced = copy with { Id = Guid.NewGuid().ToString("D") };
        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [synced], [], null);

        Assert.Equal(0, result.Deleted);
        var stored = await db.HealthSamples.GetAllAsync();
        Assert.Equal([synced], stored.Samples);
        Assert.Equal(1, stored.SkippedCount);
    }

    [Fact]
    public async Task The_same_start_from_another_origin_is_kept()
    {
        using var db = await OpenDatabase.CreateAsync();
        var garmin = Steps(120, Morning);
        var other = Steps(100, Morning, Other);

        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [garmin, other], [], null);

        Assert.Equal(2, (await db.HealthSamples.GetAllAsync()).Samples.Count);
    }

    [Fact]
    public async Task Deleted_ids_are_removed_only_for_their_kind()
    {
        using var db = await OpenDatabase.CreateAsync();
        var steps = Steps(120, Morning);
        var sleep = Sleep(Morning.AddHours(-9), Morning.AddHours(-2)) with { Id = "shared-id" };
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [steps], [], null);
        await db.HealthSamples.ApplyAsync(HealthDataKind.SleepSession, [sleep], [], null);

        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [], [steps.Id, "shared-id", "unknown"], null);

        Assert.Equal(new(0, 1, 0), result with { ChangedDays = null });
        Assert.Equal([sleep], (await db.HealthSamples.GetAllAsync()).Samples);
    }

    [Fact]
    public async Task A_replaced_window_drops_old_rows_of_the_kind_from_its_start()
    {
        using var db = await OpenDatabase.CreateAsync();
        var old = Steps(1, Morning.AddDays(-40), day: Day.AddDays(-40));
        var gone = Steps(2, Morning.AddDays(-3), day: Day.AddDays(-3));
        var sleep = Sleep(Morning.AddHours(-9), Morning.AddHours(-2));
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [old, gone], [], null);
        await db.HealthSamples.ApplyAsync(HealthDataKind.SleepSession, [sleep], [], null);

        var fresh = Steps(3, Morning);
        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [fresh], [], Morning.AddDays(-30));

        Assert.Equal(new(1, 1, 0), result with { ChangedDays = null });
        Assert.Equal([old, sleep, fresh], (await db.HealthSamples.GetAllAsync()).Samples);
    }

    [Fact]
    public async Task Invalid_samples_and_other_kinds_are_rejected_not_stored()
    {
        using var db = await OpenDatabase.CreateAsync();
        var valid = Steps(10, Morning);
        var invalid = Steps(-5, Morning.AddHours(1));
        var otherKind = Sleep(Morning.AddHours(-9), Morning.AddHours(-2));

        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [valid, invalid, otherKind], [], null);

        Assert.Equal(new(1, 0, 2), result with { ChangedDays = null });
        Assert.Equal([valid], (await db.HealthSamples.GetAllAsync()).Samples);
    }

    [Fact]
    public async Task Unreadable_rows_are_skipped_and_kept()
    {
        using var db = await OpenDatabase.CreateAsync();
        var a = Steps(1, Morning);
        var b = Steps(2, Morning.AddHours(1));
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [a, b], [], null);

        // Changed metadata no longer matches the associated data.
        await db.ExecuteAsync("UPDATE health_samples SET origin = 'com.evil' WHERE id = $id;", ("$id", a.Id));
        var result = await db.HealthSamples.GetRangeAsync(Day, Day);

        Assert.Equal(1, result.SkippedCount);
        Assert.Equal([b], result.Samples);
        Assert.Equal(2, await CountRowsAsync(db));
    }

    [Fact]
    public async Task Swapped_ciphertext_between_rows_is_unreadable()
    {
        using var db = await OpenDatabase.CreateAsync();
        var a = Steps(1, Morning);
        var b = Steps(2, Morning.AddHours(1));
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [a, b], [], null);

        await db.ExecuteAsync("""
            UPDATE health_samples SET (nonce, ciphertext, tag) =
                (SELECT nonce, ciphertext, tag FROM health_samples WHERE id = $b)
            WHERE id = $a;
            """, ("$a", a.Id), ("$b", b.Id));

        Assert.Equal(1, (await db.HealthSamples.GetAllAsync()).SkippedCount);
    }

    [Fact]
    public async Task Origin_days_count_distinct_days_per_origin()
    {
        using var db = await OpenDatabase.CreateAsync();
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps,
        [
            Steps(1, Morning), Steps(2, Morning.AddHours(1)),
            Steps(3, Morning.AddDays(1), day: Day.AddDays(1)),
            Steps(4, Morning, Other),
        ], [], null);

        var days = await db.HealthSamples.GetOriginDaysAsync(HealthDataKind.Steps);

        Assert.Equal(new Dictionary<string, int> { [Garmin] = 2, [Other] = 1 }, days);
        Assert.Empty(await db.HealthSamples.GetOriginDaysAsync(HealthDataKind.HeartRate));
    }

    [Fact]
    public async Task Applying_reports_the_days_of_written_and_removed_rows()
    {
        using var db = await OpenDatabase.CreateAsync();
        var early = Steps(1, Morning.AddDays(-3), day: Day.AddDays(-3));
        var moved = Steps(2, Morning.AddDays(-2), day: Day.AddDays(-2));
        var slot = Steps(3, Morning.AddDays(-1), day: Day.AddDays(-1));
        var late = Steps(4, Morning, day: Day);
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [early, moved, slot, late], [], null);

        // Deleted by ID, moved to another day, a new value next to a stored one.
        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps,
            [moved with { Day = Day.AddDays(1), StartUtc = Morning.AddDays(1), EndUtc = Morning.AddDays(1).AddMinutes(15) },
                Steps(5, slot.StartUtc, day: Day.AddDays(-1))],
            [early.Id], null);

        Assert.Equal([Day.AddDays(-3), Day.AddDays(-2), Day.AddDays(-1), Day.AddDays(1)], result.ChangedDays!.Order());
    }

    [Fact]
    public async Task A_replaced_window_reports_the_days_it_removed()
    {
        using var db = await OpenDatabase.CreateAsync();
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps,
            [Steps(1, Morning.AddDays(-5), day: Day.AddDays(-5)), Steps(2, Morning.AddDays(-1), day: Day.AddDays(-1))], [], null);

        var result = await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(3, Morning)], [], Morning.AddDays(-2));

        Assert.Equal([Day.AddDays(-1), Day], result.ChangedDays!.Order());
    }

    [Fact]
    public async Task Origin_days_of_all_kinds_come_in_one_read()
    {
        using var db = await OpenDatabase.CreateAsync();
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps,
            [Steps(1, Morning), Steps(2, Morning.AddDays(1), day: Day.AddDays(1)), Steps(4, Morning, Other)], [], null);
        await db.HealthSamples.ApplyAsync(HealthDataKind.SleepSession, [Sleep(Morning.AddHours(-9), Morning.AddHours(-2))], [], null);
        await db.ExecuteAsync("UPDATE health_samples SET kind = 'future' WHERE origin = $o;", ("$o", Other));

        var all = await db.HealthSamples.GetAllOriginDaysAsync();

        Assert.Equal([HealthDataKind.SleepSession, HealthDataKind.Steps], all.Keys.Order());
        Assert.Equal(new Dictionary<string, int> { [Garmin] = 2 }, all[HealthDataKind.Steps]);
    }

    [Fact]
    public async Task Coverage_lists_each_day_and_kind_with_samples_in_the_range()
    {
        using var db = await OpenDatabase.CreateAsync();
        Assert.Empty(await db.HealthSamples.GetCoverageAsync(DateOnly.MinValue, DateOnly.MaxValue));

        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps,
            [Steps(1, Morning.AddDays(-40), day: Day.AddDays(-40)), Steps(2, Morning), Steps(3, Morning.AddHours(1))], [], null);
        await db.HealthSamples.ApplyAsync(HealthDataKind.SleepSession, [Sleep(Morning.AddHours(-9), Morning.AddHours(-2))], [], null);

        Assert.Equal(
            [(Day.AddDays(-40), HealthDataKind.Steps), (Day, HealthDataKind.SleepSession), (Day, HealthDataKind.Steps)],
            (await db.HealthSamples.GetCoverageAsync(DateOnly.MinValue, DateOnly.MaxValue)).Order());
        Assert.Equal(2, (await db.HealthSamples.GetCoverageAsync(Day, Day)).Count);
    }

    [Fact]
    public async Task Delete_all_removes_every_row()
    {
        using var db = await OpenDatabase.CreateAsync();
        await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(1, Morning), Steps(2, Morning.AddHours(1))], [], null);

        Assert.Equal(2, await db.HealthSamples.DeleteAllAsync());
        Assert.Equal(0, await CountRowsAsync(db));
    }

    [Fact]
    public async Task Database_files_and_logs_contain_no_health_values()
    {
        var loggerFactory = new CapturingLoggerFactory();
        string directory;
        byte[][] files;
        var sample = Steps(SentinelValue, Morning);
        using (var db = await OpenDatabase.CreateAsync(loggerFactory))
        {
            await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [sample, Steps(-1, Morning.AddHours(2))], [], null);
            await db.HealthSamples.GetRangeAsync(Day, Day);
            await db.ExecuteAsync("UPDATE health_samples SET day = '2026-11-04' WHERE id = $id;", ("$id", sample.Id));
            await db.HealthSamples.GetAllAsync();
            await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [], [sample.Id], Morning);
            await db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [sample], [], null);
            directory = db.File.DirectoryPath;
            SqliteConnection.ClearAllPools();
            files = [.. Directory.GetFiles(directory).Select(File.ReadAllBytes)];
            await db.HealthSamples.DeleteAllAsync();
        }

        // Positive control: the plain origin column is found, so the search works.
        Assert.Contains(files, f => Contains(f, Garmin));
        foreach (var needle in new[] { "987654", "\"value\"", "\"v\":" })
        {
            Assert.DoesNotContain(files, f => Contains(f, needle));
        }

        var logs = loggerFactory.Logs;
        Assert.Contains(logs, l => l.EventId.Id == 6001);
        Assert.Contains(logs, l => l.EventId.Id == 6002);
        Assert.Contains(logs, l => l.EventId.Id == 6003);
        Assert.Contains(logs, l => l.EventId.Id == 6004);
        foreach (var log in logs)
        {
            Assert.Null(log.Exception);
            foreach (var text in log.StateValues.Append(log.Message).OfType<string>())
            {
                foreach (var needle in new[] { "987654", Garmin, sample.Id, "2026-11-0", "garmin" })
                {
                    Assert.DoesNotContain(needle, text, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
    }

    private static async Task<long> CountRowsAsync(OpenDatabase db)
    {
        await using var connection = await db.File.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM health_samples;";
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static bool Contains(byte[] haystack, string needle) =>
        haystack.AsSpan().IndexOf(Encoding.UTF8.GetBytes(needle)) >= 0;
}
