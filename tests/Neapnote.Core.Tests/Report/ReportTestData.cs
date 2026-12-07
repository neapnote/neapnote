using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.History;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Report;

/// <summary>Entries for the report tests, by date, in UTC (one zone keeps the crash days obvious).</summary>
internal sealed class ReportTestData
{
    public static readonly DateTimeOffset Now = new(2026, 11, 14, 18, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly Today = new(2026, 11, 14);

    public List<Entry> Entries { get; } = [];

    public static DateOnly D(int month, int day) => new(2026, month, day);

    public ReportTestData Add(DateOnly day, ModulePayload payload, int hour = 20)
    {
        var at = new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero);
        Entries.Add(new Entry { Id = Guid.NewGuid(), Day = day, CreatedUtc = at, UpdatedUtc = at, Payload = payload });
        return this;
    }

    /// <param name="last">Last local day the crash touches; null for a running crash.</param>
    public ReportTestData Crash(DateOnly first, DateOnly? last, string? trigger = null)
    {
        var start = new DateTimeOffset(first.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
        DateTimeOffset? end = last is { } l ? new DateTimeOffset(l.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero) : null;
        return Add(first, new CrashPayload { StartUtc = start, EndUtc = end, SuspectedTrigger = trigger }, 10);
    }

    public HistoryWindow Window(DateOnly from, DateOnly to) => new(
        from,
        to,
        [.. Entries.Where(e => e.Day >= from && e.Day <= to)],
        [.. Entries.Where(e => e.Module == ModuleId.Crash)],
        0);

    public static IReadOnlySet<ModuleId> All { get; } = Enum.GetValues<ModuleId>().ToHashSet();

    public static IReadOnlySet<ModuleId> Without(params ModuleId[] modules) => All.Except(modules).ToHashSet();

    public static AnalysisFeature Feature(string key, ModuleId? module, bool continuous = true) =>
        new(key, module, module is null ? FeatureOrigin.Health : FeatureOrigin.Entry, key, null, continuous, key, false);

    public static AnalysisHint Hint(AnalysisFeature first, AnalysisFeature? second = null) => new(
        new AnalysisCondition(first, ConditionCut.Present, null),
        second is null ? null : new AnalysisCondition(second, ConditionCut.Present, null),
        5, 8, 0.2, 3, 0.001, 0.01, [3, 1, 1], HintStrength.Strong, new DayComparison(10, 4, 100, 10, 4, 0.01), []);

    public static CrashReviewRow Row(AnalysisFeature feature) =>
        new(feature, 0.9, 8, 4, 2, 6, 0, 10, [8, 8, 8], 60);

    public static CrashReview Review(DateOnly start, params AnalysisFeature[] rows) =>
        new(start, 60, [.. rows.Select(Row)], [], []);
}
