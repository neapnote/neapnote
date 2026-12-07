using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Core.History;

/// <summary>How the history treats a field of the module catalog.</summary>
public enum FieldTreatment
{
    /// <summary>A line or bar series.</summary>
    Series,

    /// <summary>A marker row.</summary>
    Marker,

    /// <summary>Shown as crash band and crash list instead of a chart.</summary>
    Band,

    /// <summary>Deliberately not in a chart (free text, or a value that would be an interpretation there).</summary>
    NotInChart,
}

/// <summary>
/// Turns the entries of a period into the charts of the history. Pure functions of the window.
/// The builder never sees the detail level: values of higher levels stay visible, days on a lower level are gaps.
/// </summary>
public static class HistorySeries
{
    private sealed record Spec(
        ModuleId Module,
        string FieldKey,
        string Key,
        string LabelKey,
        SeriesKind Kind,
        SeriesUnit Unit,
        ValueRange? Axis,
        Func<ModulePayload, double?> Value,
        string? HelpKey = null,
        SeriesNoteKind NoteKind = SeriesNoteKind.None,
        Func<ModulePayload, IReadOnlyList<string>>? Note = null);

    private sealed record MarkerSpec(
        ModuleId Module,
        string FieldKey,
        Func<ModulePayload, IEnumerable<(string? TagId, Mark Mark)>> Marks,
        Func<ModulePayload, string?>? Note = null);

    // The explanation of a series: its field's, when the field has one; a derived series (strongest, count, sum) passes its own.
    private static string? HelpOf(ModuleId module, string field, string? own) =>
        own ?? ModuleCatalog.Get(module).Fields.SelectMany(f => f.SubFields.Prepend(f))
            .FirstOrDefault(f => f.Key == field && f.HasHelp)?.HelpKey;

    private static Spec Line(ModuleId module, string field, string labelKey, ValueRange axis, Func<ModulePayload, double?> value,
        string? help = null, SeriesNoteKind noteKind = SeriesNoteKind.None, Func<ModulePayload, IReadOnlyList<string>>? note = null) =>
        new(module, field, $"{module}.{labelKey}", labelKey, SeriesKind.Line, SeriesUnit.Number, axis, value,
            HelpOf(module, field, help), noteKind, note);

    private static Spec Bar(ModuleId module, string field, string labelKey, SeriesUnit unit, Func<ModulePayload, double?> value,
        string? help = null) =>
        new(module, field, $"{module}.{labelKey}", labelKey, SeriesKind.Bar, unit, null, value, HelpOf(module, field, help));

    private static double? Of(int? value) => value;

