using Neapnote.Core.Platform;
using Neapnote.Core.Storage;

namespace Neapnote.Core.Health;

public enum HealthSyncMode
{
    /// <summary>No token: the 30-day window was read and replaced.</summary>
    Full,
    /// <summary>Changes since the stored token were applied.</summary>
    Incremental,
    /// <summary>The token had expired; the window was read again.</summary>
    FullAfterExpiredToken,
}

/// <summary>What happened to one kind. <see cref="Failure"/> is set when it stopped early.</summary>
public sealed record HealthKindSyncResult(
    HealthDataKind Kind, HealthSyncMode? Mode, int Written, int Deleted, int Rejected,
    HealthSourceFailure? Failure = null, string? ErrorType = null);

public enum HealthSyncOutcome
{
    NotSupported,
    /// <summary>Nothing to read: no wanted kind is granted.</summary>
    NothingGranted,
    Completed,
    /// <summary>At least one kind failed; the others may have finished.</summary>
    Partial,
}

/// <param name="RunFailure">Set when the run stopped before any kind (asking for the granted kinds failed).</param>
public sealed record HealthSyncReport(
    HealthSyncOutcome Outcome, IReadOnlyList<HealthKindSyncResult> Kinds,
    HealthSourceFailure? RunFailure = null, string? RunErrorType = null)
{
    public int Written => Kinds.Sum(k => k.Written);

    public int Deleted => Kinds.Sum(k => k.Deleted);
}

