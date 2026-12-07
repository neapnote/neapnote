namespace Neapnote.Core.Reminders;

/// <summary>Finds the next moment of a daily reminder that follows the local wall clock.</summary>
public static class ReminderSchedule
{
    /// <summary>
    /// The first occurrence strictly after <paramref name="nowUtc"/>. A clock time inside a daylight saving gap moves
    /// to the next valid moment; one that happens twice uses the earlier moment only, so it never fires twice.
    /// </summary>
    /// <param name="notBeforeDay">
    /// When set, only a reminder of this local day or a later one counts: the person has already recorded the day, so
    /// today's reminder is skipped.
    /// </param>
    public static DateTimeOffset NextOccurrence(
        DateTimeOffset nowUtc, TimeOnly localTime, TimeZoneInfo zone, DateOnly? notBeforeDay = null)
    {
        var minute = new TimeOnly(localTime.Hour, localTime.Minute);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, zone).DateTime);

        // Starts a day early: yesterday's time can be pushed past midnight by a gap and still lie ahead.
        for (var day = today.AddDays(-1); ; day = day.AddDays(1))
        {
            if (notBeforeDay is { } earliest && day < earliest)
            {
                continue;
            }

            var candidate = Resolve(day, minute, zone);
            if (candidate > nowUtc)
            {
                return candidate;
            }
        }
    }

    private static DateTimeOffset Resolve(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        var wallClock = day.ToDateTime(time, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(wallClock))
        {
            wallClock = wallClock.AddMinutes(1);
        }

        // Of two moments with the same clock time, the larger offset is the earlier one.
        var offset = zone.IsAmbiguousTime(wallClock)
            ? zone.GetAmbiguousTimeOffsets(wallClock).Max()
            : zone.GetUtcOffset(wallClock);
        return new DateTimeOffset(wallClock, offset).ToUniversalTime();
    }
}
