using Bunit;
using Microsoft.AspNetCore.Components;
using Neapnote.Core.Modules;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

public class FieldComponentTests : UiTestContext
{
    private static EventCallback<T> Capture<T>(Action<T> sink) => EventCallback.Factory.Create<T>(new object(), sink);

    [Fact]
    public void YesNoField_starts_not_recorded_and_keeps_no_as_no_until_reset()
    {
        bool? value = null;
        var calls = 0;
        var cut = Render<YesNoField>(p => p
            .Add(c => c.Label, "Enough")
            .Add(c => c.ValueChanged, Capture<bool?>(v => { value = v; calls++; })));
        var options = () => cut.FindAll("[role=radio]");

        Assert.All(options(), o => Assert.Equal("false", o.GetAttribute("aria-checked")));
        Assert.True(cut.Find("button.icon-button").HasAttribute("disabled"));

        options()[1].Click();
        Assert.False(value);
        Assert.Equal("true", options()[1].GetAttribute("aria-checked"));

        options()[1].Click();
        Assert.Equal(1, calls);
        Assert.False(value);

        options()[0].Click();
        Assert.True(value);

        cut.Find("button.icon-button").Click();
        Assert.Null(value);
        Assert.All(options(), o => Assert.Equal("false", o.GetAttribute("aria-checked")));
    }

    [Fact]
    public void ChoiceField_selects_one_option_and_resets()
    {
        string? value = null;
        var cut = Render<ChoiceField>(p => p
            .Add(c => c.Label, "Phase")
            .Add(c => c.Options, ModuleCatalog.CyclePhases)
            .Add(c => c.ValueChanged, Capture<string?>(v => value = v)));

        cut.FindAll("[role=radio]")[2].Click();
        Assert.Equal("ovulation", value);
        Assert.Single(cut.FindAll("[role=radio][aria-checked=true]"));

        cut.FindAll("[role=radio]")[0].Click();
        Assert.Equal("menstrual", value);

        cut.Find("button.icon-button").Click();
        Assert.Null(value);
    }

    [Fact]
    public void TimeField_parses_the_time_offers_now_only_when_asked_and_resets()
    {
        TimeOnly? value = null;
        var cut = Render<TimeField>(p => p
            .Add(c => c.Label, "Last meal")
            .Add(c => c.Now, new TimeOnly(9, 41))
            .Add(c => c.ValueChanged, Capture<TimeOnly?>(v => value = v)));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent == "Now");

        cut.Find("input").Change("18:05");
        Assert.Equal(new TimeOnly(18, 5), value);

        cut.Render(p => p.Add(c => c.ShowNow, true));
        cut.FindAll("button").Single(b => b.TextContent == "Now").Click();
        Assert.Equal(new TimeOnly(9, 41), value);

        cut.Find("button.icon-button").Click();
        Assert.Null(value);
    }

    [Fact]
    public void TimeField_shows_an_error_under_the_field()
    {
        var cut = Render<TimeField>(p => p.Add(c => c.Label, "Last meal").Add(c => c.Error, "Still ahead."));

        Assert.Equal("Still ahead.", cut.Find(".field-error").TextContent);
        Assert.Equal("true", cut.Find("input").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void TextField_limits_the_length_and_counts_near_the_limit()
    {
        string? value = null;
        var cut = Render<TextField>(p => p
            .Add(c => c.Label, "Note")
            .Add(c => c.MaxLength, 10)
            .Add(c => c.Multiline, true)
            .Add(c => c.ValueChanged, Capture<string?>(v => value = v)));
        Assert.Equal("10", cut.Find("textarea").GetAttribute("maxlength"));
        Assert.Empty(cut.FindAll(".text-field__count"));

        cut.Find("textarea").Input("12345678");

        Assert.Equal("12345678", value);
        cut.Render(p => p.Add(c => c.Value, value));
        Assert.Equal("8 / 10", cut.Find(".text-field__count").TextContent);
    }

    [Fact]
    public void TextField_treats_whitespace_as_not_recorded_and_reports_blur()
    {
        string? value = "x";
        var blurred = false;
        var cut = Render<TextField>(p => p
            .Add(c => c.Label, "Note")
            .Add(c => c.MaxLength, 100)
            .Add(c => c.ValueChanged, Capture<string?>(v => value = v))
            .Add(c => c.OnBlur, EventCallback.Factory.Create(new object(), () => blurred = true)));

        cut.Find("input").Input("   ");
        Assert.Null(value);

        cut.Find("input").Blur();
        Assert.True(blurred);
    }
}
