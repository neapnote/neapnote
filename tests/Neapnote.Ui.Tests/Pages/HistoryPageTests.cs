using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Crash;
using Neapnote.Ui.History;
using HistoryPage = Neapnote.Ui.Pages.History;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>The history calendar and crash list. "Now" is 2026-10-28 09:00 UTC, the zone is UTC.</summary>
public class HistoryPageTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static DateTimeOffset At(int month, int day, int hour = 9) => new(2026, month, day, hour, 0, 0, TimeSpan.Zero);

    private void SeedEnergy(DateOnly day, int? overall)
    {
        var entry = Entry.Create(day, new EnergyPayload { Overall = overall }, Clock);
        EntryRepository.Entries[entry.Id] = entry;
    }

    private Entry SeedCrash(DateTimeOffset start, DateTimeOffset? end)
    {
        var entry = Entry.Create(DateOnly.FromDateTime(start.UtcDateTime), new CrashPayload { StartUtc = start, EndUtc = end }, Clock);
        EntryRepository.Entries[entry.Id] = entry;
        return entry;
    }

    private IRenderedComponent<HistoryPage> RenderPage()
    {
        var cut = Render<HistoryPage>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cal__grid")), Timeout);
        return cut;
    }

    private static IElement Day(IRenderedComponent<HistoryPage> cut, int day) =>
        cut.FindAll(".cal__day").Single(d => d.QuerySelector(".cal__number")!.TextContent == day.ToString());

    private static string Title(IRenderedComponent<HistoryPage> cut) => cut.Find(".cal__title").TextContent;

    private static void Click(IRenderedComponent<HistoryPage> cut, string label) =>
        cut.Find($"button[aria-label='{label}']").Click();

    [Fact]
    public void The_calendar_opens_on_the_current_month_and_loads_once()
    {
        var cut = RenderPage();

        Assert.Equal("October 2026", Title(cut));
        Assert.Equal(1, EntryRepository.RangeWithModuleQueries);
    }

    [Fact]
    public void English_weeks_start_on_sunday_and_german_weeks_on_monday()
    {
        var english = RenderPage();
        var heads = english.FindAll(".cal__grid th").Select(h => h.GetAttribute("abbr")).ToArray();
        Assert.Equal("Sunday", heads[0]);

        var german = RenderGerman();
        Assert.Equal("Montag", german.FindAll(".cal__grid th").Select(h => h.GetAttribute("abbr")).First());
    }

    private IRenderedComponent<HistoryPage> RenderGerman()
    {
        Settings.UpdatePreferencesAsync(p => p with { Culture = "de" }).GetAwaiter().GetResult();
        return RenderPage();
    }

    [Fact]
    public void The_first_of_october_2026_sits_in_the_thursday_column()
    {
        var cut = RenderPage();

        // Sunday first: Thursday is the fifth cell of the first row.
        var firstRow = cut.FindAll(".cal__grid tbody tr")[0].Children;
        Assert.Equal("1", firstRow[4].QuerySelector(".cal__number")!.TextContent);
        Assert.Equal(4, firstRow.Count(c => c.ClassList.Contains("cal__empty")));
    }

    [Fact]
    public void Days_after_today_are_not_links()
    {
        var cut = RenderPage();

        Assert.Equal(28, cut.FindAll(".cal__day").Count);
        Assert.DoesNotContain(cut.FindAll(".cal__day"), d => d.QuerySelector(".cal__number")!.TextContent == "29");
        Assert.DoesNotContain(cut.FindAll("a"), a => a.GetAttribute("href")!.Contains("2026-10-29"));
    }

    [Fact]
    public void Every_day_links_to_its_today_view_and_today_links_to_the_root()
    {
        var cut = RenderPage();

        Assert.Equal("./?day=2026-10-12", Day(cut, 12).GetAttribute("href"));
        Assert.Equal("./", Day(cut, 28).GetAttribute("href"));
        Assert.Equal("date", Day(cut, 28).GetAttribute("aria-current"));
    }

    [Fact]
    public void A_day_is_labelled_with_its_value_a_missing_value_and_its_crashes()
    {
        SeedEnergy(new DateOnly(2026, 10, 12), 3);
        SeedCrash(At(10, 14, 6), At(10, 14, 8));
        SeedCrash(At(10, 14, 12), At(10, 14, 14));
        SeedCrash(At(10, 20, 6), At(10, 20, 8));

        var cut = RenderPage();

        Assert.Equal("October 12, overall: 3 of 5", Day(cut, 12).GetAttribute("aria-label"));
        Assert.Equal("October 13, no value recorded", Day(cut, 13).GetAttribute("aria-label"));
        Assert.Equal("October 14, no value recorded, 2 crashes", Day(cut, 14).GetAttribute("aria-label"));
        Assert.Equal("October 20, no value recorded, crash", Day(cut, 20).GetAttribute("aria-label"));
    }

    [Fact]
    public void The_shade_follows_the_overall_value_and_a_missing_value_gets_none()
    {
        SeedEnergy(new DateOnly(2026, 10, 5), 4);
        SeedEnergy(new DateOnly(2026, 10, 6), null);

        var cut = RenderPage();

        Assert.Contains("cal__tile--v4", Day(cut, 5).QuerySelector(".cal__tile")!.ClassList);
        Assert.Contains("cal__tile--none", Day(cut, 6).QuerySelector(".cal__tile")!.ClassList);
        Assert.Contains("cal__tile--none", Day(cut, 7).QuerySelector(".cal__tile")!.ClassList);
    }

    [Fact]
    public void A_crash_over_a_week_break_ends_pointed_and_goes_on_pointed_in_the_next_row()
    {
        // 2026-10-10 is a Saturday, the last column of a Sunday-first week; the crash lasts until Monday the 12th.
        SeedCrash(At(10, 10), At(10, 12));

        var cut = RenderPage();

        Assert.Empty(Day(cut, 9).QuerySelectorAll(".cal__crash"));
        Assert.Equal("cal__crash cal__crash--into cal__crash--open-into", Classes(Day(cut, 10)));
        Assert.Equal("cal__crash cal__crash--from cal__crash--into cal__crash--open-from", Classes(Day(cut, 11)));
        Assert.Equal("cal__crash cal__crash--from", Classes(Day(cut, 12)));
        Assert.Empty(Day(cut, 13).QuerySelectorAll(".cal__crash"));
    }

    [Fact]
    public void A_crash_inside_one_week_runs_through_without_pointed_ends()
    {
        SeedCrash(At(10, 13), At(10, 15));

        var cut = RenderPage();

        Assert.Equal("cal__crash cal__crash--into", Classes(Day(cut, 13)));
        Assert.Equal("cal__crash cal__crash--from cal__crash--into", Classes(Day(cut, 14)));
        Assert.Equal("cal__crash cal__crash--from", Classes(Day(cut, 15)));
    }

    [Fact]
    public void A_crash_coming_from_the_month_before_starts_pointed_at_the_month_edge()
    {
        SeedCrash(At(9, 29), At(10, 2));

        var cut = RenderPage();

        Assert.Equal("cal__crash cal__crash--from cal__crash--into cal__crash--open-from", Classes(Day(cut, 1)));
    }

    [Fact]
    public void A_running_crash_ends_in_dashes_on_today_and_runs_through_before()
    {
        SeedCrash(At(10, 27), null);

        var cut = RenderPage();

        Assert.Equal("cal__crash cal__crash--into", Classes(Day(cut, 27)));
        Assert.Equal("cal__crash cal__crash--from cal__crash--running", Classes(Day(cut, 28)));
        Assert.Equal("October 28, no value recorded, crash, still running", Day(cut, 28).GetAttribute("aria-label"));
        Assert.Equal("October 27, no value recorded, crash", Day(cut, 27).GetAttribute("aria-label"));
    }

    [Fact]
    public void A_crash_ending_exactly_at_midnight_marks_only_the_day_before()
    {
        SeedCrash(At(10, 20, 22), At(10, 21, 0));

        var cut = RenderPage();

        Assert.NotEmpty(Day(cut, 20).QuerySelectorAll(".cal__crash"));
        Assert.Empty(Day(cut, 21).QuerySelectorAll(".cal__crash"));
        Assert.Equal("October 21, no value recorded", Day(cut, 21).GetAttribute("aria-label"));
    }

    [Fact]
    public void A_crash_day_keeps_its_shade_and_the_label_names_the_crash()
    {
        SeedEnergy(new DateOnly(2026, 10, 14), 4);
        SeedCrash(At(10, 14, 6), At(10, 14, 8));

        var cut = RenderPage();

        var tile = Day(cut, 14).QuerySelector(".cal__tile")!;
        Assert.Equal("cal__tile cal__tile--v4", string.Join(' ', tile.ClassList));
        Assert.Equal("October 14, overall: 4 of 5, crash", Day(cut, 14).GetAttribute("aria-label"));
    }

    [Fact]
    public void No_value_looks_different_from_the_lowest_step_in_class_and_legend()
    {
        SeedEnergy(new DateOnly(2026, 10, 5), 1);

        var cut = RenderPage();

        var lowest = Day(cut, 5).QuerySelector(".cal__tile")!.ClassList.ToArray();
        var none = Day(cut, 6).QuerySelector(".cal__tile")!.ClassList.ToArray();
        Assert.Contains("cal__tile--v1", lowest);
        Assert.DoesNotContain("cal__tile--none", lowest);
        Assert.Contains("cal__tile--none", none);
        Assert.DoesNotContain("cal__tile--v1", none);
        Assert.NotNull(cut.Find(".cal__legend .cal__swatch.cal__tile--none"));
        Assert.NotNull(cut.Find(".cal__legend .cal__swatch.cal__tile--v1"));
    }

    [Fact]
    public void The_legend_has_no_value_and_five_numbered_boxes_of_one_kind_with_end_labels_and_no_emoji()
    {
        var cut = RenderPage();

        Assert.Equal("Overall", cut.Find(".cal__legend-title").TextContent);
        var boxes = cut.FindAll(".cal__scale > .cal__swatch");
        Assert.Equal(["–", "1", "2", "3", "4", "5"], boxes.Select(e => e.TextContent));
        Assert.Contains("cal__tile--none", boxes[0].ClassList);
        Assert.Equal(["cal__tile--v1", "cal__tile--v2", "cal__tile--v3", "cal__tile--v4", "cal__tile--v5"],
            boxes.Skip(1).Select(e => e.ClassList.Single(c => c.StartsWith("cal__tile--v"))));
        Assert.All(boxes, b => Assert.Null(b.GetAttribute("style")));
        Assert.Equal("Very low", cut.Find(".cal__scale-label--low").TextContent);
        Assert.Equal("Very good", cut.Find(".cal__scale-label--high").TextContent);
        Assert.Equal("No value", cut.Find(".cal__scale-label--none").TextContent);
        Assert.DoesNotMatch(@"\p{So}", cut.Find(".cal__legend").TextContent);
        Assert.Equal("Crash", cut.Find(".cal__legend-crash").TextContent);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void A_step_sets_its_class_and_nothing_else(int step)
    {
        SeedEnergy(new DateOnly(2026, 10, 5), step);

        var tile = Day(RenderPage(), 5).QuerySelector(".cal__tile")!;

        Assert.Equal($"cal__tile cal__tile--v{step}", string.Join(' ', tile.ClassList));
        Assert.Null(tile.GetAttribute("style"));
    }

    [Fact]
    public void No_value_has_no_step_class_and_no_inline_style()
    {
        var tile = Day(RenderPage(), 6).QuerySelector(".cal__tile")!;

        Assert.Equal("cal__tile cal__tile--none", string.Join(' ', tile.ClassList));
        Assert.Null(tile.GetAttribute("style"));
    }

    [Fact]
    public void A_running_crash_in_the_list_reads_since_and_ongoing()
    {
        SeedCrash(At(10, 27), null);

        var cut = RenderPage();

        var row = cut.Find(".crash-row").TextContent;
        Assert.StartsWith("since Oct 27", row);
        Assert.EndsWith(", ongoing", row);
        Assert.Contains("crash-row--running", cut.Find(".crash-row").ClassList);
    }

    /// <summary>The narrow date column of the report: the date with its time keeps together, the words around it wrap.</summary>
    [Fact]
    public void For_the_report_only_the_date_of_a_running_crash_keeps_together()
    {
        var running = SeedCrash(At(10, 27), null);
        var ended = SeedCrash(At(10, 20), At(10, 21));
        var texts = Services.GetRequiredService<Neapnote.Ui.Crash.CrashText>();

        // ICU may already put a narrow no-break space before "AM"; what matters is that no plain space is left in a date.
        var runningText = texts.Describe(running, noBreakInDates: true);
        Assert.StartsWith("since Oct\u00A027\u00A09:00", runningText, StringComparison.Ordinal);
        Assert.EndsWith(", ongoing", runningText, StringComparison.Ordinal);
        Assert.Equal(2, runningText.Count(c => c == ' '));
        var endedParts = texts.Describe(ended, noBreakInDates: true).Split(" – ");
        Assert.Equal(2, endedParts.Length);
        Assert.All(endedParts, part => Assert.DoesNotContain(' ', part));
        Assert.DoesNotContain('\u00A0', texts.Describe(running));
    }

    private static string Classes(IElement day) =>
        string.Join(' ', day.QuerySelector(".cal__crash")!.ClassList.Where(c => c.StartsWith("cal__crash")));

    [Fact]
    public void Two_crashes_on_a_day_show_their_number()
    {
        SeedCrash(At(10, 14, 6), At(10, 14, 8));
        SeedCrash(At(10, 14, 12), At(10, 14, 14));

        var cut = RenderPage();

        Assert.Equal("2", Day(cut, 14).QuerySelector(".cal__crash-count")!.TextContent);
        Assert.Null(Day(cut, 15).QuerySelector(".cal__crash-count"));
    }

    [Fact]
    public async Task Crashes_show_although_the_crash_module_is_switched_off()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults().Select(m => m with { Enabled = m.Module != ModuleId.Crash }).ToList());
        SeedCrash(At(10, 10), At(10, 11));
        SeedCrash(At(10, 27), null);

        var cut = RenderPage();

        Assert.NotEmpty(Day(cut, 10).QuerySelectorAll(".cal__crash"));
        Assert.Contains("cal__crash--running", Classes(Day(cut, 28)));
        Assert.Equal(2, cut.FindAll(".crash-row").Count);
    }

    [Fact]
    public void The_next_month_is_blocked_in_the_current_month()
    {
        var cut = RenderPage();

        Assert.True(cut.Find("button[aria-label='Next month']").HasAttribute("disabled"));
        Assert.False(cut.Find("button[aria-label='Previous month']").HasAttribute("disabled"));
    }

    [Fact]
    public void A_month_inside_the_ninety_days_needs_no_further_query_and_one_outside_needs_one()
    {
        var cut = RenderPage();

        Click(cut, "Previous month");
        cut.WaitForAssertion(() => Assert.Equal("September 2026", Title(cut)), Timeout);
        Assert.Equal(1, EntryRepository.RangeWithModuleQueries);

        Click(cut, "Previous month");
        cut.WaitForAssertion(() => Assert.Equal("August 2026", Title(cut)), Timeout);
        Assert.Equal(1, EntryRepository.RangeWithModuleQueries);

        Click(cut, "Previous month");
        cut.WaitForAssertion(() => Assert.Equal("July 2026", Title(cut)), Timeout);
        Assert.Equal(2, EntryRepository.RangeWithModuleQueries);
    }

    [Fact]
    public void A_month_outside_the_ninety_days_shows_its_entries_and_the_crash_that_reaches_into_it()
    {
        SeedEnergy(new DateOnly(2026, 6, 15), 2);
        SeedCrash(At(6, 29), At(7, 2));

        var cut = RenderPage();
        Click(cut, "Previous month");
        Click(cut, "Previous month");
        Click(cut, "Previous month");
        cut.WaitForAssertion(() => Assert.Equal("July 2026", Title(cut)), Timeout);

        Assert.NotEmpty(Day(cut, 1).QuerySelectorAll(".cal__crash"));
        Assert.NotEmpty(Day(cut, 2).QuerySelectorAll(".cal__crash"));
        Assert.Empty(Day(cut, 3).QuerySelectorAll(".cal__crash"));

        Click(cut, "Previous month");
        cut.WaitForAssertion(() => Assert.Equal("June 2026", Title(cut)), Timeout);
        Assert.Contains("cal__tile--v2", Day(cut, 15).QuerySelector(".cal__tile")!.ClassList);
        Assert.NotEmpty(Day(cut, 29).QuerySelectorAll(".cal__crash"));
    }

    [Fact]
    public void The_shown_month_survives_a_trip_away_and_back()
    {
        var first = RenderPage();
        Click(first, "Previous month");
        first.WaitForAssertion(() => Assert.Equal("September 2026", Title(first)), Timeout);
        first.Dispose();

        var second = RenderPage();

        Assert.Equal("September 2026", Title(second));
        Assert.Equal(DateOnly.Parse("2026-09-01"), Services.GetRequiredService<HistorySession>().Month);
    }

    [Fact]
    public void The_crash_list_names_every_crash_of_the_range_newest_first()
    {
        SeedCrash(At(10, 3, 8), At(10, 3, 10));
        SeedCrash(At(10, 20, 8), At(10, 21, 6));
        SeedCrash(At(9, 5, 8), At(9, 5, 10));

        var cut = RenderPage();

        var rows = cut.FindAll(".crash-row").Select(r => r.TextContent).ToArray();
        Assert.Equal(2, rows.Length);
        Assert.StartsWith("Oct 20", rows[0]);
        Assert.StartsWith("Oct 3", rows[1]);
        Assert.Equal("Crashes in the last 30 days", cut.Find("#history-crashes-title").TextContent);
    }

    [Fact]
    public void A_range_without_crashes_says_so()
    {
        SeedEnergy(new DateOnly(2026, 10, 5), 3);

        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".crash-row"));
        Assert.Contains("No crash recorded", cut.Find(".history-crashes").TextContent);
    }

    [Fact]
    public void A_crash_row_opens_the_editor()
    {
        var crash = SeedCrash(At(10, 20, 8), At(10, 20, 10));
        var cut = RenderPage();

        cut.Find(".crash-row").Click();

        var request = Services.GetRequiredService<CrashState>().Editor;
        Assert.Equal(new CrashEditorRequest(crash.Id, new DateOnly(2026, 10, 20)), request);
    }

    [Fact]
    public void Without_any_entry_a_calm_sentence_appears()
    {
        var cut = RenderPage();

        Assert.Contains("Nothing recorded yet", cut.Markup);
    }

    [Fact]
    public void Unreadable_entries_are_reported_by_their_number()
    {
        EntryRepository.Unreadable = 2;

        var cut = RenderPage();

        Assert.Contains("2 entries could not be read.", cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public void A_failing_store_shows_a_retry_and_no_details()
    {
        EntryRepository.FailWith = new InvalidOperationException("secret detail");

        var cut = Render<HistoryPage>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")), Timeout);

        Assert.DoesNotContain("secret detail", cut.Markup);
        EntryRepository.FailWith = null;
        cut.FindAll("button").Single(b => b.TextContent == "Try again").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cal__grid")), Timeout);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task A_crash_change_loads_the_history_again()
    {
        var cut = RenderPage();
        Assert.Empty(Day(cut, 28).QuerySelectorAll(".cal__crash"));

        await cut.InvokeAsync(() => Services.GetRequiredService<CrashState>().StartAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(Day(cut, 28).QuerySelectorAll(".cal__crash")), Timeout);
        Assert.True(EntryRepository.RangeWithModuleQueries >= 2);
    }

    [Fact]
    public void Opening_the_history_again_reads_nothing_while_no_entry_changed()
    {
        RenderPage().Dispose();
        var before = EntryRepository.RangeWithModuleQueries;

        RenderPage();

        Assert.Equal(before, EntryRepository.RangeWithModuleQueries);
    }

    [Fact]
    public void Opening_the_editor_does_not_load_again()
    {
        SeedCrash(At(10, 20, 8), At(10, 20, 10));
        var cut = RenderPage();
        var before = EntryRepository.RangeWithModuleQueries;

        cut.Find(".crash-row").Click();

        Assert.Equal(before, EntryRepository.RangeWithModuleQueries);
    }

    [Fact]
    public void The_legend_parts_open_their_explanation_on_long_press()
    {
        var cut = RenderPage();

        var targets = cut.FindAll(".cal__legend [data-help]").Select(e => e.GetAttribute("data-help")!).ToArray();

        Assert.Equal(["HistoryHelp_Calendar", "HistoryHelp_Calendar", "HistoryHelp_NoValue", "HistoryHelp_NoValue", "HistoryHelp_CrashBar"], targets);
        Assert.Empty(cut.FindAll(".cal__grid [data-help]"));
    }

    [Fact]
    public void Each_crash_entry_is_framed_and_the_list_itself_is_not()
    {
        SeedCrash(At(10, 20, 8), At(10, 20, 10));
        SeedCrash(At(10, 3, 8), At(10, 3, 10));

        var cut = RenderPage();

        Assert.All(cut.FindAll(".history-crashes .crash-row"), r => Assert.Contains("crash-row--framed", r.ClassList));
        Assert.Equal(2, cut.FindAll(".crash-row--framed").Count);
        Assert.Empty(cut.FindAll(".history-crashes__panel"));
    }
}
