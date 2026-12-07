using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Platform;
using Neapnote.Ui.Layout;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Layout;

/// <summary>Haptic feedback reaches the host only while the setting is on, and the page learns about every change.</summary>
public class HapticsHostTests : UiTestContext
{
    private const string Module = "./_content/Neapnote.Ui/js/haptics.js";

    private readonly FakeHaptics _haptics = new();
    private readonly BunitJSModuleInterop _module;

    public HapticsHostTests()
    {
        Services.AddSingleton<IHapticsService>(_haptics);
        _module = JSInterop.SetupModule(Module);
        _module.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task The_page_starts_with_haptics_on_by_default()
    {
        await Settings.EnsureLoadedAsync();

        Render<HapticsHost>();

        var call = Assert.Single(_module.Invocations["start"]);
        Assert.Equal(true, call.Arguments[1]);
    }

    [Fact]
    public async Task Turning_the_setting_off_and_on_tells_the_page()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<HapticsHost>();

        await cut.InvokeAsync(() => Settings.UpdatePreferencesAsync(p => p with { HapticsEnabled = false }));
        await cut.InvokeAsync(() => Settings.UpdatePreferencesAsync(p => p with { HapticsEnabled = true }));

        cut.WaitForAssertion(() => Assert.Equal(
            [false, true], _module.Invocations["setEnabled"].Select(c => (bool)c.Arguments[1]!)));
    }

    [Fact]
    public async Task Feedback_reaches_the_host_while_the_setting_is_on()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<HapticsHost>();

        cut.Instance.Perform("tap");
        cut.Instance.Perform("tick");
        cut.Instance.Perform("confirm");

        Assert.Equal([HapticKind.Tap, HapticKind.Tick, HapticKind.Confirm], _haptics.Performed);
    }

    [Fact]
    public async Task No_feedback_reaches_the_host_while_the_setting_is_off()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { HapticsEnabled = false });
        var cut = Render<HapticsHost>();

        cut.Instance.Perform("tap");

        Assert.Empty(_haptics.Performed);
        Assert.Equal(false, Assert.Single(_module.Invocations["start"]).Arguments[1]);
    }

    [Theory]
    [InlineData("buzz")]
    [InlineData("7")]
    [InlineData("")]
    public async Task Unknown_kinds_are_ignored(string kind)
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<HapticsHost>();

        cut.Instance.Perform(kind);

        Assert.Empty(_haptics.Performed);
    }

    [Fact]
    public async Task The_switch_in_the_advanced_settings_stores_the_choice_and_confirms_turning_on()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<AdvancedSettingsPage>();

        cut.Find("#input-heading + .list-group input[role=switch]").Change(false);
        cut.WaitForAssertion(() => Assert.False(Settings.Current.Preferences.HapticsEnabled));
        Assert.Empty(_haptics.Performed);

        cut.Find("#input-heading + .list-group input[role=switch]").Change(true);
        cut.WaitForAssertion(() => Assert.True(Settings.Current.Preferences.HapticsEnabled));
        Assert.Equal([HapticKind.Tap], _haptics.Performed);
    }

    [Fact]
    public async Task Date_and_time_fields_are_marked_quiet()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<Neapnote.Ui.Components.TimeField>(p => p
            .Add(c => c.Label, "Time"));

        Assert.Equal("off", cut.Find(".time-field").GetAttribute("data-haptic"));
    }

    private sealed class FakeHaptics : IHapticsService
    {
        public List<HapticKind> Performed { get; } = [];

        public void Perform(HapticKind kind) => Performed.Add(kind);
    }
}
