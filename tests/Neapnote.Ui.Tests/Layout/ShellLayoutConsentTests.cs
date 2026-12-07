using System.Reflection;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Settings;
using Neapnote.Ui.Layout;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Layout;

public class ShellLayoutConsentTests : UiTestContext
{
    private IRenderedComponent<ShellLayout> RenderShell() =>
        Render<ShellLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<p id=\"body\">content</p>"))));

    [Fact]
    public async Task Without_consent_the_app_is_replaced_by_a_calm_notice()
    {
        await Settings.AcceptDisclaimerAsync();
        await Settings.CompleteOnboardingAsync(Settings.Current.Modules);
        await Settings.WithdrawDisclaimerAsync();

        var cut = RenderShell();

        Assert.Empty(cut.FindAll("#body"));
        Assert.Empty(cut.FindAll("nav"));
        Assert.Contains("Consent needed", cut.Markup);
        Assert.Contains("not a medical device", cut.Find(".consent-gate").TextContent);
    }

    public static TheoryData<string, string> NoWarranty => new()
    {
        { "en", "Using it is voluntary and your own responsibility, without warranty." },
        { "de", "Die Nutzung ist freiwillig und erfolgt auf eigene Verantwortung, ohne Gewähr." },
        { "es", "Su uso es voluntario y bajo tu propia responsabilidad, sin garantía." },
        { "bs", "Korištenje je dobrovoljno i na vlastitu odgovornost, bez garancije." },
    };

    [Theory]
    [MemberData(nameof(NoWarranty))]
    public async Task The_notice_ends_its_disclaimer_with_the_no_warranty_sentence(string culture, string sentence)
    {
        await Settings.AcceptDisclaimerAsync();
        await Settings.CompleteOnboardingAsync(Settings.Current.Modules);
        await Settings.WithdrawDisclaimerAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = culture });

        var cut = RenderShell();

        Assert.Contains(cut.FindAll(".consent-gate p"), p => p.TextContent.EndsWith(sentence, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Agreeing_in_the_notice_brings_the_app_back()
    {
        await Settings.AcceptDisclaimerAsync();
        await Settings.CompleteOnboardingAsync(Settings.Current.Modules);
        await Settings.WithdrawDisclaimerAsync();
        var cut = RenderShell();

        cut.Find(".consent-gate button").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#body")));
        Assert.True(Settings.Current.Preferences.DisclaimerAccepted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Before_the_onboarding_is_completed_the_shell_sends_to_it_and_shows_nothing(bool accepted)
    {
        if (accepted)
        {
            await Settings.AcceptDisclaimerAsync();
        }

        var cut = RenderShell();

        Assert.Empty(cut.FindAll("#body"));
        Assert.Empty(cut.FindAll("nav"));
        Assert.EndsWith("/onboarding", Services.GetRequiredService<BunitNavigationManager>().Uri);
    }

    // The gate lives in ShellLayout, so a page with its own layout would be reachable without consent. The restore
    // page is the deliberate exception: it is offered on the first onboarding page, shows only counts
    // and dates of the person's own file, and never takes the consent from it; Today then asks through the gate.
    // The privacy page shows no data of the person, and Health Connect may open it before the consent is given.
    [Fact]
    public void Only_the_onboarding_the_restore_and_the_privacy_page_leave_the_shell_layout()
    {
        var pagesWithOwnLayout = typeof(Onboarding).Assembly.GetTypes()
            .Where(t => t.GetCustomAttributes<RouteAttribute>().Any() && t.GetCustomAttribute<LayoutAttribute>() is not null);

        Assert.Equal([typeof(Onboarding), typeof(PrivacyPage), typeof(RestorePage)], pagesWithOwnLayout.OrderBy(t => t.Name));
    }

    [Fact]
    public async Task With_consent_the_app_is_shown()
    {
        await Settings.AcceptDisclaimerAsync();
        await Settings.CompleteOnboardingAsync(Settings.Current.Modules);

        var cut = RenderShell();

        Assert.NotEmpty(cut.FindAll("#body"));
        Assert.Empty(cut.FindAll(".consent-gate"));
    }
}
