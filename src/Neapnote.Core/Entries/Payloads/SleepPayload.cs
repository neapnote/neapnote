using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

/// <summary>Sleep of the night ending on the entry's day.</summary>
public sealed record SleepPayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Sleep;

    public int? Quality { get; init; }

    public int? DurationMinutes { get; init; }

    public int? Awakenings { get; init; }

    public override bool IsEmpty() => Quality is null && DurationMinutes is null && Awakenings is null;

    private protected override void Validate(PayloadValidator validator)
    {
        validator.Range("quality", Quality, ValueRanges.EmojiScale);
        validator.Range("durationMinutes", DurationMinutes, ValueRanges.DayMinutes);
        validator.Range("awakenings", Awakenings, ValueRanges.Awakenings);
    }
}
