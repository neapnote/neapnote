using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.History;
using HistoryPage = Neapnote.Ui.Pages.History;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>The history charts, range choice, chips and tables. "Today" is 2026-10-28, the zone is UTC.</summary>
public class HistoryChartsTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static DateOnly D(int month, int day) => new(2026, month, day);

    private static DateTimeOffset At(int month, int day, int hour = 9) => new(2026, month, day, hour, 0, 0, TimeSpan.Zero);

    private void Seed(DateOnly day, ModulePayload payload)
    {
        var entry = Entry.Create(day, payload, Clock);
        EntryRepository.Entries[entry.Id] = entry;
    }

    private void SeedCrash(DateTimeOffset start, DateTimeOffset? end) =>
        Seed(DateOnly.FromDateTime(start.UtcDateTime), new CrashPayload { StartUtc = start, EndUtc = end });

    private IRenderedComponent<HistoryPage> RenderPage()
    {
        var cut = Render<HistoryPage>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cal__grid")), Timeout);
        return cut;
    }

    private static IElement Card(IRenderedComponent<HistoryPage> cut, string heading) =>
        cut.FindAll(".history-module").Single(c => c.QuerySelector("h3")!.TextContent == heading);

    private static IElement Chart(IElement card, string title) =>
        card.QuerySelectorAll(".chart").Single(c => c.QuerySelector(".chart__title")!.TextContent == title);

    private static string Summary(IElement chart) => chart.QuerySelector(".chart__summary")!.TextContent;

    private static void ChooseRange(IRenderedComponent<HistoryPage> cut, string label) =>
        cut.FindAll("button[role=radio]").Single(b => b.TextContent == label).Click();

    // --- range -----------------------------------------------------------------------------------------------

    [Fact]
    public void The_range_defaults_to_30_days_and_offers_7_30_and_90()
    {
        var cut = RenderPage();

        var options = cut.FindAll("button[role=radio]");
        Assert.Equal(["7 days", "30 days", "90 days"], options.Select(o => o.TextContent));
        Assert.Equal(["false", "true", "false"], options.Select(o => o.GetAttribute("aria-checked")));
    }

    [Fact]
    public void Choosing_a_range_is_saved_as_the_next_suggestion_and_read_back()
    {
        var cut = RenderPage();

        ChooseRange(cut, "90 days");

        Assert.Equal(HistoryRange.Days90, Settings.Current.Preferences.HistoryRange);
        var again = RenderPage();
        Assert.Equal("true", again.FindAll("button[role=radio]").Single(b => b.TextContent == "90 days").GetAttribute("aria-checked"));
    }

    [Fact]
    public void The_choice_holds_for_the_visit_when_saving_it_fails()
    {
        var cut = RenderPage();
        Repository.FailWritesWith = new IOException("disk full");

        ChooseRange(cut, "7 days");

        Assert.Equal("true", cut.FindAll("button[role=radio]").Single(b => b.TextContent == "7 days").GetAttribute("aria-checked"));
        Assert.Equal("Crashes in the last 7 days", cut.Find("#history-crashes-title").TextContent);
        Repository.FailWritesWith = null;
    }

    [Fact]
    public void Switching_the_range_loads_nothing_again()
    {
        Seed(D(10, 20), new EnergyPayload { Overall = 3 });
        var cut = RenderPage();
        Assert.Equal(1, EntryRepository.RangeWithModuleQueries);

        ChooseRange(cut, "7 days");
        ChooseRange(cut, "90 days");
        ChooseRange(cut, "30 days");

        Assert.Equal(1, EntryRepository.RangeWithModuleQueries);
    }

    [Fact]
    public void The_charts_cover_the_chosen_range_ending_today()
    {
        Seed(D(10, 28), new EnergyPayload { Overall = 4 });
        var cut = RenderPage();

        Assert.Equal("Recorded on 1 of 30 days · lowest 4 · highest 4 · average 4", Summary(Chart(Card(cut, "Well-being"), "Overall (1–5)")));

        ChooseRange(cut, "7 days");

        Assert.Equal("Recorded on 1 of 7 days · lowest 4 · highest 4 · average 4", Summary(Chart(Card(cut, "Well-being"), "Overall (1–5)")));
    }

    [Fact]
    public void An_entry_older_than_the_range_is_not_in_its_charts_but_is_after_widening()
    {
        Seed(D(10, 1), new EnergyPayload { Overall = 2 });
        Seed(D(10, 27), new EnergyPayload { Overall = 4 });
        var cut = RenderPage();
        ChooseRange(cut, "7 days");

        Assert.Equal("Recorded on 1 of 7 days · lowest 4 · highest 4 · average 4", Summary(Chart(Card(cut, "Well-being"), "Overall (1–5)")));

        ChooseRange(cut, "30 days");

        Assert.Equal("Recorded on 2 of 30 days · lowest 2 · highest 4 · average 3", Summary(Chart(Card(cut, "Well-being"), "Overall (1–5)")));
    }

    // --- crash list ------------------------------------------------------------------------------------------

    [Fact]
    public void The_crash_list_follows_the_range()
    {
        SeedCrash(At(10, 26, 8), At(10, 26, 10));
        SeedCrash(At(10, 3, 8), At(10, 3, 10));
        SeedCrash(At(8, 20, 8), At(8, 20, 10));
        var cut = RenderPage();

        Assert.Equal(2, cut.FindAll(".crash-row").Count);

        ChooseRange(cut, "7 days");
        Assert.Single(cut.FindAll(".crash-row"));

        ChooseRange(cut, "90 days");
        Assert.Equal(3, cut.FindAll(".crash-row").Count);
        Assert.Equal("Crashes in the last 90 days", cut.Find("#history-crashes-title").TextContent);
    }

    [Fact]
    public void A_crash_that_began_before_the_range_but_reaches_into_it_is_listed_and_shaded()
    {
        SeedCrash(At(10, 18, 8), At(10, 24, 10));
        Seed(D(10, 25), new EnergyPayload { Overall = 3 });
        var cut = RenderPage();
        ChooseRange(cut, "7 days");

        Assert.Single(cut.FindAll(".crash-row"));
        // 22nd to 24th lie in the range: days 0 to 2 of 7, 10 units each.
        var band = Chart(Card(cut, "Well-being"), "Overall (1–5)").QuerySelector(".chart__band")!;
        Assert.Equal("0", band.GetAttribute("x"));
        Assert.Equal("30", band.GetAttribute("width"));
    }

    // --- cards -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_modules_with_values_in_the_range_get_a_card_in_the_persons_order()
    {
        Seed(D(10, 27), new EnergyPayload { Overall = 3 });
        Seed(D(10, 27), new SleepPayload { Quality = 2 });
        Seed(D(9, 1), new StrainPayload { Overall = 5 });
        var cut = RenderPage();

        Assert.Equal(["Well-being", "Sleep"], cut.FindAll(".history-module h3").Select(h => h.TextContent));

        await Settings.SaveModulesAsync([.. Settings.Current.Modules.Select(m => m.Module == ModuleId.Sleep ? m with { Order = -1 } : m)]);
        cut = RenderPage();
        Assert.Equal(["Sleep", "Well-being"], cut.FindAll(".history-module h3").Select(h => h.TextContent));
    }

    [Fact]
    public void A_switched_off_module_keeps_its_charts_while_the_range_has_values()
    {
        Seed(D(10, 27), new MovementPayload { Rating = 4 });
        var movement = Settings.Current.Modules.Single(m => m.Module == ModuleId.Movement);
        Assert.False(movement.Enabled);

        var cut = RenderPage();

        Assert.Equal(["Movement"], cut.FindAll(".history-module h3").Select(h => h.TextContent));
    }

    [Fact]
    public void A_range_without_values_says_so_and_an_empty_store_says_nothing_yet()
    {
        Seed(D(8, 1), new EnergyPayload { Overall = 3 });
        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".history-module"));
        Assert.Contains("No values recorded in this period.", cut.Find(".history-modules").TextContent);
    }

    [Fact]
    public void A_gap_draws_nothing_and_a_true_zero_draws_a_baseline_stroke()
    {
        Seed(D(10, 26), new SleepPayload { Awakenings = 0 });
        Seed(D(10, 27), new SleepPayload { Quality = 3 });
        var cut = RenderPage();

        var awakenings = Chart(Card(cut, "Sleep"), "Times woken up");

        // One bar-zero stroke for the 26th; nothing for the 27th (an entry without the field) or any other day.
        Assert.Equal("M271.5 96H278.5", awakenings.QuerySelector(".chart__bar-zero")!.GetAttribute("d"));
        Assert.Equal("", awakenings.QuerySelector(".chart__bar")!.GetAttribute("d"));
        Assert.Equal("Recorded on 1 of 30 days · lowest 0 · highest 0 · average 0", Summary(awakenings));
    }

    [Fact]
    public void A_line_starts_a_new_stretch_after_a_gap()
    {
        Seed(D(10, 24), new EnergyPayload { Overall = 2 });
        Seed(D(10, 25), new EnergyPayload { Overall = 3 });
        Seed(D(10, 27), new EnergyPayload { Overall = 4 });
        var cut = RenderPage();

        var line = Chart(Card(cut, "Well-being"), "Overall (1–5)").QuerySelector(".chart__line")!.GetAttribute("d")!;

        Assert.Equal(2, line.Count(c => c == 'M'));
    }

    [Fact]
    public void Sleep_duration_shows_hours_in_title_and_summary()
    {
        Seed(D(10, 27), new SleepPayload { DurationMinutes = 450 });
        var cut = RenderPage();

        var chart = Chart(Card(cut, "Sleep"), "Sleep duration (h)");

        Assert.Equal("Recorded on 1 of 30 days · lowest 7.5\u00A0h · highest 7.5\u00A0h · average 7.5\u00A0h", Summary(chart));
    }

    [Fact]
    public async Task Numbers_in_paths_stay_invariant_and_texts_follow_the_language()
    {
        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });
        Seed(D(10, 27), new SleepPayload { DurationMinutes = 450 });
        Seed(D(10, 26), new SleepPayload { DurationMinutes = 400 });
        var cut = RenderPage();

        var chart = Chart(Card(cut, "Schlaf"), "Schlafdauer (h)");

        Assert.Contains("7,5\u00A0h", Summary(chart));
        Assert.DoesNotContain(',', chart.QuerySelector(".chart__bar")!.GetAttribute("d")!);
        Assert.Contains(".", chart.QuerySelector(".chart__bar")!.GetAttribute("d")!);
    }

    [Fact]
    public void Chart_ids_are_unique_and_the_markup_carries_no_colour_of_its_own()
    {
        Seed(D(10, 27), new EnergyPayload { Overall = 3, Energy = 4, Mood = 5 });
        var cut = RenderPage();

        var ids = cut.FindAll(".chart [id]").Select(e => e.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.NotEmpty(ids);
        Assert.All(cut.FindAll(".chart .chart__plot"), svg =>
        {
            foreach (var id in svg.GetAttribute("aria-labelledby")!.Split(' '))
            {
                Assert.NotNull(cut.Find($"#{id}"));
            }
        });
        var html = string.Concat(cut.FindAll(".history-module").Select(m => m.OuterHtml));
        Assert.DoesNotContain("--color", html);
        Assert.DoesNotContain("fill=\"#", html);
        Assert.DoesNotContain("stroke=\"#", html);
        Assert.DoesNotContain("rgb", html);
    }

    // --- marker rows -----------------------------------------------------------------------------------------

    [Fact]
    public void Yes_and_no_answers_are_filled_and_hollow_dots_and_the_hint_explains_the_ring()
    {
        Seed(D(10, 26), new HydrationPayload { FluidSufficient = true });
        Seed(D(10, 27), new HydrationPayload { FluidSufficient = false });
        var cut = RenderPage();

        var card = Card(cut, "Fluids & salt");

        Assert.Single(card.QuerySelectorAll(".markers__row"));
        Assert.Equal("Enough fluids: yes on 1 day, no on 1 of 30 days", card.QuerySelector(".markers__strip")!.GetAttribute("aria-label"));
        Assert.Contains("A hollow dot means", card.QuerySelector(".markers__hint")!.TextContent);
        Assert.DoesNotContain("markers__strip--dense", card.QuerySelector(".markers__strip")!.ClassName);

        // Over 30 days a ring would not fit a slot; a "no" becomes a smaller dot and the hint says so.
        ChooseRange(cut, "90 days");

        card = Card(cut, "Fluids & salt");
        Assert.Contains("markers__strip--dense", card.QuerySelector(".markers__strip")!.ClassName);
        Assert.Contains("A small dot means", card.QuerySelector(".markers__hint")!.TextContent);
    }

    [Fact]
    public void Fluid_intake_is_drawn_in_litres_without_repeating_the_unit_of_the_field_label()
    {
        Seed(D(10, 27), new HydrationPayload { FluidMilliliters = 1500 });
        var cut = RenderPage();

        var chart = Chart(Card(cut, "Fluids & salt"), "Fluid intake (l)");

        Assert.Equal("Recorded on 1 of 30 days · lowest 1.5\u00A0l · highest 1.5\u00A0l · average 1.5\u00A0l", Summary(chart));
    }

    [Fact]
    public void From_five_rows_the_most_frequent_four_show_and_a_button_reveals_the_rest()
    {
        Seed(D(10, 27), new MovementPayload { Activities = [Item("walking"), Item("cycling"), Item("stretching"), Item("physiotherapy"), Item("household")] });
        Seed(D(10, 26), new MovementPayload { Activities = [Item("household")] });
        var cut = RenderPage();
        var card = Card(cut, "Movement");

        Assert.Equal(4, card.QuerySelectorAll(".markers__row").Length);
        Assert.Equal("Housework", card.QuerySelector(".markers__row .markers__label")!.TextContent);
        var more = card.QuerySelector(".markers__more")!;
        Assert.Equal("More (1)", more.TextContent);

        more.Click();

        Assert.Equal(5, Card(cut, "Movement").QuerySelectorAll(".markers__row").Length);
        Assert.Equal("true", Card(cut, "Movement").QuerySelector(".markers__more")!.GetAttribute("aria-expanded"));
    }

    private static ActivityItem Item(string id) => new() { TagId = id };

    [Fact]
    public async Task A_hidden_tag_keeps_its_name_and_an_unknown_id_gets_a_neutral_text()
    {
        Seed(D(10, 27), new MovementPayload { Activities = [Item("walking"), Item("gone-after-restore")] });
        await Settings.SetTagHiddenAsync(ModuleId.Movement, "activities", "walking", hidden: true);
        var cut = RenderPage();

        var labels = Card(cut, "Movement").QuerySelectorAll(".markers__label").Select(l => l.TextContent).ToList();

        Assert.Contains("Walking", labels);
        Assert.Contains("Unknown entry", labels);
    }

    [Fact]
    public void A_note_is_marked_and_only_its_preview_reaches_the_day_ruler()
    {
        Seed(D(10, 27), new NotePayload { Text = "Doctor in the morning, then tired and lay down the whole evening" });
        var cut = RenderPage();

        var card = Card(cut, "Note");
        var row = card.QuerySelector(".markers__row")!;

        Assert.Equal("Note recorded", card.QuerySelector(".markers__label")!.TextContent);
        var notes = System.Text.Json.JsonSerializer.Deserialize<string[]>(row.GetAttribute("data-ruler-notes")!)!;
        Assert.Equal("Doctor in the morning, then tired and…", notes[^2]);
        Assert.Equal("", notes[^1]);
        Assert.DoesNotContain("whole evening", cut.Markup);
    }

    [Fact]
    public void Marker_rows_other_than_the_note_carry_no_texts()
    {
        Seed(D(10, 27), new HydrationPayload { FluidSufficient = true });
        var cut = RenderPage();

        Assert.All(cut.FindAll(".markers__row"), r => Assert.Null(r.GetAttribute("data-ruler-notes")));
    }

    // --- back to top -----------------------------------------------------------------------------------------

    [Fact]
    public void The_page_offers_a_way_back_to_its_top_that_starts_hidden_and_inert()
    {
        var module = JSInterop.SetupModule("./_content/Neapnote.Ui/js/backtotop.js");
        module.Mode = JSRuntimeMode.Loose;
        var cut = RenderPage();

        var button = cut.Find("button.back-to-top");

        Assert.Equal("Back to top", button.GetAttribute("aria-label"));
        Assert.Equal("true", button.GetAttribute("aria-hidden"));
        Assert.Equal("-1", button.GetAttribute("tabindex"));
        Assert.True(button.HasAttribute("inert"));
        // The spacer keeps the end of the page clear of the button.
        Assert.Equal("back-to-top-spacer", button.PreviousElementSibling?.ClassName);
        Assert.Equal("-1", cut.Find("h1#history-title").GetAttribute("tabindex"));
        cut.WaitForAssertion(() => Assert.Equal("history-title", Assert.Single(module.Invocations["attach"]).Arguments[1]), Timeout);
    }

    // --- symptoms --------------------------------------------------------------------------------------------

    private void SeedSymptoms()
    {
        Seed(D(10, 25), new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog", Intensity = 4 }, new SymptomItem { TagId = "fatigue", Intensity = 7 }] });
        Seed(D(10, 26), new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue", Intensity = 2 }] });
        Seed(D(10, 27), new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog" }] });
    }

    [Fact]
    public void Symptoms_always_show_the_strongest_value_and_the_count_and_offer_a_chip_per_symptom()
    {
        SeedSymptoms();
        var cut = RenderPage();
        var card = Card(cut, "Symptoms");

        Assert.Equal(["Strength of the strongest symptom (0–10)", "Number of symptoms"], card.QuerySelectorAll(".chart__title").Select(t => t.TextContent));
        // Most frequent first; both occur on two days, so the catalog order (fatigue first) decides.
        Assert.Equal(["Fatigue", "Brain fog"], card.QuerySelectorAll(".chip").Select(c => c.TextContent));
        Assert.All(card.QuerySelectorAll(".chip"), c => Assert.Equal("false", c.GetAttribute("aria-pressed")));
    }

    [Fact]
    public void A_chip_adds_the_strength_of_one_symptom_as_a_further_line_and_a_second_tap_removes_it()
    {
        SeedSymptoms();
        var cut = RenderPage();

        cut.FindAll(".chip").Single(c => c.TextContent == "Brain fog").Click();

        var card = Card(cut, "Symptoms");
        Assert.Equal(["Strength of the strongest symptom (0–10)", "Number of symptoms", "Brain fog: strength (0–10)"], card.QuerySelectorAll(".chart__title").Select(t => t.TextContent));
        Assert.Equal(["Fatigue"], card.QuerySelectorAll(".chip[aria-pressed=false]").Select(c => c.TextContent));
        Assert.Equal(["Brain fog"], card.QuerySelectorAll(".chip[aria-pressed=true]").Select(c => c.TextContent));
        // Brain fog without a strength on the 27th is a gap, not 0: one recorded day of 30.
        Assert.Equal("Recorded on 1 of 30 days · lowest 4 · highest 4 · average 4", Summary(Chart(card, "Brain fog: strength (0–10)")));

        cut.FindAll(".chip").Single(c => c.GetAttribute("aria-pressed") == "true").Click();

        Assert.Equal(2, Card(cut, "Symptoms").QuerySelectorAll(".chart__title").Length);
    }

    [Fact]
    public void The_chosen_symptom_line_appears_only_in_the_symptoms_card()
    {
        SeedSymptoms();
        Seed(D(10, 27), new EnergyPayload { Overall = 4 });
        Seed(D(10, 27), new SleepPayload { Quality = 3 });
        var cut = RenderPage();

        cut.FindAll(".chip").Single(c => c.TextContent == "Brain fog").Click();

        var withLine = cut.FindAll(".history-module")
            .Where(card => card.QuerySelectorAll(".chart__title").Any(t => t.TextContent.StartsWith("Brain fog", StringComparison.Ordinal)))
            .ToList();
        Assert.Single(withLine);
        Assert.Contains("Symptoms", withLine[0].QuerySelector("h3")!.TextContent);
    }

    [Fact]
    public void The_symptom_choice_is_not_stored()
    {
        SeedSymptoms();
        var cut = RenderPage();
        cut.FindAll(".chip").First().Click();
        var writes = Repository.Writes;

        cut.FindAll(".chip")[1].Click();

        // Only the session remembers it: nothing was written.
        Assert.Equal(writes, Repository.Writes);
        Assert.Equal("brainFog", Services.GetRequiredService<HistorySession>().Symptom);
    }

    [Fact]
    public async Task A_hidden_symptom_stays_selectable_with_its_name()
    {
        SeedSymptoms();
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "fatigue", hidden: true);
        var cut = RenderPage();

        Assert.Contains("Fatigue", Card(cut, "Symptoms").QuerySelectorAll(".chip").Select(c => c.TextContent));
    }

    // --- tables ----------------------------------------------------------------------------------------------

    [Fact]
    public void The_table_is_not_rendered_until_it_is_opened()
    {
        Seed(D(10, 27), new EnergyPayload { Overall = 3 });
        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".values__table"));
        var toggle = cut.Find(".history-module__table-toggle");
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Equal("Show values as table", toggle.TextContent);

        toggle.Click();

        Assert.Single(cut.FindAll(".values__table"));
        Assert.Equal("true", cut.Find(".history-module__table-toggle").GetAttribute("aria-expanded"));
        Assert.Equal("Hide table", cut.Find(".history-module__table-toggle").TextContent);
    }

    [Fact]
    public void The_table_lists_the_newest_day_first_marks_gaps_with_a_dash_and_names_crash_days()
    {
        Seed(D(10, 27), new EnergyPayload { Overall = 3, Mood = 8 });
        Seed(D(10, 26), new EnergyPayload { Overall = 2 });
        SeedCrash(At(10, 27, 6), At(10, 27, 8));
        var cut = RenderPage();

        cut.Find(".history-module__table-toggle").Click();

        var table = cut.Find(".values__table");
        var headers = table.QuerySelectorAll("thead th").Select(h => h.TextContent).ToList();
        Assert.Equal(["Day", "Overall (1–5)", "Mood (0–10)"], headers);
        var rows = table.QuerySelectorAll("tbody tr").ToList();
        Assert.Equal(30, rows.Count);
        Assert.StartsWith("Wed Oct 28", rows[0].QuerySelector("th")!.TextContent);
        Assert.Equal(["–", "–"], rows[0].QuerySelectorAll("td").Select(c => c.TextContent));
        Assert.Contains("Tue Oct 27", rows[1].QuerySelector("th")!.TextContent);
        Assert.Contains("Crash", rows[1].QuerySelector("th")!.TextContent);
        Assert.Equal(["3", "8"], rows[1].QuerySelectorAll("td").Select(c => c.TextContent));
        Assert.Equal(["2", "–"], rows[2].QuerySelectorAll("td").Select(c => c.TextContent));
        Assert.DoesNotContain("Crash", rows[0].QuerySelector("th")!.TextContent);
    }

    // --- folded figures, ruler data, help, notes ------------------------------------------------------------

    [Fact]
    public void The_figures_are_folded_by_default_open_with_the_title_and_the_sentence_stays_for_screen_readers()
    {
        Seed(D(10, 26), new EnergyPayload { Overall = 1 });
        Seed(D(10, 27), new EnergyPayload { Overall = 3 });
        var cut = RenderPage();
        var chart = Chart(Card(cut, "Well-being"), "Overall (1–5)");

        Assert.Empty(chart.QuerySelectorAll(".chart__fact"));
        var head = chart.QuerySelector(".chart__head")!;
        Assert.Equal("false", head.GetAttribute("aria-expanded"));
        Assert.Equal("Recorded on 2 of 30 days · lowest 1 · highest 3 · average 2", Summary(chart));

        head.Click();

        chart = Chart(Card(cut, "Well-being"), "Overall (1–5)");
        Assert.Equal("true", chart.QuerySelector(".chart__head")!.GetAttribute("aria-expanded"));
        Assert.Equal(["Days recorded", "Lowest", "Highest", "Average"], chart.QuerySelectorAll(".chart__fact dt").Select(t => t.TextContent));
        Assert.Equal(["2 of 30", "1", "3", "2"], chart.QuerySelectorAll(".chart__fact dd").Select(t => t.TextContent));
    }

    [Fact]
    public void The_card_carries_what_the_day_ruler_reads()
    {
        Seed(D(10, 27), new EnergyPayload { Overall = 3 });
        Seed(D(10, 26), new EnergyPayload { Overall = 2 });
        Seed(D(10, 27), new SleepPayload { DurationMinutes = 450 });
        SeedCrash(At(10, 26, 6), At(10, 26, 8));
        var cut = RenderPage();

        var card = Card(cut, "Well-being");
        Assert.NotNull(card.GetAttribute("data-ruler"));
        Assert.Equal("2026-09-29", card.GetAttribute("data-ruler-from"));
        Assert.Equal("30", card.GetAttribute("data-ruler-days"));
        var dates = card.GetAttribute("data-ruler-dates")!.Split('|');
        Assert.Equal(30, dates.Length);
        Assert.Equal("Tue Sep 29", dates[0]);
        Assert.Equal("Wed Oct 28", dates[29]);
        Assert.Equal(".", card.GetAttribute("data-ruler-decimal"));
        Assert.Equal(",", card.GetAttribute("data-ruler-group"));
        Assert.Equal("27", card.GetAttribute("data-ruler-crash"));
        var values = Chart(card, "Overall (1–5)").GetAttribute("data-ruler-values")!.Split(',');
        Assert.Equal(30, values.Length);
        Assert.Equal(["2", "3", ""], values[27..30]);
        Assert.Equal("Overall", Chart(card, "Overall (1–5)").GetAttribute("data-ruler-label"));
        Assert.Equal("h", Chart(Card(cut, "Sleep"), "Sleep duration (h)").GetAttribute("data-ruler-unit"));
        Assert.Equal("7.5", Chart(Card(cut, "Sleep"), "Sleep duration (h)").GetAttribute("data-ruler-values")!.Split(',')[28]);
        Assert.NotEmpty(card.QuerySelectorAll("[data-ruler-plot] .ruler"));
        Assert.NotNull(card.QuerySelector(".ruler-pop"));
    }

    [Fact]
    public void The_ruler_names_the_strongest_symptom_of_each_day_and_the_table_gets_a_which_column()
    {
        SeedSymptoms();
        var cut = RenderPage();

        var card = Card(cut, "Symptoms");
        var notes = System.Text.Json.JsonSerializer.Deserialize<string[]>(Chart(card, "Strength of the strongest symptom (0–10)").GetAttribute("data-ruler-notes")!)!;
        // The 25th: fatigue 7 beats brain fog 4. The 26th: fatigue. The 27th: brain fog without a strength names nothing.
        Assert.Equal(["Fatigue", "Fatigue", ""], notes[26..29]);

        card.QuerySelector(".history-module__table-toggle")!.Click();

        var headers = Card(cut, "Symptoms").QuerySelectorAll("thead th").Select(h => h.TextContent).ToList();
        Assert.Equal(["Day", "Strength of the strongest symptom (0–10)", "Which", "Number of symptoms"], headers);
    }

    [Fact]
    public async Task Titles_and_labels_carry_their_help_target_where_there_is_one()
    {
        Seed(D(10, 27), new SleepPayload { Awakenings = 1, DurationMinutes = 400 });
        Seed(D(10, 27), new MovementPayload { Activities = [Item("walking")] });
        Seed(D(10, 27), new HydrationPayload { FluidSufficient = true });
        await Settings.AddCustomTagAsync(ModuleId.Movement, "activities", "Yoga", [], "Slow stretching.");
        var cut = RenderPage();

        Assert.Equal("ModuleHelp_Sleep", Card(cut, "Sleep").QuerySelector("h3")!.GetAttribute("data-help"));
        Assert.Equal("SleepHelp_Awakenings", Chart(Card(cut, "Sleep"), "Times woken up").QuerySelector(".chart__head")!.GetAttribute("data-help"));
        Assert.Null(Chart(Card(cut, "Sleep"), "Sleep duration (h)").QuerySelector(".chart__head")!.GetAttribute("data-help"));
        Assert.Equal("MovementTagHelp_Walking", Card(cut, "Movement").QuerySelector(".markers__label")!.GetAttribute("data-help"));
        Assert.Equal("HydrationHelp_FluidSufficient", Card(cut, "Fluids & salt").QuerySelector(".markers__label")!.GetAttribute("data-help"));
    }

    [Fact]
    public void Rows_without_a_yes_no_question_say_what_a_dot_means_and_yes_no_rows_keep_their_hint()
    {
        Seed(D(10, 27), new MovementPayload { Activities = [Item("walking")] });
        Seed(D(10, 27), new HydrationPayload { FluidSufficient = false });
        var cut = RenderPage();

        Assert.Contains("A dot marks a day with an entry", Card(cut, "Movement").QuerySelector(".markers__hint")!.TextContent);
        Assert.Contains("A hollow dot means", Card(cut, "Fluids & salt").QuerySelector(".markers__hint")!.TextContent);
        Assert.Equal("1", Card(cut, "Fluids & salt").QuerySelector("[data-ruler-marks]")!.GetAttribute("data-ruler-yesno"));
        Assert.Null(Card(cut, "Movement").QuerySelector("[data-ruler-marks]")!.GetAttribute("data-ruler-yesno"));
    }

    [Fact]
    public void The_charts_part_has_its_own_heading_with_the_range_and_crash_list_below_it()
    {
        var cut = RenderPage();

        var charts = cut.Find(".history-charts");
        Assert.Equal("Charts", charts.QuerySelector("h2")!.TextContent);
        Assert.NotNull(charts.QuerySelector(".history-range"));
        Assert.NotNull(charts.QuerySelector(".history-crashes"));
        Assert.Empty(cut.FindAll(".cal .history-range"));
    }

    // --- Health Connect ------------------------------------------------------------------------------------------

    private static Neapnote.Core.Health.HealthValue Hc(double value) => new(value, FakeHealthSource.Watch);

    [Fact]
    public void Health_values_follow_the_own_series_under_a_quiet_line_and_name_their_source_in_the_ruler()
    {
        EnableHealthConnect();
        Seed(D(10, 27), new SleepPayload { Quality = 4 });
        HealthDays.Days[D(10, 27)] = new Neapnote.Core.Health.HealthDay(D(10, 27))
        {
            Sleep = new Neapnote.Core.Health.SleepSummary(TimeSpan.FromMinutes(434), TimeSpan.FromMinutes(460),
                new Dictionary<Neapnote.Core.Health.SleepStageKind, TimeSpan>
                {
                    [Neapnote.Core.Health.SleepStageKind.Deep] = TimeSpan.FromMinutes(80),
                    [Neapnote.Core.Health.SleepStageKind.Light] = TimeSpan.FromMinutes(223),
                },
                At(10, 26, 22), At(10, 27, 6), FakeHealthSource.Watch),
            Steps = Hc(3619),
        };

        var cut = RenderPage();

        var sleep = Card(cut, "Sleep");
        var section = sleep.QuerySelector(".history-health")!;
        Assert.Equal("From Health Connect", section.QuerySelector(".history-health__title")!.TextContent);
        var chart = section.QuerySelector(".chart")!;
        Assert.Equal("Sleep (h)", chart.QuerySelector(".chart__title")!.TextContent);
        Assert.Equal("Sleep (Health Connect)", chart.GetAttribute("data-ruler-label"));
        var notes = System.Text.Json.JsonSerializer.Deserialize<string[]>(chart.GetAttribute("data-ruler-notes")!)!;
        Assert.Equal("Deep\u00A01\u00A0h\u00A020\u00A0min · Light\u00A03\u00A0h\u00A043\u00A0min", notes[^2]);
        // The own series come first, then the section.
        Assert.Null(sleep.QuerySelectorAll(".chart").First().Closest(".history-health"));

        // Movement has no entries, only steps from Health Connect: it still gets its card.
        var movement = Card(cut, "Movement");
        Assert.Equal("Steps", movement.QuerySelector(".history-health .chart__title")!.TextContent);
        Assert.Contains("3,619", Summary(movement.QuerySelector(".history-health .chart")!));
    }

    [Fact]
    public void Switched_off_the_kept_health_values_stay_hidden()
    {
        Seed(D(10, 27), new SleepPayload { Quality = 4 });
        HealthDays.Days[D(10, 27)] = new Neapnote.Core.Health.HealthDay(D(10, 27)) { RestingHeartRate = Hc(58), MaxHeartRate = Hc(141) };

        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".history-heart"));
        Assert.DoesNotContain("Health Connect", cut.Markup);
    }

    [Fact]
    public void Heart_values_get_a_card_of_their_own_after_the_modules_with_a_ring_for_values_outside()
    {
        EnableHealthConnect();
        Seed(D(10, 27), new SleepPayload { Quality = 4 });
        HealthDays.Days[D(10, 26)] = new Neapnote.Core.Health.HealthDay(D(10, 26)) { RestingHeartRate = Hc(38) };
        HealthDays.Days[D(10, 27)] = new Neapnote.Core.Health.HealthDay(D(10, 27)) { RestingHeartRate = Hc(58), MaxHeartRate = Hc(141) };

        var cut = RenderPage();

        var cards = cut.FindAll(".history-modules > section");
        var heart = cards[^1];
        Assert.Contains("history-heart", heart.ClassName);
        Assert.Equal("Heart", heart.QuerySelector("h3")!.TextContent);
        Assert.Equal("Automatically from Health Connect", heart.QuerySelector(".history-heart__subtitle")!.TextContent);
        Assert.Equal(["Resting heart rate (bpm)", "Highest heart rate (bpm)"],
            heart.QuerySelectorAll(".chart__title").Select(t => t.TextContent));
        Assert.Single(heart.QuerySelectorAll(".chart__outside--hole"));
        Assert.Contains("A ring on the edge marks a value outside the scale", heart.TextContent);

        heart.QuerySelector(".history-module__table-toggle")!.Click();
        var table = cut.Find(".history-heart table");
        Assert.Contains("Resting heart rate (Health Connect)", table.TextContent);
        Assert.Contains("38\u00A0bpm", table.TextContent);
    }

    [Fact]
    public void Without_health_values_there_is_no_section_and_no_heart_card()
    {
        Seed(D(10, 27), new SleepPayload { Quality = 4 });

        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".history-health"));
        Assert.Empty(cut.FindAll(".history-heart"));
    }
}
