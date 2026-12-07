using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

public sealed record PainPayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Pain;

    public IReadOnlyList<PainRegion>? Regions { get; init; }

    public override bool IsEmpty() => Regions is not { Count: > 0 };

    public override IEnumerable<string> TagIdsOf(string fieldKey) =>
        fieldKey == "kinds" ? Regions?.SelectMany(r => r.Kinds ?? []) ?? [] : [];

    /// <summary>
    /// A region without intensity that only had removed kinds is dropped; a region that never had kinds stays, because a
    /// marked region alone is a value too.
    /// </summary>
    public override ModulePayload WithoutTags(string fieldKey, Func<string, bool> remove)
    {
        if (fieldKey != "kinds" || Regions is null)
        {
            return this;
        }

        var regions = new List<PainRegion>(Regions.Count);
        foreach (var region in Regions)
        {
            if (region.Kinds is null)
            {
                regions.Add(region);
                continue;
            }

            var kinds = Without(region.Kinds, remove);
            if (kinds is not null || region.Intensity is not null)
            {
                regions.Add(ReferenceEquals(kinds, region.Kinds) ? region : region with { Kinds = kinds });
            }
        }

        return this with { Regions = regions.Count == 0 ? null : regions };
    }

    public override ModulePayload WithTagsRenamed(string fieldKey, Func<string, string> rename)
    {
        if (fieldKey != "kinds" || Regions is null)
        {
            return this;
        }

        var changed = false;
        var regions = Regions.Select(r =>
        {
            if (r.Kinds is null || Renamed(r.Kinds, k => k, (_, id) => id, rename) is var kinds && ReferenceEquals(kinds, r.Kinds))
            {
                return r;
            }

            changed = true;
            return r with { Kinds = kinds };
        }).ToList();
        return changed ? this with { Regions = regions } : this;
    }

    private protected override void Validate(PayloadValidator validator) =>
        validator.Items("regions", Regions, r => r.RegionId, BodyRegions.IsKnown, static (v, path, region) =>
        {
            v.Range($"{path}.intensity", region.Intensity, Intensity.Range);
            v.TagIds($"{path}.kinds", region.Kinds);
            v.Rule($"{path}.kinds", region.Kinds?.All(k => PainKindScope.Applies(k, region.RegionId)) ?? true);
        });
}

public sealed record PainRegion
{
    /// <summary>An id from <see cref="BodyRegions"/>.</summary>
    public required string RegionId { get; init; }

    /// <summary>0–10, see <see cref="Modules.Intensity"/>.</summary>
    public int? Intensity { get; init; }

    public IReadOnlyList<string>? Kinds { get; init; }
}
