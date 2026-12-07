using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Crash;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>Nothing the person entered gets lost or changed without notice.</summary>
public class CrashEditorSafetyTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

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

    private async Task<Entry> SeedAsync(DateTimeOffset start, DateTimeOffset? end = null)
    {
        var result = await Crashes.SaveAsync(null, new CrashPayload { StartUtc = start, EndUtc = end });
        Assert.Equal(CrashResult.Saved, result.Result);
        await State.RefreshAsync();
        return result.Entry!;
    }

    private async Task<IRenderedComponent<CrashEditorHost>> OpenAsync(Entry crash)
    {
        await EnableAsync(ModuleId.Crash);
        var host = Render<CrashEditorHost>();
        State.OpenEditor(crash.Id, crash.Day);
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("dialog input")), Timeout);
        return host;
    }

    private CrashPayload Stored(Guid id) => CrashService.PayloadOf(EntryRepository.Entries[id]);

    private static IElement Button(IRenderedComponent<CrashEditorHost> host, string text) =>
        host.FindAll("button").Single(b => b.TextContent == text);

    [Fact]
    public async Task On_the_day_the_clocks_go_back_a_change_keeps_a_time_that_occurs_twice()
    {
        // 2026-10-25, Berlin: 00:50Z is the first 02:50, 01:10Z the second 02:10.
        Clock.LocalTimeZone = Berlin;
        var crash = await SeedAsync(Utc(25, 0, 50), Utc(25, 1, 10));
        var host = await OpenAsync(crash);

        host.FindAll("[role=radio]")[1].Click();

        host.WaitForAssertion(() => Assert.Equal(Intensity.Moderate, Stored(crash.Id).Severity), Timeout);
        Assert.Equal((Utc(25, 0, 50), Utc(25, 1, 10)), (Stored(crash.Id).StartUtc, Stored(crash.Id).EndUtc));
        Assert.Empty(host.FindAll(".field-error--box"));
    }

    [Fact]
    public async Task Now_in_the_second_hour_of_the_clock_change_stores_the_true_instant()
    {
        Clock.LocalTimeZone = Berlin;
        Clock.UtcNow = Utc(25, 1, 30);
        var crash = await SeedAsync(Utc(25, 0, 10), Utc(25, 0, 20));
        var host = await OpenAsync(crash);

        host.FindAll(".datetime-field")[1].QuerySelectorAll("button").Single(b => b.TextContent == "Now").Click();

        host.WaitForAssertion(() => Assert.Equal(Utc(25, 1, 30), Stored(crash.Id).EndUtc), Timeout);
    }

    [Fact]
    public async Task With_refused_times_severity_and_text_are_saved_and_closing_drops_only_the_times()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        host.FindAll("input[type=time]")[1].Change("07:00");
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll(".field-error--box")), Timeout);

        host.FindAll("[role=radio]")[2].Click();
        host.WaitForAssertion(() => Assert.Equal(Intensity.Severe, Stored(crash.Id).Severity), Timeout);
        host.Find("dialog textarea").Input("a long day");
        Assert.NotEmpty(host.FindAll(".field-error--box"));
        Assert.DoesNotContain(host.FindAll("button"), b => b.TextContent == "Done");
        Button(host, "Discard times and close").Click();

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
        Assert.Equal("a long day", Stored(crash.Id).SuspectedTrigger);
        Assert.Equal(Utc(20, 10), Stored(crash.Id).EndUtc);
    }

    [Fact]
    public async Task If_storing_fails_on_closing_the_sheet_stays_open_once_and_closing_again_discards()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        EntryRepository.FailWith = new InvalidOperationException("disk full");
        host.Find("dialog textarea").Input("a long day");

        Button(host, "Done").Click();

        host.WaitForAssertion(() => Assert.Contains("close once more to discard", host.Markup), Timeout);
        Assert.NotEmpty(host.FindAll("dialog"));

        Button(host, "Done").Click();

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
        Assert.Null(Stored(crash.Id).SuspectedTrigger);
    }

    [Fact]
    public async Task A_failed_save_is_tried_again_on_closing()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        var field = host.Find("dialog textarea");
        EntryRepository.FailWith = new InvalidOperationException("disk full");
        field.Input("a long day");
        field.Blur();
        host.WaitForAssertion(() => Assert.Contains("Saving did not work", host.Markup), Timeout);

        EntryRepository.FailWith = null;
        Button(host, "Done").Click();

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
        Assert.Equal("a long day", Stored(crash.Id).SuspectedTrigger);
    }

    [Fact]
    public async Task Emptying_the_time_of_the_end_changes_nothing_and_the_value_comes_back()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        var expected = host.FindAll("input[type=time]")[1].GetAttribute("value");

        host.FindAll("input[type=time]")[1].Change("");
        host.FindAll("input[type=time]")[1].Blur();

        Assert.Equal(Utc(20, 10), Stored(crash.Id).EndUtc);
        Assert.Equal(expected, host.FindAll("input[type=time]")[1].GetAttribute("value"));
        Assert.Empty(host.FindAll(".datetime-field__empty"));
    }

    private static void PickDate(IRenderedComponent<CrashEditorHost> host, int field, string day)
    {
        host.FindAll(".datetime-field__date")[field].Click();
        host.FindAll("dialog .day-picker__day").Single(d => d.TextContent == day).Click();
    }

    [Fact]
    public async Task The_date_opens_the_plain_day_picker_and_one_tap_takes_the_day_without_closing_the_editor()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        Assert.Empty(host.FindAll("input[type=date]"));

        PickDate(host, 1, "21");

        host.WaitForAssertion(() => Assert.Equal(Utc(21, 10), Stored(crash.Id).EndUtc), Timeout);
        Assert.Empty(host.FindAll(".day-picker"));
        Assert.NotEmpty(host.FindAll(".crash-editor"));
    }

    [Fact]
    public async Task Emptying_a_part_of_the_beginning_changes_nothing()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);

        host.FindAll("input[type=time]")[0].Change("");
        host.FindAll("input[type=time]")[0].Blur();

        Assert.Equal(Utc(20, 8), Stored(crash.Id).StartUtc);
        Assert.Equal("08:00", host.FindAll("input[type=time]")[0].GetAttribute("value"));
    }

    [Fact]
    public async Task Ending_in_the_settings_shows_a_failure_and_ignores_a_second_tap()
    {
        await EnableAsync(ModuleId.Energy);
        var crash = await SeedAsync(Utc(28, 8));
        var settings = Render<ModulesSettingsPage>();
        EntryRepository.FailWith = new InvalidOperationException("disk full");

        settings.FindAll("button").Single(b => b.TextContent == "End now").Click();

        settings.WaitForAssertion(() => Assert.Contains("Saving did not work", settings.Markup), Timeout);
        Assert.Null(Stored(crash.Id).EndUtc);

        EntryRepository.FailWith = null;
        var gate = new TaskCompletionSource();
        EntryRepository.SaveGate = gate;
        var button = settings.FindAll("button").Single(b => b.TextContent == "End now");
        button.Click();
        settings.WaitForAssertion(() => Assert.True(settings.FindAll("button").Single(b => b.TextContent == "End now").HasAttribute("disabled")), Timeout);
        gate.SetResult();

        settings.WaitForAssertion(() => Assert.Equal(Utc(28, 9), Stored(crash.Id).EndUtc), Timeout);
        settings.WaitForAssertion(() => Assert.DoesNotContain("Saving did not work", settings.Markup), Timeout);
    }

    [Fact]
    public async Task Now_uses_the_time_of_the_tap()
    {
        var crash = await SeedAsync(Utc(20, 8));
        var host = await OpenAsync(crash);
        Clock.UtcNow = Clock.UtcNow.AddMinutes(12);

        Button(host, "Set end").Click();

        host.WaitForAssertion(() => Assert.Equal(Utc(28, 9, 12), Stored(crash.Id).EndUtc), Timeout);
    }

    [Fact]
    public async Task The_latest_date_follows_the_clock_when_the_picker_opens()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        Clock.UtcNow = Utc(29, 0, 10);

        host.FindAll(".datetime-field__date")[0].Click();

        Assert.False(host.FindAll("dialog .day-picker__day").Single(d => d.TextContent == "29").HasAttribute("disabled"));
        Assert.True(host.FindAll("dialog .day-picker__day").Single(d => d.TextContent == "30").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Typed_text_is_saved_after_a_pause_without_leaving_the_field()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);

        host.Find("dialog textarea").Input("a long day");

        Assert.Null(Stored(crash.Id).SuspectedTrigger);
        host.WaitForAssertion(() => Assert.Equal("a long day", Stored(crash.Id).SuspectedTrigger), Timeout);
    }

    [Fact]
    public async Task A_valid_change_after_a_refused_one_clears_the_reason()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        host.FindAll("input[type=time]")[1].Change("07:00");
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll(".field-error--box")), Timeout);

        host.FindAll("input[type=time]")[1].Change("09:00");

        host.WaitForAssertion(() => Assert.Empty(host.FindAll(".field-error--box")), Timeout);
        Assert.Equal(Utc(20, 9), Stored(crash.Id).EndUtc);
        Assert.Single(host.FindAll("button"), b => b.TextContent == "Done");
    }

    [Fact]
    public async Task A_read_error_on_opening_shows_a_note_and_the_sheet_can_be_closed()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        await EnableAsync(ModuleId.Crash);
        var host = Render<CrashEditorHost>();

        // The seed left the crashes in the shared load; a change elsewhere makes the editor read again.
        EntryChanges.Notify();
        EntryRepository.FailWith = new InvalidOperationException("locked");

        State.OpenEditor(crash.Id, crash.Day);

        host.WaitForAssertion(() => Assert.Contains("could not be read", host.Markup), Timeout);
        Button(host, "Close").Click();
        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
    }

    [Fact]
    public async Task A_read_error_on_the_card_shows_a_note()
    {
        await EnableAsync(ModuleId.Crash);
        EntryRepository.FailWith = new InvalidOperationException("locked");

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.Contains("could not be read", cut.Markup), Timeout);
    }

    [Fact]
    public async Task A_double_tap_on_Add_stores_one_crash_even_with_no_duration()
    {
        await EnableAsync(ModuleId.Crash);
        var host = Render<CrashEditorHost>();
        State.OpenNew(new DateOnly(2026, 10, 20));
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("dialog input")), Timeout);
        Button(host, "Set end").Click();
        PickDate(host, 1, "20");
        host.FindAll("input[type=time]")[1].Change("12:00");
        var gate = new TaskCompletionSource();
        EntryRepository.SaveGate = gate;

        Button(host, "Add").Click();
        host.WaitForAssertion(() => Assert.True(Button(host, "Add").HasAttribute("disabled")), Timeout);
        gate.SetResult();

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
        Assert.Single(EntryRepository.Entries);
    }

    [Fact]
    public async Task Add_is_disabled_with_the_reason_while_the_new_crash_is_invalid_and_opens_up_when_it_is_fixed()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(21, 8), Utc(21, 10));
        var host = Render<CrashEditorHost>();

        State.OpenNew(new DateOnly(2026, 10, 20));

        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll(".field-error--box")), Timeout);
        Assert.True(Button(host, "Add").HasAttribute("disabled"));
        Assert.Contains("would run into the crash", host.FindAll(".datetime-field")[1].TextContent);
        Assert.DoesNotContain("Not saved", host.Markup);

        Button(host, "Set end").Click();
        host.WaitForAssertion(() => Assert.Contains("Overlaps the crash", host.Markup), Timeout);
        Assert.True(Button(host, "Add").HasAttribute("disabled"));

        PickDate(host, 1, "20");
        host.FindAll("input[type=time]")[1].Change("13:00");

        host.WaitForAssertion(() => Assert.False(Button(host, "Add").HasAttribute("disabled")), Timeout);
        Assert.Empty(host.FindAll(".field-error--box"));
        Assert.Single(EntryRepository.Entries);

        Button(host, "Add").Click();
        host.WaitForAssertion(() => Assert.Equal(2, EntryRepository.Entries.Count), Timeout);
    }

    [Fact]
    public async Task A_new_crash_can_always_be_cancelled_while_Add_is_disabled()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(21, 8), Utc(21, 10));
        var host = Render<CrashEditorHost>();
        State.OpenNew(new DateOnly(2026, 10, 20));
        host.WaitForAssertion(() => Assert.True(Button(host, "Add").HasAttribute("disabled")), Timeout);

        Button(host, "Cancel").Click();

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
        Assert.Single(EntryRepository.Entries);
    }

    [Fact]
    public async Task A_failed_delete_says_so_and_keeps_the_crash_and_later_changes_are_saved()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        Button(host, "Delete").Click();
        EntryRepository.FailWith = new InvalidOperationException("locked");

        Button(host, "Delete crash").Click();

        host.WaitForAssertion(() => Assert.Contains("Deleting did not work", host.Markup), Timeout);
        Assert.Contains(crash.Id, EntryRepository.Entries.Keys);

        EntryRepository.FailWith = null;
        host.FindAll("[role=radio]")[0].Click();
        host.WaitForAssertion(() => Assert.Equal(Intensity.Mild, Stored(crash.Id).Severity), Timeout);
    }

    [Fact]
    public async Task A_crash_that_is_already_gone_counts_as_deleted()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        Button(host, "Delete").Click();
        EntryRepository.Entries.Remove(crash.Id);

        Button(host, "Delete crash").Click();

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
    }

    [Fact]
    public async Task Text_waiting_for_its_pause_is_not_saved_after_deleting()
    {
        var crash = await SeedAsync(Utc(20, 8), Utc(20, 10));
        var host = await OpenAsync(crash);
        host.Find("dialog textarea").Input("a long day");
        Button(host, "Delete").Click();

        Button(host, "Delete crash").Click();

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("dialog")), Timeout);
        Assert.Empty(EntryRepository.Entries);
    }

    [Fact]
    public async Task A_refused_severity_in_the_banner_shows_a_failure()
    {
        await EnableAsync(ModuleId.Crash);
        await SeedAsync(Utc(28, 8));
        var banner = Render<CrashBanner>();
        banner.Find(".crash-banner button").Click();
        banner.WaitForAssertion(() => Assert.NotEmpty(banner.FindAll("[role=radio]")), Timeout);
        EntryRepository.FailWith = new InvalidOperationException("locked");

        banner.FindAll("[role=radio]")[0].Click();

        banner.WaitForAssertion(() => Assert.Contains("Saving did not work", banner.Markup), Timeout);
    }

    [Fact]
    public async Task A_slow_read_cannot_bring_back_an_ended_crash()
    {
        await EnableAsync(ModuleId.Crash);
        var crash = await SeedAsync(Utc(28, 8));

        // The seed left the crashes in the shared load; a change elsewhere makes the refresh read (slowly) again.
        EntryChanges.Notify();
        var gate = new TaskCompletionSource();
        EntryRepository.ReadGate = gate;
        var slowRead = State.RefreshAsync();

        await State.EndAsync(crash.Id);
        gate.SetResult();
        await slowRead;

        Assert.Null(State.Running);
    }
}
