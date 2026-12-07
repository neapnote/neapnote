using System.Text.Json;
using System.Text.Json.Serialization;
using Neapnote.Core.Storage;

namespace Neapnote.Core.Health;

/// <summary>The user's Health Connect choices (setting <c>app.health</c>, part of the backup).</summary>
/// <param name="HeartEnabled">"Read heart values"; preselected on the explanation screen.</param>
/// <param name="PreferredOrigins">Explicit source per kind; a missing kind is "automatic".</param>
/// <param name="Enabled">
/// The main switch "Use Health Connect", off by default and after the update. Off means off
/// everywhere: no sync, no permission request, and kept values stay hidden until it is switched on again.
/// </param>
public sealed record HealthSettings(
    bool HeartEnabled, IReadOnlyDictionary<HealthDataKind, string> PreferredOrigins, bool Enabled = false)
{
    public static HealthSettings Defaults { get; } = new(true, new Dictionary<HealthDataKind, string>());

    public bool Equals(HealthSettings? other) =>
        other is not null && HeartEnabled == other.HeartEnabled && Enabled == other.Enabled
        && PreferredOrigins.Count == other.PreferredOrigins.Count
        && PreferredOrigins.All(p => other.PreferredOrigins.TryGetValue(p.Key, out var o) && o == p.Value);

    public override int GetHashCode() => HashCode.Combine(HeartEnabled, Enabled, PreferredOrigins.Count);
}

/// <summary>
/// Progress of the sync (setting <c>hc.syncState</c>): one changes token per kind and the time of the last full run.
/// Never part of a backup; tokens belong to this device's Health Connect.
/// </summary>
public sealed record HealthSyncState(
    IReadOnlyDictionary<HealthDataKind, string> Tokens, DateTimeOffset? LastCompleteRunUtc)
{
    public static HealthSyncState Empty { get; } = new(new Dictionary<HealthDataKind, string>(), null);

    /// <summary>
    /// Kinds whose first import without a token only adds and updates, never removes ("additive"): set when a
    /// restore brought values in, which Health Connect on this device may not know. A kind loses
    /// the mark only with its first successful import without a token; skipping it (permission, inactive) or a
    /// failure keeps the mark.
    /// </summary>
    public IReadOnlySet<HealthDataKind> AdditiveKinds { get; init; } = new HashSet<HealthDataKind>();
}

/// <summary>
/// What the stored day values (<c>health_days</c>) were computed with (setting <c>hc.dayState</c>, never in a backup):
/// the version of the computation and the source used per kind. When either differs from the current one, every day
/// is computed again (<see cref="HealthDayStore"/>).
/// </summary>
public sealed record HealthDayBasis(int Version, IReadOnlyDictionary<HealthDataKind, string> Origins)
{
    public bool Equals(HealthDayBasis? other) =>
        other is not null && Version == other.Version
        && Origins.Count == other.Origins.Count
        && Origins.All(p => other.Origins.TryGetValue(p.Key, out var o) && o == p.Value);

    public override int GetHashCode() => HashCode.Combine(Version, Origins.Count);
}

/// <summary>Reads and writes <see cref="HealthSettings"/>, <see cref="HealthSyncState"/> and <see cref="HealthDayBasis"/>.</summary>
/// <param name="changes">Moved on when the source choice is saved: it changes the day values.</param>
public sealed class HealthSettingsStore(ISettingsRepository repository, HealthValueChanges? changes = null)
{
    public const string SettingsKey = "app.health";
    public const string SyncStateKey = "hc.syncState";
    public const string DayBasisKey = "hc.dayState";
    public const string AccessPromptKey = "hc.accessPrompt";

    /// <summary>Missing or malformed JSON gives the defaults; unknown kinds are dropped.</summary>
    /// <exception cref="RecordUnreadableException">The stored value cannot be decrypted; it is never overwritten silently.</exception>
    public async Task<HealthSettings> LoadAsync(CancellationToken cancellationToken = default) =>
        ParseSettings(await repository.GetAsync(SettingsKey, cancellationToken)) ?? HealthSettings.Defaults;

    /// <summary>Whether the main switch is on (<see cref="HealthSettings.Enabled"/>).</summary>
    /// <exception cref="RecordUnreadableException">The stored value cannot be decrypted.</exception>
    public async Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Enabled;

    public async Task SaveAsync(HealthSettings settings, CancellationToken cancellationToken = default)
    {
        try
        {
            await repository.SetAsync(SettingsKey, SerializeSettings(settings), cancellationToken);
        }
        finally
        {
            changes?.Notify();
        }
    }

