using Bunit;
using Microsoft.AspNetCore.Components;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

/// <summary>The passphrase input with its clear button.</summary>
public class PassphraseFieldTests : UiTestContext
{
    [Fact]
    public void The_clear_button_shows_only_while_there_is_text()
    {
        var cut = Render<PassphraseField>(p => p.Add(c => c.Id, "pass").Add(c => c.Value, ""));
        Assert.Empty(cut.FindAll(".passphrase-field__clear"));

        cut.Render(p => p.Add(c => c.Value, "abc"));

        var clear = cut.Find(".passphrase-field__clear");
        Assert.Equal("Clear passphrase", clear.GetAttribute("aria-label"));
        Assert.Equal("pass", clear.GetAttribute("aria-controls"));
    }

    [Fact]
    public void Clearing_empties_the_value_and_keeps_the_focus_in_the_field()
    {
        string? value = null;
        var cut = Render<PassphraseField>(p => p
            .Add(c => c.Id, "pass")
            .Add(c => c.Value, "secret words")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string>(new object(), v => value = v)));

        cut.Find(".passphrase-field__clear").Click();

        Assert.Equal("", value);
        JSInterop.VerifyFocusAsyncInvoke();
    }

    [Fact]
    public void Enter_is_reported_only_with_text()
    {
        var entered = 0;
        var onEnter = EventCallback.Factory.Create(new object(), () => entered++);
        var cut = Render<PassphraseField>(p => p.Add(c => c.Id, "pass").Add(c => c.Value, "").Add(c => c.OnEnter, onEnter));

        cut.Find("#pass").KeyDown("Enter");
        Assert.Equal(0, entered);

        cut.Render(p => p.Add(c => c.Value, "abc"));
        cut.Find("#pass").KeyDown("Enter");
        Assert.Equal(1, entered);
    }
}
