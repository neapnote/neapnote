using Neapnote.Core.CheckIn;

namespace Neapnote.Core.Tests.CheckIn;

public class LocalTimeTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Fact]
    public void A_normal_time_converts_with_the_zone_offset()
    {
        var utc = LocalTime.ToUtc(new DateOnly(2026, 7, 1), new TimeOnly(12, 30), Berlin);

        Assert.Equal(new DateTimeOffset(2026, 7, 1, 10, 30, 0, TimeSpan.Zero), utc);
    }

    [Fact]
    public void A_time_skipped_by_the_clock_change_moves_to_the_first_valid_minute()
    {
        var utc = LocalTime.ToUtc(new DateOnly(2026, 3, 29), new TimeOnly(2, 30), Berlin);

        Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero), utc);
    }

    [Fact]
    public void An_ambiguous_time_means_the_earlier_instant()
    {
        var utc = LocalTime.ToUtc(new DateOnly(2026, 10, 25), new TimeOnly(2, 30), Berlin);

        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), utc);
    }

    [Fact]
    public void Seconds_are_dropped_and_the_local_time_round_trips()
    {
        var utc = LocalTime.ToUtc(new DateOnly(2026, 1, 10), new TimeOnly(8, 15, 40), Berlin);

        Assert.Equal(new TimeOnly(8, 15), LocalTime.ToLocal(utc, Berlin));
    }
}
