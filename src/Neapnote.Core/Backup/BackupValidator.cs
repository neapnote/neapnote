using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Backup;

/// <summary>
/// Checks a decrypted document completely before anything is written: all or nothing. Payloads go through
/// <see cref="PayloadSerializer"/> (older versions are migrated, newer ones rejected) and the same field validation
/// as normal saving. Failures name only the kind, never content.
/// </summary>
public static class BackupValidator
{
    /// <exception cref="BackupException">
    /// <see cref="BackupFailure.UnsupportedVersion"/> for a newer document, <see cref="BackupFailure.InvalidContent"/>
    /// or <see cref="BackupFailure.TooLarge"/> otherwise.
    /// </exception>
    public static BackupData Validate(BackupContent content)
    {
        if (content.FormatVersion > BackupFormat.DocumentVersion)
        {
            throw new BackupException(BackupFailure.UnsupportedVersion);
        }

        if (content.FormatVersion < 1 || content.CreatedUtc.Offset != TimeSpan.Zero)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        var rawEntries = content.Entries ?? [];
        var rawSamples = content.HealthSamples ?? [];
        var rawDays = content.HealthDays ?? [];
        if (rawEntries.Count > BackupFormat.MaxEntries || rawSamples.Count > BackupFormat.MaxHealthSamples
            || rawDays.Count > BackupFormat.MaxHealthDays)
        {
            throw new BackupException(BackupFailure.TooLarge);
        }

        var ids = new HashSet<Guid>();
        var entries = new List<Entry>(rawEntries.Count);
        foreach (var raw in rawEntries)
        {
            entries.Add(ValidateEntry(raw, ids));
        }

        // The app allows only one ongoing crash at a time; a file with more could not be shown or ended sensibly.
        // Overlaps and day duplicates are left to merging.
        if (entries.Count(e => e.Payload is CrashPayload { EndUtc: null }) > 1)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        var sampleIds = new HashSet<string>(StringComparer.Ordinal);
        var samples = new List<HealthSample>(rawSamples.Count);
        foreach (var raw in rawSamples)
        {
            samples.Add(ValidateSample(raw, sampleIds));
        }

        var dayKeys = new HashSet<DateOnly>();
        var days = new List<HealthDay>(rawDays.Count);
        foreach (var raw in rawDays)
        {
            days.Add(ValidateDay(raw, dayKeys));
        }

        return new BackupData(content.CreatedUtc, entries, FilterSettings(content.Settings), samples, days);
    }

    private static Entry ValidateEntry(BackupEntry raw, HashSet<Guid> ids)
    {
        if (raw is null || raw.Id == Guid.Empty || !ids.Add(raw.Id)
            || !TryParseDay(raw.Day, out var day)
            || raw.Module is null || !ModuleKeys.TryParse(raw.Module, out var module)
            || raw.CreatedUtc.Offset != TimeSpan.Zero || raw.UpdatedUtc.Offset != TimeSpan.Zero
            || raw.Payload is null)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        ModulePayload payload;
        try
        {
            payload = PayloadSerializer.Deserialize(module, raw.PayloadVersion, JsonSerializer.SerializeToUtf8Bytes(raw.Payload));
        }
        catch (PayloadFormatException) when (raw.PayloadVersion > ModuleCatalog.Get(module).PayloadVersion)
        {
            throw new BackupException(BackupFailure.UnsupportedVersion);
        }
        catch (PayloadFormatException)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        if (payload.GetInvalidFields().Count > 0)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        return new Entry
        {
            Id = raw.Id,
            Day = day,
            CreatedUtc = raw.CreatedUtc,
            UpdatedUtc = raw.UpdatedUtc,
            Payload = payload,
        };
    }

    /// <summary>The day may lie this far from the UTC dates of start and end (local zones, sleep ending on the day).</summary>
    private const int MaxDayDistance = 2;

    /// <summary>
    /// A raw value must pass the same rules as a sync (<see cref="HealthSampleRules"/>). A kind or payload version this
    /// app does not know comes from a newer app.
    /// </summary>
    private static HealthSample ValidateSample(BackupHealthSample raw, HashSet<string> ids)
    {
        // JSON allows null elements in every list; they are content no app writes.
        if (raw is null || raw.Kind is null || raw.Payload is null
            || raw.Payload.Points?.Contains(null!) == true || raw.Payload.Stages?.Contains(null!) == true)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        if (!HealthKinds.TryParse(raw.Kind, out var kind))
        {
            throw new BackupException(BackupFailure.UnsupportedVersion);
        }

        if (raw.Payload.V > HealthPayloadSerializer.CurrentVersion)
        {
            throw new BackupException(BackupFailure.UnsupportedVersion);
        }

        if (raw.Payload.V < 1 || raw.Id is null || raw.Origin is null || !TryParseDay(raw.Day, out var day)
            || day < DateOnly.FromDateTime(raw.StartUtc.UtcDateTime).AddDays(-MaxDayDistance)
            || day > DateOnly.FromDateTime(raw.EndUtc.UtcDateTime).AddDays(MaxDayDistance))
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        var sample = new HealthSample(raw.Id, kind.Value, raw.Origin, day, raw.StartUtc, raw.EndUtc,
            raw.Payload.ToPayload());
        // Several records of one app may share a start (one per item of a meal); only the ID is unique.
        if (HealthSampleRules.Violations(sample).Count > 0 || !ids.Add(sample.Id))
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        return sample;
    }

    private static HealthDay ValidateDay(BackupHealthDay raw, HashSet<DateOnly> days)
    {
        if (raw is null || !TryParseDay(raw.Day, out var day) || !days.Add(day) || raw.Payload is not JsonObject payload)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        int version;
        try
        {
            version = payload["v"]?.GetValue<int>() ?? 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }

        if (version > HealthDaySerializer.CurrentVersion)
        {
            throw new BackupException(BackupFailure.UnsupportedVersion);
        }

        try
        {
            return HealthDaySerializer.Deserialize(day, JsonSerializer.SerializeToUtf8Bytes(payload));
        }
        catch (HealthPayloadFormatException)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }
    }

    private static Dictionary<string, string> FilterSettings(IReadOnlyDictionary<string, string>? settings)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (settings is null)
        {
            return result;
        }

        foreach (var (key, value) in settings)
        {
            // Everything outside the allowlist is dropped, in particular the reserved sys.* keys.
            if (!BackupFormat.SettingKeys.Contains(key, StringComparer.Ordinal))
            {
                continue;
            }

            if (value is null || value.Length > BackupFormat.MaxSettingChars)
            {
                throw new BackupException(BackupFailure.InvalidContent);
            }

            result[key] = value;
        }

        return result;
    }

    private static bool TryParseDay(string? text, out DateOnly day)
    {
        day = default;
        return text is { Length: 10 }
            && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
    }
}
