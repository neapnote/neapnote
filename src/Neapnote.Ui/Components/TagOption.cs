namespace Neapnote.Ui.Components;

/// <summary>A selectable tag with its display label (localized for catalog tags, as typed for custom tags).
/// <see cref="Help"/> is what a long press explains: a help key, the id of a custom tag that has a description, or <c>null</c>.
/// <see cref="Hidden"/> tags are left out of the pickers unless the day uses them.</summary>
public sealed record TagOption(string Id, string Label, string? Help = null, bool Hidden = false);
