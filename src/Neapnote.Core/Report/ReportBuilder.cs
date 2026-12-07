using Neapnote.Core.Analysis;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.History;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Report;

/// <summary>The figures on the cover, all for the chosen period only.</summary>
/// <param name="RecordedDays">Days with a non-empty own entry of a chosen module other than crash and note (the days the analysis counts as recorded).</param>
/// <param name="Crashes">Crashes that touch the period, each counted once (also one that began before it).</param>
/// <param name="CrashDays">Days of the period that lie in a crash.</param>
/// <param name="MeanOverall">Mean of "overall" (1–5) over the days with a value; null without the module or a value.</param>
/// <param name="PainDays">Days with at least one painful region; null without the pain module.</param>
public sealed record ReportFigures(int Days, int RecordedDays, int Crashes, int CrashDays, double? MeanOverall, int? PainDays);

/// <summary>One region of the pain body map summed over the period.</summary>
/// <param name="Days">Days with pain in this region.</param>
/// <param name="MeanIntensity">Mean strength (0–10) over those days that carry a strength; null if none does.</param>
public sealed record PainRegionSummary(string RegionId, int Days, double? MeanIntensity);

public enum ReportNoteKind
{
    Note,

    /// <summary>"What came before?" of a crash; the day is the crash's first day.</summary>
    BeforeCrash,

    /// <summary>The dose note of a medication; <see cref="ReportNote.TagId"/> names it.</summary>
    DoseNote,
}

/// <summary>One line of free text in the notes appendix (only with "include notes").</summary>
public sealed record ReportNote(DateOnly Day, ReportNoteKind Kind, string Text, string? TagId = null);

/// <summary>
/// The pure parts of the report: figures, pain summary, notes and the filter of hints and crash
/// reviews. Everything works on an already loaded <see cref="HistoryWindow"/>; nothing here reads the store.
/// </summary>
public static class ReportBuilder
{
    public static ReportFigures Figures(HistoryWindow window, IReadOnlySet<ModuleId> modules, DateTimeOffset now,
        TimeZoneInfo zone)
    {
        var days = Length(window);
        var latest = FeatureExtractor.LatestPerDay(window.From, days, window.Entries, modules);
        var recorded = latest.Values.SelectMany(list => list.Select(x => x.Index)).Distinct().Count();

        var spans = window.SpansIn(window.From, window.To, now, zone);
        var crashDays = new HashSet<DateOnly>();
        foreach (var span in spans.Select(s => s.Span))
        {
            var first = span.FirstDay < window.From ? window.From : span.FirstDay;
            var last = span.LastDay > window.To ? window.To : span.LastDay;
            for (var day = first; day <= last; day = day.AddDays(1))
            {
                crashDays.Add(day);
            }
        }

        double? mean = null;
        if (modules.Contains(ModuleId.Energy))
        {
            var values = latest[ModuleId.Energy].Select(x => ((EnergyPayload)x.Payload).Overall).OfType<int>().ToList();
            mean = values.Count > 0 ? values.Average() : null;
        }

        int? painDays = modules.Contains(ModuleId.Pain)
            ? latest[ModuleId.Pain].Count(x => ((PainPayload)x.Payload).Regions is { Count: > 0 })
            : null;
        return new ReportFigures(days, recorded, spans.Count, crashDays.Count, mean, painDays);
    }

