using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

public sealed record MovementPayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Movement;

    public int? Rating { get; init; }

    public IReadOnlyList<ActivityItem>? Activities { get; init; }

    public override bool IsEmpty() => Rating is null && Activities is not { Count: > 0 };

    public override IEnumerable<string> TagIdsOf(string fieldKey) =>
        fieldKey == "activities" ? Activities?.Select(a => a.TagId) ?? [] : [];

    public override ModulePayload WithoutTags(string fieldKey, Func<string, bool> remove) =>
        fieldKey == "activities" && Activities is not null
            ? this with { Activities = Without(Activities, a => remove(a.TagId)) }
            : this;

    public override ModulePayload WithTagsRenamed(string fieldKey, Func<string, string> rename) =>
        fieldKey == "activities" && Activities is not null
            && Renamed(Activities, a => a.TagId, (a, id) => a with { TagId = id }, rename) is var activities
            && !ReferenceEquals(activities, Activities)
            ? this with { Activities = activities }
            : this;

    private protected override void Validate(PayloadValidator validator)
    {
        validator.Range("rating", Rating, ValueRanges.EmojiScale);
        validator.Items("activities", Activities, a => a.TagId, TagIds.IsValid, static (v, path, item) =>
            v.Range($"{path}.durationMinutes", item.DurationMinutes, ValueRanges.DayMinutes));
    }
}

public sealed record ActivityItem
{
    public required string TagId { get; init; }

    public int? DurationMinutes { get; init; }
}
