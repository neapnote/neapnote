using Neapnote.Core.Health;
using Neapnote.Core.Platform;

namespace Neapnote.Core.Tests.Fakes;

/// <summary>
/// A scripted Health Connect: records per kind, a change log with numbered tokens, expired tokens and injectable failures.
/// </summary>
public sealed class FakeHealthDataSource : IHealthDataSource
{
    private readonly List<(int Seq, HealthDataKind Kind, HealthSample? Upsert, string? DeletedId)> _log = [];

    public HealthAvailability Availability { get; set; } = HealthAvailability.Available;

    public HashSet<HealthDataKind> Granted { get; } = [];

    public Dictionary<HealthDataKind, List<HealthSample>> Records { get; } = [];

    public HashSet<string> ExpiredTokens { get; } = [];

    /// <summary>Records per page for <see cref="ReadAsync"/>; changes per page for <see cref="GetChangesAsync"/>.</summary>
    public int PageSize { get; set; } = 1000;

    /// <summary>Throws from any read of the kind (after <see cref="FailAfterCalls"/> successful calls).</summary>
    public Dictionary<HealthDataKind, HealthSourceFailure> Failures { get; } = [];

    public int FailAfterCalls { get; set; }

    public HealthSourceFailure? GrantedFailure { get; set; }

    public List<(HealthDataKind Kind, DateTimeOffset From, DateTimeOffset To)> Reads { get; } = [];

    public List<HealthDataKind> ChangeCalls { get; } = [];

    private int _calls;
    private int _issued;

    public void Add(HealthSample sample)
    {
        Store(sample);
        _log.Add((_log.Count + 1, sample.Kind, sample, null));
    }

    public void Delete(HealthDataKind kind, string id)
    {
        Records[kind].RemoveAll(s => s.Id == id);
        _log.Add((_log.Count + 1, kind, null, id));
    }

    /// <summary>Adds a record without a change-log entry (as if it predated every token).</summary>
    public void Seed(HealthSample sample) => Store(sample);

    /// <summary>When set, <see cref="GetGrantedKindsAsync"/> waits for it (to hold a run open in a test).</summary>
    public TaskCompletionSource? GrantedGate { get; set; }

    public async Task<IReadOnlySet<HealthDataKind>> GetGrantedKindsAsync(CancellationToken cancellationToken = default)
    {
        if (GrantedGate is { } gate)
        {
            await gate.Task;
        }

        return GrantedFailure is { } failure
            ? throw new HealthSourceException(failure)
            : Granted.ToHashSet();
    }

    public Task<IReadOnlySet<HealthDataKind>> RequestPermissionsAsync(IReadOnlySet<HealthDataKind> kinds,
        CancellationToken cancellationToken = default)
    {
        Granted.UnionWith(kinds);
        return GetGrantedKindsAsync(cancellationToken);
    }

    public Task<string> GetChangesTokenAsync(HealthDataKind kind, CancellationToken cancellationToken = default)
    {
        Check(kind);
        return Task.FromResult($"{kind.ToKey()}:{_log.Count}:{++_issued}");
    }

    /// <summary>
    /// When set, the next <see cref="ReadAsync"/> signals <see cref="ReadStarted"/> and waits for it (to hold a run open
    /// after it has asked for the granted kinds).
    /// </summary>
    public TaskCompletionSource? ReadGate { get; set; }

    public TaskCompletionSource ReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<HealthPage> ReadAsync(HealthDataKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        string? pageToken, CancellationToken cancellationToken = default)
    {
        if (ReadGate is { } gate)
        {
            ReadGate = null;
            ReadStarted.TrySetResult();
            await gate.Task.WaitAsync(cancellationToken);
        }

        Check(kind);
        Reads.Add((kind, fromUtc, toUtc));
        var offset = pageToken is null ? 0 : int.Parse(pageToken, System.Globalization.CultureInfo.InvariantCulture);
        var all = Records.GetValueOrDefault(kind, [])
            .Where(s => s.StartUtc >= fromUtc && s.StartUtc < toUtc).OrderBy(s => s.StartUtc).ToList();
        var page = all.Skip(offset).Take(PageSize).ToList();
        var next = offset + page.Count < all.Count ? (offset + page.Count).ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        return new HealthPage(page, next);
    }

    public Task OpenSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RevokeAccessAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public string? GetSourceName(string origin) => null;

    public Task<HealthChanges> GetChangesAsync(HealthDataKind kind, string token,
        CancellationToken cancellationToken = default)
    {
        Check(kind);
        ChangeCalls.Add(kind);
        if (ExpiredTokens.Contains(token))
        {
            throw new HealthSourceException(HealthSourceFailure.TokenExpired);
        }

        var seq = int.Parse(token.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture);
        var pending = _log.Where(e => e.Seq > seq && e.Kind == kind).ToList();
        var page = pending.Take(PageSize).ToList();
        var last = page.Count > 0 ? page[^1].Seq : _log.Count;
        var hasMore = pending.Count > page.Count;
        return Task.FromResult(new HealthChanges(
            page.Where(e => e.Upsert is not null).Select(e => e.Upsert!).ToList(),
            page.Where(e => e.DeletedId is not null).Select(e => e.DeletedId!).ToList(),
            $"{kind.ToKey()}:{(hasMore ? last : _log.Count)}:{++_issued}",
            hasMore));
    }

    private void Store(HealthSample sample)
    {
        if (!Records.TryGetValue(sample.Kind, out var list))
        {
            Records[sample.Kind] = list = [];
        }

        list.RemoveAll(s => s.Id == sample.Id);
        list.Add(sample);
    }

    private void Check(HealthDataKind kind)
    {
        if (Failures.TryGetValue(kind, out var failure) && _calls++ >= FailAfterCalls)
        {
            throw new HealthSourceException(failure, "FakeError");
        }
    }
}
