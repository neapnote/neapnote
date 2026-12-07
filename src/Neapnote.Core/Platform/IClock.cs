namespace Neapnote.Core.Platform;

/// <summary>
/// Source of the current time. Use this instead of <c>DateTime.Now</c> so that time can be faked in tests.
/// </summary>
public interface IClock
{
    /// <summary>The current instant, always with a zero offset (UTC).</summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>The device's local time zone, used to map instants to calendar days.</summary>
    TimeZoneInfo LocalTimeZone { get; }
}

public static class ClockExtensions
{
    /// <summary>The current calendar day in the local time zone.</summary>
    public static DateOnly Today(this IClock clock) => clock.ToLocalDay(clock.UtcNow);

    /// <summary>The calendar day on which <paramref name="instant"/> falls in the local time zone.</summary>
    public static DateOnly ToLocalDay(this IClock clock, DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, clock.LocalTimeZone).DateTime);
}
