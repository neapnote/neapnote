using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;

namespace Neapnote.Core.Backup;

/// <summary>The plaintext columns of a stored entry that could not be read.</summary>
public sealed record StoredEntryKey(Guid Id, DateOnly Day, ModuleId Module);

/// <summary>What is stored on the device, as far as merging needs it.</summary>
/// <param name="Unreadable">Entries that could not be decrypted: only their id, day and module are known.</param>
/// <param name="HasWallpaperImage">Whether an own picture is stored (readable or not).</param>
public sealed record DeviceEntries(IReadOnlyList<Entry> Entries, IReadOnlyList<StoredEntryKey> Unreadable, bool HasWallpaperImage)
{
    /// <summary>The device's health values; empty when it has none.</summary>
    public DeviceHealth Health { get; init; } = DeviceHealth.None;

    /// <summary>Neither entries nor health values (readable or not).</summary>
    public bool IsEmpty => Entries.Count == 0 && Unreadable.Count == 0 && Health.IsEmpty;
}

/// <summary>
/// The device's health values as far as merging needs them. Raw values by their plain columns, so unreadable rows
/// count as well.
/// </summary>
/// <param name="SampleIds">Record IDs of every stored raw value.</param>
/// <param name="SampleCopies">
/// Stored raw values that may hold the same record as a value of the file under another ID: those whose ID is not in
/// the file, at the kind, origin and start of a file value whose ID is not stored. Only these are decrypted.
/// </param>
/// <param name="Days">The readable day values.</param>
/// <param name="UnreadableDays">Days whose stored row cannot be read; the file's day is left out there.</param>
public sealed record DeviceHealth(
    IReadOnlySet<string> SampleIds,
    IReadOnlyList<DeviceSampleCopy> SampleCopies,
    IReadOnlyDictionary<DateOnly, HealthDay> Days,
    IReadOnlySet<DateOnly> UnreadableDays)
{
    public static DeviceHealth None { get; } = new(new HashSet<string>(), [], new Dictionary<DateOnly, HealthDay>(),
        new HashSet<DateOnly>());

    public bool IsEmpty => SampleIds.Count == 0 && Days.Count == 0 && UnreadableDays.Count == 0;
}

/// <summary>A stored raw value that may be a copy of a value in the file.</summary>
/// <param name="Payload">The decrypted content; <c>null</c> when the row cannot be read.</param>
public sealed record DeviceSampleCopy(
    HealthDataKind Kind,
    string Origin,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    HealthPayload? Payload);

/// <summary>Counts only: what merging adds and why entries of the file are left out.</summary>
/// <param name="AlreadyThere">The device has an entry with the same id.</param>
/// <param name="DayTaken">The device already has this module on that day.</param>
/// <param name="CrashOverlap">The crash overlaps a crash on the device.</param>
/// <param name="Unreadable">The id or the day of an unreadable device entry is taken.</param>
/// <param name="OlderInFile">The file itself has a newer entry for the same day or an overlapping newer crash.</param>
/// <param name="InDisabledModules">Added entries of modules that are switched off on the device.</param>
/// <param name="AddedTags">Custom tags of the file that the device did not know.</param>
public sealed record MergeSummary(
    int Added, int AlreadyThere, int DayTaken, int CrashOverlap, int Unreadable, int OlderInFile,
    int InDisabledModules, int AddedTags)
{
    public int Skipped => AlreadyThere + DayTaken + CrashOverlap + Unreadable + OlderInFile;

    /// <summary>Days on which the file adds a raw value or fills an empty day value field.</summary>
    public int HealthDaysAdded { get; init; }
}

/// <summary>
/// The result of planning a merge: only additions. <paramref name="Settings"/> holds the values to write
/// (<c>app.customTags</c>, and <c>app.wallpaperImage</c> when the device has no picture).
/// </summary>
/// <param name="DeviceHasData">The device has entries or health values; otherwise only "replace" makes sense.</param>
public sealed record MergePlan(
    IReadOnlyList<Entry> Entries, IReadOnlyDictionary<string, string> Settings, MergeSummary Summary, bool DeviceHasData)
{
    /// <summary>The device stores health values (raw or day values, readable or not).</summary>
    public bool DeviceHasHealth { get; init; }

    /// <summary>Raw values of the file the device has neither by ID nor by (kind, origin, start).</summary>
    public IReadOnlyList<HealthSample> HealthSamples { get; init; } = [];

    /// <summary>
    /// Day values to write: the file's day where the device has none, or the device's day with its empty fields
    /// filled from the file.
    /// </summary>
    public IReadOnlyList<HealthDay> HealthDays { get; init; } = [];
}