/// <summary>
/// Reads Health Connect into <c>health_samples</c>: full import of the last 30 days without a token,
/// then incremental through the changes token, full again when the token expired. Foreground only; the caller
/// starts it on app start and on "Sync now". Core does not log; the caller logs the report.
/// </summary>
public sealed class HealthSyncService(
    IHealthDataSource source, IHealthSampleRepository samples, HealthSettingsStore store, IClock clock,
    HealthDayStore days)
{
    public static readonly TimeSpan InitialWindow = TimeSpan.FromDays(30);

    /// <summary>Guards against a source that never stops paging.</summary>
    internal const int MaxPages = 2_000;

    private readonly object _lock = new();

    /// <summary>The latest run: the one going on, or the follow-up waiting for it.</summary>
    private Task<HealthSyncReport>? _running;

    /// <summary>The follow-up that has not started yet; later calls join it.</summary>
    private FollowUp? _pending;

    /// <summary>
    /// Syncs the <paramref name="wanted"/> kinds that are granted. A call while a run is going on does not join it: the
    /// run asked for the granted kinds at its start, and a kind allowed since (the usual reason for the call) would be
    /// left out. It gets one follow-up run instead, shared by every call until it starts, for all the kinds they want.
    /// The follow-up waits for the run before it (whatever its outcome) and stops before it starts when
    /// <paramref name="cancellationToken"/> of the call that created it is cancelled. Joined calls share the run's
    /// token: the only caller cancels every run at once (to pause the sync for a restore), never one alone.
    /// </summary>
    public Task<HealthSyncReport> SyncAsync(IReadOnlySet<HealthDataKind> wanted,
        CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (_pending is { } pending)
            {
                pending.Wanted.UnionWith(wanted);
                return pending.Run;
            }

            if (_running is { IsCompleted: false } running)
            {
                var followUp = new FollowUp([.. wanted]);
                followUp.Run = RunAfterAsync(running, followUp, cancellationToken);
                _pending = followUp;
                _running = followUp.Run;
                return followUp.Run;
            }

            _running = RunAsync(wanted, cancellationToken);
            return _running;
        }
    }

    private async Task<HealthSyncReport> RunAfterAsync(Task previous, FollowUp followUp,
        CancellationToken cancellationToken)
    {
        // Never inside the caller's lock: the follow-up is registered before it goes on.
        await Task.Yield();
        try
        {
            await previous;
        }
        catch (Exception)
        {
            // The callers of that run see its failure; this one starts afresh.
        }

        HashSet<HealthDataKind> wanted;
        lock (_lock)
        {
            if (_pending == followUp)
            {
                _pending = null;
            }

            wanted = [.. followUp.Wanted];
        }

        cancellationToken.ThrowIfCancellationRequested();
        return await RunAsync(wanted, cancellationToken);
    }

    /// <summary>A run waiting for the one going on; <see cref="Wanted"/> grows until it starts (under the lock).</summary>
    private sealed class FollowUp(HashSet<HealthDataKind> wanted)
    {
        public HashSet<HealthDataKind> Wanted { get; } = wanted;

        public Task<HealthSyncReport> Run { get; set; } = null!;
    }

    private async Task<HealthSyncReport> RunAsync(IReadOnlySet<HealthDataKind> wanted,
        CancellationToken cancellationToken)
    {
        await Task.Yield();
        if (source.Availability != HealthAvailability.Available)
        {
            return new HealthSyncReport(HealthSyncOutcome.NotSupported, []);
        }

        IReadOnlySet<HealthDataKind> granted;
        try
        {
            granted = await source.GetGrantedKindsAsync(cancellationToken);
        }
        catch (HealthSourceException ex)
        {
            return new HealthSyncReport(HealthSyncOutcome.Partial, [], ex.Failure, ex.ErrorType);
        }

        var active = HealthKinds.All.Where(k => wanted.Contains(k) && granted.Contains(k)).ToList();
        var state = await store.LoadSyncStateAsync(cancellationToken);

        // Kinds no longer read lose their token: granting them again starts with a full import.
        var tokens = state.Tokens.Where(p => active.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
        if (tokens.Count != state.Tokens.Count)
        {
            state = state with { Tokens = tokens };
            await store.SaveSyncStateAsync(state, cancellationToken);
        }

        if (active.Count == 0)
        {
            return new HealthSyncReport(HealthSyncOutcome.NothingGranted, []);
        }

        var results = new List<HealthKindSyncResult>();
        // One computation for the whole run: per kind, the first import would read the stored samples of every day
        // several times (and compute every day again for each new source), about 20 s of 50 on the test device.
        var changedDays = new HashSet<(DateOnly, HealthDataKind)>();
        try
        {
            foreach (var kind in active)
            {
                cancellationToken.ThrowIfCancellationRequested();
                HealthKindSyncResult result;
                (result, state) = await SyncKindAsync(kind, state, changedDays, cancellationToken);
                results.Add(result);
                if (result.Failure is HealthSourceFailure.NotForeground or HealthSourceFailure.RateLimited
                    or HealthSourceFailure.Unavailable)
                {
                    // The remaining kinds would fail the same way; the next run continues.
                    break;
                }
            }
        }
        finally
        {
            // Also after a failure: the pages written before it are stored and count.
            await days.RefreshAsync(changedDays, CancellationToken.None);
        }

        var complete = results.Count == active.Count && results.TrueForAll(r => r.Failure is null);
        if (complete)
        {
            state = state with { LastCompleteRunUtc = clock.UtcNow };
            await store.SaveSyncStateAsync(state, cancellationToken);
        }

        return new HealthSyncReport(complete ? HealthSyncOutcome.Completed : HealthSyncOutcome.Partial, results);
    }

    private async Task<(HealthKindSyncResult Result, HealthSyncState State)> SyncKindAsync(HealthDataKind kind,
        HealthSyncState state, HashSet<(DateOnly, HealthDataKind)> changedDays, CancellationToken cancellationToken)
    {
        // Only the field of this kind is computed again; a training's next day is added by the day store.
        void Changed(HealthApplyResult applied)
        {
            foreach (var day in applied.ChangedDays ?? [])
            {
                changedDays.Add((day, kind));
            }
        }

        var written = 0;
        var deleted = 0;
        var rejected = 0;
        HealthSyncMode? mode = null;
        try
        {
            if (state.Tokens.TryGetValue(kind, out var token))
            {
                mode = HealthSyncMode.Incremental;
                try
                {
                    for (var page = 0; page < MaxPages; page++)
                    {
                        var changes = await source.GetChangesAsync(kind, token, cancellationToken);
                        var applied = await samples.ApplyAsync(kind, changes.Upserts, changes.DeletedIds, null,
                            cancellationToken);
                        Changed(applied);
                        (written, deleted, rejected) =
                            (written + applied.Written, deleted + applied.Deleted, rejected + applied.Rejected);
                        token = changes.NextToken;
                        state = WithToken(state, kind, token);
                        await store.SaveSyncStateAsync(state, cancellationToken);
                        if (!changes.HasMore)
                        {
                            break;
                        }
                    }
                }
                catch (HealthSourceException ex) when (ex.Failure == HealthSourceFailure.TokenExpired)
                {
                    mode = HealthSyncMode.FullAfterExpiredToken;
                    state = WithoutToken(state, kind);
                    await store.SaveSyncStateAsync(state, cancellationToken);
                    (written, deleted, rejected, state) = await FullImportAsync(kind, state, written, deleted,
                        rejected, Changed, cancellationToken);
                }
            }
            else
            {
                mode = HealthSyncMode.Full;
                (written, deleted, rejected, state) = await FullImportAsync(kind, state, 0, 0, 0, Changed,
                    cancellationToken);
            }

            return (new HealthKindSyncResult(kind, mode, written, deleted, rejected), state);
        }
        catch (HealthSourceException ex)
        {
            if (ex.Failure == HealthSourceFailure.PermissionMissing)
            {
                state = WithoutToken(state, kind);
                await store.SaveSyncStateAsync(state, cancellationToken);
            }

            return (new HealthKindSyncResult(kind, mode, written, deleted, rejected, ex.Failure, ex.ErrorType), state);
        }
    }

    /// <summary>
    /// The token is taken before reading, so changes made while reading arrive with the next incremental run; the
    /// window is replaced in one write, so deletions made in Health Connect while no token was valid disappear. A kind
    /// marked additive (<see cref="HealthSyncState.AdditiveKinds"/>) only adds and updates.
    /// </summary>
    private async Task<(int Written, int Deleted, int Rejected, HealthSyncState State)> FullImportAsync(
        HealthDataKind kind, HealthSyncState state, int written, int deleted, int rejected,
        Action<HealthApplyResult> changed, CancellationToken cancellationToken)
    {
        var token = await source.GetChangesTokenAsync(kind, cancellationToken);
        var to = clock.UtcNow;
        var from = to - InitialWindow;
        var read = new List<HealthSample>();
        string? pageToken = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var result = await source.ReadAsync(kind, from, to, pageToken, cancellationToken);
            read.AddRange(result.Samples);
            pageToken = result.NextPageToken;
            if (pageToken is null)
            {
                break;
            }
        }

        // After a restore the stored values may hold days this Health Connect does not know (a new phone): the first
        // import then only adds. Deletions arrive later through the changes log.
        var additive = state.AdditiveKinds.Contains(kind);
        var applied = await samples.ApplyAsync(kind, read, [], additive ? null : from, cancellationToken);
        changed(applied);
        // Token and mark in one write: the mark goes only with a successful import.
        state = WithToken(state, kind, token) with { AdditiveKinds = Without(state.AdditiveKinds, kind) };
        await store.SaveSyncStateAsync(state, cancellationToken);
        return (written + applied.Written, deleted + applied.Deleted, rejected + applied.Rejected, state);
    }

    private static HashSet<HealthDataKind> Without(IReadOnlySet<HealthDataKind> kinds, HealthDataKind kind) =>
        [.. kinds.Where(k => k != kind)];

    private static HealthSyncState WithToken(HealthSyncState state, HealthDataKind kind, string token)
    {
        var tokens = state.Tokens.ToDictionary(p => p.Key, p => p.Value);
        tokens[kind] = token;
        return state with { Tokens = tokens };
    }

    private static HealthSyncState WithoutToken(HealthSyncState state, HealthDataKind kind) =>
        state with { Tokens = state.Tokens.Where(p => p.Key != kind).ToDictionary(p => p.Key, p => p.Value) };
}
