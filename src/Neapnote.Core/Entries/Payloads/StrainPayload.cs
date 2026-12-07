using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

public sealed record StrainPayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Strain;

    public int? Overall { get; init; }

    public int? Physical { get; init; }

    public int? Cognitive { get; init; }

    public int? Emotional { get; init; }

    public override bool IsEmpty() => Overall is null && Physical is null && Cognitive is null && Emotional is null;

    private protected override void Validate(PayloadValidator validator)
    {
        validator.Range("overall", Overall, ValueRanges.Scale);
        validator.Range("physical", Physical, ValueRanges.Scale);
        validator.Range("cognitive", Cognitive, ValueRanges.Scale);
        validator.Range("emotional", Emotional, ValueRanges.Scale);
    }
}
