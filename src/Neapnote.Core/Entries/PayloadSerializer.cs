using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

/// <summary>UTF-8 JSON of a payload and the version it was written with (<c>payload_version</c>).</summary>
public sealed record SerializedPayload(int Version, byte[] Utf8Json);

/// <summary>
/// Converts payloads to and from versioned JSON. Older versions are upgraded through
/// <see cref="PayloadMigrations"/>; newer versions than the app knows are rejected.
/// </summary>
public static class PayloadSerializer
{
    public static SerializedPayload Serialize(ModulePayload payload)
    {
        var definition = ModuleCatalog.Get(payload.Module);
        var json = JsonSerializer.SerializeToUtf8Bytes(payload, TypeInfo(definition));
        return new SerializedPayload(definition.PayloadVersion, json);
    }

    public static ModulePayload Deserialize(ModuleId module, int version, ReadOnlySpan<byte> utf8Json) =>
        Deserialize(module, version, utf8Json, ModuleCatalog.Get(module).PayloadVersion, PayloadMigrations.All);

    internal static ModulePayload Deserialize(ModuleId module, int version, ReadOnlySpan<byte> utf8Json,
        int currentVersion, IReadOnlyList<PayloadMigration> migrations)
    {
        if (version < 1 || version > currentVersion)
        {
            throw PayloadFormatException.UnsupportedVersion(module, version);
        }

        var typeInfo = TypeInfo(ModuleCatalog.Get(module));
        object? payload;
        try
        {
            if (version == currentVersion)
            {
                payload = JsonSerializer.Deserialize(utf8Json, typeInfo);
            }
            else
            {
                var node = JsonNode.Parse(utf8Json);
                for (var v = version; v < currentVersion && node is not null; v++)
                {
                    var step = migrations.SingleOrDefault(m => m.Module == module && m.FromVersion == v)
                        ?? throw PayloadFormatException.UnsupportedVersion(module, version);
                    node = step.Migrate(node);
                }

                payload = node?.Deserialize(typeInfo);
            }
        }
        catch (JsonException)
        {
            // The inner exception is deliberately dropped: its message may quote parts of the payload.
            throw PayloadFormatException.Unreadable(module, version);
        }

        return payload as ModulePayload ?? throw PayloadFormatException.Unreadable(module, version);
    }

    private static JsonTypeInfo TypeInfo(ModuleDefinition definition) =>
        PayloadJsonContext.Default.GetTypeInfo(definition.PayloadType)
        ?? throw new InvalidOperationException($"No JSON metadata for module '{definition.Key}'.");
}
