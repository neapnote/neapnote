using System.Text.Json;
using Android.Webkit;
using AndroidX.Activity;
using AndroidX.Lifecycle;
using Microsoft.AspNetCore.Components.WebView;
using Neapnote.Core.Platform;
using AWebView = Android.Webkit.WebView;
using Platform = Microsoft.Maui.ApplicationModel.Platform;

namespace Neapnote.App;

/// <summary>
/// Hardens the WebView (no files, no external URLs, no remote debugging outside Debug) and routes the back button
/// through <see cref="BackNavigation"/>.
/// </summary>
internal static class WebViewHost
{
    private const string StateScript =
        "(function(){var s=history.state;return {sheet:!!document.querySelector('dialog[open]'),path:location.pathname,"
        + "index:(s&&typeof s._index==='number')?s._index:0,busy:!!document.querySelector('[data-busy]')};})()";

    // Same path as Escape: the cancel event first (the components close through it), then close().
    private const string CloseSheetScript =
        "(function(){var d=document.querySelectorAll('dialog[open]');var t=d[d.length-1];"
        + "if(t&&t.dispatchEvent(new Event('cancel',{cancelable:true}))){t.close();}})()";

    private const string BackScript = "history.back()";

    private const string HomeScript =
        "(window.Blazor&&Blazor.navigateTo)?Blazor.navigateTo('/'):location.assign('/')";

    public static void Initialize(AWebView webView)
    {
        var settings = webView.Settings;
        settings.AllowFileAccess = false;
        settings.AllowContentAccess = false;
        settings.SetSupportMultipleWindows(false);
        settings.SetGeolocationEnabled(false);
        settings.SetSupportZoom(false);
        webView.OverScrollMode = Android.Views.OverScrollMode.Never;

        if (Platform.CurrentActivity is ComponentActivity activity && activity is ILifecycleOwner owner)
        {
            // Registered after the BlazorWebView's own callback, so it takes precedence (the last one added wins).
            activity.OnBackPressedDispatcher.AddCallback(owner, new BackCallback(() => OnBack(webView, activity)));
        }
    }

    /// <summary>Only the app's own origin loads; everything else is dropped instead of leaving for a browser.</summary>
    public static void OnUrlLoading(UrlLoadingEventArgs e)
    {
        // The origin is https://0.0.0.0 or https://0.0.0.1 (the MAUI default depends on a runtime switch).
        if (e.Url.Host is not ("0.0.0.0" or "0.0.0.1"))
        {
            e.UrlLoadingStrategy = UrlLoadingStrategy.CancelLoad;
        }
    }

    private static void OnBack(AWebView webView, Android.App.Activity activity) =>
        webView.EvaluateJavascript(StateScript, new Callback(json =>
        {
            var action = Decide(json);
            switch (action)
            {
                case BackAction.CloseSheet:
                    webView.EvaluateJavascript(CloseSheetScript, null);
                    break;
                case BackAction.GoBack:
                    webView.EvaluateJavascript(BackScript, null);
                    break;
                case BackAction.GoHome:
                    webView.EvaluateJavascript(HomeScript, null);
                    break;
                case BackAction.Stay:
                    break;
                default:
                    activity.MoveTaskToBack(true);
                    break;
            }
        }));

    private static BackAction Decide(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(json ?? "null");
            var root = document.RootElement;
            return BackNavigation.Decide(
                root.GetProperty("sheet").GetBoolean(),
                root.GetProperty("path").GetString(),
                root.GetProperty("index").GetInt32(),
                root.TryGetProperty("busy", out var busy) && busy.GetBoolean());
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // The page state is unreadable (not loaded yet): the safe choice is to leave the app as before.
            return BackAction.LeaveApp;
        }
    }

    private sealed class BackCallback(Action onBack) : OnBackPressedCallback(true)
    {
        public override void HandleOnBackPressed() => onBack();
    }

    private sealed class Callback(Action<string?> onValue) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => onValue(value?.ToString());
    }
}
