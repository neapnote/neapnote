using System.Text.Json;
using Neapnote.Core.Analysis;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;

namespace Neapnote.Core.Settings;

/// <summary>
/// Stores <see cref="AppPreferences"/> and the module configuration as two JSON settings. Missing or unreadable JSON
/// falls back to defaults; a value that cannot be decrypted is reported as <see cref="RecordUnreadableException"/>
/// and never overwritten silently.
/// </summary>
public sealed class AppSettingsService(ISettingsRepository repository, IClock clock) : IAppSettingsService
{
    internal const string PreferencesKey = "app.preferences";
    internal const string ModulesKey = "app.modules";
    internal const string CustomTagsKey = "app.customTags";

    /// <summary>The stored JSON of <see cref="AppPreferences"/> for <paramref name="preferences"/>.</summary>
    internal static string SerializePreferences(AppPreferences preferences) =>
        JsonSerializer.Serialize(ToStored(preferences), SettingsJsonContext.Default.StoredPreferences);

    /// <summary>Reads stored preferences; <c>null</c> for missing or malformed JSON.</summary>
    internal static AppPreferences? ParsePreferences(string? json) =>
        Deserialize(json, SettingsJsonContext.Default.StoredPreferences, ToPreferences);

    /// <summary>Reads stored custom tags; <c>null</c> for missing or malformed JSON.</summary>
    internal static IReadOnlyList<CustomTag>? ParseCustomTags(string? json) =>
        Deserialize(json, SettingsJsonContext.Default.ListStoredCustomTag, ToCustomTags);

    /// <summary>The stored JSON of <paramref name="tags"/>.</summary>
    internal static string SerializeCustomTags(IReadOnlyList<CustomTag> tags) =>
        JsonSerializer.Serialize(tags.Select(ToStored).ToList(), SettingsJsonContext.Default.ListStoredCustomTag);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private AppSettings _current = AppSettings.CreateDefaults();
    private volatile bool _loaded;

    public AppSettings Current => Volatile.Read(ref _current);

    public bool IsLoaded => _loaded;

