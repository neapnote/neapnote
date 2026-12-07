using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Settings;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Backup;

public class BackupRestoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset BackupConsent = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DeviceConsent = new(2026, 11, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly FakeSettingsRepository _repository = new();
    private readonly FakeClock _clock = new(Now);

    private static BackupData Data(params KeyValuePair<string, string>[] settings) =>
        new(Now, [], settings.ToDictionary(s => s.Key, s => s.Value), [], []);

    private static KeyValuePair<string, string> S(string key, string value) => new(key, value);

    private static string Json(AppPreferences p) => AppSettingsService.SerializePreferences(p);

    [Fact]
    public void Consent_stays_with_the_device_and_everything_else_comes_from_the_backup()
    {
        var fromBackup = AppPreferences.Default with
        {
            Culture = "de",
            Theme = ThemeChoice.Light,
            OnboardingCompleted = true,
            DisclaimerAcceptedUtc = BackupConsent,
            ReminderEnabled = true,
            ReminderTime = new TimeOnly(7, 30),
        };
        var device = AppPreferences.Default with { Culture = "en", DisclaimerAcceptedUtc = DeviceConsent };

        var prepared = BackupPreferences.ForRestore(
            Data(S("app.preferences", Json(fromBackup))), device);

        var restored = AppSettingsService.ParsePreferences(prepared.Settings["app.preferences"])!;
        Assert.Equal(DeviceConsent, restored.DisclaimerAcceptedUtc);
        Assert.Equal("de", restored.Culture);
        Assert.Equal(ThemeChoice.Light, restored.Theme);
        Assert.True(restored.OnboardingCompleted);
        Assert.True(restored.ReminderEnabled);
        Assert.Equal(new TimeOnly(7, 30), restored.ReminderTime);
    }

    [Fact]
    public void A_fresh_device_without_consent_does_not_receive_the_consent_of_the_file()
    {
        var fromBackup = AppPreferences.Default with { OnboardingCompleted = true, DisclaimerAcceptedUtc = BackupConsent };

        var prepared = BackupPreferences.ForRestore(Data(S("app.preferences", Json(fromBackup))), AppPreferences.Default);

        var restored = AppSettingsService.ParsePreferences(prepared.Settings["app.preferences"])!;
        Assert.Null(restored.DisclaimerAcceptedUtc);
        Assert.True(restored.OnboardingCompleted);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json {")]
    public void Missing_or_unreadable_preferences_give_the_defaults_with_the_device_consent(string? json)
    {
        var data = json is null ? Data() : Data(S("app.preferences", json));

        var prepared = BackupPreferences.ForRestore(data, AppPreferences.Default with { DisclaimerAcceptedUtc = DeviceConsent });

        var restored = AppSettingsService.ParsePreferences(prepared.Settings["app.preferences"])!;
        Assert.Equal(DeviceConsent, restored.DisclaimerAcceptedUtc);
        Assert.False(restored.OnboardingCompleted);
    }

    [Fact]
    public void Other_settings_pass_through_unchanged()
    {
        var prepared = BackupPreferences.ForRestore(Data(S("app.modules", "[1]")), AppPreferences.Default);

        Assert.Equal("[1]", prepared.Settings["app.modules"]);
    }

    [Fact]
    public async Task Settings_reload_picks_up_values_stored_behind_the_service()
    {
        var service = new AppSettingsService(_repository, _clock);
        await service.EnsureLoadedAsync();
        var raised = 0;
        service.Changed += () => raised++;
        _repository.Values["app.preferences"] = Json(AppPreferences.Default with { Culture = "de" });

        await service.ReloadAsync();

        Assert.Equal("de", service.Current.Preferences.Culture);
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task Restorer_replaces_then_reloads_settings_and_picture()
    {
        var service = new AppSettingsService(_repository, _clock);
        _repository.Values["app.preferences"] = Json(AppPreferences.Default with { DisclaimerAcceptedUtc = DeviceConsent });
        var wallpaper = new WallpaperImageStore(_repository);
        var wallpaperChanged = 0;
        wallpaper.Changed += () => wallpaperChanged++;
        var backup = new FakeBackup(_repository, Json(AppPreferences.Default with { Culture = "de", OnboardingCompleted = true }));
        var restorer = new BackupRestorer(backup, service, wallpaper);

        var result = await restorer.ReplaceAsync(Data(S("app.preferences", Json(AppPreferences.Default with { Culture = "de", OnboardingCompleted = true, DisclaimerAcceptedUtc = BackupConsent }))));

        Assert.Equal(0, result.EntriesWritten);
        Assert.Equal("de", service.Current.Preferences.Culture);
        Assert.True(service.Current.Preferences.OnboardingCompleted);
        Assert.Equal(DeviceConsent, service.Current.Preferences.DisclaimerAcceptedUtc);
        Assert.Equal(1, wallpaperChanged);
    }

    [Fact]
    public async Task Replace_takes_the_hidden_analysis_features_of_the_file()
    {
        var service = new AppSettingsService(_repository, _clock);
        _repository.Values["app.preferences"] = Json(AppPreferences.Default with { HiddenAnalysisFeatures = ["hc.steps"] });
        var restorer = new BackupRestorer(new FakeBackup(_repository, null), service, new WallpaperImageStore(_repository));

        await restorer.ReplaceAsync(Data(S("app.preferences",
            Json(AppPreferences.Default with { HiddenAnalysisFeatures = ["nutrition.tags:coffee", "strain.overall"] }))));

        Assert.Equal(["nutrition.tags:coffee", "strain.overall"], service.Current.Preferences.HiddenAnalysisFeatures);
    }

    [Fact]
    public async Task Replace_with_a_file_without_hidden_features_shows_everything_again()
    {
        var service = new AppSettingsService(_repository, _clock);
        _repository.Values["app.preferences"] = Json(AppPreferences.Default with { HiddenAnalysisFeatures = ["hc.steps"] });
        var restorer = new BackupRestorer(new FakeBackup(_repository, null), service, new WallpaperImageStore(_repository));

        await restorer.ReplaceAsync(Data(S("app.preferences", Json(AppPreferences.Default with { Culture = "de" }))));

        Assert.Empty(service.Current.Preferences.HiddenFeatureSet);
    }

    [Fact]
    public async Task Merge_keeps_the_hidden_analysis_features_of_the_device()
    {
        var service = new AppSettingsService(_repository, _clock);
        _repository.Values["app.preferences"] = Json(AppPreferences.Default with { HiddenAnalysisFeatures = ["hc.steps"] });
        var backup = new FakeBackup(_repository, null);
        var restorer = new BackupRestorer(backup, service, new WallpaperImageStore(_repository));

        await restorer.MergeAsync(Data(S("app.preferences",
            Json(AppPreferences.Default with { HiddenAnalysisFeatures = ["strain.overall"] }))));

        Assert.False(backup.Merged!.Settings.ContainsKey("app.preferences"));
        Assert.Equal(["hc.steps"], service.Current.Preferences.HiddenAnalysisFeatures);
    }

    [Fact]
    public async Task Failed_replace_reloads_nothing_and_keeps_the_settings()
    {
        var service = new AppSettingsService(_repository, _clock);
        await service.EnsureLoadedAsync();
        var raised = 0;
        service.Changed += () => raised++;
        var restorer = new BackupRestorer(new FakeBackup(_repository, null, fail: true), service, new WallpaperImageStore(_repository));

        await Assert.ThrowsAsync<InvalidOperationException>(() => restorer.ReplaceAsync(Data()));

        Assert.Equal(0, raised);
    }

    private sealed class FakeBackup(FakeSettingsRepository repository, string? storePreferences, bool fail = false) : IBackupService
    {
        public Task<BackupExportResult> ExportAsync(string passphrase, bool includeWallpaper, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<BackupData> OpenAsync(byte[] file, string passphrase, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RestoreResult> ReplaceAsync(BackupData data, CancellationToken cancellationToken = default)
        {
            if (fail)
            {
                throw new InvalidOperationException();
            }

            // Like the real service: stores what it was given.
            foreach (var (key, value) in data.Settings)
            {
                repository.Values[key] = value;
            }

            _ = storePreferences;
            return Task.FromResult(new RestoreResult(data.Entries.Count, data.Settings.Count));
        }

        public DeviceEntries Device { get; set; } = new([], [], HasWallpaperImage: false);

        public MergePlan? Merged { get; private set; }

        public Task<DeviceEntries> ReadDeviceEntriesAsync(IReadOnlyCollection<HealthSample> fileSamples,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Device);

        public Task<MergeResult> MergeAsync(MergePlan plan, CancellationToken cancellationToken = default)
        {
            if (fail)
            {
                throw new InvalidOperationException();
            }

            Merged = plan;
            foreach (var (key, value) in plan.Settings)
            {
                repository.Values[key] = value;
            }

            return Task.FromResult(new MergeResult(plan.Entries.Count, plan.Settings.Count));
        }
    }
}
