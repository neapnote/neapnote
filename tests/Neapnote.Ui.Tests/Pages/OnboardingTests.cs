using Bunit;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

public class OnboardingTests : UiTestContext
{
    private IRenderedComponent<Onboarding> RenderOnboarding() => Render<Onboarding>();

    private static void Next(IRenderedComponent<Onboarding> cut) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() is "Next" or "Weiter").Click();

    // Looked up fresh each time: every change renders again and invalidates handlers found earlier.
    private static void SetModule(IRenderedComponent<Onboarding> cut, string name, bool enabled)
    {
        var rows = cut.FindAll(".module-list .toggle-row");
        rows.Single(r => r.TextContent.Contains(name)).QuerySelector("input")!.Change(enabled);
    }

    private static bool IsModuleChecked(IRenderedComponent<Onboarding> cut, string name) =>
        cut.FindAll(".module-list .toggle-row")
            .Single(r => r.TextContent.Contains(name)).QuerySelector("input")!.HasAttribute("checked");

    [Fact]
    public void Modules_step_lists_the_suggestion_first_in_order_with_badges_and_the_note()
    {
        var cut = RenderOnboarding();
        Next(cut);
        Next(cut);
        cut.Find("input[type=checkbox]").Change(true);
        Next(cut);

        var lists = cut.FindAll(".module-list");
        Assert.Equal(2, lists.Count);
        var suggested = lists[0].QuerySelectorAll(".module-row__text > span:first-child").Select(e => e.TextContent.Trim());
        Assert.Equal(["Well-being", "Sleep", "Exertion", "Crash"], suggested);
        Assert.Equal(4, lists[0].QuerySelectorAll(".badge").Length);
        Assert.Empty(lists[1].QuerySelectorAll(".badge"));
        Assert.DoesNotContain(lists[1].QuerySelectorAll(".module-row__text > span:first-child"), e => e.TextContent.Trim() is "Well-being" or "Crash");
        Assert.NotNull(cut.Find(".module-note"));
        Assert.True(IsModuleChecked(cut, "Exertion"));
        Assert.False(IsModuleChecked(cut, "Pain"));
    }

    [Fact]
    public void Welcome_step_shows_the_lead_and_four_points()
    {
        var cut = RenderOnboarding();
        Next(cut);

        Assert.NotNull(cut.Find(".onboarding__lead"));
        Assert.Equal(4, cut.FindAll(".feature").Count);
    }

    [Fact]
    public async Task Starts_dark_with_dark_marked_as_recommended()
    {
        await Settings.EnsureLoadedAsync();
        var cut = RenderOnboarding();

        var dark = cut.FindAll("[role=radio]").Single(r => r.TextContent.Contains("Dark"));

        Assert.Equal("true", dark.GetAttribute("aria-checked"));
        Assert.Contains("Recommended", dark.TextContent);
        Assert.Equal(ThemeChoice.Dark, Settings.Current.Preferences.Theme);
    }

    public static TheoryData<string, string> NoWarranty => new()
    {
        { "en", "Using it is voluntary and your own responsibility, without warranty." },
        { "de", "Die Nutzung ist freiwillig und erfolgt auf eigene Verantwortung, ohne Gewähr." },
        { "es", "Su uso es voluntario y bajo tu propia responsabilidad, sin garantía." },
        { "bs", "Korištenje je dobrovoljno i na vlastitu odgovornost, bez garancije." },
    };

    /// <summary>Where the consent is given, the disclaimer ends with the no-warranty sentence.</summary>
    [Theory]
    [MemberData(nameof(NoWarranty))]
    public async Task The_disclaimer_step_ends_with_the_no_warranty_sentence(string culture, string sentence)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = culture });
        var cut = RenderOnboarding();
        cut.FindAll(".button--primary").Last().Click();
        cut.FindAll(".button--primary").Last().Click();

        Assert.NotNull(cut.Find("input[type=checkbox]"));
        Assert.Contains(cut.FindAll("p"), p => p.TextContent.EndsWith(sentence, StringComparison.Ordinal));
    }

    [Fact]
    public void Next_is_blocked_until_the_disclaimer_is_accepted()
    {
        var cut = RenderOnboarding();
        Next(cut);
        Next(cut);

        var next = cut.FindAll("button").Single(b => b.TextContent.Trim() == "Next");
        Assert.True(next.HasAttribute("disabled"));

        cut.Find("input[type=checkbox]").Change(true);
        next = cut.FindAll("button").Single(b => b.TextContent.Trim() == "Next");
        Assert.False(next.HasAttribute("disabled"));
    }

    [Fact]
    public async Task Finishing_stores_consent_modules_and_the_flag_and_leaves_for_today()
    {
        var navigation = Services.GetRequiredService<BunitNavigationManager>();
        var cut = RenderOnboarding();
        Next(cut);
        Next(cut);
        cut.Find("input[type=checkbox]").Change(true);
        Next(cut);

        // Energy, Sleep, Strain and Crash are suggested; add Pain and drop Sleep and Strain.
        SetModule(cut, "Pain", true);
        SetModule(cut, "Sleep", false);
        SetModule(cut, "Exertion", false);
        Next(cut);
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Later").Click();

        await Settings.EnsureLoadedAsync();
        Assert.True(Settings.Current.Preferences.OnboardingCompleted);
        Assert.NotNull(Settings.Current.Preferences.DisclaimerAcceptedUtc);
        Assert.Equal(
            [ModuleId.Energy, ModuleId.Crash, ModuleId.Pain],
            Settings.Current.EnabledModules.Select(m => m.Module));
        Assert.EndsWith("/", navigation.Uri);
    }

    [Fact]
    public async Task Saved_settings_are_read_again_by_a_new_service_instance()
    {
        var cut = RenderOnboarding();
        Next(cut);
        Next(cut);
        cut.Find("input[type=checkbox]").Change(true);
        Next(cut);
        Next(cut);
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Later").Click();

        var reloaded = new AppSettingsService(Repository, new Neapnote.Core.Platform.SystemClock());
        await reloaded.EnsureLoadedAsync();

        Assert.True(reloaded.Current.Preferences.OnboardingCompleted);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 11)]
    public async Task The_first_run_can_end_with_a_tour(int option, int steps)
    {
        var cut = RenderOnboarding();
        Next(cut);
        Next(cut);
        cut.Find("input[type=checkbox]").Change(true);
        Next(cut);
        Next(cut);

        cut.FindAll(".tour-choice__option")[option].Click();

        await Settings.EnsureLoadedAsync();
        Assert.True(Settings.Current.Preferences.OnboardingCompleted);
        var tour = Services.GetRequiredService<Neapnote.Ui.Tour.TourState>();
        Assert.True(tour.IsRunning);
        Assert.Equal(steps, tour.StepCount);
    }

    [Fact]
    public async Task Later_starts_no_tour_and_a_repeat_does_not_ask()
    {
        var cut = RenderOnboarding();
        Next(cut);
        Next(cut);
        cut.Find("input[type=checkbox]").Change(true);
        Next(cut);
        Next(cut);
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Later").Click();
        await Settings.EnsureLoadedAsync();
        Assert.False(Services.GetRequiredService<Neapnote.Ui.Tour.TourState>().IsRunning);

        var repeat = RenderOnboarding();
        Next(repeat);
        Next(repeat);
        Next(repeat);
        Assert.Empty(repeat.FindAll(".tour-choice__option"));
        Assert.Contains(repeat.FindAll("button"), b => b.TextContent.Trim() == "Finish");
    }

    [Fact]
    
    public async Task Repeating_starts_from_the_stored_state_and_writes_nothing_until_finish()
    {
        await Settings.AcceptDisclaimerAsync();
        var consent = Settings.Current.Preferences.DisclaimerAcceptedUtc;
        await Settings.CompleteOnboardingAsync(Settings.Current.Modules
            .Select(m => m.Module == ModuleId.Note ? m with { Enabled = true } : m).ToList());
        var writes = Repository.Writes;

        var cut = RenderOnboarding();
        Next(cut);
        Next(cut);

        var consentBox = cut.Find("input[type=checkbox]");
        Assert.True(consentBox.HasAttribute("checked"));
        Assert.False(consentBox.HasAttribute("disabled"));

        Next(cut);
        Assert.True(IsModuleChecked(cut, "Note"));

        SetModule(cut, "Pain", true);
        Assert.Equal(writes, Repository.Writes);

        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Finish").Click();

        Assert.Equal(consent, Settings.Current.Preferences.DisclaimerAcceptedUtc);
        Assert.Contains(Settings.Current.Modules, m => m.Module == ModuleId.Pain && m.Enabled);
        Assert.Contains(Settings.Current.Modules, m => m.Module == ModuleId.Note && m.Enabled);
    }

    [Fact]
    public async Task Consent_can_be_withdrawn_and_given_again_when_viewing_the_introduction_again()
    {
        await Settings.AcceptDisclaimerAsync();
        await Settings.CompleteOnboardingAsync(Settings.Current.Modules);
        var cut = RenderOnboarding();
        Next(cut);
        Next(cut);

        cut.Find("input[type=checkbox]").Change(false);

        Assert.False(Settings.Current.Preferences.DisclaimerAccepted);
        Assert.True(cut.FindAll("button").Single(b => b.TextContent.Trim() == "Next").HasAttribute("disabled"));

        cut.Find("input[type=checkbox]").Change(true);

        Assert.True(Settings.Current.Preferences.DisclaimerAccepted);
    }

    [Fact]
    public void Switching_the_language_rerenders_the_open_step_without_losing_it()
    {
        var cut = RenderOnboarding();

        cut.FindAll("[role=radio]").Single(r => r.TextContent.Contains("Deutsch")).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Schritt 1 von 5", cut.Markup);
            Assert.Contains("Sprache und Darstellung", cut.Markup);
        });
        Assert.Equal("de", Settings.Current.Preferences.Culture);
    }
}
