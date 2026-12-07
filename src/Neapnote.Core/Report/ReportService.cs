using Neapnote.Core.Analysis;
using Neapnote.Core.Health;
using Neapnote.Core.History;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;

namespace Neapnote.Core.Report;

/// <summary>Everything one report shows, loaded for one request.</summary>
/// <param name="Window">The entries of the chosen modules in the period and every crash; notes only with the option.</param>
/// <param name="Health">Health Connect day values of the period; empty while it is off.</param>
/// <param name="Analysis">The analysis (cached run of the analysis page); null without hints and reviews.</param>
/// <param name="Hints">The hints to show (hidden features and modules left out of the report are filtered).</param>
/// <param name="Reviews">Crash reviews of crashes that began in the period, filtered the same way.</param>
/// <param name="HiddenFeatures">Hidden features of the analysis page; the report says how many, never which.</param>
/// <param name="SkippedEntries">Stored entries that could not be read and are missing from the report or its hints, each once.</param>
public sealed record ReportData(
    ReportRequest Request,
    DateTimeOffset Now,
    TimeZoneInfo Zone,
    HistoryWindow Window,
    IReadOnlyList<HealthDay> Health,
    bool HeartEnabled,
    ReportFigures Figures,
    IReadOnlyList<PainRegionSummary> Pain,
    IReadOnlyList<ReportNote> Notes,
    AnalysisRun? Analysis,
    IReadOnlyList<AnalysisHint> Hints,
    IReadOnlyList<CrashReview> Reviews,
    int HiddenFeatures,
    int SkippedEntries)
{
    public DateOnly From => Window.From;

    public DateOnly To => Window.To;
}

/// <summary>
/// Loads a report: the entries of the chosen modules in the period plus every crash in one query
/// (notes are read only with "include notes"), the Health Connect day values of the period, and the analysis from its
/// cache when hints are part of the report. Nothing is kept: a report is made rarely and its data stay in memory only
/// while the page shows it. Core does not log; the caller logs failures by type only.
/// </summary>
public sealed class ReportService(
    IEntryRepository entries,
    HealthDayStore healthDays,
    HealthSettingsStore healthSettings,
    AnalysisService analysis,
    IAppSettingsService settings,
    IClock clock)
{
    public async Task<ReportData> LoadAsync(ReportRequest request, CancellationToken cancellationToken = default)
    {
        if (!request.IsValid)
        {
            throw new ArgumentException("The period is not one of the choices.", nameof(request));
        }

        await settings.EnsureLoadedAsync(cancellationToken);
        var now = clock.UtcNow;
        var zone = clock.LocalTimeZone;
        var to = clock.ToLocalDay(now);
        var from = request.FirstDay(to);

        var entriesTask = entries.GetRangeOfModulesAsync(from, to, request.ModulesToLoad(), ModuleId.Crash, cancellationToken);
        var healthTask = healthDays.GetRangeAsync(from, to, cancellationToken);
        var heartTask = healthSettings.LoadAsync(cancellationToken);
        var analysisTask = request.IncludeHints ? RunAnalysisAsync(cancellationToken) : Task.FromResult<AnalysisRun?>(null);
        await Task.WhenAll(entriesTask, healthTask, heartTask, analysisTask);

        var loaded = await entriesTask;
        var window = new HistoryWindow(
            from,
            to,
            [.. loaded.Entries.Where(e => e.Day >= from && e.Day <= to)],
            [.. loaded.Entries.Where(e => e.Module == ModuleId.Crash)],
            loaded.SkippedCount);
        var run = await analysisTask;
        var hidden = AnalysisVisibility.Normalize(settings.Current.Preferences.HiddenAnalysisFeatures).ToHashSet(StringComparer.Ordinal);

        return new ReportData(
            request,
            now,
            zone,
            window,
            (await healthTask).Days,
            (await heartTask).HeartEnabled,
            ReportBuilder.Figures(window, request.Modules, now, zone),
            ReportBuilder.Pain(window, request.Modules),
            request.IncludeNotes ? ReportBuilder.Notes(window, request.Modules, now, zone) : [],
            run,
            run is null ? [] : ReportBuilder.Hints(run.Result.Hints, hidden, request.Modules),
            run is null ? [] : ReportBuilder.Reviews(run.Result.CrashReviews, hidden, request.Modules, from, to),
            hidden.Count,
            CountSkipped(loaded, run));
    }

    /// <summary>
    /// Each unreadable entry once: the report and its analysis read overlapping sets (all crashes, the days of the
    /// period), and an entry missing from either one is missing from the report.
    /// </summary>
    private static int CountSkipped(EntryQueryResult loaded, AnalysisRun? run) =>
        loaded.SkippedIds.Union(run?.SkippedIds ?? [], StringComparer.Ordinal).Count();

    private async Task<AnalysisRun?> RunAnalysisAsync(CancellationToken cancellationToken) =>
        await analysis.RunAsync(cancellationToken);
}