    public event Action? Changed;

    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_loaded)
        {
            return;
        }

        var changed = await WithGateAsync(async () => await LoadIfNeededAsync(cancellationToken), cancellationToken);
        RaiseIf(changed);
    }

    public async Task ReloadAsync(CancellationToken cancellationToken = default)
    {
        var changed = await WithGateAsync(async () =>
        {
            _loaded = false;
            return await LoadIfNeededAsync(cancellationToken);
        }, cancellationToken);
        RaiseIf(changed);
    }

    public async Task UpdatePreferencesAsync(
        Func<AppPreferences, AppPreferences> update, CancellationToken cancellationToken = default)
    {
        var changed = await WithGateAsync(async () =>
        {
            var loaded = await LoadIfNeededAsync(cancellationToken);
            var updated = update(Current.Preferences);
            if (updated == Current.Preferences)
            {
                return loaded;
            }

            await WritePreferencesAsync(updated, cancellationToken);
            Publish(Current with { Preferences = updated });
            return true;
        }, cancellationToken);
        RaiseIf(changed);
    }

    public async Task SaveModulesAsync(
        IReadOnlyList<ModuleSettings> modules, CancellationToken cancellationToken = default)
    {
        var changed = await WithGateAsync(async () =>
        {
            var loaded = await LoadIfNeededAsync(cancellationToken);
            return await StoreModulesAsync(modules, cancellationToken) || loaded;
        }, cancellationToken);
        RaiseIf(changed);
    }

    public async Task<AddCustomTagResult> AddCustomTagAsync(
        ModuleId module,
        string fieldKey,
        string label,
        IReadOnlyCollection<TagLabel> catalogLabels,
        string? description = null,
        CancellationToken cancellationToken = default)
    {
        AddCustomTagResult? result = null;
        var changed = await WithGateAsync(async () =>
        {
            var loaded = await LoadIfNeededAsync(cancellationToken);
            var verdict = CustomTagRules.Evaluate(label, ExistingLabels(module, fieldKey, catalogLabels, exceptId: null), description);
            if (verdict.Check != CustomTagCheck.Valid)
            {
                result = new AddCustomTagResult(verdict.Check, null, verdict.ExistingId);
                return loaded;
            }

            // Created only now: an empty label must come back as a verdict, and creating checks it by throwing.
            var tag = CustomTag.Create(module, fieldKey, CustomTagRules.Normalize(label), description);
            await StoreCustomTagsAsync(Current.CustomTags.Append(tag).ToList(), cancellationToken);
            result = new AddCustomTagResult(CustomTagCheck.Valid, tag);
            return true;
        }, cancellationToken);
        RaiseIf(changed);
        return result!;
    }

    public async Task<CustomTagCheck> UpdateCustomTagAsync(
        string id,
        string label,
        string? description,
        IReadOnlyCollection<TagLabel> catalogLabels,
        CancellationToken cancellationToken = default)
    {
        var check = CustomTagCheck.Valid;
        var changed = await WithGateAsync(async () =>
        {
            var loaded = await LoadIfNeededAsync(cancellationToken);
            var tag = Current.CustomTags.FirstOrDefault(t => t.Id == id)
                ?? throw new ArgumentException("There is no custom tag with this id.", nameof(id));
            var verdict = CustomTagRules.Evaluate(label, ExistingLabels(tag.Module, tag.FieldKey, catalogLabels, id), description);
            if (verdict.Check != CustomTagCheck.Valid)
            {
                // Renaming into a hidden tag's name is rejected like any other duplicate.
                check = verdict.Check == CustomTagCheck.HiddenDuplicate ? CustomTagCheck.Duplicate : verdict.Check;
                return loaded;
            }

            var updated = tag with { Label = CustomTagRules.Normalize(label), Description = CustomTagRules.NormalizeDescription(description) };
            if (updated == tag)
            {
                return loaded;
            }

            await StoreCustomTagsAsync(Current.CustomTags.Select(t => t.Id == id ? updated : t).ToList(), cancellationToken);
            return true;
        }, cancellationToken);
        RaiseIf(changed);
        return check;
    }

    public async Task SetTagHiddenAsync(
        ModuleId module, string fieldKey, string tagId, bool hidden, CancellationToken cancellationToken = default)
    {
        var changed = await WithGateAsync(async () =>
        {
            var loaded = await LoadIfNeededAsync(cancellationToken);
            if (TagIds.IsCustom(tagId))
            {
                var tag = Current.CustomTags.FirstOrDefault(t => t.Id == tagId && t.Module == module && t.FieldKey == fieldKey)
                    ?? throw new ArgumentException("The tag does not belong to this field of the module.", nameof(tagId));
                if (tag.Hidden == hidden)
                {
                    return loaded;
                }

                await StoreCustomTagsAsync(
                    Current.CustomTags.Select(t => t.Id == tagId ? t with { Hidden = hidden } : t).ToList(), cancellationToken);
                return true;
            }

            if (ModuleCatalog.Get(module).FindTagField(fieldKey) is not { } field || field.Options.All(o => o.Id != tagId))
            {
                throw new ArgumentException("The tag does not belong to this field of the module.", nameof(tagId));
            }

            var modules = Current.Modules
                .Select(m => m.Module == module ? m with { HiddenTags = m.HiddenTags.With(fieldKey, tagId, hidden) } : m)
                .ToList();
            return await StoreModulesAsync(modules, cancellationToken) || loaded;
        }, cancellationToken);
        RaiseIf(changed);
    }

    public Task AcceptDisclaimerAsync(CancellationToken cancellationToken = default) =>
        UpdatePreferencesAsync(
            p => p.DisclaimerAccepted ? p : p with { DisclaimerAcceptedUtc = clock.UtcNow },
            cancellationToken);

    public Task WithdrawDisclaimerAsync(CancellationToken cancellationToken = default) =>
        UpdatePreferencesAsync(p => p with { DisclaimerAcceptedUtc = null }, cancellationToken);

    public async Task CompleteOnboardingAsync(
        IReadOnlyList<ModuleSettings> modules, CancellationToken cancellationToken = default)
    {
        var changed = await WithGateAsync(async () =>
        {
            var loaded = await LoadIfNeededAsync(cancellationToken);
            if (!Current.Preferences.DisclaimerAccepted)
            {
                throw new InvalidOperationException("The onboarding cannot be completed before the disclaimer is accepted.");
            }

            // Modules first: if the second write fails, the onboarding is simply shown again.
            var modulesChanged = await StoreModulesAsync(modules, cancellationToken);
            var preferences = Current.Preferences;
            if (preferences.OnboardingCompleted)
            {
                return modulesChanged || loaded;
            }

            preferences = preferences with { OnboardingCompleted = true };
            await WritePreferencesAsync(preferences, cancellationToken);
            Publish(Current with { Preferences = preferences });
            return true;
        }, cancellationToken);
        RaiseIf(changed);
    }

    /// <returns>Whether this call published state; the first load always does.</returns>
    private async Task<bool> LoadIfNeededAsync(CancellationToken cancellationToken)
    {
        if (_loaded)
        {
            return false;
        }

        var preferences = ParsePreferences(await repository.GetAsync(PreferencesKey, cancellationToken))
            ?? AppPreferences.Default;
        var modules = Deserialize(
            await repository.GetAsync(ModulesKey, cancellationToken),
            SettingsJsonContext.Default.ListStoredModule,
            ToModules);

        var customTags = Deserialize(
            await repository.GetAsync(CustomTagsKey, cancellationToken),
            SettingsJsonContext.Default.ListStoredCustomTag,
            ToCustomTags);

        Publish(new AppSettings(preferences, ModuleSettings.Normalize(modules ?? [])) { CustomTags = customTags ?? [] });
        _loaded = true;
        return true;
    }

    /// <summary>All labels a tag of the field must not repeat: custom tags (except <paramref name="exceptId"/>) and the catalog.</summary>
    private IEnumerable<TagLabel> ExistingLabels(
        ModuleId module, string fieldKey, IReadOnlyCollection<TagLabel> catalogLabels, string? exceptId) =>
        Current.CustomTagsFor(module, fieldKey)
            .Where(t => t.Id != exceptId)
            .Select(t => new TagLabel(t.Id, t.Label, t.Hidden))
            .Concat(catalogLabels.Select(l => l with { Hidden = Current.IsTagHidden(module, fieldKey, l.Id) }));

    private async Task StoreCustomTagsAsync(IReadOnlyList<CustomTag> tags, CancellationToken cancellationToken)
    {
        await repository.SetAsync(CustomTagsKey, SerializeCustomTags(tags), cancellationToken);
        Publish(Current with { CustomTags = tags });
    }

    private async Task<bool> StoreModulesAsync(IReadOnlyList<ModuleSettings> modules, CancellationToken cancellationToken)
    {
        var normalized = ModuleSettings.Normalize(modules);
        if (normalized.SequenceEqual(Current.Modules))
        {
            return false;
        }

        var stored = normalized
            .Select(m => new StoredModule(m.Module.ToKey(), m.Enabled, m.Order, (int)m.DetailLevel, ToStored(m.HiddenTags)))
            .ToList();
        await repository.SetAsync(
            ModulesKey,
            JsonSerializer.Serialize(stored, SettingsJsonContext.Default.ListStoredModule),
            cancellationToken);
        Publish(Current with { Modules = normalized });
        return true;
    }

    private Task WritePreferencesAsync(AppPreferences preferences, CancellationToken cancellationToken) =>
        repository.SetAsync(PreferencesKey, SerializePreferences(preferences), cancellationToken);

    private static StoredPreferences ToStored(AppPreferences preferences) =>
        new(preferences.Culture, preferences.Theme, preferences.Font, preferences.LargeText,
            preferences.OnboardingCompleted, preferences.DisclaimerAcceptedUtc,
            preferences.Wallpaper, preferences.HelpTipDismissed, preferences.PainMapView, preferences.HistoryRange,
            preferences.CompletedDaysShown?.ToList(), preferences.ReminderEnabled, preferences.ReminderTime,
            preferences.HapticsEnabled, preferences.WallpaperDim,
            preferences.HiddenAnalysisFeatures is { Count: > 0 } hidden ? [.. hidden] : null);

    private static AppPreferences ToPreferences(StoredPreferences stored) =>
        new(stored.Culture, stored.Theme, stored.Font, stored.LargeText, stored.OnboardingCompleted, stored.DisclaimerAcceptedUtc,
            stored.Wallpaper, stored.HelpTipDismissed, stored.PainMapView, stored.HistoryRange, stored.CompletedDaysShown,
            stored.ReminderEnabled, stored.ReminderTime, stored.HapticsEnabled,
            WallpaperDimming.Normalize(stored.WallpaperDim), AnalysisVisibility.Normalize(stored.HiddenAnalysisFeatures));

    private static StoredCustomTag ToStored(CustomTag tag) =>
        new(tag.Id, tag.Module.ToKey(), tag.FieldKey, tag.Label, tag.Description, tag.Hidden);

    private static Dictionary<string, List<string>>? ToStored(HiddenCatalogTags hidden) =>
        hidden.IsEmpty
            ? null
            : hidden.Items.GroupBy(i => i.FieldKey).ToDictionary(g => g.Key, g => g.Select(i => i.TagId).ToList());

    private static IReadOnlyList<CustomTag> ToCustomTags(List<StoredCustomTag> stored) =>
        stored
            .Where(s => s.Id is not null && s.FieldKey is not null && s.Label is not null && TagIds.IsCustom(s.Id))
            .Select(s => ModuleKeys.TryParse(s.Module, out var id) && s.Label.Trim().Length > 0
                ? new CustomTag(s.Id, id, s.FieldKey, s.Label, CustomTagRules.NormalizeDescription(s.Description), s.Hidden)
                : null)
            .OfType<CustomTag>()
            .DistinctBy(t => t.Id)
            .ToList();

    /// <summary>Keeps only ids that are catalog options of a TagSet field of the module; anything else is dropped.</summary>
    private static HiddenCatalogTags ToHidden(ModuleId module, Dictionary<string, List<string>>? stored)
    {
        if (stored is null)
        {
            return HiddenCatalogTags.None;
        }

        var definition = ModuleCatalog.Get(module);
        return HiddenCatalogTags.From(stored.SelectMany(field =>
            definition.FindTagField(field.Key) is { } tagField && field.Value is not null
                ? field.Value.Where(id => tagField.Options.Any(o => o.Id == id)).Select(id => (field.Key, id))
                : []));
    }

    private static IEnumerable<ModuleSettings> ToModules(List<StoredModule> stored) =>
        stored
            .Where(s => s.Module is not null && Enum.IsDefined((DetailLevel)s.DetailLevel))
            .Select(s => ModuleKeys.TryParse(s.Module, out var id)
                ? new ModuleSettings(id, s.Enabled, s.Order, (DetailLevel)s.DetailLevel) { HiddenTags = ToHidden(id, s.HiddenTags) }
                : null)
            .OfType<ModuleSettings>();

    private static TResult? Deserialize<TStored, TResult>(
        string? json,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<TStored> typeInfo,
        Func<TStored, TResult> convert)
        where TResult : class
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            var stored = JsonSerializer.Deserialize(json, typeInfo);
            return stored is null ? null : convert(stored);
        }
        catch (JsonException)
        {
            // Not worth failing the start for; the defaults apply and the next change overwrites the value.
            return null;
        }
    }

    private void Publish(AppSettings settings) => Volatile.Write(ref _current, settings);

    private void RaiseIf(bool changed)
    {
        if (changed)
        {
            Changed?.Invoke();
        }
    }

    private async Task<bool> WithGateAsync(Func<Task<bool>> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await action();
        }
        finally
        {
            _gate.Release();
        }
    }
}
