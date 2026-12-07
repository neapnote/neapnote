using Neapnote.Core.CheckIn;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Settings;

/// <summary>
/// Typed access to the person's preferences and module configuration, stored through
/// <see cref="Storage.ISettingsRepository"/>. Until <see cref="EnsureLoadedAsync"/> has run, <see cref="Current"/>
/// holds the defaults.
/// </summary>
public interface IAppSettingsService
{
    AppSettings Current { get; }

    bool IsLoaded { get; }

    /// <summary>Raised after every change, and once after the first load.</summary>
    event Action? Changed;

    /// <summary>Loads the stored settings once; later calls return immediately.</summary>
    Task EnsureLoadedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards the cached state and loads the stored settings again, then raises <see cref="Changed"/>. Used after a
    /// restore replaced the stored values behind the service's back.
    /// </summary>
    Task ReloadAsync(CancellationToken cancellationToken = default);

    Task UpdatePreferencesAsync(Func<AppPreferences, AppPreferences> update, CancellationToken cancellationToken = default);

    /// <summary>Stores the module configuration. The list is normalized: all modules present, orders gap-free.</summary>
    Task SaveModulesAsync(IReadOnlyList<ModuleSettings> modules, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a custom tag for a TagSet field and stores it. The label is checked against all custom tags of the
    /// field and <paramref name="catalogLabels"/> (the localized catalog labels of that field), hidden ones included.
    /// A label that belongs to a hidden tag gives <see cref="CustomTagCheck.HiddenDuplicate"/> and the tag's id.
    /// </summary>
    /// <exception cref="ArgumentException">The field is not a tag set of this module.</exception>
    Task<AddCustomTagResult> AddCustomTagAsync(
        ModuleId module,
        string fieldKey,
        string label,
        IReadOnlyCollection<TagLabel> catalogLabels,
        string? description = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Renames a custom tag and replaces its description (<c>null</c> clears it). The ids in old entries stay, so the
    /// new name shows everywhere. The label must not repeat another tag of the field, hidden ones and catalog labels included.
    /// </summary>
    /// <returns>
    /// <see cref="CustomTagCheck.Valid"/> when stored; <see cref="CustomTagCheck.Duplicate"/> also covers hidden tags.
    /// </returns>
    /// <exception cref="ArgumentException">There is no custom tag with this id.</exception>
    Task<CustomTagCheck> UpdateCustomTagAsync(
        string id,
        string label,
        string? description,
        IReadOnlyCollection<TagLabel> catalogLabels,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Hides a tag from the pickers or shows it again. Works for custom tags and catalog tags of a TagSet field;
    /// entries that use the tag are untouched.
    /// </summary>
    /// <exception cref="ArgumentException">The tag does not belong to this field of the module.</exception>
    Task SetTagHiddenAsync(
        ModuleId module, string fieldKey, string tagId, bool hidden, CancellationToken cancellationToken = default);

    /// <summary>Records the consent time. Does nothing while the disclaimer is accepted; after a withdrawal it records a new time.</summary>
    Task AcceptDisclaimerAsync(CancellationToken cancellationToken = default);

    /// <summary>Withdraws the consent. Stored entries and settings stay untouched; does nothing without consent.</summary>
    Task WithdrawDisclaimerAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the module choice and marks the onboarding as completed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The disclaimer has not been accepted.</exception>
    Task CompleteOnboardingAsync(IReadOnlyList<ModuleSettings> modules, CancellationToken cancellationToken = default);
}

/// <summary>The outcome of adding a custom tag; <see cref="Tag"/> is set only when <see cref="Check"/> is valid.</summary>
/// <param name="ExistingId">The tag that already has the label, for <see cref="CustomTagCheck.HiddenDuplicate"/>.</param>
public sealed record AddCustomTagResult(CustomTagCheck Check, CustomTag? Tag, string? ExistingId = null);
