using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

public sealed record EnergyPayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Energy;

    /// <summary>General condition, EmojiScale 1–5.</summary>
    public int? Overall { get; init; }

    public int? Energy { get; init; }

    public int? Mood { get; init; }

    public override bool IsEmpty() => Overall is null && Energy is null && Mood is null;

    private protected override void Validate(PayloadValidator validator)
    {
        validator.Range("overall", Overall, ValueRanges.EmojiScale);
        validator.Range("energy", Energy, ValueRanges.Scale);
        validator.Range("mood", Mood, ValueRanges.Scale);
    }
}