    /// <summary>
    /// A missing, malformed or undecryptable state counts as empty: the next sync imports the 30-day window again,
    /// which loses nothing (tokens are no user data).
    /// </summary>
    public async Task<HealthSyncState> LoadSyncStateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return ParseSyncState(await repository.GetAsync(SyncStateKey, cancellationToken)) ?? HealthSyncState.Empty;
        }
        catch (RecordUnreadableException)
        {
            return HealthSyncState.Empty;
        }
    }

    public Task SaveSyncStateAsync(HealthSyncState state, CancellationToken cancellationToken = default) =>
        repository.SetAsync(SyncStateKey, SerializeSyncState(state), cancellationToken);

    /// <summary>The stored JSON of <paramref name="state"/>; a restore writes it within its own transaction.</summary>
    public static string SerializeSyncState(HealthSyncState state) =>
        JsonSerializer.Serialize(new StoredHealthSyncState(
            state.Tokens.ToDictionary(p => p.Key.ToKey(), p => p.Value), state.LastCompleteRunUtc,
            state.AdditiveKinds.Count == 0 ? null : [.. state.AdditiveKinds.Select(k => k.ToKey()).Order(StringComparer.Ordinal)]),
            HealthSettingsJsonContext.Default.StoredHealthSyncState);

    public Task ResetSyncStateAsync(CancellationToken cancellationToken = default) =>
        repository.RemoveAsync(SyncStateKey, cancellationToken);

    /// <summary>A missing, malformed or undecryptable basis is <c>null</c>: the day values are computed again.</summary>
    public async Task<HealthDayBasis?> LoadDayBasisAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var json = await repository.GetAsync(DayBasisKey, cancellationToken);
            if (json is null)
            {
                return null;
            }

            var stored = JsonSerializer.Deserialize(json, HealthSettingsJsonContext.Default.StoredHealthDayBasis);
            return stored is null ? null : new HealthDayBasis(stored.Version, ParseKinds(stored.Origins));
        }
        catch (Exception ex) when (ex is RecordUnreadableException or JsonException)
        {
            return null;
        }
    }

    public Task SaveDayBasisAsync(HealthDayBasis basis, CancellationToken cancellationToken = default) =>
        repository.SetAsync(DayBasisKey, JsonSerializer.Serialize(new StoredHealthDayBasis(basis.Version,
            basis.Origins.ToDictionary(p => p.Key.ToKey(), p => p.Value)),
            HealthSettingsJsonContext.Default.StoredHealthDayBasis), cancellationToken);

    public Task ResetDayBasisAsync(CancellationToken cancellationToken = default) =>
        repository.RemoveAsync(DayBasisKey, cancellationToken);

    /// <summary>A missing, malformed or undecryptable state is <see cref="HealthAccessPromptState.Empty"/>.</summary>
    public async Task<HealthAccessPromptState> LoadAccessPromptAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var json = await repository.GetAsync(AccessPromptKey, cancellationToken);
            var stored = json is null
                ? null
                : JsonSerializer.Deserialize(json, HealthSettingsJsonContext.Default.StoredHealthAccessPrompt);
            return stored is null ? HealthAccessPromptState.Empty : new HealthAccessPromptState(stored.Count, stored.LastShownDay);
        }
        catch (Exception ex) when (ex is RecordUnreadableException or JsonException)
        {
            return HealthAccessPromptState.Empty;
        }
    }

    public Task SaveAccessPromptAsync(HealthAccessPromptState state, CancellationToken cancellationToken = default) =>
        repository.SetAsync(AccessPromptKey, JsonSerializer.Serialize(
            new StoredHealthAccessPrompt(state.Count, state.LastShownDay),
            HealthSettingsJsonContext.Default.StoredHealthAccessPrompt), cancellationToken);

    public Task ResetAccessPromptAsync(CancellationToken cancellationToken = default) =>
        repository.RemoveAsync(AccessPromptKey, cancellationToken);

    /// <summary>The stored JSON of <paramref name="settings"/> (also used by the backup).</summary>
    public static string SerializeSettings(HealthSettings settings) =>
        JsonSerializer.Serialize(new StoredHealthSettings(settings.HeartEnabled,
            settings.PreferredOrigins.ToDictionary(p => p.Key.ToKey(), p => p.Value), settings.Enabled),
            HealthSettingsJsonContext.Default.StoredHealthSettings);

    /// <summary>Reads stored settings; <c>null</c> for missing or malformed JSON.</summary>
    public static HealthSettings? ParseSettings(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            var stored = JsonSerializer.Deserialize(json, HealthSettingsJsonContext.Default.StoredHealthSettings);
            return stored is null ? null : new HealthSettings(stored.HeartEnabled, ParseKinds(stored.PreferredOrigins), stored.Enabled);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Missing or malformed JSON is <c>null</c>; unknown kinds are dropped. An older state has no marks.</summary>
    public static HealthSyncState? ParseSyncState(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            var stored = JsonSerializer.Deserialize(json, HealthSettingsJsonContext.Default.StoredHealthSyncState);
            return stored is null
                ? null
                : new HealthSyncState(ParseKinds(stored.Tokens), stored.LastCompleteRunUtc)
                {
                    AdditiveKinds = (stored.Additive ?? [])
                        .Select(key => HealthKinds.TryParse(key, out var kind) ? kind : null)
                        .OfType<HealthDataKind>()
                        .ToHashSet(),
                };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Dictionary<HealthDataKind, string> ParseKinds(Dictionary<string, string>? byKey)
    {
        var result = new Dictionary<HealthDataKind, string>();
        foreach (var (key, value) in byKey ?? [])
        {
            if (HealthKinds.TryParse(key, out var kind) && !string.IsNullOrWhiteSpace(value))
            {
                result[kind.Value] = value;
            }
        }

        return result;
    }
}

/// <param name="Enabled">Missing (stored before the main switch existed) means off.</param>
internal sealed record StoredHealthSettings(
    bool HeartEnabled = true, Dictionary<string, string>? PreferredOrigins = null, bool Enabled = false);

internal sealed record StoredHealthSyncState(
    Dictionary<string, string>? Tokens = null, DateTimeOffset? LastCompleteRunUtc = null, List<string>? Additive = null);

internal sealed record StoredHealthAccessPrompt(int Count = 0, DateOnly? LastShownDay = null);

internal sealed record StoredHealthDayBasis(int Version = 0, Dictionary<string, string>? Origins = null);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(StoredHealthSettings))]
[JsonSerializable(typeof(StoredHealthSyncState))]
[JsonSerializable(typeof(StoredHealthDayBasis))]
[JsonSerializable(typeof(StoredHealthAccessPrompt))]
internal sealed partial class HealthSettingsJsonContext : JsonSerializerContext;