    private static readonly IReadOnlyList<Spec> Specs =
    [
        Line(ModuleId.Energy, "overall", "Energy_Overall", ValueRanges.EmojiScale, p => Of(((EnergyPayload)p).Overall)),
        Line(ModuleId.Energy, "energy", "Energy_Energy", ValueRanges.Scale, p => Of(((EnergyPayload)p).Energy)),
        Line(ModuleId.Energy, "mood", "Energy_Mood", ValueRanges.Scale, p => Of(((EnergyPayload)p).Mood)),

        Line(ModuleId.Sleep, "quality", "Sleep_Quality", ValueRanges.EmojiScale, p => Of(((SleepPayload)p).Quality)),
        Bar(ModuleId.Sleep, "durationMinutes", "Sleep_DurationMinutes", SeriesUnit.Hours,
            p => ((SleepPayload)p).DurationMinutes / 60.0),
        Bar(ModuleId.Sleep, "awakenings", "Sleep_Awakenings", SeriesUnit.Number, p => Of(((SleepPayload)p).Awakenings)),

        // Strongest value of the day; no strength set anywhere means no value, never 0.
        Line(ModuleId.Pain, "intensity", "HistorySeries_PainMax", Intensity.Range,
            p => MaxOf(((PainPayload)p).Regions?.Select(r => r.Intensity)),
            "HistorySeriesHelp_PainMax", SeriesNoteKind.BodyRegion,
            p => Strongest(((PainPayload)p).Regions?.Select(r => (r.RegionId, r.Intensity)))),
        Bar(ModuleId.Pain, "regions", "HistorySeries_PainCount", SeriesUnit.Number, p => CountOf(((PainPayload)p).Regions),
            "HistorySeriesHelp_PainCount"),

        Line(ModuleId.Symptoms, "intensity", "HistorySeries_SymptomsMax", Intensity.Range,
            p => MaxOf(((SymptomsPayload)p).Items?.Select(i => i.Intensity)),
            "HistorySeriesHelp_SymptomsMax", SeriesNoteKind.SymptomTag,
            p => Strongest(((SymptomsPayload)p).Items?.Select(i => (i.TagId, i.Intensity)))),
        Bar(ModuleId.Symptoms, "items", "HistorySeries_SymptomsCount", SeriesUnit.Number, p => CountOf(((SymptomsPayload)p).Items),
            "HistorySeriesHelp_SymptomsCount"),

        Line(ModuleId.Strain, "overall", "Strain_Overall", ValueRanges.Scale, p => Of(((StrainPayload)p).Overall)),
        Line(ModuleId.Strain, "physical", "Strain_Physical", ValueRanges.Scale, p => Of(((StrainPayload)p).Physical)),
        Line(ModuleId.Strain, "cognitive", "Strain_Cognitive", ValueRanges.Scale, p => Of(((StrainPayload)p).Cognitive)),
        Line(ModuleId.Strain, "emotional", "Strain_Emotional", ValueRanges.Scale, p => Of(((StrainPayload)p).Emotional)),

        Line(ModuleId.Movement, "rating", "HistorySeries_MovementRating", ValueRanges.EmojiScale, p => Of(((MovementPayload)p).Rating)),
        // Sum of the durations that were entered; no duration at all means no value.
        Bar(ModuleId.Movement, "durationMinutes", "HistorySeries_MovementMinutes", SeriesUnit.Minutes, p =>
            ((MovementPayload)p).Activities is { } items && items.Any(a => a.DurationMinutes is not null)
                ? items.Sum(a => a.DurationMinutes ?? 0)
                : null,
            "HistorySeriesHelp_MovementMinutes"),

        Bar(ModuleId.Nutrition, "mealCount", "Nutrition_MealCount", SeriesUnit.Number, p => Of(((NutritionPayload)p).MealCount)),

        // Own label: the field label already carries "(ml)", the series is drawn in litres.
        Bar(ModuleId.Hydration, "fluidMilliliters", "HistorySeries_FluidLiters", SeriesUnit.Liters,
            p => ((HydrationPayload)p).FluidMilliliters / 1000.0),
    ];

    private static readonly IReadOnlyList<MarkerSpec> MarkerSpecs =
    [
        new(ModuleId.Pain, "kinds", p => TagMarks(((PainPayload)p).Regions?.SelectMany(r => r.Kinds ?? []))),
        new(ModuleId.Movement, "activities", p => TagMarks(((MovementPayload)p).Activities?.Select(a => a.TagId))),
        new(ModuleId.Nutrition, "tags", p => TagMarks(((NutritionPayload)p).Tags)),
        new(ModuleId.Medication, "items", p => TagMarks(((MedicationPayload)p).Items?.Select(i => i.TagId))),
        new(ModuleId.Hydration, "fluidSufficient", p => YesNo(((HydrationPayload)p).FluidSufficient)),
        new(ModuleId.Hydration, "saltSufficient", p => YesNo(((HydrationPayload)p).SaltSufficient)),
        new(ModuleId.Cycle, "menstruating", p => YesNo(((CyclePayload)p).Menstruating)),
        new(ModuleId.Cycle, "phase", p => TagMarks(((CyclePayload)p).Phase is { } phase ? [phase] : null)),
        new(ModuleId.Note, "text", p => p.IsEmpty() ? [] : [(null, Mark.Yes)], p => NotePreview.Of(((NotePayload)p).Text)),
    ];

    /// <summary>
    /// Fields that are not a series or marker row. Every other field of <see cref="ModuleCatalog"/> is covered by a
    /// spec above; a test enforces that every field has exactly one treatment, so a new field cannot go missing.
    /// </summary>
    private static readonly IReadOnlyDictionary<(ModuleId, string), FieldTreatment> Other =
        new Dictionary<(ModuleId, string), FieldTreatment>
        {
            [(ModuleId.Nutrition, "lastMealUtc")] = FieldTreatment.NotInChart,
            [(ModuleId.Medication, "doseNote")] = FieldTreatment.NotInChart,
            [(ModuleId.Crash, "startUtc")] = FieldTreatment.Band,
            [(ModuleId.Crash, "endUtc")] = FieldTreatment.Band,
            [(ModuleId.Crash, "severity")] = FieldTreatment.Band,
            [(ModuleId.Crash, "suspectedTrigger")] = FieldTreatment.NotInChart,
        };

