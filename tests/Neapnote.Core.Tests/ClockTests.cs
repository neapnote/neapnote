using Neapnote.Core.Platform;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests;

public class ClockTests
{
    private static readonly TimeZoneInfo PlusTwo =
        TimeZoneInfo.CreateCustomTimeZone("Test+02", TimeSpan.FromHours(2), "Test+02", "Test+02");

    private static readonly TimeZoneInfo MinusFive =
        TimeZoneInfo.CreateCustomTimeZone("Test-05", TimeSpan.FromHours(-5), "Test-05", "Test-05");

    [Fact]
    public void Today_uses_the_local_time_zone_ahead_of_utc()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 3, 31, 22, 30, 0, TimeSpan.Zero), PlusTwo);

        Assert.Equal(new DateOnly(2026, 4, 1), clock.Today());
    }

    [Fact]
    public void Today_uses_the_local_time_zone_behind_utc()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 4, 1, 3, 0, 0, TimeSpan.Zero), MinusFive);

        Assert.Equal(new DateOnly(2026, 3, 31), clock.Today());
    }

    [Fact]
    public void ToLocalDay_ignores_the_offset_of_the_given_instant()
    {
        var clock = new FakeClock(DateTimeOffset.UnixEpoch, TimeZoneInfo.Utc);
        var instant = new DateTimeOffset(2026, 4, 1, 1, 0, 0, TimeSpan.FromHours(2));

        Assert.Equal(new DateOnly(2026, 3, 31), clock.ToLocalDay(instant));
    }

    [Fact]
    public void SystemClock_returns_utc()
    {
        Assert.Equal(TimeSpan.Zero, new SystemClock().UtcNow.Offset);
    }
}
