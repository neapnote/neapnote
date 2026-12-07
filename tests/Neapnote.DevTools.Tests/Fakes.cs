using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;

namespace Neapnote.DevTools.Tests;

internal sealed class FakeClock(DateTimeOffset utcNow, TimeZoneInfo? zone = null) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;

    public TimeZoneInfo LocalTimeZone { get; set; } = zone ?? TimeZoneInfo.Utc;
}

internal sealed class InMemoryEntryRepository : IEntryRepository
{
    public Dictionary<Guid, Entry> Entries { get; } = [];

    /// <summary>Entries that exist but cannot be read; reads report this many as skipped.</summary>
    public int Unreadable { get; set; }

    /// <summary>The same ids in every read: they stand for the same stored records.</summary>
    private List<string> UnreadableIds => [.. Enumerable.Range(0, Unreadable).Select(i => $"unreadable-{i}")];

    public int Deletes { get; private set; }

    public Task SaveAsync(Entry entry, CancellationToken cancellationToken = default)
    {
        Entries[entry.Id] = entry;
        return Task.CompletedTask;
    }

    public Task<Entry?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Entries.GetValueOrDefault(id));

    public Task<EntryQueryResult> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        Task.FromResult(new EntryQueryResult(
            Entries.Values.Where(e => e.Day >= from && e.Day <= to).OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(),
            UnreadableIds));

    public Task<EntryQueryResult> GetRangeWithModuleAsync(DateOnly from, DateOnly to, ModuleId module,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new EntryQueryResult(
            Entries.Values.Where(e => (e.Day >= from && e.Day <= to) || e.Module == module)
                .OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(),
            UnreadableIds));

    public Task<EntryQueryResult> GetRangeOfModulesAsync(DateOnly from, DateOnly to,
        IReadOnlyCollection<ModuleId> modules, ModuleId always, CancellationToken cancellationToken = default) =>
        Task.FromResult(new EntryQueryResult(
            Entries.Values.Where(e => (e.Day >= from && e.Day <= to && modules.Contains(e.Module)) || e.Module == always)
                .OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(),
            UnreadableIds));

    public Task<EntryQueryResult> GetModuleAsync(ModuleId module, DateOnly? from = null, DateOnly? to = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new EntryQueryResult(
            Entries.Values
                .Where(e => e.Module == module && (from is null || e.Day >= from) && (to is null || e.Day <= to))
                .OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(),
            UnreadableIds));

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Deletes++;
        return Task.FromResult(Entries.Remove(id));
    }
}

internal sealed class InMemorySettingsRepository : ISettingsRepository
{
    private readonly Dictionary<string, string> _values = [];

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(_values.GetValueOrDefault(key));

    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        _values[key] = value;
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(_values.Remove(key));
}

internal sealed class InMemoryHealthDayRepository : IHealthDayRepository
{
    public SortedDictionary<DateOnly, Neapnote.Core.Health.HealthDay> Days { get; } = [];

    public int Writes { get; private set; }

    public Task<HealthDayQueryResult> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        Task.FromResult(new HealthDayQueryResult(Days.Values.Where(d => d.Day >= from && d.Day <= to).ToList(), 0));

    public Task WriteDaysAsync(IReadOnlyList<Neapnote.Core.Health.HealthDay> days, CancellationToken cancellationToken = default)
    {
        Writes++;
        foreach (var day in days)
        {
            Days[day.Day] = day;
        }

        return Task.CompletedTask;
    }

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        var count = Days.Count;
        Days.Clear();
        return Task.FromResult(count);
    }
}

/// <summary>Only the coverage the seed writer asks for; raw values themselves are not needed.</summary>
internal sealed class CoverageOnlySampleRepository : IHealthSampleRepository
{
    public List<(DateOnly Day, Neapnote.Core.Health.HealthDataKind Kind)> Covered { get; } = [];

    public Task<IReadOnlyList<(DateOnly Day, Neapnote.Core.Health.HealthDataKind Kind)>> GetCoverageAsync(DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<(DateOnly, Neapnote.Core.Health.HealthDataKind)>>(
            Covered.Where(c => c.Day >= from && c.Day <= to).ToList());

    public Task<HealthSampleQueryResult> GetRangeAsync(DateOnly from, DateOnly to,
        IReadOnlyCollection<Neapnote.Core.Health.HealthDataKind>? kinds = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<HealthSampleQueryResult> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<HealthApplyResult> ApplyAsync(Neapnote.Core.Health.HealthDataKind kind, IReadOnlyList<Neapnote.Core.Health.HealthSample> upserts,
        IReadOnlyCollection<string> deletedIds, DateTimeOffset? replaceFromUtc, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyDictionary<string, int>> GetOriginDaysAsync(Neapnote.Core.Health.HealthDataKind kind,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyDictionary<Neapnote.Core.Health.HealthDataKind, IReadOnlyDictionary<string, int>>> GetAllOriginDaysAsync(
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
