using Bunit;
using Microsoft.AspNetCore.Components;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

public class InputComponentTests : UiTestContext
{
    private static EventCallback<int?> Capture(Action<int?> sink) =>
        EventCallback.Factory.Create<int?>(new object(), sink);

    [Fact]
    public void EmojiScale_selects_a_step_and_clears_it_with_a_second_tap()
    {
        int? value = null;
        var cut = Render<EmojiScale>(p => p
            .Add(c => c.Label, "Mood")
            .Add(c => c.ValueChanged, Capture(v => value = v)));
        var options = () => cut.FindAll("[role=radio]");

        Assert.Equal(5, options().Count);
        options()[2].Click();
        Assert.Equal(3, value);
        Assert.Equal("true", options()[2].GetAttribute("aria-checked"));

        options()[2].Click();
        Assert.Null(value);
        Assert.All(options(), o => Assert.Equal("false", o.GetAttribute("aria-checked")));
    }

    [Fact]
    public void EmojiScale_steps_have_text_labels()
    {
        var cut = Render<EmojiScale>(p => p.Add(c => c.Label, "Mood"));

        Assert.Equal("Very low", cut.FindAll("[role=radio]")[0].GetAttribute("aria-label"));
        Assert.Equal("Very good", cut.FindAll("[role=radio]")[4].GetAttribute("aria-label"));
    }

    [Fact]
    public void ScaleSlider_shows_a_dash_until_it_is_used_and_can_be_cleared()
    {
        int? value = null;
        var cut = Render<ScaleSlider>(p => p
            .Add(c => c.Label, "Energy")
            .Add(c => c.ValueChanged, Capture(v => value = v)));
        Assert.Equal("–", cut.Find("output").TextContent);
        Assert.All(cut.FindAll("button"), b => Assert.True(b.HasAttribute("disabled")));
        Assert.Contains("scale-slider--unset", cut.Find(".scale-slider").ClassList);

        cut.Find("input").Input(7);
        Assert.Equal(7, value);
        Assert.Equal("7", cut.Find("output").TextContent);

        cut.Find("[aria-label='Clear']").Click();
        Assert.Null(value);
        Assert.Equal("–", cut.Find("output").TextContent);
    }

