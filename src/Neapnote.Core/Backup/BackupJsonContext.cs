using System.Text.Json.Serialization;

namespace Neapnote.Core.Backup;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    // Sleep stages in health payloads are stored by name, as in health_samples.
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(BackupContent))]
[JsonSerializable(typeof(BackupHealthSample))]
internal sealed partial class BackupJsonContext : JsonSerializerContext;