    /// <summary>The treatment of a catalog field (a sub field counts like a field), or null when it has none.</summary>
    public static FieldTreatment? TreatmentOf(ModuleId module, string fieldKey)
    {
        if (Specs.Any(s => s.Module == module && s.FieldKey == fieldKey))
        {
            return FieldTreatment.Series;
        }

        if (MarkerSpecs.Any(s => s.Module == module && s.FieldKey == fieldKey))
        {
            return FieldTreatment.Marker;
        }

        return Other.TryGetValue((module, fieldKey), out var treatment) ? treatment : null;
    }

    /// <summary>
    /// All charts of the period, in catalog order; the Ui sorts the modules by the person's order. The day values from
    /// Health Connect (<paramref name="health"/>) add their series under the module they belong to; a module with
    /// only those still gets its card.
    /// </summary>
    public static IReadOnlyList<ModuleSeries> Build(HistoryWindow window,
        IReadOnlyDictionary<DateOnly, HealthDay>? health = null)
    {
        var result = new List<ModuleSeries>();
        foreach (var definition in ModuleCatalog.All.Where(m => m.Id != ModuleId.Crash))
        {
            var healthSeries = health is null
                ? []
                : HealthHistorySeries.Of(definition.Id, window.From, window.To, health);
            var payloads = PayloadsByDay(window, definition.Id);
            if (payloads.Count == 0 && healthSeries.Count == 0)
            {
                continue;
            }

            var series = Specs
                .Where(s => s.Module == definition.Id)
                .Select(s => new ChartSeries(s.Module, s.Key, s.LabelKey, s.Kind, s.Unit, s.Axis, window.From,
                    Values(window, payloads, s.Value), s.HelpKey, s.NoteKind, Notes(window, payloads, s)))
                .Where(s => s.Stats is not null)
                .ToList();
            var markers = MarkerSpecs
                .Where(s => s.Module == definition.Id)
                .SelectMany(s => Rows(window, payloads, s))
                .ToList();

            if (series.Count + markers.Count + healthSeries.Count > 0)
            {
                result.Add(new ModuleSeries(definition.Id, series, markers) { Health = healthSeries });
            }
        }

        return result;
    }

    /// <summary>
    /// The strength of one symptom per day. A day without that symptom is a gap, not 0: "not chosen" does not mean
    /// "no complaints". A symptom chosen without a strength is a gap in the line too.
    /// </summary>
    public static ChartSeries SymptomIntensity(HistoryWindow window, string tagId)
    {
        var payloads = PayloadsByDay(window, ModuleId.Symptoms);
        return new ChartSeries(ModuleId.Symptoms, $"Symptoms.chosen.{tagId}", "HistorySeries_SymptomChosen", SeriesKind.Line,
            SeriesUnit.Number, Intensity.Range, window.From,
            Values(window, payloads, p => ((SymptomsPayload)p).Items?.FirstOrDefault(i => i.TagId == tagId)?.Intensity));
    }

    /// <summary>The symptoms recorded in the period, the most frequent first, ties in catalog order.</summary>
    public static IReadOnlyList<string> SymptomTags(HistoryWindow window)
    {
        var days = new Dictionary<string, int>();
        foreach (var payload in PayloadsByDay(window, ModuleId.Symptoms).Values)
        {
            foreach (var id in ((SymptomsPayload)payload).Items?.Select(i => i.TagId).Distinct() ?? [])
            {
                days[id] = days.GetValueOrDefault(id) + 1;
            }
        }

        return Sorted(days, ModuleCatalog.SymptomTags);
    }

    private static IReadOnlyList<MarkerRow> Rows(HistoryWindow window, Dictionary<DateOnly, ModulePayload> payloads, MarkerSpec spec)
    {
        var count = DayCount(window);
        // Rows are keyed by tag id; a row for a whole field (no tag) uses the empty id.
        var rows = new Dictionary<string, Mark[]>();
        foreach (var (day, payload) in payloads)
        {
            var index = day.DayNumber - window.From.DayNumber;
            foreach (var (tagId, mark) in spec.Marks(payload))
            {
                var id = tagId ?? "";
                if (!rows.TryGetValue(id, out var marks))
                {
                    rows[id] = marks = new Mark[count];
                }

                // Yes wins over No if a day names the same tag twice (cannot happen for valid payloads).
                if (marks[index] != Mark.Yes)
                {
                    marks[index] = mark;
                }
            }
        }

        var ids = Sorted(rows.ToDictionary(r => r.Key, r => r.Value.Count(m => m != Mark.None)), CatalogOptions(spec));
        var notes = spec.Note is null ? null : NotesOf(window, payloads, spec.Note);
        return [.. ids.Select(id => new MarkerRow(spec.Module, spec.FieldKey, id.Length == 0 ? null : id, window.From, rows[id]) { Notes = notes })];
    }

