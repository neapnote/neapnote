using Bunit;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests;

public class RenderedEventsTests : UiTestContext
{
    [Fact]
    public async Task An_event_on_a_busy_renderer_has_run_when_the_call_returns()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == ModuleId.Hydration, DetailLevel = DetailLevel.Standard })
            .ToList());
        var cut = Render<Home>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section.card")));
        var slider = cut.Find("input[type=range]");

        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var busy = Task.Run(() => cut.InvokeAsync(() =>
        {
            entered.Set();
            release.Wait();
        }));
        entered.Wait();
        var releasing = Task.Delay(50).ContinueWith(_ => release.Set(), TaskScheduler.Default);

        slider.Input(1250);

        Assert.Equal("1.25 l", cut.Find("output").TextContent);
        await Task.WhenAll(busy, releasing);
    }
}
