using Microsoft.Extensions.Localization;
using Neapnote.Core.CheckIn;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Components;

/// <summary>The message for a rejected custom tag label or description.</summary>
public static class TagErrors
{
    /// <returns><c>null</c> for <see cref="CustomTagCheck.Valid"/>.</returns>
    public static string? Message(IStringLocalizer<Strings> localizer, CustomTagCheck check) => check switch
    {
        CustomTagCheck.Valid => null,
        CustomTagCheck.Empty => localizer["TagPicker_ErrorEmpty"].Value,
        CustomTagCheck.TooLong => localizer["TagPicker_ErrorTooLong", CustomTagRules.MaxLength].Value,
        CustomTagCheck.DescriptionTooLong => localizer["TagPicker_ErrorDescriptionTooLong", CustomTagRules.MaxDescriptionLength].Value,
        _ => localizer["TagPicker_ErrorDuplicate"].Value,
    };
}
