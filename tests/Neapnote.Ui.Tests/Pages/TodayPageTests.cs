using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

public class TodayPageTests : UiTestContext
{
    private static readonly DateOnly Today = new(2026, 10, 28);
    private static readonly TimeSpan SaveTimeout = TimeSpan.FromSeconds(5);

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private async Task EnableAsync(DetailLevel level, params ModuleId[] enabled)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = enabled.Contains(m.Module), DetailLevel = level })
            .ToList());
    }

    private IRenderedComponent<Home> RenderHome(string? day = null)
    {
        if (day is not null)
        {
            Navigation.NavigateTo($"/?day={day}");
        }

        var cut = Render<Home>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("main.page")));
        return cut;
    }

    private void Seed(DateOnly day, ModulePayload payload)
    {
        var entry = Entry.Create(day, payload, Clock);
        EntryRepository.Entries[entry.Id] = entry;
    }

    private static IElement Card(IRenderedComponent<Home> cut, string title) =>
        cut.FindAll("section.card").Single(c => c.QuerySelector(".card__title")!.TextContent == title);

    private static string[] Titles(IRenderedComponent<Home> cut) =>
        cut.FindAll(".card__title").Select(t => t.TextContent).ToArray();

    private static void Eventually(IRenderedComponent<Home> cut, Action assertion) =>
        cut.WaitForSaved(assertion, SaveTimeout);

    private ModulePayload StoredPayload(ModuleId module, DateOnly day) =>
        EntryRepository.Entries.Values.Single(e => e.Module == module && e.Day == day).Payload;

    [Fact]
    public async Task Only_enabled_modules_show_in_the_persons_order()
    {
        var cut = RenderHome();
        Assert.Equal(["Well-being", "Sleep", "Exertion", "Crash"], Titles(cut));

        await EnableAsync(DetailLevel.Minimal, ModuleId.Strain, ModuleId.Pain, ModuleId.Energy, ModuleId.Crash);

        cut.WaitForAssertion(() => Assert.Equal(["Well-being", "Exertion", "Crash", "Pain"], Titles(cut)));
    }

    [Fact]
    public async Task Opening_reads_the_day_and_the_day_before_once_each()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Energy, ModuleId.Sleep, ModuleId.Strain, ModuleId.Pain,
            ModuleId.Hydration, ModuleId.Crash);
        Seed(Today.AddDays(-1), new EnergyPayload { Overall = 3 });
        Seed(Today.AddDays(-1), new SleepPayload { Quality = 4 });
        EntryRepository.RangeQueries.Clear();

        var cut = RenderHome();
        cut.WaitForAssertion(() => Assert.Equal(5, cut.FindAll("section.card").Count(c => c.QuerySelector(".card__title")!.TextContent != "Crash")));

        // Every card asks for the day before ("as yesterday"); they share one load. Wider ranges are the tag favorites.
        Assert.Equal(
            [(Today.AddDays(-1), Today.AddDays(-1)), (Today, Today)],
            EntryRepository.RangeQueries.Where(q => q.From == q.To).Order());
    }

    [Fact]
    public async Task Without_enabled_modules_a_hint_points_to_the_settings()
    {
        await EnableAsync(DetailLevel.Minimal);

        var cut = RenderHome();

        Assert.Empty(Titles(cut));
        Assert.Contains("choose them in the settings", cut.Markup);
    }

    [Fact]
    public async Task A_minimal_check_in_of_all_modules_needs_at_most_five_taps()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Energy, ModuleId.Sleep, ModuleId.Symptoms, ModuleId.Strain);
        var cut = RenderHome();
        var taps = 0;

        Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[3].Click();
        taps++;
        Card(cut, "Sleep").QuerySelectorAll("[role=radio]")[2].Click();
        taps++;
        Card(cut, "Symptoms").QuerySelectorAll(".tag-chip").Single(c => c.TextContent == "Fatigue").Click();
        taps++;
        Card(cut, "Symptoms").QuerySelectorAll(".intensity-buttons [role=radio]")[1].Click();
        taps++;
        Card(cut, "Exertion").QuerySelector("input[type=range]")!.Input(6);
        taps++;

        Eventually(cut, () => Assert.Equal(4, EntryRepository.Entries.Count));
        Assert.True(taps <= 5);
        Assert.All(EntryRepository.Entries.Values, e => Assert.Equal(Today, e.Day));
        Assert.Equal(4, ((EnergyPayload)StoredPayload(ModuleId.Energy, Today)).Overall);
        Assert.Equal(3, ((SleepPayload)StoredPayload(ModuleId.Sleep, Today)).Quality);
        var symptom = Assert.Single(((SymptomsPayload)StoredPayload(ModuleId.Symptoms, Today)).Items!);
        Assert.Equal(("fatigue", 6), (symptom.TagId, symptom.Intensity));
        Assert.Equal(6, ((StrainPayload)StoredPayload(ModuleId.Strain, Today)).Overall);
    }

    [Fact]
    public void The_default_modules_need_two_taps()
    {
        var cut = RenderHome();

        Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[1].Click();
        Card(cut, "Sleep").QuerySelectorAll("[role=radio]")[1].Click();

        Eventually(cut, () => Assert.Equal(2, EntryRepository.Entries.Count));
    }

    [Fact]
    public void Changes_are_saved_and_clearing_every_value_deletes_the_entry()
    {
        var cut = RenderHome();

        Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[3].Click();
        Eventually(cut, () => Assert.Single(EntryRepository.Entries));
        Eventually(cut, () => Assert.Contains("Saved", Card(cut, "Well-being").TextContent));

        Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[3].Click();
        Eventually(cut, () => Assert.Empty(EntryRepository.Entries));
    }

    [Fact]
    public void A_stored_entry_is_shown()
    {
        Seed(Today, new EnergyPayload { Overall = 2 });

        var cut = RenderHome();

        Assert.Equal("true", Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[1].GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task Leaving_the_page_saves_a_pending_change_at_once()
    {
        var cut = RenderHome();
        Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[4].Click();
        Assert.Empty(EntryRepository.Entries);

        await DisposeComponentsAsync();

        Assert.Single(EntryRepository.Entries);
    }

    [Fact]
    public async Task The_well_being_labels_carry_their_help_target()
    {
        await EnableAsync(DetailLevel.Standard, ModuleId.Energy);
        var cut = RenderHome();

        var labels = Card(cut, "Well-being").QuerySelectorAll(".scale-slider__label[data-help]");

        Assert.Equal(["Overall", "Energy", "Mood"], labels.Select(l => l.TextContent));
        Assert.Equal(["EnergyHelp_Overall", "EnergyHelp_Energy", "EnergyHelp_Mood"], labels.Select(l => l.GetAttribute("data-help")));
        Assert.Equal("ModuleHelp_Energy", Card(cut, "Well-being").QuerySelector(".card__title")!.GetAttribute("data-help"));
    }

    [Fact]
    public async Task Fields_that_need_a_definition_carry_their_help_target_and_self_explaining_ones_do_not()
    {
        await EnableAsync(DetailLevel.Detailed, ModuleId.Sleep, ModuleId.Strain, ModuleId.Hydration);
        var cut = RenderHome();

        Assert.Equal(["SleepHelp_Awakenings"], Card(cut, "Sleep").QuerySelectorAll(".number-field__label[data-help]").Select(l => l.GetAttribute("data-help")));
        Assert.Equal(["HydrationHelp_FluidSufficient", "HydrationHelp_SaltSufficient"], Card(cut, "Fluids & salt").QuerySelectorAll(".yes-no-field__label[data-help]").Select(l => l.GetAttribute("data-help")));
        // Overall exertion, sleep duration and fluid amount explain themselves.
        Assert.Equal(["StrainHelp_Physical", "StrainHelp_Cognitive", "StrainHelp_Emotional"],
            Card(cut, "Exertion").QuerySelectorAll(".scale-slider__label[data-help]").Select(l => l.GetAttribute("data-help")));
        Assert.Empty(Card(cut, "Sleep").QuerySelectorAll(".scale-slider__label[data-help]"));
    }

    [Fact]
    public async Task The_detail_level_controls_the_fields()
    {
        await EnableAsync(DetailLevel.Detailed, ModuleId.Energy, ModuleId.Sleep);
        var cut = RenderHome();

        Assert.Equal(2, Card(cut, "Well-being").QuerySelectorAll("input[type=range]").Length);
        Assert.Single(Card(cut, "Sleep").QuerySelectorAll("input[type=range]"));
        Assert.NotNull(Card(cut, "Sleep").QuerySelector(".number-field"));

        await EnableAsync(DetailLevel.Minimal, ModuleId.Energy, ModuleId.Sleep);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(Card(cut, "Well-being").QuerySelectorAll("input[type=range]"));
            Assert.Null(Card(cut, "Sleep").QuerySelector(".number-field"));
        });
    }

    [Fact]
    public async Task Sleep_duration_is_a_quarter_hour_slider_up_to_fourteen_hours()
    {
        await EnableAsync(DetailLevel.Standard, ModuleId.Sleep);
        var cut = RenderHome();
        var slider = Card(cut, "Sleep").QuerySelector("input[type=range]")!;

        Assert.Equal(("0", "840", "15"), (slider.GetAttribute("min"), slider.GetAttribute("max"), slider.GetAttribute("step")));
        Assert.Equal("–", Card(cut, "Sleep").QuerySelector("output")!.TextContent);

        slider.Input(450);

        Assert.Equal("7 h 30 min", Card(cut, "Sleep").QuerySelector("output")!.TextContent);
        Eventually(cut, () => Assert.Equal(450, ((SleepPayload)StoredPayload(ModuleId.Sleep, Today)).DurationMinutes));
    }

    [Fact]
    public void Same_as_yesterday_fills_an_empty_card_and_is_offered_for_sleep_too()
    {
        Seed(Today.AddDays(-1), new EnergyPayload { Overall = 5 });
        Seed(Today.AddDays(-1), new SleepPayload { Quality = 3 });
        var cut = RenderHome();

        var buttons = cut.FindAll("button").Where(b => b.TextContent == "Same as yesterday").ToList();
        Assert.Equal(2, buttons.Count);
        Assert.Contains(buttons[0], Card(cut, "Well-being").QuerySelectorAll("button"));
        Assert.Contains(buttons[1], Card(cut, "Sleep").QuerySelectorAll("button"));

        buttons[0].Click();

        Assert.Equal("true", Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[4].GetAttribute("aria-checked"));
        Assert.Equal(5, ((EnergyPayload)StoredPayload(ModuleId.Energy, Today)).Overall);
        Assert.DoesNotContain(Card(cut, "Well-being").QuerySelectorAll("button"), b => b.TextContent == "Same as yesterday");
    }

    [Fact]
    public void Same_as_yesterday_returns_when_the_card_is_emptied_again_and_fills_it()
    {
        Seed(Today.AddDays(-1), new EnergyPayload { Overall = 5 });
        Seed(Today, new EnergyPayload { Overall = 2 });
        var cut = RenderHome();
        var button = () => Card(cut, "Well-being").QuerySelectorAll("button").SingleOrDefault(b => b.TextContent == "Same as yesterday");
        Assert.Null(button());

        Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[3].Click();
        Assert.Null(button());
        // Tapping the chosen value again clears it, leaving the card empty.
        Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[3].Click();

        Assert.NotNull(button());

        button()!.Click();

        Eventually(cut, () => Assert.Equal(5, ((EnergyPayload)StoredPayload(ModuleId.Energy, Today)).Overall));
        Assert.Null(button());
    }

    [Fact]
    public void When_filling_in_an_earlier_day_the_copy_button_names_the_day_it_copies_from()
    {
        Seed(new DateOnly(2026, 9, 4), new EnergyPayload { Overall = 4 });
        Seed(Today.AddDays(-1), new EnergyPayload { Overall = 2 });

        var earlier = RenderHome("2026-09-05");
        var labels = earlier.FindAll("button.button--ghost").Select(b => b.TextContent.Trim()).ToList();

        Assert.Contains("Same as September 4", labels);
        Assert.DoesNotContain("Same as yesterday", labels);

        var today = RenderHome("2026-10-28");

        Assert.Contains(today.FindAll("button.button--ghost"), b => b.TextContent.Trim() == "Same as yesterday");
    }

    [Fact]
    public void Same_as_yesterday_is_not_offered_when_the_card_has_values()
    {
        Seed(Today.AddDays(-1), new EnergyPayload { Overall = 5 });
        Seed(Today, new EnergyPayload { Overall = 1 });

        var cut = RenderHome();

        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent == "Same as yesterday");
    }

    [Fact]
    public async Task Same_as_yesterday_disappears_after_the_first_change()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Strain);
        Seed(Today.AddDays(-1), new StrainPayload { Overall = 8 });
        var cut = RenderHome();

        Card(cut, "Exertion").QuerySelector("input[type=range]")!.Input(2);

        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent == "Same as yesterday");
    }

    [Fact]
    public void Previous_day_navigates_and_next_day_is_disabled_today()
    {
        var cut = RenderHome();
        var nav = () => cut.Find(".day-bar").QuerySelectorAll(".icon-button");
        Assert.True(nav()[1].HasAttribute("disabled"));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent == "Today");

        nav()[0].Click();

        Assert.EndsWith("?day=2026-10-27", Navigation.Uri);
    }

    [Fact]
    public void The_screen_follows_navigation_between_days()
    {
        Seed(Today.AddDays(-1), new EnergyPayload { Overall = 2 });
        var cut = RenderHome();
        Assert.Equal("Today", cut.Find("h1").TextContent);

        cut.Find("[aria-label='Previous day']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Tuesday", cut.Find("h1").TextContent);
            Assert.Contains("27", cut.Find("h1").TextContent);
            Assert.Equal("Oct 27", cut.Find(".day-bar__text").TextContent);
            Assert.Equal("true", Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[1].GetAttribute("aria-checked"));
        });

        cut.FindAll("button").Single(b => b.TextContent == "Today").Click();

        cut.WaitForAssertion(() => Assert.Equal("Today", cut.Find("h1").TextContent));
    }

    [Fact]
    public void Another_page_address_does_not_change_the_day()
    {
        var cut = RenderHome("2026-10-20");

        Navigation.NavigateTo("/settings");

        Assert.Contains("Tuesday", cut.Find("h1").TextContent);
        Assert.Contains("2026", cut.Find("h1").TextContent);
    }

    [Fact]
    public void A_past_day_can_be_backfilled_and_offers_a_way_back_to_today()
    {
        var cut = RenderHome("2026-10-20");
        Assert.Contains("Tuesday", cut.Find("h1").TextContent);
        Assert.Contains("2026", cut.Find("h1").TextContent);
        Assert.False(cut.Find("[aria-label='Next day']").HasAttribute("disabled"));

        Card(cut, "Well-being").QuerySelectorAll("[role=radio]")[0].Click();

        Eventually(cut, () => Assert.Equal(1, ((EnergyPayload)StoredPayload(ModuleId.Energy, new DateOnly(2026, 10, 20))).Overall));
        Assert.DoesNotContain(EntryRepository.Entries.Values, e => e.Day == Today);

        cut.FindAll("button").Single(b => b.TextContent == "Today").Click();

        Assert.DoesNotContain("day=", Navigation.Uri);
    }

    [Fact]
    public void Future_days_in_the_address_mean_today()
    {
        var cut = RenderHome("2099-01-01");

        Assert.Equal("Today", cut.Find("h1").TextContent);
        Assert.Equal("Oct 28", cut.Find(".day-bar__text").TextContent);
    }

    [Fact]
    public void The_year_shows_in_the_day_bar_only_for_other_years()
    {
        var cut = RenderHome("2025-12-31");

        Assert.Contains("Wednesday", cut.Find("h1").TextContent);
        Assert.Contains("2025", cut.Find(".day-bar__text").TextContent);
    }

    [Fact]
    public void The_day_picker_is_a_plain_calendar_without_the_marks_of_the_history()
    {
        EntryRepository.Entries[Guid.NewGuid()] = Entry.Create(new DateOnly(2026, 10, 3), new EnergyPayload { Overall = 2 }, Clock);
        var cut = RenderHome("2026-10-03");
        Assert.Empty(cut.FindAll("input[type=date]"));
        Assert.Empty(cut.FindAll("dialog.sheet"));

        cut.Find(".day-bar__input").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("dialog.sheet .cal__grid")));
        Assert.Equal("October 2026", cut.Find("dialog.sheet .cal__title").TextContent);
        Assert.Empty(cut.FindAll("dialog.sheet .cal__legend"));
        Assert.Empty(cut.FindAll("dialog.sheet .cal__tile"));
        Assert.Empty(cut.FindAll("dialog.sheet .cal__crash"));
        Assert.Equal("3", cut.Find("dialog.sheet .day-picker__day--current").TextContent);
    }

    [Fact]
    public void A_day_in_the_picker_opens_at_once_and_closes_the_picker()
    {
        var cut = RenderHome();
        cut.Find(".day-bar__input").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("dialog.sheet .day-picker__day")));
        Assert.DoesNotContain(cut.FindAll("dialog.sheet button"), b => b.TextContent is "Set" or "OK" or "Cancel" or "Clear");

        cut.FindAll("dialog.sheet .day-picker__day").Single(d => d.TextContent == "3").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("dialog.sheet")));
        Assert.Contains("day=2026-10-03", Navigation.Uri);
    }

    [Fact]
    public void Days_after_today_cannot_be_picked()
    {
        var cut = RenderHome();
        cut.Find(".day-bar__input").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("dialog.sheet .day-picker__day")));

        Assert.True(cut.FindAll("dialog.sheet .day-picker__day").Single(d => d.TextContent == "29").HasAttribute("disabled"));
        Assert.False(cut.FindAll("dialog.sheet .day-picker__day").Single(d => d.TextContent == "28").HasAttribute("disabled"));
    }

    [Fact]
    public void Navigating_to_a_day_closes_the_picker()
    {
        var cut = RenderHome();
        cut.Find(".day-bar__input").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("dialog.sheet")));

        Navigation.NavigateTo("?day=2026-10-03");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("dialog.sheet")));
        Assert.Contains("3", cut.Find(".day-bar__text").TextContent);
    }

    [Fact]
    public void The_picker_can_be_closed_without_picking()
    {
        var cut = RenderHome();
        cut.Find(".day-bar__input").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("dialog.sheet")));

        cut.Find("dialog.sheet .day-picker > .button").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("dialog.sheet")));
        Assert.DoesNotContain("day=", Navigation.Uri);
    }

    [Fact]
    public async Task Symptom_intensity_is_a_slider_above_the_minimal_level_and_optional()
    {
        await EnableAsync(DetailLevel.Standard, ModuleId.Symptoms);
        var cut = RenderHome();

        Card(cut, "Symptoms").QuerySelectorAll(".tag-chip").Single(c => c.TextContent == "Brain fog").Click();

        Assert.Single(Card(cut, "Symptoms").QuerySelectorAll("input[type=range]"));
        Assert.Empty(Card(cut, "Symptoms").QuerySelectorAll(".intensity-buttons"));
        Eventually(cut, () => Assert.Null(((SymptomsPayload)StoredPayload(ModuleId.Symptoms, Today)).Items![0].Intensity));
    }

    [Fact]
    public async Task Often_used_symptoms_come_first()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        Seed(Today.AddDays(-3), new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog" }] });

        var cut = RenderHome();

        var chips = Card(cut, "Symptoms").QuerySelectorAll(".tag-chip");
        Assert.Equal(["Brain fog"], chips.Select(c => c.TextContent));
        var more = Card(cut, "Symptoms").QuerySelector(".tag-picker__more")!;
        Assert.Equal("More (8)", more.TextContent.Trim());

        more.Click();

        chips = Card(cut, "Symptoms").QuerySelectorAll(".tag-chip");
        Assert.Equal(9, chips.Length);
        Assert.Equal("Brain fog", chips[0].TextContent);
        Assert.Equal("Fatigue", chips[1].TextContent);
    }

    [Fact]
    public async Task Without_favorites_the_first_six_symptoms_show_and_the_rest_opens_on_demand()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);

        var cut = RenderHome();

        Assert.Equal(6, Card(cut, "Symptoms").QuerySelectorAll(".tag-chip").Length);
        var more = Card(cut, "Symptoms").QuerySelector(".tag-picker__more")!;
        Assert.Equal("More (3)", more.TextContent.Trim());

        more.Click();

        Assert.Equal(9, Card(cut, "Symptoms").QuerySelectorAll(".tag-chip").Length);
    }

    [Fact]
    public async Task A_hidden_symptom_is_not_offered_and_is_not_a_favorite()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        Seed(Today.AddDays(-3), new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog" }] });
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        var cut = RenderHome();

        Card(cut, "Symptoms").QuerySelector(".tag-picker__more")!.Click();
        var chips = Card(cut, "Symptoms").QuerySelectorAll(".tag-chip").Select(c => c.TextContent).ToList();
        Assert.Equal(8, chips.Count);
        Assert.DoesNotContain("Brain fog", chips);
    }

    [Fact]
    public async Task A_hidden_symptom_set_on_the_day_stays_visible_and_can_be_taken_out()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        Seed(Today, new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog", Intensity = 6 }] });
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);
        var cut = RenderHome();
        var chip = () => Card(cut, "Symptoms").QuerySelectorAll(".tag-chip").Single(c => c.TextContent == "Brain fog");
        Assert.Equal("true", chip().GetAttribute("aria-pressed"));

        chip().Click();

        Assert.Equal("false", chip().GetAttribute("aria-pressed"));
        // An empty card deletes its entry.
        Eventually(cut, () => Assert.DoesNotContain(
            EntryRepository.Entries.Values, e => e.Module == ModuleId.Symptoms && e.Day == Today));

        chip().Click();

        Assert.Equal("true", chip().GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task An_old_entry_keeps_showing_a_hidden_symptom_by_name_in_its_intensity_row()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        Seed(Today, new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog", Intensity = 6 }] });
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        var cut = RenderHome();

        Assert.Equal("Brain fog", Card(cut, "Symptoms").QuerySelector(".selected-item__name")!.TextContent);
    }

    [Fact]
    public async Task A_new_tag_named_like_a_hidden_symptom_shows_it_again_selected_instead_of_creating_a_duplicate()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);
        var cut = RenderHome();

        Card(cut, "Symptoms").QuerySelector("button.tag-picker__add")!.Click();
        Card(cut, "Symptoms").QuerySelector("input[type=text]")!.Input("brain fog");
        Card(cut, "Symptoms").QuerySelector("form")!.Submit();
        Assert.Contains("is hidden", Card(cut, "Symptoms").QuerySelector("[role=alert]")!.TextContent);
        Assert.Empty(Settings.Current.CustomTags);

        Card(cut, "Symptoms").QuerySelectorAll("button").Single(b => b.TextContent == "Show and select").Click();

        Assert.False(Settings.Current.IsTagHidden(ModuleId.Symptoms, "items", "brainFog"));
        Assert.Empty(Settings.Current.CustomTags);
        var chip = Card(cut, "Symptoms").QuerySelectorAll(".tag-chip").Single(c => c.TextContent == "Brain fog");
        Assert.Equal("true", chip.GetAttribute("aria-pressed"));
        Eventually(cut, () => Assert.Equal(
            "brainFog", Assert.Single(((SymptomsPayload)StoredPayload(ModuleId.Symptoms, Today)).Items!).TagId));
    }

    [Fact]
    public async Task Same_as_yesterday_leaves_out_hidden_symptoms_and_is_missing_when_nothing_is_left()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        Seed(Today.AddDays(-1), new SymptomsPayload
        {
            Items = [new SymptomItem { TagId = "brainFog", Intensity = 3 }, new SymptomItem { TagId = "fatigue", Intensity = 6 }],
        });
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);
        var cut = RenderHome();

        cut.FindAll("button").Single(b => b.TextContent == "Same as yesterday").Click();

        Eventually(cut, () => Assert.Equal("fatigue", Assert.Single(((SymptomsPayload)StoredPayload(ModuleId.Symptoms, Today)).Items!).TagId));
        Assert.DoesNotContain(Card(cut, "Symptoms").QuerySelectorAll(".tag-chip"), c => c.TextContent == "Brain fog");
    }

    [Fact]
    public async Task Same_as_yesterday_is_not_offered_when_only_hidden_symptoms_were_set()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        Seed(Today.AddDays(-1), new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog" }] });
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        var cut = RenderHome();

        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent == "Same as yesterday");
    }

    [Fact]
    public async Task An_own_symptom_tag_is_created_selected_and_stored()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        var cut = RenderHome();

        Card(cut, "Symptoms").QuerySelector("button.tag-picker__add")!.Click();
        Card(cut, "Symptoms").QuerySelector("input[type=text]")!.Input("Tinnitus");
        Card(cut, "Symptoms").QuerySelector("form")!.Submit();

        var tag = Assert.Single(Settings.Current.CustomTags);
        Assert.Equal("Tinnitus", tag.Label);
        var chip = Card(cut, "Symptoms").QuerySelectorAll(".tag-chip").Single(c => c.TextContent == "Tinnitus");
        Assert.Equal("true", chip.GetAttribute("aria-pressed"));
        Eventually(cut, () => Assert.Equal(
            tag.Id, ((SymptomsPayload)StoredPayload(ModuleId.Symptoms, Today)).Items![0].TagId));
    }

    [Fact]
    public async Task An_own_tag_named_like_a_catalog_tag_is_rejected()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        var cut = RenderHome();

        Card(cut, "Symptoms").QuerySelector("button.tag-picker__add")!.Click();
        Card(cut, "Symptoms").QuerySelector("input[type=text]")!.Input("fatigue");
        Card(cut, "Symptoms").QuerySelector("form")!.Submit();

        Assert.Equal("This entry already exists.", Card(cut, "Symptoms").QuerySelector("[role=alert]")!.TextContent);
        Assert.Empty(Settings.Current.CustomTags);
    }

    [Fact]
    public async Task The_help_tip_shows_once_and_can_be_dismissed()
    {
        await Settings.EnsureLoadedAsync();
        var cut = RenderHome();
        Assert.Single(cut.FindAll(".tip"));

        cut.Find(".tip button").Click();

        Assert.Empty(cut.FindAll(".tip"));
        Assert.True(Settings.Current.Preferences.HelpTipDismissed);
    }

    [Fact]
    public async Task The_help_tip_stays_away_once_the_gesture_is_known()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { HelpTipDismissed = true });

        var cut = RenderHome();

        Assert.Empty(cut.FindAll(".tip"));
    }

    [Fact]
    public async Task An_own_tag_can_be_created_with_a_description()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Symptoms);
        var cut = RenderHome();

        Card(cut, "Symptoms").QuerySelector("button.tag-picker__add")!.Click();
        Card(cut, "Symptoms").QuerySelector("textarea")!.Input("A ringing in the ears.");
        Card(cut, "Symptoms").QuerySelector("input[type=text]")!.Input("Tinnitus");
        Card(cut, "Symptoms").QuerySelector("form")!.Submit();

        var tag = Assert.Single(Settings.Current.CustomTags);
        Assert.Equal("A ringing in the ears.", tag.Description);
        var chip = Card(cut, "Symptoms").QuerySelectorAll(".tag-chip").Single(c => c.TextContent == "Tinnitus");
        Assert.Equal(tag.Id, chip.GetAttribute("data-help"));
    }

    [Fact]
    public async Task Today_names_a_merge_once_with_new_and_left_out_entries()
    {
        await Settings.EnsureLoadedAsync();
        var notice = Services.GetRequiredService<Neapnote.Ui.Backup.RestoreNotice>();
        notice.Set(new Neapnote.Core.Backup.MergeSummary(4, 1, 1, 0, 0, 0, 0, 0));

        var cut = RenderHome();

        Assert.Equal("Backup merged. New entries: 4, left out: 2.", cut.Find(".restore-notice").TextContent);
        Assert.Null(notice.Take());
    }

    [Fact]
    public async Task The_restore_notice_goes_away_once_the_day_changes()
    {
        await Settings.EnsureLoadedAsync();
        Services.GetRequiredService<Neapnote.Ui.Backup.RestoreNotice>().Set(new Neapnote.Core.Backup.RestoreResult(5, 3));
        var cut = RenderHome();
        Assert.Single(cut.FindAll(".restore-notice"));

        Navigation.NavigateTo("?day=2026-10-27");
        cut.WaitForAssertion(() => Assert.Contains("27", cut.Find(".day-bar__text").TextContent));
        Assert.Empty(cut.FindAll(".restore-notice"));

        Navigation.NavigateTo("/");
        cut.WaitForAssertion(() => Assert.Equal("Today", cut.Find("h1").TextContent));
        Assert.Empty(cut.FindAll(".restore-notice"));
    }
}
