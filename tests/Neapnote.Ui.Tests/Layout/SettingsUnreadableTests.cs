using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Ui.Layout;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Layout;

/// <summary>Settings that cannot be decrypted stop the app with a notice and are never overwritten.</summary>
public class SettingsUnreadableTests : UiTestContext
{
    private IRenderedComponent<ShellLayout> RenderShell() =>
        Render<ShellLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<p id=\"body\">content</p>"))));

    // Stored through a second service, so that the one under test still has to load them.
    private async Task StoreCompletedOnboardingAsync()
    {
        var earlier = new AppSettingsService(Repository, Clock);
        await earlier.AcceptDisclaimerAsync();
        await earlier.CompleteOnboardingAsync(earlier.Current.Modules);
    }

    private void BreakReads() => Repository.FailReadsWith = RecordUnreadableException.ForSetting("CryptographicException");

    [Fact]
    public async Task The_shell_shows_only_the_notice_and_writes_nothing()
    {
        await StoreCompletedOnboardingAsync();
        var writes = Repository.Writes;
        BreakReads();

        var cut = RenderShell();

        Assert.NotEmpty(cut.FindAll(".settings-unreadable"));
        Assert.Empty(cut.FindAll("#body"));
        Assert.Empty(cut.FindAll("nav"));
        Assert.Empty(cut.FindAll(".consent-gate"));
        Assert.Equal(writes, Repository.Writes);
        Assert.DoesNotContain("onboarding", Services.GetRequiredService<BunitNavigationManager>().Uri);
    }

    [Fact]
    public async Task Retrying_in_the_shell_brings_the_app_back_with_the_stored_settings()
    {
        await StoreCompletedOnboardingAsync();
        BreakReads();
        var cut = RenderShell();

        cut.Find(".settings-unreadable button").Click();
        Assert.NotEmpty(cut.FindAll(".settings-unreadable"));

        Repository.FailReadsWith = null;
        cut.Find(".settings-unreadable button").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#body")));
        Assert.Empty(cut.FindAll(".settings-unreadable"));
        Assert.True(Settings.Current.Preferences.DisclaimerAccepted);
    }

    [Fact]
    public async Task The_onboarding_shows_only_the_notice_and_can_retry()
    {
        await StoreCompletedOnboardingAsync();
        var writes = Repository.Writes;
        BreakReads();

        var cut = Render<Onboarding>();

        Assert.NotEmpty(cut.FindAll(".settings-unreadable"));
        Assert.Empty(cut.FindAll(".onboarding"));
        Assert.Equal(writes, Repository.Writes);

        Repository.FailReadsWith = null;
        cut.Find(".settings-unreadable button").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".onboarding")));
    }

    [Fact]
    public void Only_the_error_type_is_logged()
    {
        const string sentinel = "SENTINEL-SETTINGS-5c1f";
        var logs = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(logs);
        Repository.FailReadsWith = new InvalidDataException(sentinel);

        RenderShell();

        var entry = Assert.Single(logs.Entries, l => l.Message.Contains("Loading the settings failed"));
        Assert.Contains(nameof(InvalidDataException), entry.Message);
        Assert.All(logs.Entries, l =>
        {
            Assert.Null(l.Exception);
            Assert.DoesNotContain(sentinel, string.Join(' ', l.Values.Append(l.Message)));
        });
    }

    [Fact]
    public async Task Moving_the_unreadable_value_aside_needs_two_steps_and_then_brings_the_app_back()
    {
        await StoreCompletedOnboardingAsync();
        BreakReads();
        var cut = RenderShell();
        Recovery_Fixes(() => Repository.FailReadsWith = null);

        cut.FindAll(".settings-unreadable button")[1].Click(); // use defaults…
        Assert.Contains("defaults", cut.Find("h1").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, Recovery.SetAsideCalls);
        cut.FindAll(".settings-unreadable button")[1].Click(); // continue
        Assert.Contains("Really", cut.Find("h1").TextContent);
        Assert.Equal(0, Recovery.SetAsideCalls);

        cut.FindAll(".settings-unreadable button")[1].Click(); // confirm

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#body")));
        Assert.Equal(1, Recovery.SetAsideCalls);
    }

    [Fact]
    public async Task Cancelling_at_any_step_changes_nothing()
    {
        await StoreCompletedOnboardingAsync();
        BreakReads();
        var cut = RenderShell();

        cut.FindAll(".settings-unreadable button")[1].Click();
        cut.FindAll(".settings-unreadable button")[0].Click(); // back
        cut.FindAll(".settings-unreadable button")[1].Click();
        cut.FindAll(".settings-unreadable button")[1].Click();
        cut.FindAll(".settings-unreadable button")[0].Click(); // cancel

        Assert.Equal(0, Recovery.SetAsideCalls);
        Assert.Contains("could not", cut.Find("p").TextContent);
        Assert.Empty(cut.FindAll("#body"));
    }

    [Fact]
    public async Task A_failed_move_says_so_and_keeps_the_notice()
    {
        await StoreCompletedOnboardingAsync();
        BreakReads();
        Recovery.FailWith = new InvalidOperationException("SENTINEL-DETAIL");
        var cut = RenderShell();
        cut.FindAll(".settings-unreadable button")[1].Click();
        cut.FindAll(".settings-unreadable button")[1].Click();

        cut.FindAll(".settings-unreadable button")[1].Click();

        Assert.Contains("did not work", cut.Markup);
        Assert.DoesNotContain("SENTINEL-DETAIL", cut.Markup);
        Assert.Empty(cut.FindAll("#body"));
    }

    [Fact]
    public async Task The_onboarding_offers_the_same_way_out()
    {
        await StoreCompletedOnboardingAsync();
        BreakReads();
        var cut = Render<Onboarding>();
        Recovery_Fixes(() => Repository.FailReadsWith = null);

        cut.FindAll(".settings-unreadable button")[1].Click();
        cut.FindAll(".settings-unreadable button")[1].Click();
        cut.FindAll(".settings-unreadable button")[1].Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".onboarding")));
        Assert.Equal(1, Recovery.SetAsideCalls);
    }

    private void Recovery_Fixes(Action fix) => Recovery.OnSetAside = fix;
}
