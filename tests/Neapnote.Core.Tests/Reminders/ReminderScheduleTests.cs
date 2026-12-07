using Neapnote.Core.Reminders;

namespace Neapnote.Core.Tests.Reminders;

public class ReminderScheduleTests
{
    // UTC+1, UTC+2 in summer. 2026: forward on March 29 at 02:00, back on October 25 at 03:00.
    private static readonly TimeZoneInfo Central = Zone(
        "Test-Central", TimeSpan.FromHours(1), TimeSpan.FromHours(1), new DateTime(1, 1, 1, 2, 0, 0), new DateTime(1, 1, 1, 3, 0, 0));

    // UTC-5, UTC-4 in summer, the switch at midnight: the day starts at 01:00 on March 8, 2026.
    private static readonly TimeZoneInfo MidnightGap = TimeZoneInfo.CreateCustomTimeZone(
        "Test-Midnight", TimeSpan.FromHours(-5), "Test-Midnight", "Test-Midnight", "Test-Midnight",
        [
            TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                new DateTime(2000, 1, 1), new DateTime(2100, 12, 31), TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 0, 0, 0), 3, 2, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 1, 0, 0), 11, 1, DayOfWeek.Sunday)),
        ]);

    // UTC+10:30, half an hour forward on March 29 at 02:00.
    private static readonly TimeZoneInfo HalfHour = Zone(
        "Test-HalfHour", new TimeSpan(10, 30, 0), TimeSpan.FromMinutes(30), new DateTime(1, 1, 1, 2, 0, 0), new DateTime(1, 1, 1, 2, 0, 0));

    private static readonly TimeZoneInfo PlusTwo =
        TimeZoneInfo.CreateCustomTimeZone("Test+02", TimeSpan.FromHours(2), "Test+02", "Test+02");

    private static readonly TimeZoneInfo MinusFive =
        TimeZoneInfo.CreateCustomTimeZone("Test-05", TimeSpan.FromHours(-5), "Test-05", "Test-05");

    private static TimeZoneInfo Zone(string id, TimeSpan offset, TimeSpan delta, DateTime forward, DateTime back) =>
        TimeZoneInfo.CreateCustomTimeZone(
            id, offset, id, id, id,
            [
                TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                    new DateTime(2000, 1, 1), new DateTime(2100, 12, 31), delta,
                    TimeZoneInfo.TransitionTime.CreateFloatingDateRule(forward, 3, 5, DayOfWeek.Sunday),
                    TimeZoneInfo.TransitionTime.CreateFloatingDateRule(back, 10, 5, DayOfWeek.Sunday)),
            ]);

    private static DateTimeOffset Utc(int month, int day, int hour, int minute = 0, int second = 0) =>
        new(2026, month, day, hour, minute, second, TimeSpan.Zero);

    [Fact]
    public void A_time_still_ahead_is_today()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 8), new TimeOnly(19, 0), PlusTwo);

        Assert.Equal(Utc(6, 10, 17), next);
    }

    [Fact]
    public void A_recorded_day_skips_the_reminder_of_that_day_and_uses_the_next()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 8), new TimeOnly(19, 0), PlusTwo, notBeforeDay: new DateOnly(2026, 6, 11));

        Assert.Equal(Utc(6, 11, 17), next);
    }

    [Fact]
    public void A_day_that_lies_in_the_past_changes_nothing()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 8), new TimeOnly(19, 0), PlusTwo, notBeforeDay: new DateOnly(2026, 6, 10));

        Assert.Equal(Utc(6, 10, 17), next);
    }

    [Fact]
    public void A_skip_that_is_already_satisfied_by_the_past_time_still_gives_tomorrow()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 18), new TimeOnly(19, 0), PlusTwo, notBeforeDay: new DateOnly(2026, 6, 11));

        Assert.Equal(Utc(6, 11, 17), next);
    }

    [Fact]
    public void A_skip_across_a_daylight_saving_gap_still_finds_the_next_valid_moment()
    {
        // 02:30 does not exist on March 29 in the test zone; skipping that day lands on March 30 at 02:30.
        var next = ReminderSchedule.NextOccurrence(
            new DateTimeOffset(2026, 3, 29, 0, 0, 0, TimeSpan.Zero), new TimeOnly(2, 30), Central, new DateOnly(2026, 3, 30));

        Assert.Equal(new DateTimeOffset(2026, 3, 30, 0, 30, 0, TimeSpan.Zero), next);
    }

    [Fact]
    public void A_time_already_past_is_tomorrow()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 18), new TimeOnly(19, 0), PlusTwo);

        Assert.Equal(Utc(6, 11, 17), next);
    }

    [Fact]
    public void Exactly_on_the_minute_is_tomorrow_so_a_fired_alarm_does_not_repeat()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 17), new TimeOnly(19, 0), PlusTwo);

        Assert.Equal(Utc(6, 11, 17), next);
    }

    [Fact]
    public void One_second_before_is_still_today()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 16, 59, 59), new TimeOnly(19, 0), PlusTwo);

        Assert.Equal(Utc(6, 10, 17), next);
    }

    [Fact]
    public void The_result_has_a_zero_offset()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 8), new TimeOnly(19, 0), PlusTwo);

        Assert.Equal(TimeSpan.Zero, next.Offset);
    }

    [Fact]
    public void Seconds_of_the_setting_are_ignored()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 8), new TimeOnly(19, 0, 30), PlusTwo);

        Assert.Equal(Utc(6, 10, 17), next);
    }

    [Fact]
    public void The_local_day_counts_not_the_utc_day()
    {
        // 23:30 UTC is already June 11 at 01:30 in the zone.
        var next = ReminderSchedule.NextOccurrence(Utc(6, 10, 23, 30), new TimeOnly(19, 0), PlusTwo);

        Assert.Equal(Utc(6, 11, 17), next);
    }

    [Fact]
    public void A_time_in_the_spring_gap_moves_to_the_first_valid_moment()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(3, 28, 12), new TimeOnly(2, 30), Central);

        // 03:00 local at UTC+2.
        Assert.Equal(Utc(3, 29, 1), next);
    }

    [Fact]
    public void The_day_after_the_gap_has_the_normal_time_again()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(3, 29, 1), new TimeOnly(2, 30), Central);

        Assert.Equal(Utc(3, 30, 0, 30), next);
    }

    [Fact]
    public void A_half_hour_gap_moves_by_half_an_hour()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(3, 28, 0), new TimeOnly(2, 10), HalfHour);

        // 02:30 local at UTC+11.
        Assert.Equal(Utc(3, 28, 15, 30), next);
    }

    [Fact]
    public void A_gap_at_midnight_stays_on_the_same_day()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(3, 7, 12), new TimeOnly(0, 15), MidnightGap);

        // March 7 at 00:15 is over; March 8 starts at 01:00 local, which is UTC-4.
        Assert.Equal(Utc(3, 8, 5), next);
    }

    [Fact]
    public void A_doubled_time_uses_the_earlier_moment()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(10, 24, 12), new TimeOnly(2, 30), Central);

        // 02:30 at UTC+2, not at UTC+1.
        Assert.Equal(Utc(10, 25, 0, 30), next);
    }

    [Fact]
    public void A_doubled_time_does_not_fire_a_second_time()
    {
        var justAfterFirst = Utc(10, 25, 0, 30);

        var next = ReminderSchedule.NextOccurrence(justAfterFirst, new TimeOnly(2, 30), Central);

        Assert.Equal(Utc(10, 26, 1, 30), next);
    }

    [Fact]
    public void Between_the_two_moments_of_a_doubled_time_the_next_is_the_following_day()
    {
        var next = ReminderSchedule.NextOccurrence(Utc(10, 25, 1), new TimeOnly(2, 30), Central);

        Assert.Equal(Utc(10, 26, 1, 30), next);
    }

    [Fact]
    public void After_a_change_of_zone_the_same_clock_time_gives_another_moment()
    {
        var now = Utc(6, 10, 8);

        var before = ReminderSchedule.NextOccurrence(now, new TimeOnly(19, 0), PlusTwo);
        var after = ReminderSchedule.NextOccurrence(now, new TimeOnly(19, 0), MinusFive);

        Assert.Equal(Utc(6, 10, 17), before);
        Assert.Equal(Utc(6, 11, 0), after);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 30)]
    [InlineData(19, 0)]
    [InlineData(23, 59)]
    public void The_result_is_always_ahead_and_at_most_a_little_over_a_day_away(int hour, int minute)
    {
        // Every 13 hours through a whole year, with both changeovers.
        foreach (var zone in new[] { Central, MidnightGap, HalfHour, PlusTwo })
        {
            for (var now = Utc(1, 1, 0); now.Year == 2026; now = now.AddHours(13))
            {
                var next = ReminderSchedule.NextOccurrence(now, new TimeOnly(hour, minute), zone);

                Assert.True(next > now);
                Assert.True(next - now <= TimeSpan.FromHours(26), $"{zone.Id} {now:O} {next:O}");
            }
        }
    }
}
