namespace Neapnote.Core.CheckIn;

/// <summary>Maps a local clock time on a calendar day to an instant and back (times are stored as UTC).</summary>
public static class LocalTime
{
    /// <summary>
    /// The instant of <paramref name="time"/> on <paramref name="day"/> in <paramref name="zone"/>. A time that
    /// does not exist (clocks go forward) moves to the first minute that does; an ambiguous time (clocks go back)
    /// means the earlier of the two.
    /// </summary>
    public static DateTimeOffset ToUtc(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(new TimeOnly(time.Hour, time.Minute));
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        var offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max()
            : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public static TimeOnly ToLocal(DateTimeOffset instant, TimeZoneInfo zone) =>
        TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);
}
