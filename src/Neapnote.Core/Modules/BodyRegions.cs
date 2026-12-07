namespace Neapnote.Core.Modules;

/// <summary>A side of the body, always seen from the person (the front view shows their left side on the right).</summary>
public enum BodySide
{
    Left,
    Right,
}

/// <summary>The views of the body map a region appears in.</summary>
[Flags]
public enum BodyViews
{
    Front = 1,
    Back = 2,
    Both = Front | Back,
}

/// <summary>Groups of the region list, head to toe.</summary>
public enum BodyRegionGroup
{
    HeadAndTorso,
    Arms,
    Legs,
}

/// <summary>
/// A tappable region of the body map. <see cref="Id"/> is stored in pain payloads and never changes;
/// regions are never removed. <see cref="Part"/> is the id without the side, shared by a left/right pair.
/// </summary>
public sealed record BodyRegion(string Id, string Part, BodySide? Side, BodyViews Views, BodyRegionGroup Group)
{
    /// <summary>Full label per region (<c>BodyRegion_KneeLeft</c>), since "left knee" inflects differently per language.</summary>
    public string LabelKey => $"BodyRegion_{char.ToUpperInvariant(Id[0])}{Id[1..]}";

    public bool IsIn(BodyViews view) => (Views & view) == view;
}

/// <summary>A group of regions, e.g. the whole left leg, in head-to-toe order.</summary>
public sealed record BodyArea(string Id, IReadOnlyList<string> RegionIds)
{
    /// <summary><c>BodyArea_LegLeft</c>.</summary>
    public string LabelKey => $"BodyArea_{char.ToUpperInvariant(Id[0])}{Id[1..]}";
}

/// <summary>
/// The regions of the pain body map. Head and torso have separate regions for the front and the
/// back; neck, arms, hips and legs are one region that both views show.
/// </summary>
public static class BodyRegions
{
    public static readonly IReadOnlyList<BodyRegion> All =
    [
        Central("head", BodyViews.Front),
        Central("backOfHead", BodyViews.Back),
        Central("neck", BodyViews.Both),
        Central("chest", BodyViews.Front),
        Central("upperBack", BodyViews.Back),
        Central("abdomen", BodyViews.Front),
        Central("lowerBack", BodyViews.Back),
        .. Pair("shoulder", BodyRegionGroup.Arms),
        .. Pair("upperArm", BodyRegionGroup.Arms),
        .. Pair("elbow", BodyRegionGroup.Arms),
        .. Pair("forearm", BodyRegionGroup.Arms),
        .. Pair("hand", BodyRegionGroup.Arms),
        .. Pair("hip", BodyRegionGroup.Legs),
        .. Pair("thigh", BodyRegionGroup.Legs),
        .. Pair("knee", BodyRegionGroup.Legs),
        .. Pair("lowerLeg", BodyRegionGroup.Legs),
        .. Pair("foot", BodyRegionGroup.Legs),
    ];

    private static readonly Dictionary<string, BodyRegion> ById = All.ToDictionary(r => r.Id, StringComparer.Ordinal);

    public static bool IsKnown(string id) => ById.ContainsKey(id);

    public static BodyRegion Get(string id) =>
        ById.TryGetValue(id, out var region) ? region : throw new ArgumentOutOfRangeException(nameof(id));

    /// <summary>The regions one view of the map shows, head to toe.</summary>
    public static IEnumerable<BodyRegion> In(BodyViews view) => All.Where(r => r.IsIn(view));

    /// <summary>
    /// Areas that are often painful as a whole. The pain card can select them in one tap and its summary names
    /// them when all their regions share one value. Ids are not stored; they only name the area in the UI.
    /// </summary>
    public static readonly IReadOnlyList<BodyArea> Areas =
    [
        Area("armLeft", "shoulderLeft", "upperArmLeft", "elbowLeft", "forearmLeft", "handLeft"),
        Area("armRight", "shoulderRight", "upperArmRight", "elbowRight", "forearmRight", "handRight"),
        Area("legLeft", "hipLeft", "thighLeft", "kneeLeft", "lowerLegLeft", "footLeft"),
        Area("legRight", "hipRight", "thighRight", "kneeRight", "lowerLegRight", "footRight"),
        Area("back", "upperBack", "lowerBack"),
    ];

    /// <summary>The areas a region belongs to.</summary>
    public static IEnumerable<BodyArea> AreasOf(string regionId) => Areas.Where(a => a.RegionIds.Contains(regionId));

    private static BodyArea Area(string id, params string[] regionIds) => new(id, regionIds);

    private static BodyRegion Central(string id, BodyViews views) =>
        new(id, id, null, views, BodyRegionGroup.HeadAndTorso);

    private static BodyRegion[] Pair(string part, BodyRegionGroup group) =>
    [
        new(part + "Left", part, BodySide.Left, BodyViews.Both, group),
        new(part + "Right", part, BodySide.Right, BodyViews.Both, group),
    ];
}
