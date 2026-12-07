using Microsoft.Extensions.Localization;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Help;

/// <summary>A title and the explanation shown in the sheet. The body of a custom tag is health data: never log it.</summary>
public sealed record HelpContent(string Title, string Body);

/// <summary>
/// Turns the <c>data-help</c> value of an element into the text to show. The value is a help key
/// (<c>ModuleHelp_Sleep</c>, <c>SymptomsTagHelp_BrainFog</c>; the title comes from the matching label key) or the id
/// of a custom tag, which shows the person's own description.
/// </summary>
public sealed class HelpResolver(IStringLocalizer<Strings> localizer, IAppSettingsService settings)
{
    private const string HelpMarker = "Help_";

    /// <returns>The content, or <c>null</c> when there is nothing to explain (unknown key, tag without description).</returns>
    public HelpContent? Resolve(string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return null;
        }

        if (TagIds.IsCustom(target))
        {
            var tag = settings.Current.CustomTags.FirstOrDefault(t => t.Id == target);
            return tag is { Description: { Length: > 0 } description } ? new HelpContent(tag.Label, description) : null;
        }

        var markerAt = target.IndexOf(HelpMarker, StringComparison.Ordinal);
        if (markerAt <= 0)
        {
            return null;
        }

        var body = localizer[target];
        if (body.ResourceNotFound)
        {
            return null;
        }

        // ModuleHelp_Sleep -> Module_Sleep, SymptomsTagHelp_BrainFog -> SymptomsTag_BrainFog
        var title = localizer[$"{target[..markerAt]}_{target[(markerAt + HelpMarker.Length)..]}"];
        return new HelpContent(title.ResourceNotFound ? target : title.Value, body.Value);
    }
}
