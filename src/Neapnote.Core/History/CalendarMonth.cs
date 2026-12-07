using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.History;

/// <summary>
/// One day cell of the calendar. <see cref="Overall"/> is the general condition (1–5) of the day, null without a
/// value. The crash flags describe the bar at the foot of the cell: <see cref="CrashFromPrevious"/> and
/// <see cref="CrashIntoNext"/> are set when one crash also covers the neighbouring day (the bar runs through),
/// <see cref="CrashRunning"/> when a running crash ends on this day (open end).
/// </summary>
public sealed record CalendarDay(
    DateOnly Day,
    int? Overall,
    int CrashCount,
    bool CrashFromPrevious,
    bool CrashIntoNext,
    bool CrashRunning)
{
    public bool HasCrash => CrashCount > 0;
}

/// <summary>
/// The weeks of a calendar month. Cells are null before the first and after the last day of the month and for days
/// after today (empty, not selectable). Core reads no culture: the first day of the week and today come as arguments.
/// </summary>
public sealed record CalendarMonth(DateOnly FirstOfMonth, IReadOnlyList<IReadOnlyList<CalendarDay?>> Weeks)
{
    public static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);

    /// <summary>The previous month, or null before the earliest selectable day.</summary>
    public static DateOnly? Previous(DateOnly firstOfMonth) =>
        firstOfMonth.AddMonths(-1) is var previous && previous.AddMonths(1).AddDays(-1) >= CheckInDay.Earliest ? previous : null;

    /// <summary>The next month, or null when it lies after today.</summary>
    public static DateOnly? Next(DateOnly firstOfMonth, DateOnly today) =>
        firstOfMonth.AddMonths(1) is var next && next <= today ? next : null;

    /// <summary>Whether a month holds a selectable day: not entirely before the earliest day, not after today.</summary>
    public static bool IsSelectable(DateOnly month, DateOnly today)
    {
        var first = MonthOf(month);
        return first <= today && first.AddMonths(1).AddDays(-1) >= CheckInDay.Earliest;
    }

    /// <summary>Whether a year holds a selectable month.</summary>
    public static bool IsSelectableYear(int year, DateOnly today) =>
        year >= CheckInDay.Earliest.Year && year <= today.Year;

    /// <summary>The weekdays of a row, starting with <paramref name="firstDayOfWeek"/>.</summary>
    public static IReadOnlyList<DayOfWeek> WeekDays(DayOfWeek firstDayOfWeek) =>
        [.. Enumerable.Range(0, 7).Select(i => (DayOfWeek)(((int)firstDayOfWeek + i) % 7))];

    /// <summary>The dates of a month by week; null before the first and after the last day. A plain grid for picking a day.</summary>
    public static IReadOnlyList<IReadOnlyList<DateOnly?>> DateGrid(DateOnly month, DayOfWeek firstDayOfWeek)
    {
        var first = MonthOf(month);
        var cells = new List<DateOnly?>();
        cells.AddRange(Enumerable.Repeat<DateOnly?>(null, ((int)first.DayOfWeek - (int)firstDayOfWeek + 7) % 7));
        for (var day = first; day.Month == first.Month && day.Year == first.Year; day = day.AddDays(1))
        {
            cells.Add(day);
        }

        cells.AddRange(Enumerable.Repeat<DateOnly?>(null, (7 - (cells.Count % 7)) % 7));
        return [.. cells.Chunk(7).Select(week => (IReadOnlyList<DateOnly?>)week)];
    }

    public static CalendarMonth Build(
        HistoryWindow window,
        DateOnly firstOfMonth,
        DayOfWeek firstDayOfWeek,
        DateOnly today,
        DateTimeOffset now,
        TimeZoneInfo zone)
    {
        firstOfMonth = MonthOf(firstOfMonth);
        var last = firstOfMonth.AddMonths(1).AddDays(-1);

        var overall = new Dictionary<DateOnly, int>();
        foreach (var entry in window.Of(ModuleId.Energy).GroupBy(e => e.Day).Select(g => g.Latest()))
        {
            if (((EnergyPayload)entry.Payload).Overall is { } value)
            {
                overall[entry.Day] = value;
            }
        }

        var spans = window.Spans(now, zone).Select(c => c.Span).ToList();
        var weeks = new List<IReadOnlyList<CalendarDay?>>();
        var row = new List<CalendarDay?>();
        var lead = ((int)firstOfMonth.DayOfWeek - (int)firstDayOfWeek + 7) % 7;
        for (var i = 0; i < lead; i++)
        {
            row.Add(null);
        }

        for (var day = firstOfMonth; day <= last; day = day.AddDays(1))
        {
            row.Add(day > today ? null : Cell(day, overall, spans));
            if (row.Count == 7)
            {
                weeks.Add(row);
                row = [];
            }
        }

        if (row.Count > 0)
        {
            while (row.Count < 7)
            {
                row.Add(null);
            }

            weeks.Add(row);
        }

        return new CalendarMonth(firstOfMonth, weeks);
    }

    private static CalendarDay Cell(DateOnly day, Dictionary<DateOnly, int> overall, List<CrashSpan> spans)
    {
        var count = 0;
        bool from = false, into = false, running = false;
        foreach (var span in spans.Where(s => s.Contains(day)))
        {
            count++;
            from |= span.Contains(day.AddDays(-1));
            into |= span.Contains(day.AddDays(1));
            running |= span.Running && span.LastDay == day;
        }

        return new CalendarDay(day, overall.TryGetValue(day, out var value) ? value : null, count, from, into, running);
    }
}
