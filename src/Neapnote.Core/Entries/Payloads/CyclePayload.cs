using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

public sealed record CyclePayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Cycle;

    public bool? Menstruating { get; init; }

    /// <summary>One of <see cref="ModuleCatalog.CyclePhases"/>.</summary>
    public string? Phase { get; init; }

    public override bool IsEmpty() => Menstruating is null && Phase is null;

    /// <summary>
    /// A copy with the answer changed. A phase that no longer fits (see <see cref="CyclePhaseRules"/>) is removed;
    /// nothing is filled in.
    /// </summary>
    public CyclePayload WithMenstruating(bool? menstruating) =>
        this with
        {
            Menstruating = menstruating,
            Phase = Phase is { } phase && !CyclePhaseRules.Allows(menstruating, phase) ? null : Phase,
        };

    private protected override void Validate(PayloadValidator validator)
    {
        validator.Choice("phase", Phase, ModuleCatalog.CyclePhases);
        // An unknown phase is already reported above; here only a known one that contradicts the answer.
        if (Phase is { } phase && ModuleCatalog.CyclePhases.Any(p => p.Id == phase))
        {
            validator.Rule("phase", CyclePhaseRules.Allows(Menstruating, phase));
        }
    }
}
