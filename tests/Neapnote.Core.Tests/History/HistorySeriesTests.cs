using Neapnote.Core.Entries;
using Neapnote.Core.History;
using Neapnote.Core.Modules;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.History;

public class HistorySeriesTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly From = new(2026, 10, 22);
    private static readonly DateOnly To = new(2026, 10, 28);
    private readonly FakeClock _clock = new(Now, TimeZoneInfo.Utc);
    private readonly List<Entry> _entries = [];

    private static DateOnly D(int day) => new(2026, 10, day);

    private void Add(int day, ModulePayload payload) => _entries.Add(Entry.Create(D(day), payload, _clock));

    private HistoryWindow Window() => new(From, To, _entries, [], 0);

    private ChartSeries Series(ModuleId module, string labelKey) =>
        HistorySeries.Build(Window()).Single(m => m.Module == module).Series.Single(s => s.LabelKey == labelKey);

    [Fact]
    public void A_day_without_entry_and_an_entry_without_the_field_are_gaps_not_zero()
    {
        Add(23, new EnergyPayload { Overall = 3 });
        Add(24, new EnergyPayload { Mood = 5 });
        Add(26, new EnergyPayload { Overall = 4 });

        var overall = Series(ModuleId.Energy, "Energy_Overall");

        Assert.Equal([null, 3, null, null, 4, null, null], overall.Values);
        Assert.Equal(7, overall.Days);
    }

    [Fact]
    public void The_statistics_ignore_gaps()
    {
        Add(22, new EnergyPayload { Overall = 2 });
        Add(24, new EnergyPayload { Overall = 4 });
        var before = Series(ModuleId.Energy, "Energy_Overall").Stats!;

        Add(25, new EnergyPayload { Mood = 9 });
        var after = Series(ModuleId.Energy, "Energy_Overall").Stats!;

        Assert.Equal(new SeriesStats(2, 7, 2, 4, 3), before);
        Assert.Equal(before, after);
    }

    [Fact]
    public void Series_without_any_value_and_modules_without_series_are_left_out()
    {
        Add(23, new EnergyPayload { Overall = 3 });

        var modules = HistorySeries.Build(Window());

        var energy = Assert.Single(modules);
        Assert.Equal(["Energy_Overall"], energy.Series.Select(s => s.LabelKey));
    }

    [Fact]
    public void Maximum_strength_without_any_strength_is_a_gap_and_the_count_still_exists()
    {
        Add(23, new PainPayload { Regions = [new PainRegion { RegionId = "head_front" }] });
        Add(24, new PainPayload
        {
            Regions = [new PainRegion { RegionId = "head_front", Intensity = 0 }, new PainRegion { RegionId = "neck_front", Intensity = 6 }],
        });

        var pain = HistorySeries.Build(Window()).Single();

        // The 23rd has a region but no strength: a gap in the line, a 1 in the count. The 24th has 0 and 6.
        Assert.Equal([null, null, 6, null, null, null, null], pain.Series.Single(s => s.LabelKey == "HistorySeries_PainMax").Values);
        Assert.Equal([null, 1, 2, null, null, null, null], pain.Series.Single(s => s.LabelKey == "HistorySeries_PainCount").Values);
    }

    [Fact]
    public void A_true_zero_stays_a_value()
    {
        Add(23, new SleepPayload { Awakenings = 0, Quality = 2 });

        var awakenings = Series(ModuleId.Sleep, "Sleep_Awakenings");

        Assert.Equal(0, awakenings.Values[1]);
        Assert.Equal(1, awakenings.Stats!.Recorded);
    }

    [Fact]
    public void Sleep_duration_is_in_hours_and_fluid_in_litres()
    {
        Add(23, new SleepPayload { DurationMinutes = 450 });
        Add(23, new HydrationPayload { FluidMilliliters = 1500 });

        Assert.Equal(7.5, Series(ModuleId.Sleep, "Sleep_DurationMinutes").Values[1]);
        Assert.Equal(SeriesUnit.Hours, Series(ModuleId.Sleep, "Sleep_DurationMinutes").Unit);
        Assert.Equal(1.5, Series(ModuleId.Hydration, "HistorySeries_FluidLiters").Values[1]);
        Assert.Equal(SeriesUnit.Liters, Series(ModuleId.Hydration, "HistorySeries_FluidLiters").Unit);
    }

    [Fact]
    public void Movement_minutes_are_the_sum_of_the_entered_durations_and_a_gap_without_any()
    {
        Add(23, new MovementPayload { Activities = [new ActivityItem { TagId = "walking", DurationMinutes = 20 }, new ActivityItem { TagId = "cycling" }, new ActivityItem { TagId = "household", DurationMinutes = 10 }] });
        Add(24, new MovementPayload { Rating = 3, Activities = [new ActivityItem { TagId = "walking" }] });

        var minutes = Series(ModuleId.Movement, "HistorySeries_MovementMinutes");

        Assert.Equal([null, 30, null, null, null, null, null], minutes.Values);
    }

    [Fact]
    public void Scales_have_a_fixed_axis_and_bars_have_none()
    {
        Add(23, new EnergyPayload { Overall = 3, Energy = 4 });
        Add(23, new SleepPayload { DurationMinutes = 400 });

        Assert.Equal(ValueRanges.EmojiScale, Series(ModuleId.Energy, "Energy_Overall").Axis);
        Assert.Equal(ValueRanges.Scale, Series(ModuleId.Energy, "Energy_Energy").Axis);
        Assert.Null(Series(ModuleId.Sleep, "Sleep_DurationMinutes").Axis);
    }

    [Fact]
    public void Values_of_higher_detail_levels_stay_and_the_builder_does_not_know_the_level()
    {
        // Mood is a Standard field, overall a Minimal one; the same module has days of both kinds.
        Add(23, new EnergyPayload { Overall = 3, Mood = 8 });
        Add(24, new EnergyPayload { Overall = 2 });

        var energy = HistorySeries.Build(Window()).Single();

        Assert.Equal([null, 8, null, null, null, null, null], energy.Series.Single(s => s.LabelKey == "Energy_Mood").Values);
        Assert.Equal([null, 3, 2, null, null, null, null], energy.Series.Single(s => s.LabelKey == "Energy_Overall").Values);
    }

    [Fact]
    public void Entries_outside_the_period_are_ignored()
    {
        _entries.Add(Entry.Create(From.AddDays(-1), new EnergyPayload { Overall = 5 }, _clock));
        _entries.Add(Entry.Create(To.AddDays(1), new EnergyPayload { Overall = 5 }, _clock));

        Assert.Empty(HistorySeries.Build(Window()));
    }

    [Fact]
    public void Marker_rows_are_sorted_by_days_then_catalog_order_and_custom_tags_come_last()
    {
        Add(22, new MovementPayload { Activities = [Item("stretching"), Item("walking"), Item("custom-b")] });
        Add(23, new MovementPayload { Activities = [Item("stretching"), Item("cycling"), Item("custom-a")] });
        Add(24, new MovementPayload { Activities = [Item("custom-a")] });

        var rows = HistorySeries.Build(Window()).Single().Markers;

        // 2 days: stretching (catalog 2), custom-a; 1 day: walking (0), cycling (1), custom-b.
        Assert.Equal(["stretching", "custom-a", "walking", "cycling", "custom-b"], rows.Select(r => r.TagId));
    }

    private static ActivityItem Item(string id) => new() { TagId = id };

    [Fact]
    public void Pain_kinds_are_counted_over_all_regions_once_per_day()
    {
        Add(23, new PainPayload
        {
            Regions =
            [
                new PainRegion { RegionId = "head_front", Kinds = ["headache"] },
                new PainRegion { RegionId = "neck_front", Kinds = ["headache", "muscle"] },
            ],
        });

        var rows = HistorySeries.Build(Window()).Single().Markers;

        // Both on one day: the tie is broken by catalog order (muscle before headache); headache counts once.
        Assert.Equal(["muscle", "headache"], rows.Select(r => r.TagId));
        Assert.Equal(1, rows.Single(r => r.TagId == "headache").Recorded);
    }

    [Fact]
    public void Yes_and_no_answers_are_marked_differently_and_an_unanswered_day_is_empty()
    {
        Add(23, new HydrationPayload { FluidSufficient = true });
        Add(24, new HydrationPayload { FluidSufficient = false });
        Add(25, new HydrationPayload { FluidMilliliters = 500 });

        var row = HistorySeries.Build(Window()).Single().Markers.Single();

        Assert.Equal([Mark.None, Mark.Yes, Mark.No, Mark.None, Mark.None, Mark.None, Mark.None], row.Marks);
        Assert.Null(row.TagId);
    }

    [Fact]
    public void A_note_is_a_marker_with_a_short_preview_and_an_empty_note_is_none()
    {
        Add(23, new NotePayload { Text = "Termin beim Arzt,\ndanach sehr müde und den ganzen Abend gelegen" });
        Add(24, new NotePayload { Text = "  " });

        var row = HistorySeries.Build(Window()).Single().Markers.Single();

        Assert.Equal([Mark.None, Mark.Yes, Mark.None, Mark.None, Mark.None, Mark.None, Mark.None], row.Marks);
        Assert.Equal([null, "Termin beim Arzt, danach sehr müde und…", null, null, null, null, null], row.Notes!);
    }

    [Fact]
    public void Other_marker_rows_carry_no_notes()
    {
        Add(23, new HydrationPayload { FluidSufficient = true });

        Assert.All(HistorySeries.Build(Window()).Single().Markers, r => Assert.Null(r.Notes));
    }

    [Fact]
    public void The_cycle_has_a_menstruation_row_and_one_row_per_phase()
    {
        Add(23, new CyclePayload { Menstruating = false, Phase = "follicular" });

        var rows = HistorySeries.Build(Window()).Single().Markers;

        Assert.Contains(rows, r => r.FieldKey == "menstruating" && r.Marks[1] == Mark.No);
        Assert.Contains(rows, r => r.FieldKey == "phase" && r.TagId == "follicular" && r.Marks[1] == Mark.Yes);
    }

    [Fact]
    public void A_chosen_symptom_is_a_gap_on_days_without_it_and_without_strength()
    {
        Add(22, new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog", Intensity = 4 }] });
        Add(23, new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue", Intensity = 7 }] });
        Add(24, new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog" }, new SymptomItem { TagId = "fatigue", Intensity = 2 }] });
        Add(25, new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog", Intensity = 0 }] });

        var series = HistorySeries.SymptomIntensity(Window(), "brainFog");

        Assert.Equal([4, null, null, 0, null, null, null], series.Values);
        Assert.Equal(Intensity.Range, series.Axis);
    }

    [Fact]
    public void Symptom_tags_are_sorted_by_days_then_catalog_order()
    {
        Add(22, new SymptomsPayload { Items = [new SymptomItem { TagId = "dizziness" }, new SymptomItem { TagId = "fatigue" }] });
        Add(23, new SymptomsPayload { Items = [new SymptomItem { TagId = "dizziness" }, new SymptomItem { TagId = "brainFog" }] });

        Assert.Equal(["dizziness", "fatigue", "brainFog"], HistorySeries.SymptomTags(Window()));
    }

    [Fact]
    public void The_strongest_symptom_and_pain_area_of_a_day_are_named_and_all_of_them_on_a_tie()
    {
        Add(23, new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue", Intensity = 7 }, new SymptomItem { TagId = "brainFog", Intensity = 7 }, new SymptomItem { TagId = "dizziness", Intensity = 2 }] });
        Add(24, new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue" }] });
        Add(23, new PainPayload { Regions = [new PainRegion { RegionId = "head_front", Intensity = 3 }, new PainRegion { RegionId = "neck_front", Intensity = 6 }] });

        var symptoms = HistorySeries.Build(Window()).Single(m => m.Module == ModuleId.Symptoms).Series.Single(s => s.LabelKey == "HistorySeries_SymptomsMax");
        var pain = HistorySeries.Build(Window()).Single(m => m.Module == ModuleId.Pain).Series.Single(s => s.LabelKey == "HistorySeries_PainMax");

        Assert.Equal(SeriesNoteKind.SymptomTag, symptoms.NoteKind);
        Assert.Equal(["fatigue", "brainFog"], symptoms.Notes![1]);
        Assert.Empty(symptoms.Notes[2]); // a symptom without strength names nothing
        Assert.Empty(symptoms.Notes[0]);
        Assert.Equal(["neck_front"], pain.Notes![1]);
        Assert.Equal(SeriesNoteKind.BodyRegion, pain.NoteKind);
    }

    [Fact]
    public void A_series_carries_the_help_of_its_field_or_its_own_and_plain_ones_none()
    {
        Add(23, new EnergyPayload { Overall = 3 });
        Add(23, new SleepPayload { Quality = 3, Awakenings = 1, DurationMinutes = 400 });
        Add(23, new PainPayload { Regions = [new PainRegion { RegionId = "head_front", Intensity = 3 }] });

        var modules = HistorySeries.Build(Window());
        string? Help(ModuleId m, string label) => modules.Single(x => x.Module == m).Series.Single(s => s.LabelKey == label).HelpKey;

        Assert.Equal("EnergyHelp_Overall", Help(ModuleId.Energy, "Energy_Overall"));
        Assert.Equal("SleepHelp_Awakenings", Help(ModuleId.Sleep, "Sleep_Awakenings"));
        Assert.Null(Help(ModuleId.Sleep, "Sleep_DurationMinutes"));
        Assert.Equal("HistorySeriesHelp_PainMax", Help(ModuleId.Pain, "HistorySeries_PainMax"));
    }

    [Fact]
    public void Every_catalog_field_has_a_series_a_marker_or_an_explicit_exclusion()
    {
        var missing = ModuleCatalog.All
            .SelectMany(m => m.Fields.SelectMany(f => f.SubFields.Prepend(f)).Select(f => (m.Id, f.Key)))
            .Where(f => HistorySeries.TreatmentOf(f.Id, f.Key) is null)
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Free_text_is_never_part_of_a_series()
    {
        Assert.Equal(FieldTreatment.NotInChart, HistorySeries.TreatmentOf(ModuleId.Medication, "doseNote"));
        Assert.Equal(FieldTreatment.NotInChart, HistorySeries.TreatmentOf(ModuleId.Crash, "suspectedTrigger"));
        Assert.Equal(FieldTreatment.NotInChart, HistorySeries.TreatmentOf(ModuleId.Nutrition, "lastMealUtc"));
    }
}
