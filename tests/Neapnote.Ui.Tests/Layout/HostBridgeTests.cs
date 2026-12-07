using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Platform;
using Neapnote.Ui.Layout;

namespace Neapnote.Ui.Tests.Layout;

/// <summary>The window insets and the theme reach the stylesheet and the system bars.</summary>
public class HostBridgeTests : UiTestContext
{
    private const string Module = "./_content/Neapnote.Ui/js/host.js";

    private readonly FakeInsets _insets = new();
    private readonly FakeBars _bars = new();
    private readonly BunitJSModuleInterop _module;

    public HostBridgeTests()
    {
        Services.AddSingleton<ISystemInsets>(_insets);
        Services.AddSingleton<ISystemBarsService>(_bars);
        _module = JSInterop.SetupModule(Module);
        _module.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void The_current_insets_are_applied_when_the_bridge_starts()
    {
        _insets.Current = new SystemInsets(48, 0, 24, 0);

        Render<HostBridge>();

        var call = Assert.Single(_module.Invocations["setInsets"]);
        Assert.Equal([48.0, 0.0, 24.0, 0.0], call.Arguments.Cast<double>().ToArray());
    }

    [Fact]
    public void A_change_of_the_insets_is_applied_again()
    {
        Render<HostBridge>();

        _insets.Current = new SystemInsets(0, 0, 0, 0);
        _insets.Raise();
        _insets.Current = new SystemInsets(30, 0, 12, 0);
        _insets.Raise();

        Assert.Equal(3, _module.Invocations["setInsets"].Count);
        Assert.Equal(30.0, _module.Invocations["setInsets"].Last().Arguments[0]);
    }

    [Fact]
    public void The_scheme_report_of_the_page_reaches_the_system_bars()
    {
        var cut = Render<HostBridge>();

        cut.Instance.OnSchemeChanged(true);
        cut.Instance.OnSchemeChanged(false);

        Assert.Equal([true, false], _bars.Reports);
        Assert.Single(_module.Invocations["watchScheme"]);
    }

    [Fact]
    public async Task After_disposal_the_bridge_ignores_further_changes()
    {
        Render<HostBridge>();
        await DisposeComponentsAsync();
        var before = _module.Invocations["setInsets"].Count;

        _insets.Raise();

        Assert.Equal(before, _module.Invocations["setInsets"].Count);
    }

    private sealed class FakeInsets : ISystemInsets
    {
        public SystemInsets Current { get; set; } = SystemInsets.None;

        public event Action? Changed;

        public void Raise() => Changed?.Invoke();
    }

    private sealed class FakeBars : ISystemBarsService
    {
        public List<bool> Reports { get; } = [];

        public void SetDarkAppearance(bool isDark) => Reports.Add(isDark);
    }
}
