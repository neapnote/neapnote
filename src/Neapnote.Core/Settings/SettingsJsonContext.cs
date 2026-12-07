using System.Text.Json.Serialization;

namespace Neapnote.Core.Settings;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(StoredPreferences))]
[JsonSerializable(typeof(List<StoredModule>))]
[JsonSerializable(typeof(List<StoredCustomTag>))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

/// <summary>Persisted shape of <see cref="AppPreferences"/>. Unknown properties are ignored when reading.</summary>
internal sealed record StoredPreferences(
    string? Culture,
    ThemeChoice Theme,
    FontChoice Font,
    bool LargeText,
    bool OnboardingCompleted,
    DateTimeOffset? DisclaimerAcceptedUtc,
    WallpaperChoice Wallpaper = WallpaperChoice.None,
    bool HelpTipDismissed = false,
    PainMapView PainMapView = PainMapView.Front,
    HistoryRange HistoryRange = HistoryRange.Days30,
    List<DateOnly>? CompletedDaysShown = null,
    bool ReminderEnabled = false,
    TimeOnly? ReminderTime = null,
    bool HapticsEnabled = true,
    int WallpaperDim = WallpaperDimming.Default,
    List<string>? HiddenAnalysisFeatures = null);

/// <summary>Persisted shape of a module setting. The module is stored by its stable key, never the enum name.</summary>
internal sealed record StoredModule(
    string Module, bool Enabled, int Order, int DetailLevel, Dictionary<string, List<string>>? HiddenTags = null);

/// <summary>Persisted shape of a custom tag; the module is stored by its stable key.</summary>
internal sealed record StoredCustomTag(
    string Id, string Module, string FieldKey, string Label, string? Description = null, bool Hidden = false);
