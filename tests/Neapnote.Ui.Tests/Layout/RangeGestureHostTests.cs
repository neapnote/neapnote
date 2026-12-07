using Bunit;
using Neapnote.Ui.Layout;

namespace Neapnote.Ui.Tests.Layout;

/// <summary>The slider gestures (rangegesture.js) start once with the layout.</summary>
public class RangeGestureHostTests : UiTestContext
{
    [Fact]
    public void The_layout_starts_the_slider_gestures_once()
    {
        var module = JSInterop.SetupModule("./_content/Neapnote.Ui/js/rangegesture.js");
        module.SetupVoid("start").SetVoidResult();

        var cut = Render<RangeGestureHost>();
        cut.Render();

        Assert.Single(module.Invocations["start"]);
        Assert.Empty(cut.Markup.Trim());
    }
}
