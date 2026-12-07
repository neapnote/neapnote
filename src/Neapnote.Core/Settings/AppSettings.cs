using Neapnote.Core.Modules;

namespace Neapnote.Core.Settings;

public sealed record AppSettings(AppPreferences Preferences, IReadOnlyList<ModuleSettings> Modules)
{
    /// <summary>The person's own tags for TagSet fields (health data).</summary>
    public IReadOnlyList<CustomTag> CustomTags { get; init; } = [];

    public static AppSettings CreateDefaults() => new(AppPreferences.Default, ModuleSettings.CreateDefaults());

    /// <summary>The enabled modules in the person's order.</summary>
    public IEnumerable<ModuleSettings> EnabledModules => Modules.Where(m => m.Enabled).OrderBy(m => m.Order);

    /// <summary>Whether a tag (built-in or custom) of the field is hidden from the picker.</summary>
    public bool IsTagHidden(ModuleId module, string fieldKey, string tagId) =>
        TagIds.IsCustom(tagId)
            ? CustomTags.Any(t => t.Id == tagId && t.Module == module && t.FieldKey == fieldKey && t.Hidden)
            : Modules.FirstOrDefault(m => m.Module == module)?.HiddenTags.Contains(fieldKey, tagId) ?? false;

    public IEnumerable<CustomTag> CustomTagsFor(ModuleId module, string fieldKey) =>
        CustomTags.Where(t => t.Module == module && t.FieldKey == fieldKey);
}
