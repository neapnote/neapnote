using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

public class RemainingModuleCardTests : UiTestContext
{
    private static readonly DateOnly Today = new(2026, 10, 28);
    private static readonly TimeSpan SaveTimeout = TimeSpan.FromSeconds(5);

    private async Task EnableAsync(DetailLevel level, params ModuleId[] enabled)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = enabled.Contains(m.Module), DetailLevel = level })
            .ToList());
    }

    private IRenderedComponent<Home> RenderHome()
    {
        var cut = Render<Home>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("main.page")));
        return cut;
    }

    private static IElement Card(IRenderedComponent<Home> cut, string title) =>
        cut.FindAll("section.card").Single(c => c.QuerySelector(".card__title")!.TextContent == title);

    private static void Eventually(IRenderedComponent<Home> cut, Action assertion) =>
        cut.WaitForSaved(assertion, SaveTimeout);

    private T Stored<T>(ModuleId module, DateOnly day) where T : ModulePayload =>
        (T)EntryRepository.Entries.Values.Single(e => e.Module == module && e.Day == day).Payload;

    private void Seed(DateOnly day, ModulePayload payload)
    {
        var entry = Entry.Create(day, payload, Clock);
        EntryRepository.Entries[entry.Id] = entry;
    }

    [Fact]
    public async Task Movement_needs_one_tap_at_minimal_and_adds_activities_with_a_duration_at_standard()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Movement);
        var cut = RenderHome();
        Card(cut, "Movement").QuerySelectorAll("[role=radio]")[1].Click();
        Eventually(cut, () => Assert.Equal(2, Stored<MovementPayload>(ModuleId.Movement, Today).Rating));
        Assert.Empty(Card(cut, "Movement").QuerySelectorAll(".tag-chip"));

        await EnableAsync(DetailLevel.Standard, ModuleId.Movement);
        cut = RenderHome();
        Card(cut, "Movement").QuerySelectorAll(".tag-chip").Single(c => c.TextContent == "Walking").Click();
        Card(cut, "Movement").QuerySelector("input[type=range]")!.Input(45);

        Eventually(cut, () =>
        {
            var activity = Stored<MovementPayload>(ModuleId.Movement, Today).Activities!.Single();
            Assert.Equal(("walking", 45), (activity.TagId, activity.DurationMinutes));
        });
        Assert.Equal("45 min", Card(cut, "Movement").QuerySelector("output")!.TextContent);
    }

    [Fact]
    public async Task Nutrition_tag_is_one_tap_and_the_last_meal_is_kept_as_utc_and_refused_in_the_future()
    {
        await EnableAsync(DetailLevel.Detailed, ModuleId.Nutrition);
        var cut = RenderHome();
        var card = () => Card(cut, "Food");

        card().QuerySelectorAll(".tag-chip").Single(c => c.TextContent == "Coffee").Click();
        card().QuerySelector("input[type=time]")!.Change("08:30");
        Eventually(cut, () =>
        {
            var stored = Stored<NutritionPayload>(ModuleId.Nutrition, Today);
            Assert.Equal(["coffee"], stored.Tags);
            Assert.Equal(new DateTimeOffset(2026, 10, 28, 8, 30, 0, TimeSpan.Zero), stored.LastMealUtc);
        });

        card().QuerySelector("input[type=time]")!.Change("23:00");

        Assert.Contains("still ahead", card().QuerySelector(".field-error")!.TextContent);
        Assert.Equal(new DateTimeOffset(2026, 10, 28, 8, 30, 0, TimeSpan.Zero),
            Stored<NutritionPayload>(ModuleId.Nutrition, Today).LastMealUtc);
    }

    private const string CompletedNote = ".day-complete";

    private static void AnswerEnergy(IRenderedComponent<Home> cut) =>
        Card(cut, "Well-being").QuerySelectorAll(".emoji-option")[2].Click();

    [Fact]
    public async Task The_note_appears_when_the_last_basic_is_recorded_and_says_more_is_possible()
    {
        await EnableAsync(DetailLevel.Detailed, ModuleId.Energy, ModuleId.Hydration, ModuleId.Note);
        var cut = RenderHome();

        AnswerEnergy(cut);
        Card(cut, "Fluids & salt").QuerySelectorAll("[role=radio]")[0].Click();
        Assert.Empty(cut.FindAll(CompletedNote));

        Card(cut, "Fluids & salt").QuerySelectorAll("[role=radio]")[3].Click();

        Eventually(cut, () => Assert.Contains("Well done!", cut.Find(CompletedNote).TextContent));
        Assert.Contains("change something", cut.Find(".day-complete__note").TextContent);
        Assert.Equal("status", cut.Find(CompletedNote).GetAttribute("role"));

        cut.Find(".day-complete .icon-button").Click();
        Assert.Empty(cut.FindAll(CompletedNote));
    }

    [Fact]
    public async Task The_note_comes_only_once_for_a_day_even_after_changes_and_a_new_visit()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Energy);
        var cut = RenderHome();
        AnswerEnergy(cut);
        Eventually(cut, () => Assert.NotEmpty(cut.FindAll(CompletedNote)));
        Eventually(cut, () => Assert.Contains(Today, Settings.Current.Preferences.CompletedDaysShown ?? []));
        cut.Find(".day-complete .icon-button").Click();

        Card(cut, "Well-being").QuerySelectorAll(".emoji-option")[4].Click();
        Assert.Empty(cut.FindAll(CompletedNote));

        var again = RenderHome();
        again.WaitForAssertion(() => Assert.NotEmpty(again.FindAll("section.card")), SaveTimeout);
        Card(again, "Well-being").QuerySelectorAll(".emoji-option")[1].Click();
        Assert.Empty(again.FindAll(CompletedNote));
    }

    [Fact]
    public async Task Today_complete_on_arrival_counts_as_recorded_for_the_reminder_without_a_note()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Energy);
        EntryRepository.Entries[Guid.NewGuid()] = Entry.Create(Today, new EnergyPayload { Overall = 3 }, Clock);

        var cut = RenderHome();

        Eventually(cut, () => Assert.Contains(Today, Settings.Current.Preferences.CompletedDaysShown ?? []));
        Assert.Empty(cut.FindAll(CompletedNote));
    }

    [Fact]
    public async Task A_past_day_that_is_complete_is_not_remembered()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Energy);
        var yesterday = Today.AddDays(-1);
        EntryRepository.Entries[Guid.NewGuid()] = Entry.Create(yesterday, new EnergyPayload { Overall = 3 }, Clock);

        var cut = Render<Neapnote.Ui.Pages.Home>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section.card")), SaveTimeout);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/?day=" + yesterday.ToString("yyyy-MM-dd"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section.card")), SaveTimeout);

        cut.WaitForAssertion(() => Assert.NotEqual("Today", cut.Find("h1").TextContent), SaveTimeout);
        Assert.DoesNotContain(yesterday, Settings.Current.Preferences.CompletedDaysShown ?? []);
    }

    [Fact]
    public async Task A_day_that_was_complete_before_the_visit_gets_no_note()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Energy);
        EntryRepository.Entries[Guid.NewGuid()] = Entry.Create(Today, new EnergyPayload { Overall = 3 }, Clock);
        var cut = RenderHome();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section.card")), SaveTimeout);

        Card(cut, "Well-being").QuerySelectorAll(".emoji-option")[1].Click();

        Assert.Empty(cut.FindAll(CompletedNote));
    }

    [Fact]
    public async Task Movement_names_the_activities_apart_from_the_feeling_only_from_Standard_on()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Movement);
        Assert.Empty(Card(RenderHome(), "Movement").QuerySelectorAll(".tag-field__label"));

        await EnableAsync(DetailLevel.Standard, ModuleId.Movement);
        Assert.Equal("Activity and duration", Card(RenderHome(), "Movement").QuerySelector(".tag-field__label")!.TextContent);
    }

    [Fact]
    public async Task Fluids_and_salt_are_answered_separately()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Hydration);
        var cut = RenderHome();
        var radios = () => Card(cut, "Fluids & salt").QuerySelectorAll("[role=radio]");
        Assert.Equal(4, radios().Length);

        radios()[0].Click();
        radios()[3].Click();

        Eventually(cut, () =>
        {
            var stored = Stored<HydrationPayload>(ModuleId.Hydration, Today);
            Assert.True(stored.FluidSufficient);
            Assert.False(stored.SaltSufficient);
        });
    }

    [Fact]
    public async Task Hydration_answers_no_is_stored_as_no_and_reset_removes_it()
    {
        await EnableAsync(DetailLevel.Standard, ModuleId.Hydration);
        var cut = RenderHome();

        Card(cut, "Fluids & salt").QuerySelectorAll("[role=radio]")[1].Click();
        Eventually(cut, () => Assert.False(Stored<HydrationPayload>(ModuleId.Hydration, Today).FluidSufficient));

        Card(cut, "Fluids & salt").QuerySelector("button.icon-button")!.Click();
        Eventually(cut, () => Assert.Empty(EntryRepository.Entries));

        Card(cut, "Fluids & salt").QuerySelector("input[type=range]")!.Input(1250);
        Assert.Equal("1.25 l", Card(cut, "Fluids & salt").QuerySelector("output")!.TextContent);
        Eventually(cut, () => Assert.Equal(1250, Stored<HydrationPayload>(ModuleId.Hydration, Today).FluidMilliliters));
    }

    [Fact]
    public async Task Cycle_phase_is_offered_from_standard_on()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Cycle);
        var cut = RenderHome();
        Assert.Equal(2, Card(cut, "Cycle").QuerySelectorAll("[role=radio]").Length);

        await EnableAsync(DetailLevel.Standard, ModuleId.Cycle);
        cut = RenderHome();
        var phases = () => Card(cut, "Cycle").QuerySelectorAll(".choice-field [role=radio]").Select(r => r.TextContent).ToList();
        Assert.Equal(4, phases().Count);
        Card(cut, "Cycle").QuerySelectorAll(".choice-field [role=radio]").Single(r => r.TextContent == "Luteal phase").Click();

        Eventually(cut, () => Assert.Equal("luteal", Stored<CyclePayload>(ModuleId.Cycle, Today).Phase));
    }

    [Fact]
    public async Task Cycle_phases_follow_the_menstruation_answer()
    {
        await EnableAsync(DetailLevel.Standard, ModuleId.Cycle);
        var cut = RenderHome();
        var phases = () => Card(cut, "Cycle").QuerySelectorAll(".choice-field [role=radio]").Select(r => r.TextContent).ToList();
        var answer = (int index) => Card(cut, "Cycle").QuerySelectorAll(".yes-no-field [role=radio]")[index];

        answer(1).Click();
        Assert.Equal(["Follicular phase", "Ovulation", "Luteal phase"], phases());

        Card(cut, "Cycle").QuerySelectorAll(".choice-field [role=radio]").Single(r => r.TextContent == "Luteal phase").Click();
        Eventually(cut, () => Assert.Equal("luteal", Stored<CyclePayload>(ModuleId.Cycle, Today).Phase));

        answer(0).Click();
        Assert.Equal(["Menstruation"], phases());
        Eventually(cut, () =>
        {
            var stored = Stored<CyclePayload>(ModuleId.Cycle, Today);
            Assert.True(stored.Menstruating);
            Assert.Null(stored.Phase);
        });

        Card(cut, "Cycle").QuerySelector(".yes-no-field button.icon-button")!.Click();
        Assert.Equal(4, phases().Count);
    }

    [Fact]
    public async Task Medication_without_own_entries_explains_and_a_dose_note_belongs_to_the_chosen_entry()
    {
        await EnableAsync(DetailLevel.Standard, ModuleId.Medication);
        var added = await Settings.AddCustomTagAsync(ModuleId.Medication, "items", "Magnesium", []);
        var cut = RenderHome();
        Assert.Empty(Card(cut, "Medication & supplements").QuerySelectorAll("textarea, input[type=text]"));

        Card(cut, "Medication & supplements").QuerySelectorAll(".tag-chip").Single(c => c.TextContent == "Magnesium").Click();
        Card(cut, "Medication & supplements").QuerySelector("input[type=text]")!.Input("evening");

        Eventually(cut, () =>
        {
            var item = Stored<MedicationPayload>(ModuleId.Medication, Today).Items!.Single();
            Assert.Equal((added.Tag!.Id, "evening"), (item.TagId, item.DoseNote));
        });
        Assert.Equal("100", Card(cut, "Medication & supplements").QuerySelector("input[type=text]")!.GetAttribute("maxlength"));
    }

    [Fact]
    public async Task Medication_without_any_own_entry_shows_a_hint()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Medication);

        var cut = RenderHome();

        Assert.Contains("Add your own", Card(cut, "Medication & supplements").TextContent);
    }

    [Fact]
    public async Task A_note_is_saved_when_the_field_loses_focus_and_never_offers_as_yesterday()
    {
        await EnableAsync(DetailLevel.Minimal, ModuleId.Note);
        Seed(Today.AddDays(-1), new NotePayload { Text = "yesterday" });
        var cut = RenderHome();
        Assert.DoesNotContain(Card(cut, "Note").QuerySelectorAll("button"), b => b.TextContent == "Same as yesterday");

        Card(cut, "Note").QuerySelector("textarea")!.Input("Slow day");
        Card(cut, "Note").QuerySelector("textarea")!.Blur();

        Eventually(cut, () => Assert.Equal("Slow day", Stored<NotePayload>(ModuleId.Note, Today).Text));
    }

    [Fact]
    public async Task Hydration_and_nutrition_offer_as_yesterday_and_move_the_last_meal()
    {
        await EnableAsync(DetailLevel.Detailed, ModuleId.Nutrition);
        Seed(Today.AddDays(-1), new NutritionPayload
        {
            MealCount = 2,
            LastMealUtc = new DateTimeOffset(2026, 10, 27, 7, 15, 0, TimeSpan.Zero),
        });
        var cut = RenderHome();

        Card(cut, "Food").QuerySelectorAll("button").Single(b => b.TextContent == "Same as yesterday").Click();

        Eventually(cut, () =>
        {
            var stored = Stored<NutritionPayload>(ModuleId.Nutrition, Today);
            Assert.Equal(2, stored.MealCount);
            Assert.Equal(new DateTimeOffset(2026, 10, 28, 7, 15, 0, TimeSpan.Zero), stored.LastMealUtc);
        });
    }

    [Fact]
    public async Task Each_field_names_what_it_adds_instead_of_a_tag()
    {
        await EnableAsync(DetailLevel.Standard, ModuleId.Movement, ModuleId.Medication, ModuleId.Nutrition, ModuleId.Symptoms);
        var cut = RenderHome();
        string[] Adds(string card) => Card(cut, card).QuerySelectorAll(".tag-picker__add").Select(b => b.TextContent).ToArray();

        Assert.Equal(["+ Own activity"], Adds("Movement"));
        Assert.Equal(["+ Medication or supplement"], Adds("Medication & supplements"));
        Assert.Equal(["+ Own entry"], Adds("Food"));
        Assert.Equal(["+ Own symptom"], Adds("Symptoms"));
    }
}
