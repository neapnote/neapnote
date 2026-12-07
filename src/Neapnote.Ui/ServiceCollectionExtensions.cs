using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Neapnote.Core.Backup;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Health;
using Neapnote.Core.History;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Ui.Backup;
using Neapnote.Ui.Components;
using Neapnote.Ui.Crash;
using Neapnote.Ui.Health;
using Neapnote.Ui.Help;
using Neapnote.Ui.History;
using Neapnote.Ui.Localization;
using Neapnote.Ui.Reminders;
using Neapnote.Ui.Tour;

namespace Neapnote.Ui;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Ui services. The host adds <c>ISettingsRepository</c>, <c>IEntryRepository</c>, <c>IHealthSampleRepository</c>, <c>IHealthDayRepository</c> and <c>IBackupService</c> (and may replace <c>IClock</c>).
    /// </summary>
    public static IServiceCollection AddNeapnoteUi(this IServiceCollection services)
    {
        services.AddLocalization();
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<ISystemInsets, NoSystemInsets>();
        services.TryAddSingleton<ISystemBarsService, NoSystemBars>();
        services.TryAddSingleton<ITimePickerService, NoTimePicker>();
        services.TryAddSingleton<INotificationService, NoNotificationService>();
        services.TryAddSingleton<IHapticsService, NoHaptics>();
        services.TryAddSingleton<IScreenAwake, NoScreenAwake>();
        services.TryAddSingleton<IStartupCultureHint, NoStartupCultureHint>();
        services.TryAddSingleton<IImagePickerService, NoImagePicker>();
        services.TryAddSingleton<IFileShareService, NoFileShareService>();
        services.TryAddSingleton<IClipboardService, NoClipboardService>();
        services.TryAddSingleton<IExternalLinkService, NoExternalLinkService>();
        services.TryAddSingleton<IAppInfo, NoAppInfo>();
        services.TryAddSingleton<IReportExport, NoReportExport>();
        services.TryAddSingleton<Neapnote.Core.Backup.IRestoreCopies, Neapnote.Core.Backup.NoRestoreCopies>();
        services.TryAddSingleton<Neapnote.Core.Storage.IDatabaseCompaction, Neapnote.Core.Storage.NoDatabaseCompaction>();
        services.TryAddSingleton<IHealthDataSource, NoHealthDataSource>();
        services.TryAddSingleton<BackupRestorer>();
        services.TryAddSingleton<WallpaperImageStore>();
        services.TryAddSingleton<IAppSettingsService, AppSettingsService>();
        services.TryAddSingleton<ReminderCoordinator>();
        services.TryAddSingleton<CultureService>();
        services.TryAddSingleton<ModuleEntryService>();
        services.TryAddSingleton<YesterdayCopier>();
        services.TryAddSingleton<CrashService>();
        services.TryAddSingleton<EntryChanges>();
        services.TryAddSingleton<HealthValueChanges>();
        services.TryAddSingleton<TagFavorites>();
        services.TryAddSingleton<HistoryService>();
        services.TryAddSingleton<HealthHistoryService>();
        services.TryAddSingleton<Neapnote.Core.Analysis.AnalysisService>();
        services.TryAddSingleton<Neapnote.Core.Report.ReportService>();
        services.TryAddSingleton<HealthSettingsStore>();
        services.TryAddSingleton<HealthDayStore>();
        services.TryAddSingleton<HealthDayService>();
        services.TryAddSingleton<HealthSyncService>();
        services.TryAddSingleton<HealthSyncCoordinator>();
        services.TryAddSingleton<Neapnote.Ui.Layout.HostNavigation>();
        services.TryAddScoped<HistorySession>();
        services.TryAddScoped<Neapnote.Ui.Theme.ShellAppearance>();
        services.TryAddScoped<PendingSaves>();
        services.TryAddScoped<Links.LinkOpener>();
        services.TryAddScoped<RestoreCoordinator>();
        services.TryAddScoped<RestoreNotice>();
        services.TryAddTransient<HelpResolver>();
        services.TryAddScoped<HelpSheet>();
        services.TryAddScoped<TagPickerSession>();
        services.TryAddScoped<CrashState>();
        services.TryAddTransient<CrashText>();
        services.TryAddTransient<Neapnote.Ui.Report.ReportDocument>();
        services.TryAddScoped<TourState>();

        // Last registration wins: replaces the default localizer, which depends on the thread culture.
        services.AddTransient(typeof(IStringLocalizer<>), typeof(CultureScopedLocalizer<>));
        return services;
    }
}