    private static IReadOnlyList<string?> NotesOf(
        HistoryWindow window, Dictionary<DateOnly, ModulePayload> payloads, Func<ModulePayload, string?> note)
    {
        var notes = new string?[DayCount(window)];
        foreach (var (day, payload) in payloads)
        {
            notes[day.DayNumber - window.From.DayNumber] = note(payload);
        }

        return notes;
    }

    private static IReadOnlyList<CatalogItem> CatalogOptions(MarkerSpec spec) =>
        ModuleCatalog.Get(spec.Module).Fields
            .SelectMany(f => f.SubFields.Prepend(f))
            .FirstOrDefault(f => f.Key == spec.FieldKey)?.Options ?? [];

    /// <summary>Ids by frequency (days), then catalog position; ids outside the catalog (custom tags) follow, ordinal.</summary>
    private static List<string> Sorted(Dictionary<string, int> days, IReadOnlyList<CatalogItem> catalog) =>
    [
        .. days
            .Select(d => (Id: d.Key, Days: d.Value, Position: catalog.ToList().FindIndex(c => c.Id == d.Key)))
            .OrderByDescending(d => d.Days)
            .ThenBy(d => d.Position < 0 ? int.MaxValue : d.Position)
            .ThenBy(d => d.Id, StringComparer.Ordinal)
            .Select(d => d.Id),
    ];

    private static IEnumerable<(string? TagId, Mark Mark)> TagMarks(IEnumerable<string>? ids) =>
        ids?.Distinct().Select(id => ((string?)id, Mark.Yes)) ?? [];

    private static IEnumerable<(string? TagId, Mark Mark)> YesNo(bool? value) =>
        value is { } answer ? [(null, answer ? Mark.Yes : Mark.No)] : [];

    /// <summary>The ids that share the highest value of the day (all of them on a tie); none when no value was set.</summary>
    private static IReadOnlyList<string> Strongest(IEnumerable<(string Id, int? Value)>? items)
    {
        var set = items?.Where(i => i.Value is not null).ToList() ?? [];
        return set.Count == 0 ? [] : [.. set.Where(i => i.Value == set.Max(x => x.Value)).Select(i => i.Id)];
    }

    private static IReadOnlyList<IReadOnlyList<string>>? Notes(HistoryWindow window, Dictionary<DateOnly, ModulePayload> payloads, Spec spec)
    {
        if (spec.Note is null)
        {
            return null;
        }

        var notes = new List<IReadOnlyList<string>>(DayCount(window));
        for (var day = window.From; day <= window.To; day = day.AddDays(1))
        {
            notes.Add(payloads.TryGetValue(day, out var payload) ? spec.Note(payload) : []);
        }

        return notes;
    }

    private static double? MaxOf(IEnumerable<int?>? values) =>
        values?.Where(v => v is not null).DefaultIfEmpty(null).Max();

    // The count exists only on days with an entry; a day without one is a gap, and an entry has at least one item.
    private static double? CountOf<T>(IReadOnlyList<T>? items) => items is { Count: > 0 } ? items.Count : null;

    private static int DayCount(HistoryWindow window) => window.To.DayNumber - window.From.DayNumber + 1;

    private static List<double?> Values(HistoryWindow window, Dictionary<DateOnly, ModulePayload> payloads, Func<ModulePayload, double?> value)
    {
        var values = new List<double?>(DayCount(window));
        for (var day = window.From; day <= window.To; day = day.AddDays(1))
        {
            values.Add(payloads.TryGetValue(day, out var payload) ? value(payload) : null);
        }

        return values;
    }

    /// <summary>One payload per day (the last changed, should the store hold two); empty payloads carry nothing.</summary>
    private static Dictionary<DateOnly, ModulePayload> PayloadsByDay(HistoryWindow window, ModuleId module) =>
        window.Of(module)
            .Where(e => e.Day >= window.From && e.Day <= window.To)
            .GroupBy(e => e.Day)
            .ToDictionary(g => g.Key, g => g.Latest().Payload);
}
