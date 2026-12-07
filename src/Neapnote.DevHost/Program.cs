using Neapnote.Core.Backup;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Data;
using Neapnote.Data.Backup;
using Neapnote.Data.Keys;
using Neapnote.Data.Repositories;
using Neapnote.DevHost.Components;
using Neapnote.DevHost.Platform;
using Neapnote.DevTools.Seed;
using Neapnote.Ui;
using Neapnote.Ui.Localization;

var builder = WebApplication.CreateBuilder(args);

// Console only; the level depends on the build, not on configuration.
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
#if DEBUG
builder.Logging.SetMinimumLevel(LogLevel.Debug);
#else
builder.Logging.SetMinimumLevel(LogLevel.Warning);
#endif

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddSingleton<INotificationService, FakeNotificationService>();
builder.Services.AddSingleton<IHapticsService, FakeHaptics>();
builder.Services.AddSingleton<IScreenAwake, FakeScreenAwake>();
builder.Services.AddSingleton<IAppInfo, DevAppInfo>();
builder.Services.AddSingleton<IHealthDataSource, FakeHealthDataSource>();
builder.Services.AddScoped<IImagePickerService, BrowserImagePicker>();
builder.Services.AddScoped<IFileShareService, BrowserFileShareService>();
builder.Services.AddScoped<IClipboardService, BrowserClipboardService>();
builder.Services.AddScoped<IExternalLinkService, BrowserExternalLinkService>();
builder.Services.AddScoped<IReportExport, BrowserReportExport>();
builder.Services.AddNeapnoteUi();

// Dev data lives in App_Data (git-ignored); the key file next to it is deliberately unprotected.
// The browser tests (Neapnote.E2E.Tests) pass --DataDirectory=<temp folder> to start from an empty app.
var dataDirectory = builder.Configuration["DataDirectory"] is { Length: > 0 } configured
    ? configured
    : Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dataDirectory);
builder.Services.AddSingleton(new FileSecureKeyStore(Path.Combine(dataDirectory, "keys")));
builder.Services.AddSingleton<ISecureKeyStore>(sp => sp.GetRequiredService<FileSecureKeyStore>());
builder.Services.AddSingleton<IRenewableKeyStore>(sp => sp.GetRequiredService<FileSecureKeyStore>());
builder.Services.AddSingleton(new NeapnoteDatabaseOptions(Path.Combine(dataDirectory, "neapnote.db")));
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
builder.Services.AddSingleton<SeedWriter>();

var app = builder.Build();

// The database is opened by the StartupGate (Ui), which also shows key and schema problems as a notice.

app.UseAntiforgery();

app.MapStaticAssets();

// The report document on its own, for laying out the sheets and for the browser tests: the same static HTML
// the preview, printing and the PDF for sharing use. DevHost only, never in the app.
if (app.Environment.IsDevelopment())
{
    app.MapGet("/report-document", async (int? days, bool? hints, bool? notes, string? without, Neapnote.Core.Report.ReportService reports,
        Neapnote.Ui.Report.ReportDocument document, IAppSettingsService settings, IDatabaseOpener database,
        CancellationToken cancellationToken) =>
    {
        // Opened by the StartupGate in the app; here possibly before any page was shown (opening twice is a no-op).
        await database.OpenAsync(cancellationToken);
        await settings.EnsureLoadedAsync(cancellationToken);
        // "without=Energy,Pain" leaves modules out, as unticking them on the page would.
        var left = (without ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var modules = settings.Current.Modules.Where(m => m.Enabled && !left.Contains(m.Module.ToString(), StringComparer.OrdinalIgnoreCase))
            .Select(m => m.Module).ToHashSet();
        var request = new Neapnote.Core.Report.ReportRequest(days ?? Neapnote.Core.Report.ReportRequest.DefaultDays, modules,
            hints ?? true, notes ?? false);
        var data = await reports.LoadAsync(request, cancellationToken);
        return Results.Content(await document.RenderAsync(data, cancellationToken), "text/html; charset=utf-8");
    });
}
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(Neapnote.Ui.Pages.Home).Assembly, typeof(Neapnote.DevTools.Seed.SeedWriter).Assembly);

await app.RunAsync();
