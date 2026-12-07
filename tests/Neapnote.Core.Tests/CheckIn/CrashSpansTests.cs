using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;

namespace Neapnote.Core.Tests.CheckIn;

public class CrashSpansTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly TimeZoneInfo Havana = TimeZoneInfo.FindSystemTimeZoneById("America/Havana");
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset At(TimeZoneInfo zone, int y, int m, int d, int h = 0, int min = 0) =>
        LocalTime.ToUtc(new DateOnly(y, m, d), new TimeOnly(h, min), zone);

    private static CrashPayload Crash(DateTimeOffset start, DateTimeOffset? end = null) =>
        new() { StartUtc = start, EndUtc = end };

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Fact]
    public void A_crash_within_one_day_covers_that_day()
    {
        var span = CrashSpans.Of(Crash(At(Berlin, 2026, 10, 20, 8), At(Berlin, 2026, 10, 20, 14)), Now, Berlin);

        Assert.Equal(new CrashSpan(D(2026, 10, 20), D(2026, 10, 20), false), span);
    }

    [Fact]
    public void A_crash_ending_exactly_at_midnight_covers_only_the_day_before()
    {
        var span = CrashSpans.Of(Crash(At(Berlin, 2026, 10, 20, 22), At(Berlin, 2026, 10, 21)), Now, Berlin);

        Assert.Equal(D(2026, 10, 20), span.LastDay);
    }

    [Fact]
    public void A_crash_ending_one_minute_after_midnight_covers_both_days()
    {
        var span = CrashSpans.Of(Crash(At(Berlin, 2026, 10, 20, 22), At(Berlin, 2026, 10, 21, 0, 1)), Now, Berlin);

        Assert.Equal(D(2026, 10, 20), span.FirstDay);
        Assert.Equal(D(2026, 10, 21), span.LastDay);
    }

    [Fact]
    public void A_crash_with_equal_start_and_end_at_midnight_belongs_to_its_start_day()
    {
        var midnight = At(Berlin, 2026, 10, 21);

        var span = CrashSpans.Of(Crash(midnight, midnight), Now, Berlin);

        Assert.Equal(new CrashSpan(D(2026, 10, 21), D(2026, 10, 21), false), span);
        Assert.True(CrashSpans.Touches(Crash(midnight, midnight), D(2026, 10, 21), Berlin));
        Assert.False(CrashSpans.Touches(Crash(midnight, midnight), D(2026, 10, 20), Berlin));
    }

    [Fact]
    public void A_running_crash_lasts_until_today()
    {
        var span = CrashSpans.Of(Crash(At(Berlin, 2026, 10, 25, 9)), Now, Berlin);

        Assert.Equal(new CrashSpan(D(2026, 10, 25), D(2026, 10, 28), true), span);
    }

    [Fact]
    public void A_running_crash_beginning_after_a_set_back_clock_covers_only_its_first_day()
    {
        var span = CrashSpans.Of(Crash(At(Berlin, 2026, 11, 2, 9)), Now, Berlin);

        Assert.Equal(new CrashSpan(D(2026, 11, 2), D(2026, 11, 2), true), span);
    }

    [Fact]
    public void The_span_uses_the_local_zone_for_the_days()
    {
        // 23:30 UTC is already the next day in Berlin.
        var span = CrashSpans.Of(Crash(new DateTimeOffset(2026, 10, 20, 23, 30, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 10, 21, 0, 30, 0, TimeSpan.Zero)), Now, Berlin);

        Assert.Equal(new CrashSpan(D(2026, 10, 21), D(2026, 10, 21), false), span);
    }

    [Fact]
    public void Days_are_counted_as_calendar_days_over_the_autumn_change()
    {
        // 2026-10-25 has 25 hours in Berlin. The crash covers the whole day and ends at the next midnight.
        var span = CrashSpans.Of(Crash(At(Berlin, 2026, 10, 24, 20), At(Berlin, 2026, 10, 26)), Now, Berlin);

        Assert.Equal(D(2026, 10, 24), span.FirstDay);
        Assert.Equal(D(2026, 10, 25), span.LastDay);
        Assert.Equal(1, span.LastDay.DayNumber - span.FirstDay.DayNumber);
    }

    [Fact]
    public void Days_are_counted_as_calendar_days_over_the_spring_change()
    {
        // 2027-03-28 has 23 hours in Berlin.
        var span = CrashSpans.Of(Crash(At(Berlin, 2027, 3, 27, 12), At(Berlin, 2027, 3, 29, 6)), new DateTimeOffset(2027, 4, 5, 0, 0, 0, TimeSpan.Zero), Berlin);

        Assert.Equal(D(2027, 3, 27), span.FirstDay);
        Assert.Equal(D(2027, 3, 29), span.LastDay);
    }

    [Fact]
    public void A_crash_ending_at_the_first_instant_after_the_spring_change_ends_the_day_before()
    {
        var end = At(Berlin, 2027, 3, 29);

        var span = CrashSpans.Of(Crash(At(Berlin, 2027, 3, 28, 1), end), Now.AddYears(1), Berlin);

        Assert.Equal(D(2027, 3, 28), span.LastDay);
    }

    [Fact]
    public void A_crash_ending_when_a_day_begins_in_a_zone_without_midnight_ends_the_day_before()
    {
        // Havana: 2026-03-08 has no 00:00, the day begins at 01:00.
        var dayStart = LocalTime.ToUtc(new DateOnly(2026, 3, 8), TimeOnly.MinValue, Havana);
        var crash = Crash(At(Havana, 2026, 3, 7, 20), dayStart);

        var span = CrashSpans.Of(crash, Now, Havana);

        Assert.Equal(D(2026, 3, 7), span.LastDay);
        Assert.False(CrashSpans.Touches(crash, D(2026, 3, 8), Havana));
    }

    [Fact]
    public void A_crash_ending_a_minute_after_a_day_began_in_havana_covers_that_day()
    {
        var dayStart = LocalTime.ToUtc(new DateOnly(2026, 3, 8), TimeOnly.MinValue, Havana);
        var crash = Crash(At(Havana, 2026, 3, 7, 20), dayStart.AddMinutes(1));

        Assert.Equal(D(2026, 3, 8), CrashSpans.Of(crash, Now, Havana).LastDay);
    }

    [Theory]
    [InlineData("Europe/Berlin")]
    [InlineData("America/Havana")]
    [InlineData("UTC")]
    public void Touches_and_Of_agree_for_every_day(string zoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var first = new DateOnly(2026, 1, 1);
        var now = LocalTime.ToUtc(first.AddDays(399), new TimeOnly(12, 0), zone);

        // Starts and ends every 7 hours / 11 hours through the year, plus boundary cases at local midnight.
        var crashes = new List<CrashPayload>();
        for (var i = 0; i < 400; i += 3)
        {
            var day = first.AddDays(i);
            var midnight = LocalTime.ToUtc(day, TimeOnly.MinValue, zone);
            crashes.Add(Crash(midnight.AddHours(-7), midnight));
            crashes.Add(Crash(midnight, midnight));
            crashes.Add(Crash(midnight.AddHours(5), midnight.AddHours(5 + 11 * (i % 5))));
            crashes.Add(Crash(midnight.AddMinutes(-1), midnight.AddMinutes(1)));
        }

        crashes.Add(Crash(LocalTime.ToUtc(first.AddDays(390), new TimeOnly(9, 0), zone)));

        foreach (var crash in crashes)
        {
            var span = CrashSpans.Of(crash, now, zone);
            for (var i = -2; i < 400; i++)
            {
                var day = first.AddDays(i);
                Assert.True(span.Contains(day) == CrashSpans.Touches(crash, day, zone),
                    $"{zoneId} {crash.StartUtc:o}–{crash.EndUtc:o} day {day}");
            }
        }
    }

    [Fact]
    public void Touches_is_false_without_a_beginning()
    {
        Assert.False(CrashSpans.Touches(new CrashPayload(), D(2026, 10, 20), Utc));
    }
}
