using System.Text;
using Microsoft.Data.Sqlite;
using Neapnote.Core.Health;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Repositories;

public class HealthDayRepositoryTests
{
    private const string Garmin = "com.garmin.android.apps.connectmobile";

    /// <summary>An unusual value that must never show up in plain text.</summary>
    private const double SentinelValue = 987654.321;

    private static readonly DateOnly Day = new(2026, 11, 5);

    private static HealthDay Steps(DateOnly day, double value) => new(day) { Steps = new HealthValue(value, Garmin) };

    [Fact]
    public async Task Days_round_trip_in_order()
    {
        using var db = await OpenDatabase.CreateAsync();
        var night = new HealthDay(Day)
        {
            Sleep = new SleepSummary(TimeSpan.FromHours(7), TimeSpan.FromHours(7.5),
                new Dictionary<SleepStageKind, TimeSpan> { [SleepStageKind.Deep] = TimeSpan.FromMinutes(80) },
                new DateTimeOffset(2026, 11, 4, 22, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 5, 5, 30, 0, TimeSpan.Zero), Garmin),
            MaxHeartRate = new HealthValue(141, Garmin),
        };

        await db.HealthDays.WriteDaysAsync([night, Steps(Day.AddDays(-1), 3619)]);
        var result = await db.HealthDays.GetRangeAsync(Day.AddDays(-10), Day);

        Assert.Equal(0, result.SkippedCount);
        Assert.Equal([Day.AddDays(-1), Day], result.Days.Select(d => d.Day));
        Assert.Equal(3619, result.Days[0].Steps?.Value);
        Assert.Equal(TimeSpan.FromMinutes(80), result.Days[1].Sleep!.Stages[SleepStageKind.Deep]);
        Assert.Equal(141, result.Days[1].MaxHeartRate?.Value);
    }

    [Fact]
    public async Task Writing_replaces_the_named_days_removes_empty_ones_and_keeps_the_others()
    {
        using var db = await OpenDatabase.CreateAsync();
        await db.HealthDays.WriteDaysAsync([Steps(Day.AddDays(-2), 1), Steps(Day.AddDays(-1), 2), Steps(Day, 3)]);

        await db.HealthDays.WriteDaysAsync([Steps(Day, 30), new HealthDay(Day.AddDays(-1))]);
        var days = (await db.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue)).Days;

        Assert.Equal([(Day.AddDays(-2), 1.0), (Day, 30.0)], days.Select(d => (d.Day, d.Steps!.Value)));
    }

    [Fact]
    public async Task Unreadable_rows_are_skipped_and_replaced_by_the_next_computation()
    {
        using var db = await OpenDatabase.CreateAsync();
        await db.HealthDays.WriteDaysAsync([Steps(Day.AddDays(-1), 1), Steps(Day, 2)]);

        // A row moved to another day no longer matches its associated data.
        await db.ExecuteAsync("UPDATE health_days SET day = '2026-11-01' WHERE day = '2026-11-04';");
        var result = await db.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue);
        Assert.Equal(1, result.SkippedCount);
        Assert.Equal([Day], result.Days.Select(d => d.Day));

        var moved = new DateOnly(2026, 11, 1);
        await db.HealthDays.WriteDaysAsync([Steps(moved, 5)]);
        Assert.Equal(0, (await db.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue)).SkippedCount);
    }

    [Fact]
    public async Task Writes_report_a_change_of_the_health_values()
    {
        using var db = await OpenDatabase.CreateAsync();
        var before = db.HealthChanges.Version;

        await db.HealthDays.WriteDaysAsync([Steps(Day, 1)]);
        var afterReplace = db.HealthChanges.Version;
        await db.HealthDays.DeleteAllAsync();

        Assert.True(afterReplace > before);
        Assert.True(db.HealthChanges.Version > afterReplace);
    }

    [Fact]
    public async Task Delete_all_removes_every_row()
    {
        using var db = await OpenDatabase.CreateAsync();
        await db.HealthDays.WriteDaysAsync([Steps(Day.AddDays(-1), 1), Steps(Day, 2)]);

        Assert.Equal(2, await db.HealthDays.DeleteAllAsync());
        Assert.Empty((await db.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue)).Days);
    }

    [Fact]
    public async Task Database_files_and_logs_contain_no_day_values()
    {
        var loggerFactory = new CapturingLoggerFactory();
        byte[][] files;
        using (var db = await OpenDatabase.CreateAsync(loggerFactory))
        {
            await db.HealthDays.WriteDaysAsync([Steps(Day, SentinelValue)]);
            await db.HealthDays.GetRangeAsync(Day, Day);
            await db.ExecuteAsync("UPDATE health_days SET day = '2026-11-01';");
            await db.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue);
            await db.HealthDays.WriteDaysAsync([Steps(Day, SentinelValue)]);
            SqliteConnection.ClearAllPools();
            files = [.. Directory.GetFiles(db.File.DirectoryPath).Select(File.ReadAllBytes)];
            await db.HealthDays.DeleteAllAsync();
        }

        // Positive control: the plain day column is found, so the search works.
        Assert.Contains(files, f => Contains(f, "2026-11-05"));
        foreach (var needle in new[] { "987654", Garmin, "\"steps\"", "\"v\":" })
        {
            Assert.DoesNotContain(files, f => Contains(f, needle));
        }

        var logs = loggerFactory.Logs;
        foreach (var id in new[] { 6005, 6006, 6007, 6008 })
        {
            Assert.Contains(logs, l => l.EventId.Id == id);
        }

        foreach (var log in logs)
        {
            Assert.Null(log.Exception);
            foreach (var text in log.StateValues.Append(log.Message).OfType<string>())
            {
                foreach (var needle in new[] { "987654", Garmin, "2026-11-0" })
                {
                    Assert.DoesNotContain(needle, text, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
    }

    private static bool Contains(byte[] haystack, string needle) =>
        haystack.AsSpan().IndexOf(Encoding.UTF8.GetBytes(needle)) >= 0;
}
