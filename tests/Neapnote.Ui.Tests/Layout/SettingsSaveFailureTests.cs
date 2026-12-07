using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Ui.Components;
using Neapnote.Ui.Pages;
using Neapnote.Ui.Tests.Reminders;
using Neapnote.Ui.Tour;

namespace Neapnote.Ui.Tests.Layout;

/// <summary>
/// A setting that cannot be saved never ends in the error bar: the stored value stays and is shown again. Only where
/// nothing else would happen, a line says so.
/// </summary>
public class SettingsSaveFailureTests : UiTestContext
{
    private void BreakWrites() => Repository.FailWritesWith = new IOException();

    [Fact]
    public async Task A_failed_finish_of_the_onboarding_stays_on_the_step_says_so_and_starts_no_tour()
    {
        var navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("onboarding");
        var cut = Render<Onboarding>();
        void Next() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Next").Click();
        Next();
        Next();
        cut.Find("input[type=checkbox]").Change(true);
        Next();
        Next();
        BreakWrites();

        cut.FindAll(".tour-choice__option")[0].Click();

        Assert.False(Settings.Current.Preferences.OnboardingCompleted);
        Assert.False(Services.GetRequiredService<TourState>().IsRunning);
        Assert.EndsWith("/onboarding", navigation.Uri, StringComparison.Ordinal);
        Assert.Contains("could not be saved", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);

        Repository.FailWritesWith = null;
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Later").Click();

        Assert.True(Settings.Current.Preferences.OnboardingCompleted);
        Assert.Empty(cut.FindAll("[role=alert]"));
        Assert.EndsWith("/", navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tag_that_cannot_be_saved_keeps_the_dialog_open_with_a_message()
    {
        var closed = 0;
        var cut = Render<TagDialog>(p => p
            .Add(d => d.Title, "New")
            .Add(d => d.SaveLabel, "Save")
            .Add(d => d.Submit, (_, _) => Task.FromException<CustomTagVerdict>(new IOException()))
            .Add(d => d.OnClosed, EventCallback.Factory.Create(this, () => closed++)));
        cut.Find("input[type=text]").Input("Walk");

        cut.Find("form").Submit();

        Assert.Equal(0, closed);
        Assert.Contains("Could not save.", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("Walk", cut.Find("input[type=text]").GetAttribute("value"));
    }

    [Fact]
    public async Task Haptics_that_cannot_be_saved_stay_as_they_were()
    {
        await Settings.EnsureLoadedAsync();
        var before = Settings.Current.Preferences.HapticsEnabled;
        var cut = Render<AdvancedSettingsPage>();
        BreakWrites();

        cut.FindAll("input[role=switch]").Single(i => i.ParentElement!.TextContent.Contains("Haptic feedback", StringComparison.Ordinal))
            .Change(!before);

        Assert.Equal(before, Settings.Current.Preferences.HapticsEnabled);
    }

    [Fact]
    public async Task A_theme_or_large_text_that_cannot_be_saved_stays_as_it_was()
    {
        await Settings.EnsureLoadedAsync();
        var theme = Settings.Current.Preferences.Theme;
        var other = theme == ThemeChoice.Light ? "Dark" : "Light";
        var cut = Render<AppearanceSettings>();
        BreakWrites();

        cut.FindAll("button[role=radio]").Single(b => b.TextContent.Trim() == other).Click();
        cut.Find("input[role=switch]").Change(true);

        Assert.Equal(theme, Settings.Current.Preferences.Theme);
        Assert.False(Settings.Current.Preferences.LargeText);
        Assert.Equal("false", cut.FindAll("button[role=radio]").Single(b => b.TextContent.Trim() == other).GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task A_module_switch_that_cannot_be_saved_stays_as_it_was()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<ModulesSettingsPage>();
        BreakWrites();

        cut.FindAll(".module-list li").Single(r => r.TextContent.Contains("Pain", StringComparison.Ordinal))
            .QuerySelector("input[role=switch]")!.Change(true);

        Assert.DoesNotContain(ModuleId.Pain, Settings.Current.EnabledModules.Select(m => m.Module));
    }

    [Fact]
    public async Task A_reminder_that_cannot_be_switched_off_stays_on()
    {
        Services.AddSingleton<INotificationService>(new FakeNotifications { Granted = true });
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { ReminderEnabled = true });
        var cut = Render<ReminderSettings>();
        BreakWrites();

        cut.Find("input[role=switch]").Change(false);

        Assert.True(Settings.Current.Preferences.ReminderEnabled);
        Assert.True(cut.Find("input[role=switch]").HasAttribute("checked"));
    }
}
