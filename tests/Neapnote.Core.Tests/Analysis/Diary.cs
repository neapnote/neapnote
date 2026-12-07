using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Analysis;

/// <summary>A hand-written diary for the analysis tests: entries by "days ago" up to <see cref="Today"/>.</summary>
internal sealed class Diary
{
    public static readonly DateTimeOffset Now = new(2026, 6, 30, 20, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly Today = new(2026, 6, 30);

    public List<Entry> Entries { get; } = [];

    public Diary Day(int daysAgo, ModulePayload payload)
    {
        var day = Today.AddDays(-daysAgo);
        var at = new DateTimeOffset(day.ToDateTime(new TimeOnly(20, 0)), TimeSpan.Zero);
        Entries.Add(new Entry { Id = Guid.NewGuid(), Day = day, CreatedUtc = at, UpdatedUtc = at, Payload = payload });
        return this;
    }

    /// <param name="days">Whole local days the crash touches; null for a running crash.</param>
    public Diary Crash(int daysAgo, int? days = 1, int hour = 10)
    {
        var day = Today.AddDays(-daysAgo);
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero);
        DateTimeOffset? end = days is { } d ? start.AddDays(d - 1).AddHours(1) : null;
        Entries.Add(new Entry
        {
            Id = Guid.NewGuid(), Day = day, CreatedUtc = start, UpdatedUtc = start,
            Payload = new CrashPayload { StartUtc = start, EndUtc = end },
        });
        return this;
    }

    public AnalysisInput Input(IReadOnlyList<HealthDay>? health = null, IReadOnlySet<ModuleId>? modules = null) =>
        new(Now, TimeZoneInfo.Utc, Entries, health ?? [], modules ?? SyntheticData.Modules, true);
}
