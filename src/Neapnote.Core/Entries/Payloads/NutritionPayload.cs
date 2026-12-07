using System.Text.Json.Serialization;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

public sealed record NutritionPayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Nutrition;

    public IReadOnlyList<string>? Tags { get; init; }

    public int? MealCount { get; init; }

    public DateTimeOffset? LastMealUtc { get; init; }

    public override bool IsEmpty() => Tags is not { Count: > 0 } && MealCount is null && LastMealUtc is null;

    public override IEnumerable<string> TagIdsOf(string fieldKey) =>
        fieldKey == "tags" ? Tags ?? [] : [];

    public override ModulePayload WithoutTags(string fieldKey, Func<string, bool> remove) =>
        fieldKey == "tags" && Tags is not null ? this with { Tags = Without(Tags, remove) } : this;

    public override ModulePayload WithTagsRenamed(string fieldKey, Func<string, string> rename) =>
        fieldKey == "tags" && Tags is not null && Renamed(Tags, t => t, (_, id) => id, rename) is var tags
            && !ReferenceEquals(tags, Tags)
            ? this with { Tags = tags }
            : this;

    public override ModulePayload ForDay(DateOnly from, DateOnly to, TimeZoneInfo zone, DateTimeOffset now)
    {
        if (LastMealUtc is not { } lastMeal)
        {
            return this;
        }

        var moved = LocalTime.ToUtc(to, LocalTime.ToLocal(lastMeal, zone), zone);
        return this with { LastMealUtc = moved > now ? null : moved };
    }

    private protected override void Validate(PayloadValidator validator)
    {
        validator.TagIds("tags", Tags);
        validator.Range("mealCount", MealCount, ValueRanges.MealCount);
        validator.Utc("lastMealUtc", LastMealUtc);
    }
}
