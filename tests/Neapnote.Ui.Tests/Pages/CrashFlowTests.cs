using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Crash;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>The crash flow in the Ui. "Now" is 2026-10-28 09:00 UTC, the zone is UTC.</summary>
public class CrashFlowTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private CrashState State => Services.GetRequiredService<CrashState>();

    private CrashService Crashes => Services.GetRequiredService<CrashService>();

    private static DateTimeOffset Utc(int day, int hour, int minute = 0) => new(2026, 10, day, hour, minute, 0, TimeSpan.Zero);

    private async Task EnableAsync(params ModuleId[] enabled)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = enabled.Contains(m.Module) })
            .ToList());
    }

    private async Task<Entry> SeedAsync(DateTimeOffset start, DateTimeOffset? end = null, int? severity = null)
    {
        var result = await Crashes.SaveAsync(null, new CrashPayload { StartUtc = start, EndUtc = end, Severity = severity });
        Assert.Equal(CrashResult.Saved, result.Result);
        await State.RefreshAsync();
        return result.Entry!;
    }

    private IRenderedComponent<CrashBanner> RenderBanner() => Render<CrashBanner>();

    private IRenderedComponent<CrashEditorHost> RenderEditorHost() => Render<CrashEditorHost>();

    private IRenderedComponent<Home> RenderHome(string? day = null)
    {
        if (day is not null)
        {
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/?day={day}");
        }

        var cut = Render<Home>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".crash-start, .crash-add, .crash-list")), Timeout);
        return cut;
    }

    private CrashPayload Stored(Guid id) => CrashService.PayloadOf(EntryRepository.Entries[id]);

    [Fact]
    public async Task The_banner_is_absent_without_a_running_crash()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(27, 8), Utc(27, 10));

        Assert.Empty(RenderBanner().FindAll(".crash-banner"));
    }

    [Fact]
    public async Task The_banner_shows_the_running_crash_and_ends_it_with_one_tap()
    {
        await EnableAsync(ModuleId.Crash);
        var crash = await SeedAsync(Utc(28, 8, 10));
        var cut = RenderBanner();
        Assert.Contains("Crash running since", cut.Find(".crash-banner__text").TextContent);

        // It stays on top while the page scrolls; the tour keeps its targets below it.
        Assert.True(cut.Find(".crash-banner").HasAttribute("data-tour-cover"));

        cut.Find(".crash-banner button.button--primary").Click();

        cut.WaitForAssertion(() => Assert.Equal(Utc(28, 9), Stored(crash.Id).EndUtc), Timeout);
        cut.WaitForAssertion(() => Assert.Contains("How severe was it?", cut.Markup), Timeout);
        Assert.True(cut.Find(".crash-banner--ended").HasAttribute("data-tour-cover"));
        Assert.Null(State.Running);
    }

    [Fact]
    public async Task A_failed_end_shows_its_message_in_the_language_chosen_afterwards()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(28, 8, 10));
        var cut = RenderBanner();
        EntryRepository.FailWith = new InvalidOperationException("disk full");

        cut.Find(".crash-banner button.button--primary").Click();
        cut.WaitForAssertion(() => Assert.Equal("Saving did not work. Please try again.", cut.Find("[role=alert]").TextContent), Timeout);

        await cut.InvokeAsync(() => Settings.UpdatePreferencesAsync(p => p with { Culture = "de" }));

        cut.WaitForAssertion(
            () => Assert.Equal("Das Speichern hat nicht geklappt. Bitte versuche es erneut.", cut.Find("[role=alert]").TextContent),
            Timeout);
    }

    [Fact]
    public async Task After_ending_the_severity_can_be_set_with_one_tap_and_the_question_goes_on_navigation()
    {
        await EnableAsync(ModuleId.Crash);
        var crash = await SeedAsync(Utc(28, 8, 10));
        var cut = RenderBanner();
        cut.Find(".crash-banner button.button--primary").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=radio]")), Timeout);

        cut.FindAll("[role=radio]")[2].Click();

        cut.WaitForAssertion(() => Assert.Equal(Intensity.Severe, Stored(crash.Id).Severity), Timeout);
        State.DismissPrompt();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".crash-banner")), Timeout);
    }

    [Fact]
    public async Task The_banner_counts_days_and_asks_whether_the_crash_still_runs_from_seven_days()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(22, 8));
        var sixDays = RenderBanner();
        Assert.Contains("for 6 days", sixDays.Find(".crash-banner__text").TextContent);
        Assert.Empty(sixDays.FindAll(".crash-banner__hint"));

        Clock.UtcNow = Utc(29, 9);
        await State.RefreshAsync();

        var cut = RenderBanner();
        Assert.Contains("for 7 days", cut.Find(".crash-banner__text").TextContent);
        Assert.Contains("Is it still going?", cut.Find(".crash-banner__hint").TextContent);
    }

    [Fact]
    public async Task The_banner_is_hidden_while_the_module_is_off_and_the_settings_offer_to_end_the_crash()
    {
        await EnableAsync(ModuleId.Energy);
        var crash = await SeedAsync(Utc(28, 8));

        Assert.Empty(RenderBanner().FindAll(".crash-banner"));

        var settings = Render<ModulesSettingsPage>();
        Assert.Contains("A crash is still running. It stays saved.", settings.Markup);
        Assert.Null(Stored(crash.Id).EndUtc);

        settings.FindAll("button").Single(b => b.TextContent == "End now").Click();

        settings.WaitForAssertion(() => Assert.Equal(Utc(28, 9), Stored(crash.Id).EndUtc), Timeout);
        settings.WaitForAssertion(() => Assert.DoesNotContain("A crash is still running", settings.Markup), Timeout);
    }

    [Fact]
    public async Task A_running_crash_stays_while_the_module_is_off_and_shows_again_when_it_is_on()
    {
        await EnableAsync(ModuleId.Crash);
        var crash = await SeedAsync(Utc(28, 8));

        // Switching the module off writes settings, not entries: the shared load of the crashes stays.
        await EnableAsync(ModuleId.Energy);
        await State.RefreshAsync();
        Assert.Equal(crash.Id, State.Running?.Id);
        Assert.Contains("A crash is still running. It stays saved.", Render<ModulesSettingsPage>().Markup);

        await EnableAsync(ModuleId.Crash);
        var banner = RenderBanner();
        banner.WaitForAssertion(() => Assert.NotEmpty(banner.FindAll(".crash-banner")), Timeout);
        Assert.Null(Stored(crash.Id).EndUtc);
    }

    [Fact]
    public async Task The_card_starts_a_crash_with_one_tap_and_keeps_one_when_started_twice()
    {
        await EnableAsync(ModuleId.Crash);
        var cut = RenderHome();

        cut.Find(".crash-start").Click();

        cut.WaitForAssertion(() => Assert.Single(EntryRepository.Entries), Timeout);
        var payload = CrashService.PayloadOf(EntryRepository.Entries.Values.Single());
        Assert.Equal((Utc(28, 9), null), (payload.StartUtc, payload.EndUtc));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".crash-start")), Timeout);

        await State.StartAsync();
        Assert.Single(EntryRepository.Entries);
    }

    [Fact]
    public async Task Two_simultaneous_starts_store_one_crash()
    {
        await EnableAsync(ModuleId.Crash);

        await Task.WhenAll(State.StartAsync(), State.StartAsync());

        Assert.Single(EntryRepository.Entries);
    }

    [Fact]
    public async Task A_past_day_offers_to_add_a_crash_beginning_at_noon_and_stores_it_only_with_Add()
    {
        await EnableAsync(ModuleId.Crash);
        var cut = RenderHome("2026-10-20");
        var host = RenderEditorHost();

        cut.Find(".crash-add").Click();

        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("dialog")), Timeout);
        Assert.Equal("10/20/2026", host.FindAll(".datetime-field__date")[0].TextContent);
        Assert.Equal("12:00", host.FindAll("input[type=time]")[0].GetAttribute("value"));
        Assert.Empty(EntryRepository.Entries);

        host.FindAll("button").Single(b => b.TextContent == "Add").Click();

        host.WaitForAssertion(() => Assert.Single(EntryRepository.Entries), Timeout);
        var stored = EntryRepository.Entries.Values.Single();
        Assert.Equal(new DateOnly(2026, 10, 20), stored.Day);
        Assert.Equal(Utc(20, 12), CrashService.PayloadOf(stored).StartUtc);
        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
    }

    [Fact]
    public async Task Cancelling_a_new_crash_stores_nothing()
    {
        await EnableAsync(ModuleId.Crash);
        var host = RenderEditorHost();
        State.OpenNew(new DateOnly(2026, 10, 20));
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("dialog")), Timeout);

        host.FindAll("button").Single(b => b.TextContent == "Cancel").Click();

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
        Assert.Empty(EntryRepository.Entries);
    }

    [Fact]
    public async Task A_second_crash_on_the_same_day_can_be_added_and_both_are_listed()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(20, 6), Utc(20, 8), Intensity.Mild);
        var cut = RenderHome("2026-10-20");
        var host = RenderEditorHost();
        Assert.EndsWith(" · Mild", cut.Find(".crash-row").TextContent);

        cut.Find(".crash-add").Click();
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("dialog")), Timeout);
        host.FindAll("button").Single(b => b.TextContent == "Add").Click();

        host.WaitForAssertion(() => Assert.Equal(2, EntryRepository.Entries.Count), Timeout);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".crash-row").Count), Timeout);
    }

    [Fact]
    public async Task A_multi_day_crash_appears_on_every_day_it_touches()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(20, 10), Utc(22, 10));

        foreach (var day in new[] { "2026-10-20", "2026-10-21", "2026-10-22" })
        {
            Assert.Single(RenderHome(day).FindAll(".crash-row"));
        }

        Assert.Empty(RenderHome("2026-10-23").FindAll(".crash-row"));
    }

    [Fact]
    public async Task A_running_crash_shows_on_the_card_as_ongoing_without_a_second_start_button()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(26, 10));

        var cut = RenderHome();

        Assert.Empty(cut.FindAll(".crash-start"));
        Assert.Contains("ongoing", cut.Find(".crash-row").TextContent);
    }

    private async Task<(IRenderedComponent<CrashEditorHost> Host, Entry Crash)> OpenEditorAsync(DateTimeOffset start, DateTimeOffset? end)
    {
        await EnableAsync(ModuleId.Crash);
        var crash = await SeedAsync(start, end);
        var host = RenderEditorHost();
        State.OpenEditor(crash.Id, new DateOnly(2026, 10, 20));
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("dialog input")), Timeout);
        return (host, crash);
    }

    private static void PickDate(IRenderedComponent<CrashEditorHost> host, int field, string day)
    {
        host.FindAll(".datetime-field__date")[field].Click();
        host.FindAll("dialog .day-picker__day").Single(d => d.TextContent == day).Click();
    }

    [Fact]
    public async Task The_editor_rejects_an_end_before_the_beginning_with_the_reason_under_the_field()
    {
        var (host, crash) = await OpenEditorAsync(Utc(20, 8), Utc(20, 10));

        host.FindAll("input[type=time]")[1].Change("07:00");

        host.WaitForAssertion(() => Assert.Contains("must not be before the start", host.Find(".field-error--box").TextContent), Timeout);
        Assert.Equal(Utc(20, 10), Stored(crash.Id).EndUtc);
    }

    [Fact]
    public async Task The_editor_rejects_a_time_in_the_future()
    {
        var (host, crash) = await OpenEditorAsync(Utc(20, 8), Utc(20, 10));

        PickDate(host, 1, "28");

        host.WaitForAssertion(() => Assert.Contains("cannot be in the future", host.Markup), Timeout);
        Assert.Equal(Utc(20, 10), Stored(crash.Id).EndUtc);
    }

    [Fact]
    public async Task The_editor_rejects_an_overlap_with_another_crash()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(20, 6), Utc(20, 8));
        var crash = await SeedAsync(Utc(20, 10), Utc(20, 12));
        var host = RenderEditorHost();
        State.OpenEditor(crash.Id, new DateOnly(2026, 10, 20));
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("dialog input")), Timeout);

        host.FindAll("input[type=time]")[0].Change("07:00");

        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll(".field-error--box")), Timeout);
        var error = host.Find(".field-error--box");
        // The date format follows the process culture, which other tests change; the text itself does not.
        Assert.Contains("Overlaps the crash", error.TextContent);
        Assert.Contains("Not saved, the earlier version stays.", error.TextContent);
        // The error belongs to the field whose time lies in the other crash: the beginning (the first block).
        Assert.NotNull(host.FindAll(".datetime-field")[0].QuerySelector(".field-error--box"));
        Assert.Equal(Utc(20, 10), Stored(crash.Id).StartUtc);
    }

    [Fact]
    public async Task An_end_that_reaches_into_the_next_crash_is_marked_at_the_end_field()
    {
        await EnableAsync(ModuleId.Crash);
        var crash = await SeedAsync(Utc(20, 6), Utc(20, 8));
        await SeedAsync(Utc(20, 10), Utc(20, 12));
        var host = RenderEditorHost();
        State.OpenEditor(crash.Id, new DateOnly(2026, 10, 20));
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("dialog input")), Timeout);

        host.FindAll("input[type=time]")[1].Change("11:00");

        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll(".field-error--box")), Timeout);
        Assert.NotNull(host.FindAll(".datetime-field")[1].QuerySelector(".field-error--box"));
        Assert.Null(host.FindAll(".datetime-field")[0].QuerySelector(".field-error--box"));
    }

    [Fact]
    public async Task A_valid_change_in_the_editor_is_saved_at_once_and_clearing_the_end_makes_the_crash_run()
    {
        var (host, crash) = await OpenEditorAsync(Utc(20, 8), Utc(20, 10));

        host.FindAll("[role=radio]")[1].Click();
        host.WaitForAssertion(() => Assert.Equal(Intensity.Moderate, Stored(crash.Id).Severity), Timeout);

        host.FindAll("input[type=time]")[0].Change("07:30");
        host.WaitForAssertion(() => Assert.Equal(Utc(20, 7, 30), Stored(crash.Id).StartUtc), Timeout);

        host.FindAll("button").Single(b => b.TextContent == "Still running").Click();
        host.WaitForAssertion(() => Assert.Null(Stored(crash.Id).EndUtc), Timeout);
        Assert.Equal(crash.Id, Assert.Single(EntryRepository.Entries).Key);
    }

    [Fact]
    public async Task Correcting_the_beginning_to_another_day_keeps_the_entry_and_moves_it()
    {
        var (host, crash) = await OpenEditorAsync(Utc(20, 8), Utc(20, 10));

        PickDate(host, 0, "19");

        host.WaitForAssertion(() => Assert.Equal(new DateOnly(2026, 10, 19), EntryRepository.Entries[crash.Id].Day), Timeout);
        Assert.Equal(Utc(19, 8), Stored(crash.Id).StartUtc);
    }

    [Fact]
    public async Task The_text_is_saved_when_the_field_loses_focus()
    {
        var (host, crash) = await OpenEditorAsync(Utc(20, 8), Utc(20, 10));
        var field = host.Find("dialog textarea");

        field.Input("a long day before");
        Assert.Null(Stored(crash.Id).SuspectedTrigger);
        field.Blur();

        host.WaitForAssertion(() => Assert.Equal("a long day before", Stored(crash.Id).SuspectedTrigger), Timeout);
    }

    [Fact]
    public async Task Deleting_asks_first()
    {
        var (host, crash) = await OpenEditorAsync(Utc(20, 8), Utc(20, 10));

        host.FindAll("button").Single(b => b.TextContent == "Delete").Click();
        Assert.Contains("Delete this crash?", host.Markup);
        Assert.Contains(crash.Id, EntryRepository.Entries.Keys);

        host.FindAll("button").Single(b => b.TextContent == "Cancel").Click();
        Assert.DoesNotContain("Delete this crash?", host.Markup);
        Assert.Contains(crash.Id, EntryRepository.Entries.Keys);

        host.FindAll("button").Single(b => b.TextContent == "Delete").Click();
        host.FindAll("button").Single(b => b.TextContent == "Delete crash").Click();

        host.WaitForAssertion(() => Assert.Empty(EntryRepository.Entries), Timeout);
        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
    }

    [Fact]
    public async Task The_banner_has_no_other_end_action_but_ending_offers_to_change_the_end()
    {
        await EnableAsync(ModuleId.Crash);
        var crash = await SeedAsync(Utc(28, 8));
        var banner = RenderBanner();
        var host = RenderEditorHost();
        Assert.Single(banner.FindAll(".crash-banner button"));

        banner.Find(".crash-banner button").Click();
        banner.WaitForAssertion(() => Assert.Contains("How severe was it?", banner.Markup), Timeout);
        banner.FindAll(".crash-banner button").Single(b => b.TextContent == "Change the end").Click();

        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("dialog input")), Timeout);
        Assert.Equal("09:00", host.FindAll("input[type=time]")[1].GetAttribute("value"));
        host.FindAll("input[type=time]")[1].Change("08:45");
        host.WaitForAssertion(() => Assert.Equal(Utc(28, 8, 45), Stored(crash.Id).EndUtc), Timeout);
    }

    [Fact]
    public async Task Ending_from_the_settings_does_not_ask_for_the_severity_when_the_module_comes_back()
    {
        await EnableAsync(ModuleId.Energy);
        await SeedAsync(Utc(28, 8));
        var settings = Render<ModulesSettingsPage>();
        settings.FindAll("button").Single(b => b.TextContent == "End now").Click();
        settings.WaitForAssertion(() => Assert.DoesNotContain("A crash is still running", settings.Markup), Timeout);

        await EnableAsync(ModuleId.Energy, ModuleId.Crash);

        Assert.Null(State.JustEnded);
        Assert.Empty(RenderBanner().FindAll(".crash-banner"));
    }
}
