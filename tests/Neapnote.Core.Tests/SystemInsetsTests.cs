using Neapnote.Core.Platform;

namespace Neapnote.Core.Tests;

public class InsetsCalculatorTests
{
    [Fact]
    public void Pixels_become_css_pixels_by_density()
    {
        var result = InsetsCalculator.Compute(new RawInsets(132, 0, 66, 0), 0, false, 2.75);

        Assert.Equal(new SystemInsets(48, 0, 24, 0), result.Css);
        Assert.Equal(0, result.ContentPaddingBottomPx);
    }

    [Fact]
    public void A_visible_keyboard_pads_the_window_and_clears_the_bottom_safe_area()
    {
        var result = InsetsCalculator.Compute(new RawInsets(100, 0, 66, 0), 900, true, 2);

        Assert.Equal(0, result.Css.Bottom);
        Assert.Equal(50, result.Css.Top);
        Assert.Equal(900, result.ContentPaddingBottomPx);
    }

    [Fact]
    public void A_hidden_keyboard_with_a_leftover_height_changes_nothing()
    {
        var result = InsetsCalculator.Compute(new RawInsets(0, 0, 66, 0), 900, false, 2);

        Assert.Equal(33, result.Css.Bottom);
        Assert.Equal(0, result.ContentPaddingBottomPx);
    }

    [Fact]
    public void A_visible_keyboard_of_height_zero_is_not_a_keyboard()
    {
        var result = InsetsCalculator.Compute(new RawInsets(0, 0, 66, 0), 0, true, 2);

        Assert.Equal(33, result.Css.Bottom);
    }

    [Fact]
    public void Cutouts_in_landscape_arrive_on_the_sides_and_negative_values_are_ignored()
    {
        var result = InsetsCalculator.Compute(new RawInsets(-5, 96, 0, 48), 0, false, 3);

        Assert.Equal(new SystemInsets(0, 32, 0, 16), result.Css);
    }

    [Fact]
    public void A_density_of_zero_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => InsetsCalculator.Compute(default, 0, false, 0));
    }
}

public class BackNavigationTests
{
    [Theory]
    [InlineData("/", 0)]
    [InlineData("", 3)]
    [InlineData("/?x=1", 2)]
    [InlineData("/onboarding", 0)]
    [InlineData("/Onboarding/", 4)]
    public void Start_page_and_onboarding_leave_the_app(string path, int index)
    {
        Assert.Equal(BackAction.LeaveApp, BackNavigation.Decide(false, path, index));
    }

    [Theory]
    [InlineData("/", 0)]
    [InlineData("/settings", 5)]
    public void An_open_sheet_is_closed_first_everywhere(string path, int index)
    {
        Assert.Equal(BackAction.CloseSheet, BackNavigation.Decide(true, path, index));
    }

    [Fact]
    public void A_page_with_earlier_app_history_goes_back()
    {
        Assert.Equal(BackAction.GoBack, BackNavigation.Decide(false, "/settings/advanced", 2));
    }

    [Fact]
    public void A_page_without_earlier_app_history_goes_to_the_start_page_and_never_leaves()
    {
        Assert.Equal(BackAction.GoHome, BackNavigation.Decide(false, "/history", 0));
    }

    [Theory]
    [InlineData(true, "/settings/health", 2)]
    [InlineData(false, "/settings/health", 2)]
    [InlineData(false, "/settings/health", 0)]
    [InlineData(false, "/", 0)]
    public void While_something_must_not_be_left_back_does_nothing(bool sheet, string path, int index)
    {
        Assert.Equal(BackAction.Stay, BackNavigation.Decide(sheet, path, index, busy: true));
    }
}
