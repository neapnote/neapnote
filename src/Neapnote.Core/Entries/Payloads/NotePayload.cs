using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

public sealed record NotePayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Note;

    public string? Text { get; init; }

    public override bool IsEmpty() => string.IsNullOrWhiteSpace(Text);

    private protected override void Validate(PayloadValidator validator) =>
        validator.MaxLength("text", Text, TextLimits.Note);
}
