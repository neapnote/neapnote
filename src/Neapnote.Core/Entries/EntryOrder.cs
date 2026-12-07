namespace Neapnote.Core.Entries;

/// <summary>
/// Which entry counts when the store holds two of a module on one day (a replaced backup can bring both): every view,
/// the editor and the analysis take the same one, the last changed.
/// </summary>
public static class EntryOrder
{
    /// <summary>The last changed first; equal times by id, so the order never depends on how the entries were read.</summary>
    public static IOrderedEnumerable<Entry> NewestFirst(this IEnumerable<Entry> entries) =>
        entries.OrderByDescending(e => e.UpdatedUtc).ThenBy(e => e.Id);

    /// <summary>The entry that counts among entries of one module on one day.</summary>
    public static Entry Latest(this IEnumerable<Entry> entries) => entries.NewestFirst().First();
}
