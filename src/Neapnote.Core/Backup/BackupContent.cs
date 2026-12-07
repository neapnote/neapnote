using System.Text.Json.Nodes;
using Neapnote.Core.Health;

namespace Neapnote.Core.Backup;

/// <summary>
/// The JSON document inside a <c>.neapbak</c>: decrypted records in their stored JSON form. Unknown properties are
/// ignored when reading, so later versions can add fields without a format break.
/// </summary>
/// <param name="HealthDays">Stored day values (<c>health_days</c>); missing in older files without health values.</param>
public sealed record BackupContent(
    int FormatVersion,
    string? AppVersion,
    DateTimeOffset CreatedUtc,
    IReadOnlyList<BackupEntry>? Entries,
    IReadOnlyDictionary<string, string>? Settings,
    IReadOnlyList<BackupHealthSample>? HealthSamples,
    IReadOnlyList<BackupHealthDay>? HealthDays = null);

/// <summary><paramref name="Day"/> is <c>yyyy-MM-dd</c>, <paramref name="Module"/> the stable module key.</summary>
public sealed record BackupEntry(
    Guid Id,
    string? Day,
    string? Module,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    int PayloadVersion,
    JsonNode? Payload);

/// <summary>
/// A raw Health Connect value as stored in <c>health_samples</c>. <paramref name="Id"/> is the
/// record ID from Health Connect, <paramref name="Kind"/> the stable key (<see cref="HealthKinds.ToKey"/>),
/// <paramref name="Payload"/> the stored JSON with its version.
/// </summary>
public sealed record BackupHealthSample(
    string? Id,
    string? Day,
    string? Kind,
    string? Origin,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    StoredHealthPayload? Payload);

/// <summary>A stored day value (<c>health_days</c>): the day and the stored JSON with its version <c>v</c>.</summary>
public sealed record BackupHealthDay(string? Day, JsonNode? Payload);
