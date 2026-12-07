namespace Neapnote.Core.Modules;

/// <summary>
/// The built-in tags of one module the person has hidden, per TagSet field. Ids stay valid in old entries,
/// hiding only removes a tag from the picker. Equality is by content.
/// </summary>
public sealed class HiddenCatalogTags : IEquatable<HiddenCatalogTags>
{
    public static readonly HiddenCatalogTags None = new([]);

    private readonly IReadOnlyList<(string FieldKey, string TagId)> _items;

    private HiddenCatalogTags(IReadOnlyList<(string FieldKey, string TagId)> items) => _items = items;

    public bool IsEmpty => _items.Count == 0;

    /// <summary>All hidden tags, ordered by field and id.</summary>
    public IReadOnlyList<(string FieldKey, string TagId)> Items => _items;

    /// <summary>Builds a set; duplicates are dropped and the order is made deterministic.</summary>
    public static HiddenCatalogTags From(IEnumerable<(string FieldKey, string TagId)> items)
    {
        var sorted = items
            .Distinct()
            .OrderBy(i => i.FieldKey, StringComparer.Ordinal)
            .ThenBy(i => i.TagId, StringComparer.Ordinal)
            .ToList();
        return sorted.Count == 0 ? None : new HiddenCatalogTags(sorted);
    }

    public bool Contains(string fieldKey, string tagId) => _items.Contains((fieldKey, tagId));

    public IEnumerable<string> For(string fieldKey) => _items.Where(i => i.FieldKey == fieldKey).Select(i => i.TagId);

    public HiddenCatalogTags With(string fieldKey, string tagId, bool hidden) =>
        From(hidden ? _items.Append((fieldKey, tagId)) : _items.Where(i => i != (fieldKey, tagId)));

    public bool Equals(HiddenCatalogTags? other) => other is not null && _items.SequenceEqual(other._items);

    public override bool Equals(object? obj) => Equals(obj as HiddenCatalogTags);

    public override int GetHashCode() =>
        _items.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.FieldKey, item.TagId));
}
