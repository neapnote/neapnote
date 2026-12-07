using Neapnote.Core.Health;
using Neapnote.Core.Platform;

namespace Neapnote.Ui.Tests;

/// <summary>A Health Connect for page tests: grants what is asked unless <see cref="Refuse"/>, serves fixed samples.</summary>
internal sealed class FakeHealthSource : IHealthDataSource
{
    public HashSet<HealthDataKind> Granted { get; } = [];

    public List<HealthSample> Samples { get; } = [];

    public bool Refuse { get; set; }

    /// <summary>When set, a request grants only these of the asked kinds.</summary>
    public IReadOnlySet<HealthDataKind>? GrantOnly { get; set; }

    public int SettingsOpened { get; private set; }

    public List<IReadOnlySet<HealthDataKind>> Requests { get; } = [];

    public HealthAvailability Availability => HealthAvailability.Available;

    public Task<IReadOnlySet<HealthDataKind>> GetGrantedKindsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlySet<HealthDataKind>>(Granted.ToHashSet());

    public Task<IReadOnlySet<HealthDataKind>> RequestPermissionsAsync(IReadOnlySet<HealthDataKind> kinds,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(kinds);
        if (!Refuse)
        {
            Granted.UnionWith(GrantOnly is { } only ? kinds.Where(only.Contains) : kinds);
        }

        return GetGrantedKindsAsync(cancellationToken);
    }

    public Task<string> GetChangesTokenAsync(HealthDataKind kind, CancellationToken cancellationToken = default) =>
        Task.FromResult("t");

    /// <summary>Calls of <see cref="ReadAsync"/>.</summary>
    public int Reads { get; private set; }

    /// <summary>While set, every read waits for it (or for the run to be stopped): a sync that keeps running.</summary>
    public TaskCompletionSource? ReadGate { get; set; }

    /// <summary>
    /// Registered on the token of every read and left registered: runs when the run is stopped, also after the read
    /// has already ended.
    /// </summary>
    public Action? ReadCancelled { get; set; }

    public async Task<HealthPage> ReadAsync(HealthDataKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        string? pageToken, CancellationToken cancellationToken = default)
    {
        Reads++;
        if (ReadCancelled is { } cancelled)
        {
            cancellationToken.Register(cancelled);
        }

        if (ReadGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        return new HealthPage(Samples.Where(s => s.Kind == kind).ToList(), null);
    }

    public Task<HealthChanges> GetChangesAsync(HealthDataKind kind, string token,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new HealthChanges([], [], token, false));

    public Task OpenSettingsAsync(CancellationToken cancellationToken = default)
    {
        SettingsOpened++;
        return Task.CompletedTask;
    }

    public int Revoked { get; private set; }

    /// <summary>
    /// While set (the default), giving back clears the grants at once, like after closing the app; unset, they stay
    /// like on Android before the app is closed.
    /// </summary>
    public bool RevokeAtOnce { get; set; } = true;

    public Task RevokeAccessAsync(CancellationToken cancellationToken = default)
    {
        Revoked++;
        if (RevokeAtOnce)
        {
            Granted.Clear();
        }

        return Task.CompletedTask;
    }

    public string? GetSourceName(string origin) => origin switch
    {
        Watch => "Garmin Connect",
        Phone => "Phone Steps",
        _ => null,
    };

    public const string Watch = "com.garmin.android.apps.connectmobile";
    public const string Phone = "com.example.phonesteps";

    public static HealthSample Steps(string origin, DateOnly day, double count = 1000) =>
        new($"steps-{origin}-{day:yyyyMMdd}", HealthDataKind.Steps, origin, day,
            new DateTimeOffset(day.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero),
            new DateTimeOffset(day.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero),
            new HealthPayload { Value = count });
}
