using Neapnote.Core.CheckIn;

namespace Neapnote.Core.Modules;

/// <summary>
/// A tag the person created for a TagSet field. <see cref="Label"/> is health data: never log it.
/// </summary>
/// <param name="Description">An optional explanation in the person's own words; also health data.</param>
/// <param name="FieldKey">The TagSet field the tag belongs to, e.g. <c>kinds</c> within Pain.</param>
/// <param name="Hidden">Hidden tags are left out of the picker but keep their name for old entries.</param>
public sealed record CustomTag(
    string Id, ModuleId Module, string FieldKey, string Label, string? Description = null, bool Hidden = false)
{
    public static CustomTag Create(ModuleId module, string fieldKey, string label, string? description = null)
    {
        if (ModuleCatalog.Get(module).FindTagField(fieldKey) is null)
        {
            throw new ArgumentException("The field is not a tag set of this module.", nameof(fieldKey));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(label);

        return new CustomTag(TagIds.NewCustomId(), module, fieldKey, label.Trim(), CustomTagRules.NormalizeDescription(description));
    }
}
