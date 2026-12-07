using Bunit;
using Microsoft.AspNetCore.Components;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

public class DayPickerSheetTests : UiTestContext
{
    private static readonly DateOnly Today = new(2026, 10, 28);

    private IRenderedComponent<DayPickerSheet> RenderSheet(DateOnly day, Action<DateOnly>? picked = null) =>
        Render<DayPickerSheet>(p => p
            .Add(c => c.Day, day)
            .Add(c => c.Max, Today)
            .Add(c => c.OnPicked, EventCallback.Factory.Create<DateOnly>(this, picked ?? (_ => { }))));

    private static string Title(IRenderedComponent<DayPickerSheet> cut) => cut.Find(".cal__title").TextContent;

    [Fact]
    public void The_title_opens_the_months_of_the_shown_year()
    {
        var cut = RenderSheet(new DateOnly(2025, 3, 10));

        cut.Find(".day-picker__title").Click();

        Assert.Equal("2025", Title(cut));
        Assert.Equal(12, cut.FindAll(".day-picker__month").Count);
        Assert.Empty(cut.FindAll(".cal__grid"));
    }

    [Fact]
    public void A_far_month_is_three_taps_away_and_its_day_can_be_picked()
    {
        DateOnly? picked = null;
        var cut = RenderSheet(Today, d => picked = d);

        cut.Find(".day-picker__title").Click();
        cut.Find("button[aria-label='Previous year']").Click();
        cut.Find("button[aria-label='January 2025']").Click();

        Assert.Equal("January 2025", Title(cut));
        cut.Find("button[aria-label='Wednesday, January 15, 2025']").Click();
        Assert.Equal(new DateOnly(2025, 1, 15), picked);
    }

    [Fact]
    public void Months_after_today_and_the_next_year_are_locked()
    {
        var cut = RenderSheet(Today);

        cut.Find(".day-picker__title").Click();

        Assert.False(cut.Find("button[aria-label='October 2026']").HasAttribute("disabled"));
        Assert.True(cut.Find("button[aria-label='November 2026']").HasAttribute("disabled"));
        Assert.True(cut.Find("button[aria-label='Next year']").HasAttribute("disabled"));
    }

    [Fact]
    public void The_shown_month_is_marked()
    {
        var cut = RenderSheet(Today);

        cut.Find(".day-picker__title").Click();

        Assert.Equal("date", cut.Find("button[aria-label='October 2026']").GetAttribute("aria-current"));
    }
}
