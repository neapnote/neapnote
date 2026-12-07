using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

public sealed record HydrationPayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Hydration;

    /// <summary>Fluids felt sufficient.</summary>
    public bool? FluidSufficient { get; init; }

    /// <summary>Salt felt sufficient.</summary>
    public bool? SaltSufficient { get; init; }

    public int? FluidMilliliters { get; init; }

    public override bool IsEmpty() => FluidSufficient is null && SaltSufficient is null && FluidMilliliters is null;

    private protected override void Validate(PayloadValidator validator) =>
        validator.Range("fluidMilliliters", FluidMilliliters, ValueRanges.FluidMilliliters);
}