    [Fact]
    public void ScaleSlider_steps_with_minus_and_plus_within_its_bounds()
    {
        int? value = null;
        var cut = Render<ScaleSlider>(p => p
            .Add(c => c.Label, "Energy")
            .Add(c => c.Value, 9)
            .Add(c => c.ValueChanged, Capture(v => value = v)));
        var plus = () => cut.Find("[aria-label='Increase Energy']");
        var minus = () => cut.Find("[aria-label='Decrease Energy']");

        plus().Click();
        Assert.Equal(10, value);
        Assert.Equal("10", cut.Find("output").TextContent);
        Assert.True(plus().HasAttribute("disabled"));

        minus().Click();
        Assert.Equal(9, value);
        Assert.False(plus().HasAttribute("disabled"));

        cut.Find("input").Input(0);
        Assert.True(minus().HasAttribute("disabled"));
        Assert.False(plus().HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("Increase Duration", 450)]
    [InlineData("Decrease Duration", 435)]
    public void ScaleSlider_steps_from_a_taken_over_value_to_the_grid(string button, int expected)
    {
        int? value = null;
        var cut = Render<ScaleSlider>(p => p
            .Add(c => c.Label, "Duration")
            .Add(c => c.Max, 840)
            .Add(c => c.Step, 15)
            .Add(c => c.Value, 437)
            .Add(c => c.ValueChanged, Capture(v => value = v)));

        cut.Find($"[aria-label='{button}']").Click();

        Assert.Equal(expected, value);
    }

    [Fact]
    public void ScaleSlider_above_its_range_fills_the_track_and_only_goes_down()
    {
        int? value = null;
        var cut = Render<ScaleSlider>(p => p
            .Add(c => c.Label, "Duration")
            .Add(c => c.Max, 240)
            .Add(c => c.Step, 5)
            .Add(c => c.Value, 600)
            .Add(c => c.ValueChanged, Capture(v => value = v)));

        Assert.Contains("--pct: 100%", cut.Find(".pill-slider").GetAttribute("style"));
        Assert.True(cut.Find("[aria-label='Increase Duration']").HasAttribute("disabled"));
        cut.Find("[aria-label='Decrease Duration']").Click();

        Assert.Equal(240, value);
    }

    [Fact]
    public void ScaleSlider_without_clear_keeps_minus_and_plus()
    {
        var cut = Render<ScaleSlider>(p => p.Add(c => c.Label, "Energy").Add(c => c.Value, 4).Add(c => c.Clearable, false));

        Assert.Empty(cut.FindAll("[aria-label='Clear']"));
        Assert.Equal(2, cut.FindAll("button").Count);
    }

    [Fact]
    public void Minus_and_plus_tick_and_lie_outside_the_gesture_surface()
    {
        var slider = Render<ScaleSlider>(p => p.Add(c => c.Label, "Energy").Add(c => c.Value, 4));
        Assert.Equal(2, slider.FindAll("button[data-haptic=tick]").Count);
        Assert.All(slider.FindAll("button"), b => Assert.Null(b.Closest("[data-range-gesture]")));
        Assert.NotNull(slider.Find("[data-range-gesture] [data-range-scale]"));

        var number = Render<NumberField>(p => p.Add(c => c.Label, "Meals").Add(c => c.Value, 2).Add(c => c.Max, 9));
        Assert.Equal(["Decrease Meals", "Increase Meals"],
            number.FindAll("button[data-haptic=tick]").Select(b => b.GetAttribute("aria-label")));
    }

    [Fact]
    public void ScaleSlider_leaves_touch_to_the_gesture_surface()
    {
        // rangegesture.js decides on the surface whether a touch is a tap, a drag or a scroll; the input takes no clicks,
        // so a click without a pointer (TalkBack, detail 0) can never set a value here.
        var cut = Render<ScaleSlider>(p => p.Add(c => c.Label, "Energy"));

        var surface = cut.Find("input[type=range]").Closest("[data-range-gesture]");
        Assert.NotNull(surface);
        Assert.Contains("pill-slider", surface.ClassList);
        Assert.Throws<MissingEventHandlerException>(() => cut.Find("input").Click());
        Assert.Equal("–", cut.Find("output").TextContent);
    }

    [Fact]
    public void ScaleSlider_records_the_minimum_when_the_gesture_sends_it_to_an_unset_slider()
    {
        int? value = null;
        var cut = Render<ScaleSlider>(p => p
            .Add(c => c.Label, "Energy")
            .Add(c => c.ValueChanged, Capture(v => value = v)));

        // A tap at the left edge sends the minimum, although the empty input already shows it.
        cut.Find("input").Input(0);

        Assert.Equal(0, value);
        Assert.Equal("0", cut.Find("output").TextContent);
    }

    [Fact]
    public void ScaleSlider_accepts_a_duration_configuration()
    {
        int? value = null;
        var cut = Render<ScaleSlider>(p => p
            .Add(c => c.Label, "Duration")
            .Add(c => c.Min, 0)
            .Add(c => c.Max, 840)
            .Add(c => c.Step, 15)
            .Add(c => c.Format, m => $"{m / 60} h {m % 60} min")
            .Add(c => c.ValueChanged, Capture(v => value = v)));
        var input = cut.Find("input");
        Assert.Equal("840", input.GetAttribute("max"));
        Assert.Equal("15", input.GetAttribute("step"));

        input.Input(450);

        Assert.Equal(450, value);
        Assert.Equal("7 h 30 min", cut.Find("output").TextContent);
    }

    [Fact]
    public void ScaleSlider_clamps_values_outside_the_range()
    {
        int? value = null;
        var cut = Render<ScaleSlider>(p => p
            .Add(c => c.Label, "Energy")
            .Add(c => c.ValueChanged, Capture(v => value = v)));

        cut.Find("input").Input(99);

        Assert.Equal(10, value);
    }

    [Fact]
    public void NumberField_counts_within_its_bounds()
    {
        int? value = null;
        var cut = Render<NumberField>(p => p
            .Add(c => c.Label, "Awakenings")
            .Add(c => c.Min, 0)
            .Add(c => c.Max, 2)
            .Add(c => c.ValueChanged, Capture(v => value = v)));
        var plus = () => cut.Find("[aria-label='Increase Awakenings']");
        var minus = () => cut.Find("[aria-label='Decrease Awakenings']");
        Assert.Equal("–", cut.Find("output").TextContent);
        Assert.True(minus().HasAttribute("disabled"));

        plus().Click();
        Assert.Equal(0, value);
        plus().Click();
        plus().Click();
        Assert.Equal(2, value);
        Assert.True(plus().HasAttribute("disabled"));

        minus().Click();
        Assert.Equal(1, value);
        cut.Find("[aria-label='Clear']").Click();
        Assert.Null(value);
    }

    [Fact]
    public void IntensityButtons_store_three_six_nine_and_toggle_off()
    {
        int? value = null;
        var cut = Render<IntensityButtons>(p => p
            .Add(c => c.Label, "Intensity")
            .Add(c => c.ValueChanged, Capture(v => value = v)));
        var buttons = () => cut.FindAll("[role=radio]");

        buttons()[0].Click();
        Assert.Equal(3, value);
        buttons()[1].Click();
        Assert.Equal(6, value);
        buttons()[2].Click();
        Assert.Equal(9, value);
        Assert.Equal("true", buttons()[2].GetAttribute("aria-checked"));
        buttons()[2].Click();
        Assert.Null(value);
    }

    [Fact]
    public void IntensityButtons_highlight_the_nearest_band_of_a_slider_value()
    {
        var cut = Render<IntensityButtons>(p => p.Add(c => c.Label, "Intensity").Add(c => c.Value, 5));

        Assert.Equal("true", cut.FindAll("[role=radio]")[1].GetAttribute("aria-checked"));
    }

    [Theory]
    [InlineData(70)]
    [InlineData(450)]
    public void ScaleSlider_draws_the_value_in_the_fill_and_over_the_track_whatever_its_length(int minutes)
    {
        var cut = Render<ScaleSlider>(p => p
            .Add(c => c.Label, "Duration")
            .Add(c => c.Min, 0)
            .Add(c => c.Max, 840)
            .Add(c => c.Value, minutes)
            .Add(c => c.Format, m => $"{m / 60} h {m % 60} min"));
        var text = $"{minutes / 60} h {minutes % 60} min";

        Assert.Equal(text, cut.Find("output").TextContent);
        Assert.Equal(text, cut.Find(".pill-slider__fill-value").TextContent);
        Assert.Equal("true", cut.Find(".pill-slider__fill").GetAttribute("aria-hidden"));
    }

    [Fact]
    public void NumberField_starts_at_the_first_value_and_can_still_reach_the_minimum()
    {
        int? value = null;
        var cut = Render<NumberField>(p => p
            .Add(c => c.Label, "Meals")
            .Add(c => c.Min, 0)
            .Add(c => c.Max, 10)
            .Add(c => c.FirstValue, 1)
            .Add(c => c.ValueChanged, Capture(v => value = v)));
        var buttons = () => cut.FindAll("button");

        buttons()[1].Click();
        Assert.Equal(1, value);

        buttons()[0].Click();
        Assert.Equal(0, value);
    }

    [Fact]
    public void SelectedItem_names_its_group_and_reports_the_removal()
    {
        var removed = false;
        var cut = Render<SelectedItem>(p => p
            .Add(c => c.Name, "Walking")
            .Add(c => c.OnRemove, EventCallback.Factory.Create(new object(), () => removed = true))
            .AddChildContent("<span class=\"inner\">value</span>"));

        Assert.Equal("Walking", cut.Find("[role=group]").GetAttribute("aria-label"));
        Assert.Equal("value", cut.Find(".inner").TextContent);
        Assert.Equal("Remove Walking", cut.Find("button").GetAttribute("aria-label"));

        cut.Find("button").Click();

        Assert.True(removed);
    }
}
