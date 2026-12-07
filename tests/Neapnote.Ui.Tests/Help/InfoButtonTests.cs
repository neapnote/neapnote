using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Ui.Components;
using Neapnote.Ui.Help;
using Neapnote.Ui.Layout;

namespace Neapnote.Ui.Tests.Help;

public class InfoButtonTests : UiTestContext
{
    [Fact]
    public async Task Tapping_the_info_button_opens_the_explanation_without_dismissing_the_long_press_tip()
    {
        await Settings.EnsureLoadedAsync();
        var host = Render<HelpHost>();
        var button = Render<InfoButton>(p => p.Add(b => b.Target, "BackupHelp_Passphrase"));

        Assert.Equal("Explanation", button.Find("button").GetAttribute("aria-label"));
        button.Find("button").Click();

        host.WaitForAssertion(() => Assert.Contains("key to your backup", host.Markup));
        Assert.Equal("Passphrase", host.Find("h2").TextContent);
        Assert.False(Settings.Current.Preferences.HelpTipDismissed);
    }

    [Fact]
    public async Task An_unknown_key_opens_nothing()
    {
        await Settings.EnsureLoadedAsync();
        var host = Render<HelpHost>();

        await Services.GetRequiredService<HelpSheet>().ShowAsync("NoSuchHelp_Key");

        Assert.Empty(host.FindAll("h2"));
    }
}
