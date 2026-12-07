using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;

namespace Neapnote.Ui.Health;

/// <summary>
/// Starts the Health Connect sync on app start and on "Sync now" for the kinds of enabled modules
/// plus the heart kinds while that switch is on. Each run first brings the stored day values up to date
/// (<see cref="HealthDayStore.EnsureCurrentAsync"/>: once after an update or a source change it computes every day
/// again), also without Health Connect, since values from a backup need them as well. While the main switch
/// "Use Health Connect" is off nothing runs at all. Never throws; logs only counts, kinds and error
/// types.
/// </summary>
public sealed class HealthSyncCoordinator(
    IHealthDataSource source,
    IAppSettingsService settings,
    HealthSettingsStore healthSettings,
    HealthSyncService sync,
    HealthDayStore days,
    IClock clock,
    IScreenAwake screenAwake,
    ILogger<HealthSyncCoordinator> logger)
{
    /// <summary>Coming back to the app syncs again only after this long.</summary>
    public static readonly TimeSpan ResumeInterval = TimeSpan.FromMinutes(30);

    private DateTimeOffset? _lastStartUtc;

    /// <summary>
    /// Whether a run is going on (for the "Sync now" waiting state). Counted, not set: runs overlap (a call during a run
    /// gets a follow-up run), and the first to end must not clear it for the other.
    /// </summary>
    public bool IsRunning => Volatile.Read(ref _active) > 0;

    private int _active;

    /// <summary>Whether the run computes every day value again; that may take a few seconds (the pages say why).</summary>
    public bool IsPreparing => days.IsRebuilding;

    /// <summary>Raised when a run starts; not on the UI thread.</summary>
    public event Action? Started;

    /// <summary>
    /// Runs like <see cref="RunAsync"/>, but only when this process has not started a run within
    /// <paramref name="interval"/>. Never throws.
    /// </summary>
    public Task<HealthSyncReport?> RunIfStaleAsync(TimeSpan interval, CancellationToken cancellationToken = default) =>
        _lastStartUtc is { } last && clock.UtcNow - last < interval
            ? Task.FromResult<HealthSyncReport?>(null)
            : RunAsync(cancellationToken);

    private DateTimeOffset? _pausedAtUtc;

    /// <summary>The app went to the background (Android <c>OnStop</c>); <see cref="OnResumed"/> measures the pause from here.</summary>
    public void OnPaused() => _pausedAtUtc = clock.UtcNow;

    /// <summary>
    /// Coming back to the app: syncs like <see cref="RunIfStaleAsync"/> with <see cref="ResumeInterval"/>. A pause in
    /// the background of at least <see cref="ResumeInterval"/> also lets the start sheet ask again
    /// (<see cref="AccessPromptRearmed"/>): Android often keeps the app for days, and "on, but never allowed" must not
    /// wait for a real restart. Its own limits still hold. Never throws.
    /// </summary>
    /// <remarks>
    /// The pause counts, not the age of the last run: switching on without allowing starts no run, and a short pause
    /// after an old run must not ask again.
    /// </remarks>
    public Task<HealthSyncReport?> OnResumed(CancellationToken cancellationToken = default)
    {
        if (_pausedAtUtc is { } paused && clock.UtcNow - paused >= ResumeInterval)
        {
            _promptTaken = false;
            AccessPromptRearmed?.Invoke();
        }

        _pausedAtUtc = null;
        return RunIfStaleAsync(ResumeInterval, cancellationToken);
    }

    /// <summary>Raised when coming back to the app makes the start sheet possible again; not on the UI thread.</summary>
    public event Action? AccessPromptRearmed;

    public bool IsSupported => source.Availability == HealthAvailability.Available;

    /// <summary>
    /// Whether this process asked Android to take the access back (switching off). Android does so only once the app
    /// is closed, and the request cannot be taken back: switched on again before that, the page says so.
    /// </summary>
    public bool AccessGivenBack { get; private set; }

    private bool _promptTaken;

    /// <summary>
    /// Once per process start and per pause of at least <see cref="ResumeInterval"/> (<see cref="OnResumed"/>): whether the start sheet "Health Connect without access" is due:
    /// on, nothing granted, and <see cref="HealthAccessPrompt.IsDue"/>. Counts the sheet as shown. A clear state (off or
    /// granted) resets the count. Returns <c>null</c> when nothing is due; never throws.
    /// </summary>
    public async Task<HealthAccessPromptInfo?> TakeAccessPromptAsync(CancellationToken cancellationToken = default)
    {
        if (_promptTaken || !IsSupported || !settings.IsLoaded)
        {
            return null;
        }

        _promptTaken = true;
        try
        {
            var state = await healthSettings.LoadAccessPromptAsync(cancellationToken);
            if (!await healthSettings.IsEnabledAsync(cancellationToken)
                || (await source.GetGrantedKindsAsync(cancellationToken)).Count > 0)
            {
                if (state.Count > 0)
                {
                    await healthSettings.ResetAccessPromptAsync(cancellationToken);
                }

                return null;
            }

            var today = clock.Today();
            if (!HealthAccessPrompt.IsDue(state, today))
            {
                return null;
            }

            var lost = (await healthSettings.LoadSyncStateAsync(cancellationToken)).LastCompleteRunUtc is not null;
            await healthSettings.SaveAccessPromptAsync(HealthAccessPrompt.Shown(state, today), cancellationToken);
            return new HealthAccessPromptInfo(lost, HealthAccessPrompt.IsLast(state));
        }
        catch (Exception ex)
        {
            HealthPageLog.PromptFailed(logger, ex.GetType().Name);
            return null;
        }
    }

    /// <summary>Gives the Health Connect access back (<see cref="IHealthDataSource.RevokeAccessAsync"/>). Never throws.</summary>
    public async Task GiveBackAccessAsync(CancellationToken cancellationToken = default)
    {
        AccessGivenBack = true;
        try
        {
            await source.RevokeAccessAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            HealthPageLog.RevokeFailed(logger, ex.GetType().Name);
        }
    }

    /// <summary>The last finished run of this process; <c>null</c> before the first.</summary>
    public HealthSyncReport? LastReport { get; private set; }

    /// <summary>Raised after every finished run, also a failed one; not on the UI thread (use <c>InvokeAsync</c>).</summary>
    public event Action? Completed;

    /// <summary>The kinds the app may read now (enabled modules plus heart while on).</summary>
    public async Task<IReadOnlySet<HealthDataKind>> WantedKindsAsync(CancellationToken cancellationToken = default)
    {
        var health = await healthSettings.LoadAsync(cancellationToken);
        return HealthKinds.Wanted(settings.Current.EnabledModules.Select(m => m.Module), health.HeartEnabled);
    }

    /// <summary>
    /// Brings the day values up to date and runs a sync if Health Connect is there. Skipped until the settings are
    /// loaded and while the main switch is off. Returns <c>null</c> when the sync was skipped or failed.
    /// </summary>
    public async Task<HealthSyncReport?> RunAsync(CancellationToken cancellationToken = default)
    {
        // Registered under the lock, started after it: the run must not execute inside the lock.
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationTokenSource stop;
        lock (_gate)
        {
            if (_suspended > 0)
            {
                // A restore is replacing the stored values: a run now would write over them.
                return null;
            }

            stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _running.Add((ended.Task, stop));
        }

        try
        {
            return await RunCoreAsync(stop.Token);
        }
        finally
        {
            lock (_gate)
            {
                _running.Remove((ended.Task, stop));
            }

            stop.Dispose();
            ended.SetResult();
        }
    }

    /// <summary>
    /// Stops a running sync, waits until it has ended and lets no new one start until the result is disposed: a
    /// restore replaces the stored values and the sync state, and a run going on would write its old state back
    /// (the "additive" marks, the day basis). Disposing starts one run, which computes the day values from the
    /// restored values and syncs (only while the main switch is on), unless <paramref name="syncAfterwards"/> is
    /// false: deleting the read values pauses the sync the same way but starts no run afterwards. Never throws.
    /// </summary>
    public async Task<IAsyncDisposable> SuspendAsync(bool syncAfterwards = true)
    {
        List<Task> running;
        lock (_gate)
        {
            _suspended++;
            running = [.. _running.Select(r => r.Run)];
            foreach (var (_, stop) in _running)
            {
                // Not Cancel(): it would run the sync's own code here, inside the lock, where an ending run removes
                // itself from the list being walked. Every source in the list is still undisposed under the lock.
                _ = stop.CancelAsync();
            }
        }

        foreach (var run in running)
        {
            // RunCoreAsync catches everything itself; the cancellation ends it quietly.
            await run;
        }

        return new Suspension(this, syncAfterwards);
    }

    private void Resume(bool syncAfterwards)
    {
        lock (_gate)
        {
            _syncAfterResume |= syncAfterwards;
            _suspended--;
            if (_suspended > 0)
            {
                return;
            }

            syncAfterwards = _syncAfterResume;
            _syncAfterResume = false;
        }

        if (syncAfterwards)
        {
            _ = RunAsync();
        }
    }

    private sealed class Suspension(HealthSyncCoordinator owner, bool syncAfterwards) : IAsyncDisposable
    {
        private int _disposed;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Resume(syncAfterwards);
            }

            return ValueTask.CompletedTask;
        }
    }

    private readonly object _gate = new();
    private readonly List<(Task Run, CancellationTokenSource Stop)> _running = [];
    private int _suspended;

    /// <summary>Whether one of the overlapping suspensions wants a run once the last one is released.</summary>
    private bool _syncAfterResume;

    private async Task<HealthSyncReport?> RunCoreAsync(CancellationToken cancellationToken)
    {
        if (!settings.IsLoaded || !await IsEnabledAsync(cancellationToken))
        {
            return null;
        }

        var start = Stopwatch.GetTimestamp();
        _lastStartUtc = clock.UtcNow;
        Interlocked.Increment(ref _active);
        Started?.Invoke();
        HealthSyncReport? report = null;
        try
        {
            await EnsureDaysAsync(cancellationToken);
            if (!IsSupported)
            {
                return null;
            }

            var wanted = await WantedKindsAsync(cancellationToken);
            // A first import (a kind without a token: new, after a restore or an expired token) writes thousands of
            // rows; the screen stays on meanwhile, released also after a failure.
            using var awake = await IsFirstImportAsync(wanted, cancellationToken) ? screenAwake.KeepOn() : null;
            // Off the UI thread: the first import writes thousands of rows (about 2.5 s for 30 days of steps on
            // the test device), and SQLite works synchronously below its async API.
            report = await Task.Run(() => sync.SyncAsync(wanted, cancellationToken), cancellationToken);
            HealthSyncLog.Finished(logger, report.Outcome, report.Kinds.Count, report.Written, report.Deleted,
                report.Kinds.Sum(k => k.Rejected), (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if (report.RunFailure is { } runFailure)
            {
                HealthSyncLog.RunFailed(logger, runFailure, report.RunErrorType ?? "");
            }

            foreach (var kind in report.Kinds.Where(k => k.Failure is not null))
            {
                HealthSyncLog.KindFailed(logger, kind.Kind, kind.Failure!.Value, kind.ErrorType ?? "");
            }

            foreach (var kind in report.Kinds.Where(k => k.Mode == HealthSyncMode.FullAfterExpiredToken))
            {
                HealthSyncLog.TokenExpired(logger, kind.Kind);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopped for a restore or by the caller; the next run continues.
        }
        catch (Exception ex)
        {
            HealthSyncLog.Failed(logger, ex.GetType().Name);
        }
        finally
        {
            LastReport = report;
            Interlocked.Decrement(ref _active);
            Completed?.Invoke();
        }

        return report;
    }

    /// <summary>
    /// Whether a granted kind of <paramref name="wanted"/> has no token yet, so the run imports its whole window. A
    /// failure counts as no: the sync reports it itself.
    /// </summary>
    private async Task<bool> IsFirstImportAsync(IReadOnlySet<HealthDataKind> wanted, CancellationToken cancellationToken)
    {
        try
        {
            var tokens = (await healthSettings.LoadSyncStateAsync(cancellationToken)).Tokens;
            var granted = await source.GetGrantedKindsAsync(cancellationToken);
            return wanted.Any(kind => granted.Contains(kind) && !tokens.ContainsKey(kind));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Whether the main switch is on; an unreadable setting counts as off (the page says what is wrong).</summary>
    private async Task<bool> IsEnabledAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await healthSettings.IsEnabledAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            HealthSyncLog.Failed(logger, ex.GetType().Name);
            return false;
        }
    }

    /// <summary>A failure leaves the old day values; the next run tries again. Off the UI thread, like the sync.</summary>
    private async Task EnsureDaysAsync(CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (await Task.Run(() => days.EnsureCurrentAsync(cancellationToken), cancellationToken))
            {
                HealthSyncLog.DaysRebuilt(logger, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
        }
        catch (Exception ex)
        {
            HealthSyncLog.DaysFailed(logger, ex.GetType().Name);
        }
    }
}

/// <summary>The start sheet "Health Connect without access" is due.</summary>
/// <param name="Lost">The access was there before (synced once): Android took it back. Otherwise it was never allowed.</param>
/// <param name="IsLast">The third and last time; the sheet says so.</param>
public sealed record HealthAccessPromptInfo(bool Lost, bool IsLast);

/// <summary>Log block 6xxx (6101+ for the Ui). Never a day, value, origin or record ID.</summary>
internal static partial class HealthSyncLog
{
    [LoggerMessage(EventId = 6101, Level = LogLevel.Information,
        Message = "Health sync {Outcome}: {KindCount} kinds, wrote {Written}, removed {Deleted}, rejected {Rejected}, in {ElapsedMs} ms")]
    public static partial void Finished(ILogger logger, HealthSyncOutcome outcome, int kindCount, int written,
        int deleted, int rejected, long elapsedMs);

    [LoggerMessage(EventId = 6102, Level = LogLevel.Warning, Message = "Health sync of {Kind} stopped: {Failure} ({ErrorType})")]
    public static partial void KindFailed(ILogger logger, HealthDataKind kind, HealthSourceFailure failure, string errorType);

    [LoggerMessage(EventId = 6103, Level = LogLevel.Information, Message = "Health changes token of {Kind} expired; imported again")]
    public static partial void TokenExpired(ILogger logger, HealthDataKind kind);

    [LoggerMessage(EventId = 6104, Level = LogLevel.Warning, Message = "Health sync failed with {ErrorType}")]
    public static partial void Failed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 6105, Level = LogLevel.Warning, Message = "Health sync could not start: {Failure} ({ErrorType})")]
    public static partial void RunFailed(ILogger logger, HealthSourceFailure failure, string errorType);

    [LoggerMessage(EventId = 6106, Level = LogLevel.Information, Message = "Health day values computed again in {ElapsedMs} ms")]
    public static partial void DaysRebuilt(ILogger logger, long elapsedMs);

    [LoggerMessage(EventId = 6107, Level = LogLevel.Warning, Message = "Computing the health day values failed with {ErrorType}")]
    public static partial void DaysFailed(ILogger logger, string errorType);
}

/// <summary>The Health Connect page: only error types.</summary>
internal static partial class HealthPageLog
{
    [LoggerMessage(EventId = 6111, Level = LogLevel.Warning, Message = "Loading the Health Connect page failed with {ErrorType}")]
    public static partial void LoadFailed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 6112, Level = LogLevel.Warning, Message = "Asking for Health Connect access failed with {ErrorType}")]
    public static partial void RequestFailed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 6113, Level = LogLevel.Warning, Message = "Saving the Health Connect settings failed with {ErrorType}")]
    public static partial void SaveFailed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 6114, Level = LogLevel.Warning, Message = "Deleting the read health values failed with {ErrorType}")]
    public static partial void DeleteFailed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 6115, Level = LogLevel.Warning, Message = "Giving back the Health Connect access failed with {ErrorType}")]
    public static partial void RevokeFailed(ILogger logger, string errorType);

    [LoggerMessage(EventId = 6116, Level = LogLevel.Warning, Message = "Checking the Health Connect access at start failed with {ErrorType}")]
    public static partial void PromptFailed(ILogger logger, string errorType);
}

/// <summary>The Health Connect lines of the cards on "Today": only error types.</summary>
internal static partial class HealthReadoutLog
{
    [LoggerMessage(EventId = 6131, Level = LogLevel.Warning, Message = "Loading the health values of a day failed with {ErrorType}")]
    public static partial void LoadFailed(ILogger logger, string errorType);
}
