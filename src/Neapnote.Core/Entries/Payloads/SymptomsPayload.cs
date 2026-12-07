using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

public sealed record SymptomsPayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Symptoms;

    public IReadOnlyList<SymptomItem>? Items { get; init; }

    public override bool IsEmpty() => Items is not { Count: > 0 };

    public override IEnumerable<string> TagIdsOf(string fieldKey) =>
        fieldKey == "items" ? Items?.Select(i => i.TagId) ?? [] : [];

    public override ModulePayload WithoutTags(string fieldKey, Func<string, bool> remove) =>
        fieldKey == "items" && Items is not null ? this with { Items = Without(Items, i => remove(i.TagId)) } : this;

    public override ModulePayload WithTagsRenamed(string fieldKey, Func<string, string> rename) =>
        fieldKey == "items" && Items is not null && Renamed(Items, i => i.TagId, (i, id) => i with { TagId = id }, rename) is var items
            && !ReferenceEquals(items, Items)
            ? this with { Items = items }
            : this;

    private protected override void Validate(PayloadValidator validator) =>
        validator.Items("items", Items, i => i.TagId, TagIds.IsValid, static (v, path, item) =>
            v.Range($"{path}.intensity", item.Intensity, Intensity.Range));
}

public sealed record SymptomItem
{
    public required string TagId { get; init; }

    /// <summary>0–10, see <see cref="Modules.Intensity"/>.</summary>
    public int? Intensity { get; init; }
}
