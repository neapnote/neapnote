using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Storage;

namespace Neapnote.Core.CheckIn;

/// <param name="Favorites">The most used tags, most used first.</param>
/// <param name="Others">All remaining tags in catalog order, custom tags last.</param>
public sealed record TagOrder(IReadOnlyList<string> Favorites, IReadOnlyList<string> Others);

/// <summary>Automatic favorites of a TagSet field.</summary>
public sealed class TagFavorites(IEntryRepository repository, EntryChanges changes)
{
    // "Today" shows several tag fields; they read the same 30 days once.
    private readonly SharedLoad<DateOnly, EntryQueryResult> _window = new(changes);

    public const int MaxFavorites = 5;
    public const int WindowDays = 30;

    public async Task<TagOrder> LoadAsync(
        DateOnly day,
        ModuleId module,
        string fieldKey,
        IReadOnlyList<string> allTagIds,
        CancellationToken cancellationToken = default)
    {
        var result = await _window.GetAsync(day,
            ct => repository.GetRangeAsync(day.AddDays(1 - WindowDays), day, ct), cancellationToken);
        return Order(result.Entries, day, module, fieldKey, allTagIds);
    }

    /// <summary>
    /// Favorites are the tags used in at least one entry of the 30 days up to and including <paramref name="day"/>,
    /// at most <see cref="MaxFavorites"/>, by number of entries and then by position in <paramref name="allTagIds"/>.
    /// </summary>
    /// <param name="allTagIds">
    /// The visible tag ids: built-in tags in catalog order, followed by the custom tags. Hidden tags are left out
    /// by the caller, which keeps them from becoming favorites; they stay in the entries.
    /// </param>
    public static TagOrder Order(
        IEnumerable<Entry> entries,
        DateOnly day,
        ModuleId module,
        string fieldKey,
        IReadOnlyList<string> allTagIds)
    {
        var position = allTagIds.Select((id, i) => (id, i)).ToDictionary(t => t.id, t => t.i);
        var first = day.AddDays(1 - WindowDays);

        var inWindow = entries.Where(e => e.Module == module && e.Day >= first && e.Day <= day);
        // A second entry of the same day is not shown anywhere, so its tags do not count either.
        if (ModuleCatalog.Get(module).Cardinality == Cardinality.OnePerDay)
        {
            inWindow = inWindow.GroupBy(e => e.Day).Select(g => g.Latest());
        }

        var counts = inWindow
            .SelectMany(e => e.Payload.TagIdsOf(fieldKey).Distinct())
            .Where(position.ContainsKey)
            .GroupBy(id => id)
            .ToDictionary(g => g.Key, g => g.Count());

        var favorites = counts
            .OrderByDescending(c => c.Value)
            .ThenBy(c => position[c.Key])
            .Take(MaxFavorites)
            .Select(c => c.Key)
            .ToList();

        return new TagOrder(favorites, allTagIds.Except(favorites).ToList());
    }
}
