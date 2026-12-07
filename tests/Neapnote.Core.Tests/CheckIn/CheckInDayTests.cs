using Neapnote.Core.CheckIn;

namespace Neapnote.Core.Tests.CheckIn;

public class CheckInDayTests
{
    private static readonly DateOnly Today = new(2026, 10, 28);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("2026-13-01")]
    [InlineData("28.10.2026")]
    [InlineData("2026-10-29")]
    [InlineData("2099-01-01")]
    public void Missing_malformed_or_future_values_mean_today(string? query)
    {
        Assert.Equal(Today, CheckInDay.Resolve(query, Today));
    }

    [Fact]
    public void A_past_day_is_kept()
    {
        Assert.Equal(new DateOnly(2026, 10, 1), CheckInDay.Resolve("2026-10-01", Today));
    }

    [Fact]
    public void Very_old_days_are_clamped_to_the_earliest()
    {
        Assert.Equal(CheckInDay.Earliest, CheckInDay.Resolve("1900-01-01", Today));
        Assert.Null(CheckInDay.Previous(CheckInDay.Earliest));
    }

    [Fact]
    public void Next_stops_at_today()
    {
        Assert.Equal(Today, CheckInDay.Next(Today.AddDays(-1), Today));
        Assert.Null(CheckInDay.Next(Today, Today));
        Assert.Equal(Today.AddDays(-1), CheckInDay.Previous(Today));
    }

    [Fact]
    public void Query_roundtrips_independent_of_culture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ar-SA");
            Assert.Equal("2026-10-28", CheckInDay.ToQuery(Today));
            Assert.Equal(Today, CheckInDay.Resolve("2026-10-28", Today));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }
}
