using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;

namespace Neapnote.Core.CheckIn;

public enum CrashResult
{
    Saved,

    /// <summary>The check found nothing against the crash; nothing was stored.</summary>
    Valid,
    NotFound,

    /// <summary>The payload has invalid fields (missing beginning, text too long, ...).</summary>
    Invalid,
    EndBeforeStart,
    StartInFuture,
    EndInFuture,

    /// <summary>The crash overlaps another one.</summary>
    Overlap,

    /// <summary>The crash has no end, but another crash begins after it.</summary>
    LaterCrashExists,

    /// <summary>The crash has no end, but another crash is still running.</summary>
    AnotherRunning,

    /// <summary>Storing failed. Never returned by the service itself, which lets storage errors through; callers use it.</summary>
    StorageFailed,
}

/// <summary>
/// The outcome of changing a crash. <see cref="Entry"/> is set when <see cref="Result"/> is <see cref="CrashResult.Saved"/>;
/// <see cref="Conflict"/> names the other crash when the change was refused because of it (overlap, later or running crash).
/// </summary>
public sealed record CrashSaveResult(CrashResult Result, Entry? Entry = null, Entry? Conflict = null);

/// <summary>All readable crashes, sorted by beginning. Unreadable entries are counted, not returned.</summary>
public sealed record CrashList(IReadOnlyList<Entry> Crashes, int SkippedCount)
{
    public Entry? Running => Crashes.FirstOrDefault(c => CrashService.PayloadOf(c).EndUtc is null);
}

/// <summary>
/// The crash flow: at most one crash runs, crashes never overlap, and nothing lies in the future.
/// Errors are results, never exceptions that could carry health data. Changes run one at a time, so a double tap
/// on start cannot create two crashes and ending twice keeps the first end. Core does not log.
/// Reads for display share one load of all crashes until an entry changes (banner, Today card, settings); start, end,
/// save and the check always read the stored crashes afresh, so their rules never see an older state.
/// </summary>
public sealed class CrashService(IEntryRepository repository, IClock clock, EntryChanges changes)
{
    private readonly SemaphoreSlim _changing = new(1, 1);

    // One key: the load always covers all crashes.
    private readonly SharedLoad<bool, CrashList> _all = new(changes);

    public static CrashPayload PayloadOf(Entry crash) => (CrashPayload)crash.Payload;

    /// <summary>All crashes for display, shared between callers. The list cannot be changed by a caller.</summary>
    public Task<CrashList> GetAllAsync(CancellationToken cancellationToken = default) =>
        _all.GetAsync(true, ReadStoredAsync, cancellationToken);

    public async Task<Entry?> GetRunningAsync(CancellationToken cancellationToken = default) =>
        (await GetAllAsync(cancellationToken)).Running;

    /// <summary>The crashes that touch the local <paramref name="day"/>, in order of their beginning.</summary>
    public async Task<IReadOnlyList<Entry>> CrashesOverlappingAsync(DateOnly day, CancellationToken cancellationToken = default)
    {
        var zone = clock.LocalTimeZone;
        var all = await GetAllAsync(cancellationToken);
        return [.. all.Crashes.Where(c => CrashSpans.Touches(PayloadOf(c), day, zone))];
    }

