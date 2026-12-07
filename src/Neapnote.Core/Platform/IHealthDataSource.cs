using Neapnote.Core.Health;

namespace Neapnote.Core.Platform;

/// <summary>
/// Read-only access to Health Connect. Android implements it with the platform API from Android 14
/// on; everywhere else it is <see cref="HealthAvailability.NotSupported"/>. Reads happen in the foreground only.
/// </summary>
/// <remarks>Failures arrive as <see cref="HealthSourceException"/>; nothing else is thrown for expected cases.</remarks>
public interface IHealthDataSource
{
    HealthAvailability Availability { get; }

    Task<IReadOnlySet<HealthDataKind>> GetGrantedKindsAsync(CancellationToken cancellationToken = default);

    /// <summary>Shows the system dialog for <paramref name="kinds"/>. Returns the kinds granted afterwards.</summary>
    Task<IReadOnlySet<HealthDataKind>> RequestPermissionsAsync(
        IReadOnlySet<HealthDataKind> kinds, CancellationToken cancellationToken = default);

    /// <summary>A changes token that covers all changes of <paramref name="kind"/> from now on.</summary>
    Task<string> GetChangesTokenAsync(HealthDataKind kind, CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of records of <paramref name="kind"/> starting in [<paramref name="fromUtc"/>, <paramref name="toUtc"/>).
    /// Start with <paramref name="pageToken"/> <c>null</c>; continue while <see cref="HealthPage.NextPageToken"/> is set.
    /// </summary>
    Task<HealthPage> ReadAsync(HealthDataKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc, string? pageToken,
        CancellationToken cancellationToken = default);

    /// <summary>Opens the Health Connect page of this app's permissions (also the way back after two refusals).</summary>
    Task OpenSettingsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives back every Health Connect permission of this app (switching Health Connect off). Android
    /// takes them back only once the app has left the foreground and its process ends; until then reads still work.
    /// Never throws.
    /// </summary>
    Task RevokeAccessAsync(CancellationToken cancellationToken = default);

    /// <summary>The display name of the app behind <paramref name="origin"/> (a package name), or <c>null</c> if unknown.</summary>
    string? GetSourceName(string origin);

    /// <summary>One page of changes since <paramref name="token"/>.</summary>
    /// <exception cref="HealthSourceException">With <see cref="HealthSourceFailure.TokenExpired"/> when the token is no longer valid.</exception>
    Task<HealthChanges> GetChangesAsync(HealthDataKind kind, string token, CancellationToken cancellationToken = default);
}

public enum HealthAvailability
{
    /// <summary>Android below 14, no Health Connect service, or not Android at all.</summary>
    NotSupported,
    Available,
}

public sealed record HealthPage(IReadOnlyList<HealthSample> Samples, string? NextPageToken);

/// <param name="Upserts">Inserted or changed records.</param>
/// <param name="DeletedIds">Record IDs deleted in Health Connect.</param>
/// <param name="NextToken">The token to continue with (also after the last page).</param>
/// <param name="HasMore">More pages follow right away.</param>
public sealed record HealthChanges(
    IReadOnlyList<HealthSample> Upserts, IReadOnlyList<string> DeletedIds, string NextToken, bool HasMore);

public enum HealthSourceFailure
{
    /// <summary>The changes token expired; a full import is needed.</summary>
    TokenExpired,
    /// <summary>The permission for the kind is missing.</summary>
    PermissionMissing,
    /// <summary>Health Connect limits the reads (quota); try again later.</summary>
    RateLimited,
    /// <summary>The app is not in the foreground any more.</summary>
    NotForeground,
    /// <summary>Health Connect is not reachable (also: not supported).</summary>
    Unavailable,
    Other,
}

/// <summary>A read from Health Connect failed. Carries only the kind of failure, never data.</summary>
public sealed class HealthSourceException(HealthSourceFailure failure, string? errorType = null)
    : Exception($"Health Connect failed: {failure}.")
{
    public HealthSourceFailure Failure { get; } = failure;

    /// <summary>Type name or error code of the underlying error, for the log.</summary>
    public string? ErrorType { get; } = errorType;
}

/// <summary>Default without Health Connect: not supported, grants nothing, every read fails as unavailable.</summary>
public sealed class NoHealthDataSource : IHealthDataSource
{
    private static readonly IReadOnlySet<HealthDataKind> None = new HashSet<HealthDataKind>();

    public HealthAvailability Availability => HealthAvailability.NotSupported;

    public Task<IReadOnlySet<HealthDataKind>> GetGrantedKindsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(None);

    public Task<IReadOnlySet<HealthDataKind>> RequestPermissionsAsync(
        IReadOnlySet<HealthDataKind> kinds, CancellationToken cancellationToken = default) => Task.FromResult(None);

    public Task<string> GetChangesTokenAsync(HealthDataKind kind, CancellationToken cancellationToken = default) =>
        throw new HealthSourceException(HealthSourceFailure.Unavailable);

    public Task<HealthPage> ReadAsync(HealthDataKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        string? pageToken, CancellationToken cancellationToken = default) =>
        throw new HealthSourceException(HealthSourceFailure.Unavailable);

    public Task OpenSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RevokeAccessAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public string? GetSourceName(string origin) => null;

    public Task<HealthChanges> GetChangesAsync(HealthDataKind kind, string token,
        CancellationToken cancellationToken = default) =>
        throw new HealthSourceException(HealthSourceFailure.Unavailable);
}
