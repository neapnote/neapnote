using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

/// <summary>
/// The module-specific data of an entry. All values are optional: a missing value is "not recorded", never 0.
/// Property names (camelCase) equal the field keys in <see cref="ModuleCatalog"/>.
/// </summary>
public abstract record ModulePayload
{
    [JsonIgnore]
    public abstract ModuleId Module { get; }

    /// <summary>
    /// Paths of fields whose values are out of range, e.g. <c>items[1].intensity</c>. Never contains values.
    /// </summary>
    public IReadOnlyList<string> GetInvalidFields()
    {
        var validator = new PayloadValidator();
        Validate(validator);
        return validator.InvalidFields;
    }

    /// <summary>Whether no field holds a value, i.e. nothing is recorded.</summary>
    public abstract bool IsEmpty();

    /// <summary>The tag ids selected in a TagSet field (built-in and custom); empty for other fields.</summary>
    public virtual IEnumerable<string> TagIdsOf(string fieldKey) => [];

    /// <summary>
    /// A copy without the tags of a TagSet field for which <paramref name="remove"/> is true, and without anything
    /// that only existed for them (their intensity, dose note or duration). Other payloads return themselves.
    /// </summary>
    public virtual ModulePayload WithoutTags(string fieldKey, Func<string, bool> remove) => this;

    /// <summary>
    /// A copy whose tags in a TagSet field are replaced by <paramref name="rename"/> (used when merging a backup maps
    /// a custom tag onto the device's tag with the same label). When two items end up with the same tag, the first one
    /// stays. Other payloads, and payloads without a renamed tag, return themselves.
    /// </summary>
    public virtual ModulePayload WithTagsRenamed(string fieldKey, Func<string, string> rename) => this;

    /// <summary>
    /// A copy for <paramref name="to"/> when the payload of <paramref name="from"/> is copied ("as yesterday").
    /// Values tied to a clock time move to the same local time of the new day; one that would then lie after
    /// <paramref name="now"/> is dropped. Other payloads return themselves.
    /// </summary>
    public virtual ModulePayload ForDay(DateOnly from, DateOnly to, TimeZoneInfo zone, DateTimeOffset now) => this;

    /// <summary>The list without the removed items: the same list when nothing is removed, <c>null</c> when nothing is left.</summary>
    private protected static IReadOnlyList<T>? Without<T>(IReadOnlyList<T> list, Func<T, bool> remove)
    {
        var kept = list.Where(i => !remove(i)).ToList();
        return kept.Count == list.Count ? list : kept.Count == 0 ? null : kept;
    }

    /// <summary>
    /// The list with renamed keys and without later duplicates: the same list when no key changes.
    /// </summary>
    private protected static IReadOnlyList<T> Renamed<T>(
        IReadOnlyList<T> list, Func<T, string> key, Func<T, string, T> withKey, Func<string, string> rename)
    {
        if (list.All(i => rename(key(i)) == key(i)))
        {
            return list;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<T>(list.Count);
        foreach (var item in list)
        {
            var renamed = rename(key(item));
            if (seen.Add(renamed))
            {
                result.Add(renamed == key(item) ? item : withKey(item, renamed));
            }
        }

        return result;
    }

    private protected abstract void Validate(PayloadValidator validator);
}
