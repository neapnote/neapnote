using System.Globalization;
using System.Text.Json;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Backup;

/// <summary>JSON conversion and building of the backup document.</summary>
public static class BackupDocument
{
    public static byte[] Serialize(BackupContent content) =>
        JsonSerializer.SerializeToUtf8Bytes(content, BackupJsonContext.Default.BackupContent);

    /// <summary>Writes the JSON straight into <paramref name="utf8Target"/>, without a buffer of the whole document.</summary>
    public static void Serialize(BackupContent content, Stream utf8Target) =>
        JsonSerializer.Serialize(utf8Target, content, BackupJsonContext.Default.BackupContent);

    /// <summary>Reads the JSON from <paramref name="utf8Json"/> as it arrives (a year of raw health values is ~120 MiB).</summary>
    /// <exception cref="BackupException"><see cref="BackupFailure.InvalidContent"/> for malformed JSON.</exception>
    public static BackupContent Deserialize(Stream utf8Json)
    {
        try
        {
            return JsonSerializer.Deserialize(utf8Json, BackupJsonContext.Default.BackupContent)
                ?? throw new BackupException(BackupFailure.InvalidContent);
        }
        catch (JsonException)
        {
            // The message of a JsonException may quote content.
            throw new BackupException(BackupFailure.InvalidContent);
        }
    }

    /// <exception cref="BackupException"><see cref="BackupFailure.InvalidContent"/> for malformed JSON.</exception>
    public static BackupContent Deserialize(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            return JsonSerializer.Deserialize(utf8Json, BackupJsonContext.Default.BackupContent)
                ?? throw new BackupException(BackupFailure.InvalidContent);
        }
        catch (JsonException)
        {
            // The message of a JsonException may quote content.
            throw new BackupException(BackupFailure.InvalidContent);
        }
    }

    public static BackupEntry ToBackupEntry(Entry entry)
    {
        var serialized = PayloadSerializer.Serialize(entry.Payload);
        return new BackupEntry(
            entry.Id,
            entry.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            entry.Module.ToKey(),
            entry.CreatedUtc,
            entry.UpdatedUtc,
            serialized.Version,
            System.Text.Json.Nodes.JsonNode.Parse(serialized.Utf8Json));
    }

    /// <summary>A raw health value in its stored form: the record ID unchanged, the payload as stored.</summary>
    public static BackupHealthSample ToBackupSample(Health.HealthSample sample) => new(
        sample.Id,
        sample.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        Health.HealthKinds.ToKey(sample.Kind),
        sample.Origin,
        sample.StartUtc.ToUniversalTime(),
        sample.EndUtc.ToUniversalTime(),
        Health.StoredHealthPayload.From(sample.Payload));

    /// <summary>Bytes <paramref name="sample"/> adds to the document's JSON, including the separating comma.</summary>
    public static long SizeOf(Health.HealthSample sample) =>
        JsonSerializer.SerializeToUtf8Bytes(ToBackupSample(sample), BackupJsonContext.Default.BackupHealthSample).Length + 1;

    /// <summary>A day value in its stored JSON form (<see cref="Health.HealthDaySerializer"/>).</summary>
    public static BackupHealthDay ToBackupDay(Health.HealthDay day) => new(
        day.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        System.Text.Json.Nodes.JsonNode.Parse(Health.HealthDaySerializer.Serialize(day)));

    public static BackupContent Create(DateTimeOffset createdUtc, string? appVersion, IEnumerable<Entry> entries,
        IEnumerable<KeyValuePair<string, string>> settings, bool includeWallpaper,
        IReadOnlyList<Health.HealthSample>? healthSamples = null, IEnumerable<Health.HealthDay>? healthDays = null)
    {
        var allowed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in settings)
        {
            if (BackupFormat.SettingKeys.Contains(key, StringComparer.Ordinal)
                && (includeWallpaper || key != BackupFormat.WallpaperSettingKey))
            {
                allowed[key] = value;
            }
        }

        return new BackupContent(
            BackupFormat.DocumentVersion,
            appVersion,
            createdUtc.ToUniversalTime(),
            entries.Select(ToBackupEntry).ToList(),
            allowed,
            // Converted one by one while the JSON is written: a year of raw values is ~300 000 samples.
            healthSamples is null ? [] : new ProjectedList<Health.HealthSample, BackupHealthSample>(healthSamples, ToBackupSample),
            healthDays?.Select(ToBackupDay).ToList() ?? []);
    }
}

/// <summary>A read-only view that converts each element when it is read; nothing is copied.</summary>
internal sealed class ProjectedList<TSource, T>(IReadOnlyList<TSource> source, Func<TSource, T> project) : IReadOnlyList<T>
{
    public int Count => source.Count;

    public T this[int index] => project(source[index]);

    public IEnumerator<T> GetEnumerator()
    {
        foreach (var item in source)
        {
            yield return project(item);
        }
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