    /// <summary>
    /// The pain regions of the period, the most frequent first (ties in the order of <see cref="BodyRegions.All"/>, unknown
    /// ids after them by id). Each day counts with its last saved pain entry, like everywhere else.
    /// </summary>
    public static IReadOnlyList<PainRegionSummary> Pain(HistoryWindow window, IReadOnlySet<ModuleId> modules)
    {
        if (!modules.Contains(ModuleId.Pain))
        {
            return [];
        }

        var latest = FeatureExtractor.LatestPerDay(window.From, Length(window), window.Entries, modules)[ModuleId.Pain];
        var sums = new Dictionary<string, (int Days, int Sum, int Rated)>(StringComparer.Ordinal);
        foreach (var (_, payload) in latest)
        {
            foreach (var region in ((PainPayload)payload).Regions ?? [])
            {
                var (d, s, r) = sums.GetValueOrDefault(region.RegionId);
                sums[region.RegionId] = region.Intensity is { } i ? (d + 1, s + i, r + 1) : (d + 1, s, r);
            }
        }

        var order = BodyRegions.All.Select((r, i) => (r.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        return
        [
            .. sums.OrderByDescending(x => x.Value.Days)
                .ThenBy(x => order.GetValueOrDefault(x.Key, int.MaxValue))
                .ThenBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => new PainRegionSummary(x.Key, x.Value.Days, x.Value.Rated > 0 ? (double)x.Value.Sum / x.Value.Rated : null)),
        ];
    }

    /// <summary>
    /// The free text of the period, by day: the note, "what came before?" of each crash that touches the period (on its
    /// first day) and the dose notes of the chosen medication module. Blank text is left out. Only for "include notes".
    /// </summary>
    public static IReadOnlyList<ReportNote> Notes(HistoryWindow window, IReadOnlySet<ModuleId> modules, DateTimeOffset now,
        TimeZoneInfo zone)
    {
        var notes = new List<ReportNote>();
        var days = Length(window);
        foreach (var entry in window.Entries
                     .Where(e => e.Module == ModuleId.Note && !e.Payload.IsEmpty() && e.Day >= window.From && e.Day <= window.To)
                     .GroupBy(e => e.Day)
                     .Select(g => g.Latest()))
        {
            notes.Add(new ReportNote(entry.Day, ReportNoteKind.Note, ((NotePayload)entry.Payload).Text!.Trim()));
        }

        foreach (var crash in window.SpansIn(window.From, window.To, now, zone))
        {
            if (CrashService.PayloadOf(crash.Crash).SuspectedTrigger is { } text && !string.IsNullOrWhiteSpace(text))
            {
                notes.Add(new ReportNote(crash.Span.FirstDay, ReportNoteKind.BeforeCrash, text.Trim()));
            }
        }

        if (modules.Contains(ModuleId.Medication))
        {
            foreach (var (index, payload) in FeatureExtractor.LatestPerDay(window.From, days, window.Entries, modules)[ModuleId.Medication])
            {
                foreach (var item in ((MedicationPayload)payload).Items ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(item.DoseNote))
                    {
                        notes.Add(new ReportNote(window.From.AddDays(index), ReportNoteKind.DoseNote, item.DoseNote.Trim(), item.TagId));
                    }
                }
            }
        }

        return [.. notes.OrderBy(n => n.Day).ThenBy(n => n.Kind).ThenBy(n => n.TagId, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The hints the report shows: those shown on the analysis page (hidden features stay out) without
    /// the ones that name a feature of a module that is not part of the report. Heart values belong to no module and
    /// stay. Display filter only: nothing is computed again and nothing takes the place of a hint left out.
    /// </summary>
    public static IReadOnlyList<AnalysisHint> Hints(IReadOnlyList<AnalysisHint> hints, IReadOnlySet<string> hidden,
        IReadOnlySet<ModuleId> modules) =>
        [
            .. AnalysisVisibility.Hints(hints, hidden)
                .Where(h => Chosen(h.First.Feature, modules) && (h.Second is null || Chosen(h.Second.Feature, modules))),
        ];

    /// <summary>
    /// The crash reviews of crashes that began in the period, latest first, without hidden features and without rows of
    /// modules that are not part of the report.
    /// </summary>
    public static IReadOnlyList<CrashReview> Reviews(IReadOnlyList<CrashReview> reviews, IReadOnlySet<string> hidden,
        IReadOnlySet<ModuleId> modules, DateOnly from, DateOnly to) =>
        [
            .. reviews.Where(r => r.StartDay >= from && r.StartDay <= to)
                .Select(r => AnalysisVisibility.Review(r, LeftOut(r, hidden, modules))),
        ];

    private static HashSet<string> LeftOut(CrashReview review, IReadOnlySet<string> hidden, IReadOnlySet<ModuleId> modules)
    {
        var keys = new HashSet<string>(hidden, StringComparer.Ordinal);
        foreach (var feature in review.Rows.Select(r => r.Feature).Concat(review.New).Concat(review.OnlyCrashDays))
        {
            if (!Chosen(feature, modules))
            {
                keys.Add(feature.Key);
            }
        }

        return keys;
    }

    private static bool Chosen(AnalysisFeature feature, IReadOnlySet<ModuleId> modules) =>
        feature.Module is not { } module || modules.Contains(module);

    private static int Length(HistoryWindow window) => window.To.DayNumber - window.From.DayNumber + 1;
}
