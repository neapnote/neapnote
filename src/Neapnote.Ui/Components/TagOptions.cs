using Microsoft.Extensions.Localization;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Components;

/// <summary>The tags of one TagSet field as the cards show them.</summary>
public static class TagOptions
{
    /// <summary>
    /// All tags of the field by id: catalog tags (localized) followed by the custom tags, hidden ones included and
    /// flagged. Names always come from this full list, so entries, summaries and reports keep showing hidden tags.
    /// </summary>
    public static Dictionary<string, TagOption> Build(
        AppSettings settings,
        IStringLocalizer<Strings> localizer,
        ModuleId module,
        string fieldKey,
        IReadOnlyList<CatalogItem> catalog) =>
        catalog
            .Select(t => new TagOption(t.Id, localizer[t.LabelKey].Value, t.HelpKey, settings.IsTagHidden(module, fieldKey, t.Id)))
            .Concat(settings.CustomTagsFor(module, fieldKey)
                .Select(t => new TagOption(t.Id, t.Label, t.Description is null ? null : t.Id, t.Hidden)))
            .ToDictionary(o => o.Id);

    /// <summary>The localized catalog labels a new or renamed custom tag must not repeat.</summary>
    public static IReadOnlyList<TagLabel> CatalogLabels(IStringLocalizer<Strings> localizer, IReadOnlyList<CatalogItem> catalog) =>
        catalog.Select(t => new TagLabel(t.Id, localizer[t.LabelKey].Value)).ToList();
}