/// <summary>
/// Merging a backup into the device: the device wins, the file only fills gaps. Nothing stored on
/// the device is changed or removed; whoever wants the file to count uses "replace". Pure and deterministic.
/// </summary>
public static class BackupMerger
{
    public static MergePlan Plan(BackupData file, DeviceEntries device, AppSettings deviceSettings)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(deviceSettings);

        var (tags, rename, addedTags) = MergeTags(file, deviceSettings.CustomTags);

        var deviceIds = device.Entries.Select(e => e.Id).ToHashSet();
        var unreadableIds = device.Unreadable.Select(k => k.Id).ToHashSet();
        var deviceSlots = device.Entries.Where(IsOnePerDay).Select(Slot).ToHashSet();
        var unreadableSlots = device.Unreadable
            .Where(k => ModuleCatalog.Get(k.Module).Cardinality == Cardinality.OnePerDay)
            .Select(k => (k.Module, k.Day))
            .ToHashSet();
        var deviceCrashes = device.Entries.Select(Interval).OfType<(DateTimeOffset, DateTimeOffset)>().ToList();

        var fileSlots = new HashSet<(ModuleId, DateOnly)>();
        var fileCrashes = new List<(DateTimeOffset Start, DateTimeOffset End)>();
        var added = new List<Entry>();
        int alreadyThere = 0, dayTaken = 0, crashOverlap = 0, unreadable = 0, olderInFile = 0;

        // Newest first: within the file, the newer of two conflicting entries wins.
        foreach (var entry in file.Entries.NewestFirst())
        {
            if (deviceIds.Contains(entry.Id))
            {
                alreadyThere++;
                continue;
            }

            if (unreadableIds.Contains(entry.Id))
            {
                unreadable++;
                continue;
            }

            if (IsOnePerDay(entry))
            {
                var slot = Slot(entry);
                if (deviceSlots.Contains(slot))
                {
                    dayTaken++;
                    continue;
                }

                if (unreadableSlots.Contains(slot))
                {
                    unreadable++;
                    continue;
                }

                if (!fileSlots.Add(slot))
                {
                    olderInFile++;
                    continue;
                }
            }

            // The times of an unreadable crash are encrypted, so an overlap with it cannot be checked.
            if (Interval(entry) is { } crash)
            {
                if (deviceCrashes.Any(c => Overlaps(c, crash)))
                {
                    crashOverlap++;
                    continue;
                }

                if (fileCrashes.Any(c => Overlaps(c, crash)))
                {
                    olderInFile++;
                    continue;
                }

                fileCrashes.Add(crash);
            }

            added.Add(Renamed(entry, rename));
        }

        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        if (addedTags > 0)
        {
            settings[BackupFormat.CustomTagsSettingKey] = AppSettingsService.SerializeCustomTags(tags);
        }

        if (!device.HasWallpaperImage && file.Settings.TryGetValue(BackupFormat.WallpaperSettingKey, out var picture))
        {
            settings[BackupFormat.WallpaperSettingKey] = picture;
        }

