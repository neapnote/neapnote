namespace Neapnote.Core.Modules;

/// <summary>
/// Which built-in kinds of pain fit which body region: a headache only on the head, joint pain
/// only where there are joints, muscle pain everywhere but the head. Other built-in kinds and custom kinds fit
/// everywhere.
/// </summary>
public static class PainKindScope
{
    public const string Headache = "headache";
    public const string Joint = "joint";
    public const string Muscle = "muscle";

    private static readonly HashSet<string> HeadRegions = new(StringComparer.Ordinal) { "head", "backOfHead" };

    // Spine (cervical, facet and sacroiliac joints) and the joints of the limbs; by BodyRegion.Part.
    private static readonly HashSet<string> JointParts = new(StringComparer.Ordinal)
    {
        "neck", "lowerBack", "shoulder", "elbow", "hand", "hip", "knee", "foot",
    };

    public static bool Applies(string kindId, string regionId)
    {
        if (!BodyRegions.IsKnown(regionId))
        {
            return false;
        }

        return kindId switch
        {
            Headache => HeadRegions.Contains(regionId),
            Joint => JointParts.Contains(BodyRegions.Get(regionId).Part),
            Muscle => !HeadRegions.Contains(regionId),
            _ => true,
        };
    }
}
