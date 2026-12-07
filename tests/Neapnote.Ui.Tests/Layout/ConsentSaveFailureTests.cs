using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Settings;
using Neapnote.Ui.Layout;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Layout;

/// <summary>A consent that could not be saved leaves the previous state in place and says so.</summary>
public class ConsentSaveFailureTests : UiTestContext
{
    private const string Sentinel = "SENTINEL-CONSENT-91ab";

    private void BreakWrites() => Repository.FailWritesWith = new IOException(Sentinel);

    private IRenderedComponent<Onboarding> RenderDisclaimerStep()
    {
        var cut = Render<Onboarding>();
        Next(cut).Click();
        Next(cut).Click();
        return cut;
    }

    private static AngleSharp.Dom.IElement Next(IRenderedComponent<Onboarding> cut) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Next");

    [Fact]
    public void A_failed_acceptance_leaves_the_box_empty_and_next_blocked()
    {
        var cut = RenderDisclaimerStep();
        BreakWrites();

        cut.Find("input[type=checkbox]").Change(true);

        Assert.False(Settings.Current.Preferences.DisclaimerAccepted);
        Assert.False(cut.Find("input[type=checkbox]").HasAttribute("checked"));
        Assert.True(Next(cut).HasAttribute("disabled"));
        Assert.NotEmpty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task A_failed_withdrawal_keeps_the_consent_and_its_time()
    {
        await Settings.AcceptDisclaimerAsync();
        await Settings.CompleteOnboardingAsync(Settings.Current.Modules);
        var consent = Settings.Current.Preferences.DisclaimerAcceptedUtc;
        var cut = RenderDisclaimerStep();
        BreakWrites();

        cut.Find("input[type=checkbox]").Change(false);

        Assert.Equal(consent, Settings.Current.Preferences.DisclaimerAcceptedUtc);
        Assert.True(cut.Find("input[type=checkbox]").HasAttribute("checked"));
        Assert.False(Next(cut).HasAttribute("disabled"));
        Assert.NotEmpty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void After_a_failure_the_next_attempt_stores_the_consent_and_clears_the_message()
    {
        var cut = RenderDisclaimerStep();
        BreakWrites();
        cut.Find("input[type=checkbox]").Change(true);

        Repository.FailWritesWith = null;
        cut.Find("input[type=checkbox]").Change(true);

        Assert.True(Settings.Current.Preferences.DisclaimerAccepted);
        Assert.True(cut.Find("input[type=checkbox]").HasAttribute("checked"));
        Assert.False(Next(cut).HasAttribute("disabled"));
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task A_failed_agreement_in_the_notice_keeps_the_app_locked_until_it_works()
    {
        await Settings.AcceptDisclaimerAsync();
        await Settings.CompleteOnboardingAsync(Settings.Current.Modules);
        await Settings.WithdrawDisclaimerAsync();
        var cut = Render<ShellLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<p id=\"body\">content</p>"))));
        BreakWrites();

        cut.Find(".consent-gate button").Click();

        Assert.Empty(cut.FindAll("#body"));
        Assert.NotEmpty(cut.FindAll(".consent-gate [role=alert]"));

        Repository.FailWritesWith = null;
        cut.Find(".consent-gate button").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#body")));
    }

    [Fact]
    public void Only_the_error_type_is_logged()
    {
        var logs = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(logs);
        var cut = RenderDisclaimerStep();
        BreakWrites();

        cut.Find("input[type=checkbox]").Change(true);

        var entry = Assert.Single(logs.Entries, l => l.Message.Contains("Saving the consent failed"));
        Assert.Contains(nameof(IOException), entry.Message);
        Assert.All(logs.Entries, l =>
        {
            Assert.Null(l.Exception);
            Assert.DoesNotContain(Sentinel, string.Join(' ', l.Values.Append(l.Message)));
        });
    }
}
