using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.History;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.History;

public class CalendarMonthTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 28);
    private readonly FakeClock _clock = new(Now, Berlin);
    private readonly List<Entry> _entries = [];

    private static DateOnly D(int m, int d) => new(2026, m, d);

    [Theory]
    [InlineData(2026, 11, true)]
    [InlineData(2026, 12, false)]
    [InlineData(2000, 1, true)]
    [InlineData(1999, 12, false)]
    public void A_month_is_selectable_between_the_earliest_day_and_today(int year, int month, bool expected)
    {
        var today = new DateOnly(2026, 11, 1);

        Assert.Equal(expected, CalendarMonth.IsSelectable(new DateOnly(year, month, 1), today));
    }

    [Theory]
    [InlineData(2026, true)]
    [InlineData(2027, false)]
    [InlineData(2000, true)]
    [InlineData(1999, false)]
    public void A_year_is_selectable_between_the_earliest_day_and_today(int year, bool expected)
    {
        Assert.Equal(expected, CalendarMonth.IsSelectableYear(year, new DateOnly(2026, 11, 1)));
    }

    [Fact]
    public void The_date_grid_starts_each_week_on_the_given_day_and_fills_whole_weeks()
    {
        var weeks = CalendarMonth.DateGrid(new DateOnly(2026, 10, 15), DayOfWeek.Monday);

        Assert.All(weeks, week => Assert.Equal(7, week.Count));
        Assert.Equal(new DateOnly?[] { null, null, null, D(10, 1), D(10, 2), D(10, 3), D(10, 4) }, weeks[0]);
        Assert.Equal(31, weeks.SelectMany(w => w).Count(d => d is not null));
        Assert.Equal(D(10, 31), weeks[^1].Last(d => d is not null));
    }

    [Fact]
    public void The_date_grid_has_no_gap_when_the_month_starts_on_the_first_weekday()
    {
        var weeks = CalendarMonth.DateGrid(new DateOnly(2026, 2, 1), DayOfWeek.Sunday);

        Assert.Equal(4, weeks.Count);
        Assert.Equal(D(2, 1), weeks[0][0]);
        Assert.Equal(D(2, 28), weeks[3][6]);
    }

    private void Energy(DateOnly day, int? overall) =>
        _entries.Add(Entry.Create(day, new EnergyPayload { Overall = overall, Mood = 5 }, _clock));

    private void Crash(DateOnly start, DateOnly? end, int hourStart = 9, int hourEnd = 15) =>
        _entries.Add(Entry.Create(start, new CrashPayload
        {
            StartUtc = LocalTime.ToUtc(start, new TimeOnly(hourStart, 0), Berlin),
            EndUtc = end is { } e ? LocalTime.ToUtc(e, new TimeOnly(hourEnd, 0), Berlin) : null,
        }, _clock));

    private CalendarMonth Build(DateOnly month, DayOfWeek first = DayOfWeek.Monday, DateOnly? today = null)
    {
        var window = new HistoryWindow(
            new DateOnly(2026, 1, 1), Today, [.. _entries.Where(e => e.Module != Neapnote.Core.Modules.ModuleId.Crash)],
            [.. _entries.Where(e => e.Module == Neapnote.Core.Modules.ModuleId.Crash)], 0);
        return CalendarMonth.Build(window, month, first, today ?? Today, Now, Berlin);
    }

    private static CalendarDay? Cell(CalendarMonth month, DateOnly day) =>
        month.Weeks.SelectMany(w => w).FirstOrDefault(c => c?.Day == day);

    [Fact]
    public void A_week_starting_on_monday_puts_the_first_of_october_2026_in_the_fourth_column()
    {
        // 2026-10-01 is a Thursday.
        var month = Build(D(10, 1), DayOfWeek.Monday);

        Assert.Equal([null, null, null], month.Weeks[0].Take(3).Select(c => c?.Day));
        Assert.Equal(D(10, 1), month.Weeks[0][3]!.Day);
        Assert.All(month.Weeks, w => Assert.Equal(7, w.Count));
    }

    [Fact]
    public void A_week_starting_on_sunday_puts_it_in_the_fifth_column()
    {
        var month = Build(D(10, 1), DayOfWeek.Sunday);

        Assert.Equal(D(10, 1), month.Weeks[0][4]!.Day);
        Assert.Null(month.Weeks[0][3]);
    }

    [Fact]
    public void Week_days_start_with_the_given_day()
    {
        Assert.Equal(DayOfWeek.Sunday, CalendarMonth.WeekDays(DayOfWeek.Sunday)[0]);
        Assert.Equal(DayOfWeek.Saturday, CalendarMonth.WeekDays(DayOfWeek.Sunday)[6]);
        Assert.Equal(DayOfWeek.Sunday, CalendarMonth.WeekDays(DayOfWeek.Monday)[6]);
    }

    [Fact]
    public void Days_after_today_are_empty_cells()
    {
        var month = Build(D(10, 1));

        Assert.NotNull(Cell(month, D(10, 28)));
        Assert.Null(Cell(month, D(10, 29)));
        Assert.Equal(28, month.Weeks.SelectMany(w => w).Count(c => c is not null));
    }

    [Fact]
    public void A_month_in_the_future_has_no_days()
    {
        Assert.All(Build(D(11, 1)).Weeks.SelectMany(w => w), c => Assert.Null(c));
    }

    [Fact]
    public void Next_is_blocked_in_the_current_month_and_previous_stops_at_the_earliest_day()
    {
        Assert.Null(CalendarMonth.Next(D(10, 1), Today));
        Assert.Equal(D(10, 1), CalendarMonth.Next(D(9, 1), Today));
        Assert.Equal(D(9, 1), CalendarMonth.Previous(D(10, 1)));
        Assert.Null(CalendarMonth.Previous(new DateOnly(2000, 1, 1)));
        Assert.Equal(new DateOnly(2000, 1, 1), CalendarMonth.Previous(new DateOnly(2000, 2, 1)));
    }

    [Fact]
    public void The_cell_carries_the_overall_value_and_no_value_stays_null_not_zero()
    {
        Energy(D(10, 5), 4);
        Energy(D(10, 6), null);

        var month = Build(D(10, 1));

        Assert.Equal(4, Cell(month, D(10, 5))!.Overall);
        Assert.Null(Cell(month, D(10, 6))!.Overall);
        Assert.Null(Cell(month, D(10, 7))!.Overall);
    }

    [Fact]
    public void A_multi_day_crash_runs_through_its_cells()
    {
        Crash(D(10, 10), D(10, 12));

        var month = Build(D(10, 1));

        Assert.False(Cell(month, D(10, 9))!.HasCrash);
        var first = Cell(month, D(10, 10))!;
        var middle = Cell(month, D(10, 11))!;
        var last = Cell(month, D(10, 12))!;
        Assert.Equal((true, false, true), (first.HasCrash, first.CrashFromPrevious, first.CrashIntoNext));
        Assert.Equal((true, true, true), (middle.HasCrash, middle.CrashFromPrevious, middle.CrashIntoNext));
        Assert.Equal((true, true, false), (last.HasCrash, last.CrashFromPrevious, last.CrashIntoNext));
        Assert.False(Cell(month, D(10, 13))!.HasCrash);
    }

    [Fact]
    public void A_crash_ending_at_midnight_does_not_color_the_next_day()
    {
        _entries.Add(Entry.Create(D(10, 10), new CrashPayload
        {
            StartUtc = LocalTime.ToUtc(D(10, 10), new TimeOnly(20, 0), Berlin),
            EndUtc = LocalTime.ToUtc(D(10, 11), TimeOnly.MinValue, Berlin),
        }, _clock));

        var month = Build(D(10, 1));

        Assert.True(Cell(month, D(10, 10))!.HasCrash);
        Assert.False(Cell(month, D(10, 11))!.HasCrash);
    }

    [Fact]
    public void Two_crashes_on_one_day_are_counted()
    {
        Crash(D(10, 10), D(10, 10), 6, 8);
        Crash(D(10, 10), D(10, 10), 12, 14);

        Assert.Equal(2, Cell(Build(D(10, 1)), D(10, 10))!.CrashCount);
    }

    [Fact]
    public void A_running_crash_runs_to_today_with_an_open_end()
    {
        Crash(D(10, 26), null);

        var month = Build(D(10, 1));

        Assert.False(Cell(month, D(10, 26))!.CrashRunning);
        Assert.True(Cell(month, D(10, 28))!.CrashRunning);
        Assert.True(Cell(month, D(10, 28))!.HasCrash);
        Assert.False(Cell(month, D(10, 28))!.CrashIntoNext);
    }

    [Fact]
    public void A_crash_from_the_month_before_shows_in_the_first_days()
    {
        Crash(D(9, 29), D(10, 2));

        var month = Build(D(10, 1));

        var first = Cell(month, D(10, 1))!;
        Assert.True(first.HasCrash);
        Assert.True(first.CrashFromPrevious);
        Assert.True(Cell(month, D(10, 2))!.HasCrash);
        Assert.False(Cell(month, D(10, 3))!.HasCrash);
    }

    [Fact]
    public void A_crash_over_the_clock_change_covers_every_calendar_day_once()
    {
        // Berlin 2026-10-25 has 25 hours.
        Crash(D(10, 24), D(10, 26));

        var month = Build(D(10, 1));

        Assert.All(new[] { 24, 25, 26 }, d => Assert.Equal(1, Cell(month, D(10, d))!.CrashCount));
    }

    [Fact]
    public void With_two_energy_entries_of_a_day_the_last_changed_gives_the_colour()
    {
        Energy(D(10, 5), 4);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Energy(D(10, 5), null);

        var month = Build(D(10, 1));

        Assert.Null(Cell(month, D(10, 5))!.Overall);
    }
}
