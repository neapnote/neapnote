using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.CheckIn;

/// <summary>Regions shown as one line of the pain summary: a whole <see cref="Area"/> with one value, or one region.</summary>
public sealed record PainGroup(BodyArea? Area, IReadOnlyList<PainRegion> Regions);

/// <summary>
/// Changes the pain card makes to a payload. The card edits a selection of one or more regions at once, so every
/// change takes a set of region ids. Regions stay in catalog order (head to toe), so the stored payload and the
/// summary do not depend on the order of the taps.
/// </summary>
public static class PainEdits
{
    private static readonly Dictionary<string, int> CatalogIndex =
        BodyRegions.All.Select((r, i) => (r.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);

    /// <summary>
    /// Adds the regions that are not there yet with the given values (those of the selection they join), keeping
    /// only the kinds that fit each region; regions already there keep theirs.
    /// </summary>
    public static PainPayload Add(PainPayload payload, IEnumerable<string> regionIds, int? intensity = null,
        IReadOnlyList<string>? kinds = null)
    {
        var regions = (payload.Regions ?? []).ToList();
        foreach (var id in regionIds)
        {
            if (!BodyRegions.IsKnown(id))
            {
                throw new ArgumentOutOfRangeException(nameof(regionIds));
            }

            if (regions.All(r => r.RegionId != id))
            {
                var fitting = (kinds ?? []).Where(k => PainKindScope.Applies(k, id)).ToList();
                regions.Add(new PainRegion { RegionId = id, Intensity = intensity, Kinds = fitting.Count > 0 ? fitting : null });
            }
        }

        return regions.Count == (payload.Regions?.Count ?? 0) ? payload : payload with { Regions = Ordered(regions) };
    }

    public static PainPayload Remove(PainPayload payload, IEnumerable<string> regionIds)
    {
        var remove = regionIds.ToHashSet(StringComparer.Ordinal);
        return payload with { Regions = (payload.Regions ?? []).Where(r => !remove.Contains(r.RegionId)).ToList() };
    }

    public static PainPayload SetIntensity(PainPayload payload, IEnumerable<string> regionIds, int? intensity) =>
        Change(payload, regionIds, r => r with { Intensity = intensity });

    /// <summary>
    /// Selects a kind of pain for the regions it fits (<see cref="PainKindScope"/>), or deselects it when all of
    /// them have it already.
    /// </summary>
    public static PainPayload ToggleKind(PainPayload payload, IReadOnlyCollection<string> regionIds, string kindId)
    {
        var fitting = regionIds.Where(id => PainKindScope.Applies(kindId, id)).ToList();
        var allHaveIt = fitting.Count > 0 && fitting.All(id => Find(payload, id)?.Kinds?.Contains(kindId) == true);
        return Change(payload, fitting, r =>
        {
            var kinds = (r.Kinds ?? []).Where(k => k != kindId).ToList();
            if (!allHaveIt)
            {
                kinds.Add(kindId);
            }

            return r with { Kinds = kinds.Count == 0 ? null : kinds };
        });
    }

    /// <summary>The intensity all given regions share, or <c>null</c> when they differ or have none.</summary>
    public static int? CommonIntensity(PainPayload payload, IEnumerable<string> regionIds)
    {
        var values = regionIds.Select(id => Find(payload, id)?.Intensity).Distinct().ToList();
        return values.Count == 1 ? values[0] : null;
    }

    /// <summary>
    /// The kinds every given region has where they fit, e.g. a headache on the head of a head-to-chest selection.
    /// In the order they first appear.
    /// </summary>
    public static IReadOnlyList<string> CommonKinds(PainPayload payload, IReadOnlyCollection<string> regionIds)
    {
        var regions = regionIds.Select(id => Find(payload, id)).ToList();
        if (regions.Count == 0 || regions.Any(r => r is null))
        {
            return [];
        }

        return regions.SelectMany(r => r!.Kinds ?? []).Distinct()
            .Where(k => regions.Where(r => PainKindScope.Applies(k, r!.RegionId)).All(r => r!.Kinds?.Contains(k) == true))
            .ToList();
    }

    /// <summary>Whether a kind fits at least one of the regions, i.e. whether the editor offers it.</summary>
    public static bool FitsAny(string kindId, IEnumerable<string> regionIds) =>
        regionIds.Any(id => PainKindScope.Applies(kindId, id));

    public static PainRegion? Find(PainPayload payload, string regionId) =>
        payload.Regions?.FirstOrDefault(r => r.RegionId == regionId);

    /// <summary>The regions in catalog order, head to toe.</summary>
    public static List<PainRegion> Ordered(IEnumerable<PainRegion> regions) =>
        regions.OrderBy(r => IndexOf(r.RegionId)).ToList();

    /// <summary>
    /// The lines of the summary, head to toe: an area whose regions are all there with the same intensity and
    /// kinds becomes one line, every other region its own.
    /// </summary>
    public static IReadOnlyList<PainGroup> Summarize(PainPayload payload)
    {
        var regions = Ordered(payload.Regions ?? []);
        var byId = regions.ToDictionary(r => r.RegionId, StringComparer.Ordinal);
        var grouped = new HashSet<string>(StringComparer.Ordinal);
        var groups = new List<(int Index, PainGroup Group)>();

        foreach (var area in BodyRegions.Areas)
        {
            if (area.RegionIds.All(byId.ContainsKey) && area.RegionIds.All(id => !grouped.Contains(id)))
            {
                var members = area.RegionIds.Select(id => byId[id]).ToList();
                if (members.All(m => SameValue(m, members[0])))
                {
                    grouped.UnionWith(area.RegionIds);
                    groups.Add((IndexOf(area.RegionIds[0]), new PainGroup(area, members)));
                }
            }
        }

        groups.AddRange(regions.Where(r => !grouped.Contains(r.RegionId))
            .Select(r => (IndexOf(r.RegionId), new PainGroup(null, [r]))));
        return groups.OrderBy(g => g.Index).Select(g => g.Group).ToList();
    }

    /// <summary>Same intensity and the same kinds, in any order.</summary>
    public static bool SameValue(PainRegion a, PainRegion b) =>
        a.Intensity == b.Intensity && (a.Kinds ?? []).ToHashSet().SetEquals(b.Kinds ?? []);

    private static PainPayload Change(PainPayload payload, IEnumerable<string> regionIds, Func<PainRegion, PainRegion> change)
    {
        var ids = regionIds.ToHashSet(StringComparer.Ordinal);
        return payload with { Regions = (payload.Regions ?? []).Select(r => ids.Contains(r.RegionId) ? change(r) : r).ToList() };
    }

    private static int IndexOf(string regionId) => CatalogIndex.GetValueOrDefault(regionId, int.MaxValue);
}
