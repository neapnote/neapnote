namespace Neapnote.Core.Health;

/// <summary>Assigns a record to a local day.</summary>
public static class HealthDays
{
    /// <summary>
    /// A sleep session counts for the day it ends on (like the sleep entry); every other kind for the day it starts.
    /// The local time uses the zone offset the source wrote, otherwise <paramref name="fallbackZone"/>.
    /// </summary>
    public static DateOnly DayOf(HealthDataKind kind, DateTimeOffset startUtc, DateTimeOffset endUtc,
        int? startOffsetSeconds, int? endOffsetSeconds, TimeZoneInfo fallbackZone) =>
        kind == HealthDataKind.SleepSession
            ? LocalDay(endUtc, endOffsetSeconds, fallbackZone)
            : LocalDay(startUtc, startOffsetSeconds, fallbackZone);

    /// <summary>The local day of <paramref name="instant"/>, with the written offset if there is one.</summary>
    public static DateOnly LocalDay(DateTimeOffset instant, int? offsetSeconds, TimeZoneInfo fallbackZone)
    {
        var local = offsetSeconds is { } seconds && HealthSampleRules.IsValidOffset(seconds)
            ? instant.ToOffset(TimeSpan.FromSeconds(seconds))
            : TimeZoneInfo.ConvertTime(instant, fallbackZone);
        return DateOnly.FromDateTime(local.DateTime);
    }

    /// <summary>The UTC instant of local midnight; in a DST gap the first valid local time after it.</summary>
    public static DateTimeOffset LocalMidnightUtc(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }

        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