    /// <summary>
    /// Starts a crash now. If one is already running, that one is returned and nothing is stored (protects against
    /// a double tap).
    /// </summary>
    public async Task<CrashSaveResult> StartAsync(CancellationToken cancellationToken = default)
    {
        await _changing.WaitAsync(cancellationToken);
        try
        {
            if ((await ReadStoredAsync(cancellationToken)).Running is { } running)
            {
                return new CrashSaveResult(CrashResult.Saved, running);
            }

            return await SaveCoreAsync(null, new CrashPayload { StartUtc = ToMinute(clock.UtcNow) }, cancellationToken);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>
    /// Ends the crash now. The end is never before the beginning, even after the device clock was set back. A crash
    /// that already has an end keeps it, so a double tap or an outdated screen cannot move it.
    /// </summary>
    public async Task<CrashSaveResult> EndAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _changing.WaitAsync(cancellationToken);
        try
        {
            var all = await ReadStoredAsync(cancellationToken);
            if (all.Crashes.FirstOrDefault(c => c.Id == id) is not { } crash)
            {
                return new CrashSaveResult(CrashResult.NotFound);
            }

            var payload = PayloadOf(crash);
            if (payload.EndUtc is not null)
            {
                return new CrashSaveResult(CrashResult.Saved, crash);
            }

            var now = ToMinute(clock.UtcNow);
            var end = payload.StartUtc is { } start && start > now ? start : now;
            return await SaveCoreAsync(id, payload with { EndUtc = end }, cancellationToken);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Creates a crash (<paramref name="id"/> null) or replaces the one with that ID, moving it to its new day.</summary>
    public async Task<CrashSaveResult> SaveAsync(Guid? id, CrashPayload payload, CancellationToken cancellationToken = default)
    {
        await _changing.WaitAsync(cancellationToken);
        try
        {
            return await SaveCoreAsync(id, payload, cancellationToken);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Applies the rules of <see cref="SaveAsync"/> without storing anything, so a form can tell the reason early.</summary>
    public async Task<CrashSaveResult> ValidateAsync(Guid? id, CrashPayload payload, CancellationToken cancellationToken = default)
    {
        var all = await ReadStoredAsync(cancellationToken);
        var existing = all.Crashes.FirstOrDefault(c => c.Id == id);
        if (id is not null && existing is null)
        {
            return new CrashSaveResult(CrashResult.NotFound);
        }

        var (failure, conflict) = Check(payload, existing is null ? null : PayloadOf(existing), all.Crashes.Where(c => c.Id != id).ToList());
        return new CrashSaveResult(failure ?? CrashResult.Valid, Conflict: conflict);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _changing.WaitAsync(cancellationToken);
        try
        {
            return await repository.DeleteAsync(id, cancellationToken);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>The stored crashes, read now and never from the shared load.</summary>
    private async Task<CrashList> ReadStoredAsync(CancellationToken cancellationToken)
    {
        var result = await repository.GetModuleAsync(ModuleId.Crash, cancellationToken: cancellationToken);
        return new CrashList([.. result.Entries.OrderBy(c => PayloadOf(c).StartUtc).ThenBy(c => c.CreatedUtc)], result.SkippedCount);
    }

    private async Task<CrashSaveResult> SaveCoreAsync(Guid? id, CrashPayload payload, CancellationToken cancellationToken)
    {
        var all = await ReadStoredAsync(cancellationToken);
        Entry? existing = null;
        if (id is { } wanted && (existing = all.Crashes.FirstOrDefault(c => c.Id == wanted)) is null)
        {
            return new CrashSaveResult(CrashResult.NotFound);
        }

        var (failure, conflict) = Check(payload, existing is null ? null : PayloadOf(existing), all.Crashes.Where(c => c.Id != id).ToList());
        if (failure is not null)
        {
            return new CrashSaveResult(failure.Value, Conflict: conflict);
        }

        var day = clock.ToLocalDay(payload.StartUtc!.Value);
        var entry = existing is null
            ? Entry.Create(day, payload, clock)
            : existing.WithPayload(payload, clock) with { Day = day };
        await repository.SaveAsync(entry, cancellationToken);
        return new CrashSaveResult(CrashResult.Saved, entry);
    }

    private (CrashResult? Failure, Entry? Conflict) Check(CrashPayload payload, CrashPayload? stored, IReadOnlyList<Entry> others)
    {
        if (payload.StartUtc is not { } start)
        {
            return (CrashResult.Invalid, null);
        }

        if (payload.EndUtc is { } end && end < start)
        {
            return (CrashResult.EndBeforeStart, null);
        }

        // Only a changed time can be refused as future: after the device clock was set back, a stored time may lie
        // ahead, and the crash must still be editable and endable.
        var now = clock.UtcNow;
        if (start > now && start != stored?.StartUtc)
        {
            return (CrashResult.StartInFuture, null);
        }

        if (payload.EndUtc > now && payload.EndUtc != stored?.EndUtc && payload.EndUtc != start)
        {
            return (CrashResult.EndInFuture, null);
        }

        if (payload.GetInvalidFields().Count > 0)
        {
            return (CrashResult.Invalid, null);
        }

        if (payload.EndUtc is null)
        {
            if (others.FirstOrDefault(o => PayloadOf(o).EndUtc is null) is { } running)
            {
                return (CrashResult.AnotherRunning, running);
            }

            if (others.FirstOrDefault(o => PayloadOf(o).StartUtc > start) is { } later)
            {
                return (CrashResult.LaterCrashExists, later);
            }
        }

        // A running crash lasts until further notice; times that only touch do not overlap.
        var open = DateTimeOffset.MaxValue;
        var thisEnd = payload.EndUtc ?? open;
        var overlapping = others.FirstOrDefault(o =>
            start < (PayloadOf(o).EndUtc ?? open) && PayloadOf(o).StartUtc < thisEnd);
        return overlapping is null ? (null, null) : (CrashResult.Overlap, overlapping);
    }

    /// <summary>
    /// The instant rounded down to the minute: the time fields work in minutes, and a crash must not begin before
    /// its predecessor ended.
    /// </summary>
    public static DateTimeOffset ToMinute(DateTimeOffset instant) =>
        new(instant.UtcTicks - instant.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero);
}