        var disabled = deviceSettings.Modules.Where(m => !m.Enabled).Select(m => m.Module).ToHashSet();
        var ordered = added.OrderBy(e => e.Day).ThenBy(e => e.Id).ToList();
        var (samples, days) = MergeHealth(file, device.Health);
        var summary = new MergeSummary(ordered.Count, alreadyThere, dayTaken, crashOverlap, unreadable, olderInFile,
            ordered.Count(e => disabled.Contains(e.Module)), addedTags)
        {
            HealthDaysAdded = samples.Select(s => s.Day).Concat(days.Select(d => d.Day)).Distinct().Count(),
        };
        return new MergePlan(ordered, settings, summary, !device.IsEmpty) { HealthSamples = samples, HealthDays = days, DeviceHasHealth = !device.Health.IsEmpty };
    }

    /// <summary>
    /// The device wins here as well: a raw value comes only when its ID is not stored and the device holds no copy of
    /// it under another ID (same kind, origin, start, end and content; an unreadable row with the same times counts
    /// as one). Each stored copy stands for one value of the file. A day value field only fills a field the device
    /// leaves empty. A day whose stored row cannot be read stays untouched. Covered fields are computed again from
    /// the raw values afterwards anyway.
    /// </summary>
    private static (List<HealthSample> Samples, List<HealthDay> Days) MergeHealth(BackupData file, DeviceHealth device)
    {
        var copies = device.SampleCopies
            .GroupBy(c => (c.Kind, c.Origin, c.StartUtc.ToUniversalTime()))
            .ToDictionary(g => g.Key, g => g.ToList());
        var samples = new List<HealthSample>();
        foreach (var sample in file.HealthSamples)
        {
            if (device.SampleIds.Contains(sample.Id))
            {
                continue;
            }

            if (copies.TryGetValue((sample.Kind, sample.Origin, sample.StartUtc.ToUniversalTime()), out var candidates))
            {
                var index = candidates.FindIndex(c => c.EndUtc == sample.EndUtc && sample.Payload.Equals(c.Payload));
                if (index < 0)
                {
                    index = candidates.FindIndex(c => c.EndUtc == sample.EndUtc && c.Payload is null);
                }

                if (index >= 0)
                {
                    candidates.RemoveAt(index);
                    continue;
                }
            }

            samples.Add(sample);
        }

        var days = new List<HealthDay>();
        foreach (var day in file.HealthDays)
        {
            if (device.UnreadableDays.Contains(day.Day))
            {
                continue;
            }

            if (!device.Days.TryGetValue(day.Day, out var stored))
            {
                days.Add(day);
                continue;
            }

            var merged = stored;
            foreach (var kind in HealthKinds.All.Where(k => !stored.HasField(k) && day.HasField(k)))
            {
                merged = merged.WithFieldOf(day, kind);
            }

            if (!ReferenceEquals(merged, stored))
            {
                days.Add(merged);
            }
        }

        return (samples, days);
    }

    /// <summary>
    /// The device's tags win: same id keeps the device's tag, the same label in the same field maps the file's id
    /// onto the device's tag (or onto the file's tag taken over first), anything else is added.
    /// </summary>
    private static (IReadOnlyList<CustomTag> Tags, IReadOnlyDictionary<string, string> Rename, int Added) MergeTags(
        BackupData file, IReadOnlyList<CustomTag> deviceTags)
    {
        file.Settings.TryGetValue(BackupFormat.CustomTagsSettingKey, out var json);
        var fileTags = AppSettingsService.ParseCustomTags(json) ?? [];

        var merged = deviceTags.ToList();
        var rename = new Dictionary<string, string>(StringComparer.Ordinal);
        var added = 0;
        foreach (var tag in fileTags)
        {
            if (merged.Any(t => t.Id == tag.Id))
            {
                continue;
            }

            var label = CustomTagRules.Normalize(tag.Label);
            // Also against the file's tags taken over already: two of them with the same label become one.
            var sameLabel = merged.FirstOrDefault(t => t.Module == tag.Module && t.FieldKey == tag.FieldKey
                && string.Equals(CustomTagRules.Normalize(t.Label), label, StringComparison.CurrentCultureIgnoreCase));
            if (sameLabel is not null)
            {
                rename[tag.Id] = sameLabel.Id;
                continue;
            }

            merged.Add(tag);
            added++;
        }

        return (merged, rename, added);
    }

    private static Entry Renamed(Entry entry, IReadOnlyDictionary<string, string> rename)
    {
        if (rename.Count == 0)
        {
            return entry;
        }

        var payload = entry.Payload;
        foreach (var field in TagFields(entry.Module))
        {
            payload = payload.WithTagsRenamed(field, id => rename.GetValueOrDefault(id, id));
        }

        return ReferenceEquals(payload, entry.Payload) ? entry : entry with { Payload = payload };
    }

    private static IEnumerable<string> TagFields(ModuleId module) =>
        ModuleCatalog.Get(module).Fields
            .SelectMany(f => f.SubFields.Prepend(f))
            .Where(f => f.Type == FieldType.TagSet)
            .Select(f => f.Key)
            .Distinct();

    private static bool IsOnePerDay(Entry entry) => ModuleCatalog.Get(entry.Module).Cardinality == Cardinality.OnePerDay;

    private static (ModuleId, DateOnly) Slot(Entry entry) => (entry.Module, entry.Day);

    /// <summary>A crash's time span; a running crash lasts until further notice.</summary>
    private static (DateTimeOffset Start, DateTimeOffset End)? Interval(Entry entry) =>
        entry.Payload is CrashPayload { StartUtc: { } start } crash ? (start, crash.EndUtc ?? DateTimeOffset.MaxValue) : null;

    /// <summary>Times that only touch do not overlap (as in <see cref="CrashService"/>).</summary>
    private static bool Overlaps((DateTimeOffset Start, DateTimeOffset End) a, (DateTimeOffset Start, DateTimeOffset End) b) =>
        a.Start < b.End && b.Start < a.End;
}
