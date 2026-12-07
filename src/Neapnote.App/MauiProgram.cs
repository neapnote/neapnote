using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;
using Neapnote.Data;
using Neapnote.Data.Backup;
using Neapnote.Data.Keys;
using Neapnote.Data.Repositories;
using Microsoft.Maui.LifecycleEvents;
using Neapnote.Data.Logging;
using Neapnote.Ui;

namespace Neapnote.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        static Neapnote.Ui.Health.HealthSyncCoordinator? HealthSync() =>
            IPlatformApplication.Current?.Services.GetService<Neapnote.Ui.Health.HealthSyncCoordinator>();

        static void ResumeHealth() => _ = HealthSync()?.OnResumed();

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        // After a change of the time zone the cached zone would stay; days must follow the device.
        // Coming back may also mean coming back from the notification settings of the system.
        builder.ConfigureLifecycleEvents(events => events.AddAndroid(android => android
            // The pause in the background starts here; a short return (a system dialog) does not count as a pause.
            .OnStop(_ => HealthSync()?.OnPaused())
            .OnResume(_ =>
            {
                TimeZoneInfo.ClearCachedData();
                IPlatformApplication.Current?.Services.GetService<AndroidClipboardService>()?.OnResumed();
                IPlatformApplication.Current?.Services.GetService<AndroidNotificationService>()?.RaisePermissionMayHaveChanged();
                // Android keeps the app alive for days; coming back reads Health Connect if the last run is old and,
                // after a longer pause, may ask about a missing access again.
                ResumeHealth();
            })));

        // Logcat plus a rotating file outside any backup; the level depends on the build.
        builder.Logging.ClearProviders();
#if DEBUG
        builder.Logging.SetMinimumLevel(LogLevel.Debug);

        // The framework's debug lines (a lookup per string, a line per rendered component) came to about 525 per visit
        // of the history on the test device, each one to logcat and to the file; they added to the lag of the Debug build.
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
#else
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
#endif
        var clock = new SystemClock();

        // The process may run only for a receiver that reads a shared file now; only what waited a day goes.
        SharedFiles.CleanStaleShareFiles(clock.UtcNow);
        builder.Logging.AddProvider(new AndroidLogcatLoggerProvider());
        builder.Logging.AddProvider(new RotatingFileLoggerProvider(
            new RotatingLogFile(Path.Combine(Android.App.Application.Context.NoBackupFilesDir!.AbsolutePath, "logs")),
            () => clock.UtcNow));

        builder.Services.AddSingleton<AndroidSystemInsets>();
        builder.Services.AddSingleton<ISystemInsets>(sp => sp.GetRequiredService<AndroidSystemInsets>());
        builder.Services.AddSingleton<ISystemBarsService, AndroidSystemBars>();
        builder.Services.AddSingleton<ITimePickerService, AndroidTimePicker>();
        builder.Services.AddSingleton<IHapticsService, AndroidHaptics>();
        builder.Services.AddSingleton<IScreenAwake, AndroidScreenAwake>();
        builder.Services.AddSingleton<Neapnote.Core.Platform.IAppInfo, MauiAppInfo>();
        builder.Services.AddSingleton<IStartupCultureHint, AndroidStartupCultureHint>();
        builder.Services.AddSingleton<IImagePickerService, AndroidImagePicker>();
        builder.Services.AddSingleton<IFileShareService, AndroidFileShareService>();
        builder.Services.AddSingleton<IReportExport, AndroidReportExport>();
        builder.Services.AddSingleton<IExternalLinkService, AndroidExternalLinkService>();
        builder.Services.AddSingleton<AndroidClipboardService>();
        builder.Services.AddSingleton<IClipboardService>(sp => sp.GetRequiredService<AndroidClipboardService>());
        builder.Services.AddSingleton<IHealthDataSource, AndroidHealthDataSource>();

        builder.Services.AddSingleton<AndroidNotificationService>();
        builder.Services.AddSingleton<INotificationService>(sp => sp.GetRequiredService<AndroidNotificationService>());

        builder.Services.AddMauiBlazorWebView();
#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
#endif

        builder.Services.AddNeapnoteUi();

        // Same registrations as the DevHost, but with the Keystore instead of a key file, and no seed or fakes.
        var dataDirectory = FileSystem.AppDataDirectory;
        Directory.CreateDirectory(Path.Combine(dataDirectory, "data"));
        builder.Services.AddSingleton<IKeyWrapper, AndroidKeystoreWrapper>();
        builder.Services.AddSingleton(sp => new WrappedKeyStore(
            Path.Combine(dataDirectory, "keys", "datakey.v1.bin"),
            sp.GetRequiredService<IKeyWrapper>(),
            sp.GetRequiredService<ILogger<WrappedKeyStore>>()));
        builder.Services.AddSingleton<ISecureKeyStore>(sp => sp.GetRequiredService<WrappedKeyStore>());
        builder.Services.AddSingleton<IRenewableKeyStore>(sp => sp.GetRequiredService<WrappedKeyStore>());
        builder.Services.AddSingleton(new NeapnoteDatabaseOptions(Path.Combine(dataDirectory, "data", "neapnote.db")));
        builder.Services.AddSingleton<NeapnoteDatabase>();
        builder.Services.AddSingleton<IDatabaseOpener>(sp => sp.GetRequiredService<NeapnoteDatabase>());
        builder.Services.AddSingleton<IStorageRecovery, StorageRecovery>();
        builder.Services.AddSingleton<IEntryRepository, EntryRepository>();
        builder.Services.AddSingleton<IHealthSampleRepository, HealthSampleRepository>();
        builder.Services.AddSingleton<IHealthDayRepository, HealthDayRepository>();
        builder.Services.AddSingleton<ISettingsRepository, SettingsRepository>();
        builder.Services.AddSingleton<BackupFile>();
        builder.Services.AddSingleton<RestoreSafetyCopy>();
        builder.Services.AddSingleton<Neapnote.Core.Backup.IRestoreCopies>(sp => sp.GetRequiredService<RestoreSafetyCopy>());
        builder.Services.AddSingleton<Neapnote.Core.Storage.IDatabaseCompaction, DatabaseCompaction>();
        builder.Services.AddSingleton<IBackupService, BackupService>();
#if DEBUG
        builder.Services.AddSingleton<Neapnote.DevTools.Seed.SeedWriter>();
        builder.Services.AddSingleton<Neapnote.DevTools.Report.ReportFaultSwitch>();
#endif

        return builder.Build();
    }
}
