using Neapnote.Core.Entries;

namespace Neapnote.Core.CheckIn;

/// <summary>The local days a crash covers. <see cref="Running"/> marks a crash without an end, shown with an open end.</summary>
public readonly record struct CrashSpan(DateOnly FirstDay, DateOnly LastDay, bool Running)
{
    public bool Contains(DateOnly day) => day >= FirstDay && day <= LastDay;
}

/// <summary>
/// Which local days a crash touches. The single definition for the crash list of a day and for the
/// calendar, so both always agree. Pure functions of payload, zone and time.
/// </summary>
public static class CrashSpans
{
    /// <summary>
    /// True when the crash touches the local <paramref name="day"/>: it begins before the day ends and (begins on the
    /// day, is still running or ends after the day began). A crash that ends exactly when a day begins belongs to the
    /// day before. A running crash touches every later day; <see cref="Of"/> limits it to today.
    /// </summary>
    public static bool Touches(CrashPayload crash, DateOnly day, TimeZoneInfo zone)
    {
        if (crash.StartUtc is not { } start)
        {
            return false;
        }

        var dayStart = LocalTime.ToUtc(day, TimeOnly.MinValue, zone);
        var dayEnd = LocalTime.ToUtc(day.AddDays(1), TimeOnly.MinValue, zone);
        return start < dayEnd && (start >= dayStart || crash.EndUtc is null || crash.EndUtc > dayStart);
    }

    /// <summary>
    /// First and last local day of the crash. A crash ending exactly at the beginning of a day ends the day before,
    /// but never before it began. A running crash lasts until the day of <paramref name="now"/>; if its beginning lies
    /// ahead (device clock set back), it covers only its first day. Whole days count: a partial day is a full day.
    /// </summary>
    public static CrashSpan Of(CrashPayload crash, DateTimeOffset now, TimeZoneInfo zone)
    {
        var start = crash.StartUtc ?? throw new ArgumentException("The crash has no beginning.", nameof(crash));
        var first = Day(start, zone);
        if (crash.EndUtc is not { } end)
        {
            var today = Day(now, zone);
            return new CrashSpan(first, today > first ? today : first, Running: true);
        }

        var last = Day(end, zone);
        if (last > first && end == LocalTime.ToUtc(last, TimeOnly.MinValue, zone))
        {
            last = last.AddDays(-1);
        }

        return new CrashSpan(first, last < first ? first : last, Running: false);
    }

    private static DateOnly Day(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);
}
