using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Settings;

public class AppSettingsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly FakeSettingsRepository _repository = new();
    private readonly FakeClock _clock = new(Now);

    private AppSettingsService CreateService() => new(_repository, _clock);

    [Fact]
    public async Task Empty_store_yields_defaults()
    {
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.True(service.IsLoaded);
        Assert.Equal(AppPreferences.Default, service.Current.Preferences);
        Assert.Equal(ModuleSettings.CreateDefaults(), service.Current.Modules);
        Assert.Equal(0, _repository.Writes);
    }

    [Fact]
    public void Dark_is_the_default_and_the_recommendation()
    {
        Assert.Equal(ThemeChoice.Dark, AppPreferences.Default.Theme);
        Assert.Equal(ThemeChoice.Dark, AppPreferences.RecommendedTheme);
    }

    [Fact]
    public async Task Loading_raises_changed_once()
    {
        var service = CreateService();
        var raised = 0;
        service.Changed += () => raised++;

        await service.EnsureLoadedAsync();
        await service.EnsureLoadedAsync();

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task Preferences_survive_a_new_service_instance()
    {
        var first = CreateService();
        await first.UpdatePreferencesAsync(p => p with { Culture = "de", Theme = ThemeChoice.Light, LargeText = true });

        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.Equal("de", second.Current.Preferences.Culture);
        Assert.Equal(ThemeChoice.Light, second.Current.Preferences.Theme);
        Assert.True(second.Current.Preferences.LargeText);
    }

    [Fact]
    public async Task Wallpaper_and_help_tip_default_to_none_and_not_dismissed()
    {
        var service = CreateService();
        await service.EnsureLoadedAsync();

        Assert.Equal(WallpaperChoice.None, service.Current.Preferences.Wallpaper);
        Assert.False(service.Current.Preferences.HelpTipDismissed);
    }

    [Fact]
    public async Task Wallpaper_and_help_tip_are_stored()
    {
        var first = CreateService();
        await first.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Mist, HelpTipDismissed = true });

        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.Equal(WallpaperChoice.Mist, second.Current.Preferences.Wallpaper);
        Assert.True(second.Current.Preferences.HelpTipDismissed);
    }

    [Fact]
    public async Task Haptics_are_on_by_default_and_for_preferences_stored_before_they_existed()
    {
        _repository.Values[AppSettingsService.PreferencesKey] =
            """{"culture":"de","theme":"Dark","font":"Nunito","largeText":false,"onboardingCompleted":true,"reminderEnabled":true}""";
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.True(AppPreferences.Default.HapticsEnabled);
        Assert.True(service.Current.Preferences.HapticsEnabled);
        Assert.True(service.Current.Preferences.ReminderEnabled);
    }

    [Fact]
    public async Task Turning_haptics_off_is_stored()
    {
        var first = CreateService();
        await first.UpdatePreferencesAsync(p => p with { HapticsEnabled = false });

        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.False(second.Current.Preferences.HapticsEnabled);
        Assert.Contains("\"hapticsEnabled\":false", _repository.Values[AppSettingsService.PreferencesKey]);
    }

    [Fact]
    public async Task Hidden_analysis_features_are_stored_and_read_back_clean()
    {
        var first = CreateService();
        await first.UpdatePreferencesAsync(p => p with { HiddenAnalysisFeatures = ["strain.overall", "hc.steps"] });
        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.Equal(["hc.steps", "strain.overall"], second.Current.Preferences.HiddenAnalysisFeatures);
        Assert.True(second.Current.Preferences.HiddenFeatureSet.SetEquals(["hc.steps", "strain.overall"]));

        _repository.Values[AppSettingsService.PreferencesKey] =
            """{"theme":"Dark","font":"Nunito","hiddenAnalysisFeatures":["sleep.quality",null,"","sleep.quality"]}""";
        var third = CreateService();
        await third.EnsureLoadedAsync();
        Assert.Equal(["sleep.quality"], third.Current.Preferences.HiddenAnalysisFeatures);
    }

    [Fact]
    public async Task Without_hidden_features_the_field_is_not_written()
    {
        var service = CreateService();
        await service.UpdatePreferencesAsync(p => p with { HiddenAnalysisFeatures = [] });

        Assert.DoesNotContain("hiddenAnalysisFeatures", _repository.Values[AppSettingsService.PreferencesKey]);
        Assert.Empty(service.Current.Preferences.HiddenFeatureSet);
    }

    [Fact]
    public async Task The_custom_wallpaper_and_its_dimming_are_stored_and_a_wild_dimming_is_normalized()
    {
        var first = CreateService();
        await first.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Custom, WallpaperDim = 80 });
        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.Equal(WallpaperChoice.Custom, second.Current.Preferences.Wallpaper);
        Assert.Equal(80, second.Current.Preferences.WallpaperDim);

        _repository.Values[AppSettingsService.PreferencesKey] =
            """{"theme":"Dark","font":"Nunito","wallpaper":"Custom","wallpaperDim":7}""";
        var third = CreateService();
        await third.EnsureLoadedAsync();
        Assert.Equal(WallpaperDimming.Min, third.Current.Preferences.WallpaperDim);
    }

    [Fact]
    public async Task Preferences_without_a_dimming_get_the_default()
    {
        _repository.Values[AppSettingsService.PreferencesKey] = """{"theme":"Dark","font":"Nunito"}""";
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.Equal(WallpaperDimming.Default, service.Current.Preferences.WallpaperDim);
    }

    [Fact]
    public async Task Preferences_stored_before_wallpapers_existed_still_load()
    {
        _repository.Values[AppSettingsService.PreferencesKey] =
            """{"culture":"de","theme":"Light","font":"Figtree","largeText":true,"onboardingCompleted":true}""";
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.Equal("de", service.Current.Preferences.Culture);
        Assert.Equal(ThemeChoice.Light, service.Current.Preferences.Theme);
        Assert.Equal(WallpaperChoice.None, service.Current.Preferences.Wallpaper);
        Assert.False(service.Current.Preferences.HelpTipDismissed);
        Assert.Equal(PainMapView.Front, service.Current.Preferences.PainMapView);
        Assert.Equal(HistoryRange.Days30, service.Current.Preferences.HistoryRange);
    }

    [Fact]
    public async Task The_history_range_is_stored()
    {
        var first = CreateService();
        await first.UpdatePreferencesAsync(p => p with { HistoryRange = HistoryRange.Days90, CompletedDaysShown = [new DateOnly(2026, 10, 3)] });

        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.Equal(HistoryRange.Days90, second.Current.Preferences.HistoryRange);
        Assert.Equal([new DateOnly(2026, 10, 3)], second.Current.Preferences.CompletedDaysShown!);
    }

    [Theory]
    [InlineData(HistoryRange.Days7, 7)]
    [InlineData(HistoryRange.Days30, 30)]
    [InlineData(HistoryRange.Days90, 90)]
    [InlineData((HistoryRange)42, 30)]
    public void A_history_range_counts_days_and_an_undefined_one_falls_back_to_the_default(HistoryRange range, int days)
    {
        Assert.Equal(days, range.Days());
    }

    [Fact]
    public async Task The_pain_map_view_is_stored()
    {
        var first = CreateService();
        await first.UpdatePreferencesAsync(p => p with { PainMapView = PainMapView.List });

        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.Equal(PainMapView.List, second.Current.Preferences.PainMapView);
    }

    [Fact]
    public async Task Font_defaults_to_nunito_and_is_stored()
    {
        var first = CreateService();
        await first.EnsureLoadedAsync();
        Assert.Equal(FontChoice.Nunito, first.Current.Preferences.Font);

        await first.UpdatePreferencesAsync(p => p with { Font = FontChoice.Atkinson });
        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.Equal(FontChoice.Atkinson, second.Current.Preferences.Font);
    }

    [Fact]
    public async Task Preferences_stored_before_the_font_existed_get_the_default_font()
    {
        _repository.Values[AppSettingsService.PreferencesKey] =
            """{"culture":"de","theme":"Light","largeText":true,"onboardingCompleted":true}""";
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.Equal("de", service.Current.Preferences.Culture);
        Assert.Equal(ThemeChoice.Light, service.Current.Preferences.Theme);
        Assert.Equal(FontChoice.Nunito, service.Current.Preferences.Font);
    }

    [Fact]
    public async Task Update_raises_changed_only_when_something_changed()
    {
        var service = CreateService();
        await service.EnsureLoadedAsync();
        var raised = 0;
        service.Changed += () => raised++;

        await service.UpdatePreferencesAsync(p => p);
        await service.UpdatePreferencesAsync(p => p with { LargeText = true });
        await service.UpdatePreferencesAsync(p => p with { LargeText = true });

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task Modules_survive_a_new_service_instance()
    {
        var first = CreateService();
        await first.EnsureLoadedAsync();
        var edited = first.Current.Modules
            .Select(m => m.Module == ModuleId.Pain ? m with { Enabled = true, DetailLevel = DetailLevel.Standard } : m)
            .ToList();
        await first.SaveModulesAsync(edited);

        var second = CreateService();
        await second.EnsureLoadedAsync();

        var pain = Assert.Single(second.Current.Modules, m => m.Module == ModuleId.Pain);
        Assert.True(pain.Enabled);
        Assert.Equal(DetailLevel.Standard, pain.DetailLevel);
    }

    [Fact]
    public async Task Modules_are_stored_by_key_not_by_enum_name()
    {
        var service = CreateService();
        await service.SaveModulesAsync(ModuleSettings.CreateDefaults().Select(m => m with { Enabled = true }).ToList());

        var json = _repository.Values[AppSettingsService.ModulesKey];

        Assert.Contains("\"module\":\"hydration\"", json);
        Assert.DoesNotContain("Hydration", json);
    }

    [Fact]
    public async Task Saving_unchanged_modules_does_not_write()
    {
        var service = CreateService();
        await service.EnsureLoadedAsync();

        await service.SaveModulesAsync(service.Current.Modules);

        Assert.Equal(0, _repository.Writes);
    }

    [Fact]
    public async Task Modules_missing_from_the_store_come_back_with_defaults()
    {
        _repository.Values[AppSettingsService.ModulesKey] =
            """[{"module":"sleep","enabled":true,"order":0,"detailLevel":1},{"module":"future","enabled":true,"order":1,"detailLevel":0}]""";
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.Equal(ModuleCatalog.All.Count, service.Current.Modules.Count);
        Assert.Equal(ModuleId.Sleep, service.Current.Modules[0].Module);
        Assert.Equal(DetailLevel.Standard, service.Current.Modules[0].DetailLevel);
        Assert.Equal(Enumerable.Range(0, ModuleCatalog.All.Count), service.Current.Modules.Select(m => m.Order));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"theme":"Neon"}""")]
    public async Task Unreadable_json_falls_back_to_defaults(string json)
    {
        _repository.Values[AppSettingsService.PreferencesKey] = json;
        _repository.Values[AppSettingsService.ModulesKey] = json;
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.Equal(AppPreferences.Default, service.Current.Preferences);
        Assert.Equal(ModuleSettings.CreateDefaults(), service.Current.Modules);
    }

    [Fact]
    public async Task Accepting_the_disclaimer_records_the_time_once()
    {
        var service = CreateService();
        await service.AcceptDisclaimerAsync();
        _clock.Advance(TimeSpan.FromDays(3));

        await service.AcceptDisclaimerAsync();

        Assert.Equal(Now, service.Current.Preferences.DisclaimerAcceptedUtc);
    }

    [Fact]
    public async Task Withdrawing_clears_the_consent_and_keeps_the_rest()
    {
        var service = CreateService();
        await service.AcceptDisclaimerAsync();
        await service.UpdatePreferencesAsync(p => p with { LargeText = true });

        await service.WithdrawDisclaimerAsync();
        await service.WithdrawDisclaimerAsync();

        Assert.False(service.Current.Preferences.DisclaimerAccepted);
        Assert.True(service.Current.Preferences.LargeText);
        var reloaded = CreateService();
        await reloaded.EnsureLoadedAsync();
        Assert.False(reloaded.Current.Preferences.DisclaimerAccepted);
    }

    [Fact]
    public async Task Accepting_again_after_a_withdrawal_records_a_new_time()
    {
        var service = CreateService();
        await service.AcceptDisclaimerAsync();
        await service.WithdrawDisclaimerAsync();
        _clock.Advance(TimeSpan.FromDays(3));

        await service.AcceptDisclaimerAsync();

        Assert.Equal(Now + TimeSpan.FromDays(3), service.Current.Preferences.DisclaimerAcceptedUtc);
    }

    [Fact]
    public async Task Onboarding_cannot_complete_without_the_disclaimer()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CompleteOnboardingAsync(ModuleSettings.CreateDefaults()));

        Assert.False(service.Current.Preferences.OnboardingCompleted);
        Assert.Equal(0, _repository.Writes);
    }

    [Fact]
    public async Task Completing_the_onboarding_stores_modules_and_the_flag()
    {
        var service = CreateService();
        await service.AcceptDisclaimerAsync();
        var chosen = ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module is ModuleId.Energy or ModuleId.Pain })
            .ToList();

        await service.CompleteOnboardingAsync(chosen);

        var reloaded = CreateService();
        await reloaded.EnsureLoadedAsync();
        Assert.True(reloaded.Current.Preferences.OnboardingCompleted);
        Assert.Equal(
            [ModuleId.Energy, ModuleId.Pain],
            reloaded.Current.EnabledModules.Select(m => m.Module));
    }

    [Fact]
    public async Task Repeating_the_onboarding_keeps_the_original_consent_and_other_preferences()
    {
        var service = CreateService();
        await service.AcceptDisclaimerAsync();
        await service.UpdatePreferencesAsync(p => p with { Culture = "de", Theme = ThemeChoice.System });
        await service.CompleteOnboardingAsync(service.Current.Modules);
        var before = service.Current.Preferences;
        _clock.Advance(TimeSpan.FromDays(30));

        await service.AcceptDisclaimerAsync();
        await service.CompleteOnboardingAsync(
            service.Current.Modules.Select(m => m.Module == ModuleId.Note ? m with { Enabled = true } : m).ToList());

        Assert.Equal(before, service.Current.Preferences);
        Assert.True(service.Current.Modules.Single(m => m.Module == ModuleId.Note).Enabled);
    }
}
