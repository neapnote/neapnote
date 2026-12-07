using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Platform;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

public class TimeInputTests : UiTestContext
{
    private sealed class FakePicker(TimeOnly? answer) : ITimePickerService
    {
        public TimeOnly? Initial { get; private set; }

        public bool IsAvailable => true;

        public Task<TimeOnly?> PickAsync(TimeOnly initial)
        {
            Initial = initial;
            return Task.FromResult(answer);
        }
    }

    [Fact]
    public void Without_a_clock_dialog_it_is_a_plain_time_input()
    {
        var cut = Render<TimeInput>(p => p.Add(c => c.Value, new TimeOnly(8, 5)));

        Assert.Equal("08:05", cut.Find("input[type=time]").GetAttribute("value"));
    }

    [Fact]
    public void The_clock_dialog_starts_at_the_value_and_reports_the_chosen_time()
    {
        var picker = new FakePicker(new TimeOnly(9, 30));
        Services.AddSingleton<ITimePickerService>(picker);
        TimeOnly? reported = null;
        var cut = Render<TimeInput>(p => p
            .Add(c => c.Value, new TimeOnly(8, 5))
            .Add(c => c.ValueChanged, (TimeOnly? v) => reported = v));
        Assert.Empty(cut.FindAll("input"));
        Assert.Equal("08:05", cut.Find("button").TextContent);

        cut.Find("button").Click();

        Assert.Equal(new TimeOnly(8, 5), picker.Initial);
        Assert.Equal(new TimeOnly(9, 30), reported);
    }

    [Fact]
    public void Cancelling_the_clock_dialog_changes_nothing()
    {
        Services.AddSingleton<ITimePickerService>(new FakePicker(null));
        var reports = 0;
        var cut = Render<TimeInput>(p => p
            .Add(c => c.Value, new TimeOnly(8, 5))
            .Add(c => c.ValueChanged, (TimeOnly? _) => reports++));

        cut.Find("button").Click();

        Assert.Equal(0, reports);
    }
}
