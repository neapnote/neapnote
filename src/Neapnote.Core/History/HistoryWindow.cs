using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.History;

/// <summary>A crash with the local days it covers.</summary>
public sealed record CrashInSpan(Entry Crash, CrashSpan Span);

/// <summary>
/// The decrypted entries of a period, held in memory by the history page only. <see cref="Entries"/> are the entries
/// of the period (crashes included, by their start day); <see cref="Crashes"/> are all readable crashes, also those
/// that began before the period. A shorter period is cut from a longer one with <see cref="Slice"/>, without reading
/// the store again.
/// </summary>
public sealed record HistoryWindow(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<Entry> Entries,
    IReadOnlyList<Entry> Crashes,
    int SkippedCount)
{
    public bool Covers(DateOnly from, DateOnly to) => from >= From && to <= To;

    /// <summary>The part of this window from <paramref name="from"/> to <paramref name="to"/>; days outside the window stay out.</summary>
    public HistoryWindow Slice(DateOnly from, DateOnly to)
    {
        from = from < From ? From : from;
        to = to > To ? To : to;
        return this with { From = from, To = to, Entries = [.. Entries.Where(e => e.Day >= from && e.Day <= to)] };
    }

    /// <summary>The entries of one module in the period, ordered by day.</summary>
    public IEnumerable<Entry> Of(ModuleId module) => Entries.Where(e => e.Module == module);

    /// <summary>
    /// All crashes with their days, ordered by beginning. The enabled flag of the module plays no part: crashes of a
    /// switched-off module are shown too.
    /// </summary>
    public IReadOnlyList<CrashInSpan> Spans(DateTimeOffset now, TimeZoneInfo zone) =>
    [
        .. Crashes
            .Select(c => new CrashInSpan(c, CrashSpans.Of(CrashService.PayloadOf(c), now, zone)))
            .OrderBy(c => CrashService.PayloadOf(c.Crash).StartUtc)
            .ThenBy(c => c.Crash.CreatedUtc),
    ];

    /// <summary>The crashes that touch the period, newest first (the crash list).</summary>
    public IReadOnlyList<CrashInSpan> SpansIn(DateOnly from, DateOnly to, DateTimeOffset now, TimeZoneInfo zone) =>
    [
        .. Spans(now, zone).Where(c => c.Span.FirstDay <= to && c.Span.LastDay >= from).Reverse(),
    ];
}
