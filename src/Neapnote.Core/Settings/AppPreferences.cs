namespace Neapnote.Core.Settings;

/// <summary>Device-wide preferences. Everything here is stored encrypted like any other setting.</summary>
/// <param name="Culture">The chosen UI language, or <c>null</c> while the person has not chosen one.</param>
/// <param name="HelpTipDismissed">The one-time hint about long-press explanations was dismissed or used.</param>
/// <param name="PainMapView">The last view of the pain card: front, back or list.</param>
/// <param name="HistoryRange">The period of the history charts: 7, 30 or 90 days.</param>
/// <param name="CompletedDaysShown">Days whose "everything is recorded" note was already shown; it appears once per day.</param>
/// <param name="ReminderEnabled">Whether the daily reminder is on; off until the person turns it on.</param>
/// <param name="ReminderTime">The clock time of the reminder; <c>null</c> while none was chosen.</param>
/// <param name="HapticsEnabled">Whether inputs give a short haptic feedback; on unless the person turns it off. The system setting still applies on top.</param>
/// <param name="WallpaperDim">How much the own picture is toned down towards the background, in percent (<see cref="WallpaperDimming"/>).</param>
/// <param name="DisclaimerAcceptedUtc">When the disclaimer was last accepted; null while it is not accepted.</param>
/// <param name="HiddenAnalysisFeatures">
/// Keys of analysis features marked as not relevant (<see cref="Analysis.AnalysisFeature.Key"/>): hidden from hints and the
/// crash review, still analysed. Sorted and distinct (<see cref="Analysis.AnalysisVisibility.Normalize"/>); keys of features
/// that are gone (module off, tag deleted) stay until shown again.
/// </param>
public sealed record AppPreferences(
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
    IReadOnlyList<DateOnly>? CompletedDaysShown = null,
    bool ReminderEnabled = false,
    TimeOnly? ReminderTime = null,
    bool HapticsEnabled = true,
    int WallpaperDim = WallpaperDimming.Default,
    IReadOnlyList<string>? HiddenAnalysisFeatures = null)
{
    /// <summary>The theme the onboarding preselects and marks as recommended.</summary>
    public const ThemeChoice RecommendedTheme = ThemeChoice.Dark;

    public static AppPreferences Default { get; } = new(null, RecommendedTheme, FontChoice.Nunito, false, false, null);

    /// <summary>The time offered when the reminder is turned on for the first time.</summary>
    public static TimeOnly DefaultReminderTime { get; } = new(19, 0);

    public TimeOnly EffectiveReminderTime => ReminderTime ?? DefaultReminderTime;

    public bool DisclaimerAccepted => DisclaimerAcceptedUtc is not null;

    /// <summary>The hidden analysis features as a set; empty while none is hidden.</summary>
    public IReadOnlySet<string> HiddenFeatureSet => (HiddenAnalysisFeatures ?? []).ToHashSet(StringComparer.Ordinal);
}
