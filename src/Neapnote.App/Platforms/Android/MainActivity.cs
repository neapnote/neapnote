using Android.App;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.View;
using Microsoft.Extensions.DependencyInjection;

namespace Neapnote.App;

[Activity(
    // A fixed Java name: the activity alias for Health Connect (AndroidManifest.xml) targets it.
    Name = "app.neapnote.MainActivity",
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density
        | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.LayoutDirection
        | ConfigChanges.Locale)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        OpenRequestedPage(Intent, runningActivity: false);

        // Opened by the person: a file shared in an earlier visit has been read by now (or never will be). A screen that
        // is only recreated (a changed font size, a return from the recent apps) keeps it, the receiver may still read.
        if (savedInstanceState is null)
        {
            SharedFiles.CleanShareDirectory();
        }

        // Registered before the activity starts, as the activity result API requires.
        AndroidImagePicker.Register(this);
        AndroidFileShareService.Register(this);
        AndroidReportExport.Register(this);

        // The recent-apps overview must not show health data (Android 13+; before that the preview stays).
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            SetRecentsScreenshotEnabled(false);
        }

        if (Window is not { DecorView: { } decor } window)
        {
            return;
        }

        // Edge-to-edge: the content runs behind the bars; the Ui keeps clear of them with the insets measured here.
        WindowCompat.SetDecorFitsSystemWindows(window, false);
#pragma warning disable CA1422 // Needed below Android 15, where the bars are not transparent by default.
        window.SetStatusBarColor(Android.Graphics.Color.Transparent);
        window.SetNavigationBarColor(Android.Graphics.Color.Transparent);
#pragma warning restore CA1422
        AndroidSystemBars.Apply(this, isDark: true);

        var insets = IPlatformApplication.Current?.Services.GetService<AndroidSystemInsets>();
        if (insets is not null)
        {
            ViewCompat.SetOnApplyWindowInsetsListener(decor, new InsetsListener(this, insets));
        }
    }

    protected override void OnStop()
    {
        // A report share that is still being made stops: from the background no app choice would come.
        AndroidReportExport.OnAppStopped();
        base.OnStop();
    }

    protected override void OnNewIntent(Android.Content.Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenRequestedPage(intent, runningActivity: true);
    }

    /// <summary>
    /// Health Connect opens the app through the activity alias to show how it uses the data. Only the
    /// system can start it (START_VIEW_PERMISSION_USAGE); the intent carries nothing else that is read.
    /// </summary>
    private static void OpenRequestedPage(Android.Content.Intent? intent, bool runningActivity)
    {
        if (intent?.Action == "android.intent.action.VIEW_PERMISSION_USAGE")
        {
            HealthHostLog.PermissionUsageOpened(HealthHostLog.Create(), runningActivity);
            IPlatformApplication.Current?.Services.GetService<Neapnote.Ui.Layout.HostNavigation>()
                ?.Request("settings/health/privacy");
        }
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        HealthPermissionRequest.OnResult(requestCode);
    }
}
