using System.Diagnostics;
using Android.Views;
using Android.Webkit;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Platform;
using Neapnote.Ui.Report;
using Color = Android.Graphics.Color;
using WebView = Android.Webkit.WebView;

namespace Neapnote.App;

/// <summary>
/// A WebView without a window for the report document: the static HTML comes in through
/// <c>LoadDataWithBaseURL</c>, never through a file. Hardened like the main WebView and more: no file or content
/// access, no JavaScript interface, no Safe Browsing, every navigation dropped, no network. It serves exactly the five
/// files of the report document from the APK under its own base URL and blocks every other request. JavaScript is on
/// only for the page script (the document holds no other). Created, used and destroyed on the main thread.
/// </summary>
internal sealed class ReportWebView
{
    /// <summary>The report's own origin; <c>.invalid</c> never resolves (RFC 2606), and the network is blocked anyway.</summary>
    private const string BaseUrl = "https://report.neapnote.invalid/";
    private const string BaseHost = "report.neapnote.invalid";
    private const string PagedScript = "document.documentElement.hasAttribute('data-paged')";
#if DEBUG
    private const string StateScript =
        "'ready=' + document.readyState + ' fonts=' + (document.fonts ? document.fonts.status : 'none')"
        + " + ' sheets=' + document.querySelectorAll('.report-sheet').length"
        + " + ' styles=' + document.styleSheets.length + ' scripts=' + document.scripts.length"
        + " + ' body=' + (document.body ? document.body.children.length : -1)";
#endif
    private const double CssPxPerMm = 96 / 25.4;
    private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan MinimumWait = TimeSpan.FromMilliseconds(1);
#if DEBUG
    private static readonly TimeSpan StateWait = TimeSpan.FromSeconds(1);
#endif

    /// <summary>The fixed list: the paths the document asks for, and where MAUI packs them in the APK.</summary>
    private static readonly Dictionary<string, (ReportAsset File, string MimeType)> Files = new(StringComparer.Ordinal)
    {
        ["/" + ReportDocument.AppStylesheet] = (ReportAsset.AppStylesheet, "text/css"),
        ["/" + ReportDocument.ReportStylesheet] = (ReportAsset.ReportStylesheet, "text/css"),
        ["/" + ReportDocument.PageScript] = (ReportAsset.PageScript, "text/javascript"),
        ["/_content/Neapnote.Ui/fonts/atkinson-report-regular.woff2"] = (ReportAsset.FontRegular, "font/woff2"),
        ["/_content/Neapnote.Ui/fonts/atkinson-report-bold.woff2"] = (ReportAsset.FontBold, "font/woff2"),
    };

    private readonly Client _client;
    private readonly ILogger _logger;
    private readonly Stopwatch _lifetime = Stopwatch.StartNew();
    private bool _destroyed;

    public ReportWebView(Android.Content.Context context, ILogger logger)
    {
        _logger = logger;
        ReportHostLog.Created(logger);
        View = new WebView(context);
        View.SetBackgroundColor(Color.White);
        var settings = View.Settings;
        settings.JavaScriptEnabled = true; // only for reportpages.js, the one script of the document
        settings.AllowFileAccess = false;
        settings.AllowContentAccess = false;
        settings.BlockNetworkLoads = true;
        settings.SafeBrowsingEnabled = false;
        settings.SetSupportMultipleWindows(false);
        settings.SetGeolocationEnabled(false);
        settings.SetSupportZoom(false);
        settings.JavaScriptCanOpenWindowsAutomatically = false;
        settings.DomStorageEnabled = false;
        settings.DatabaseEnabled = false;
        settings.CacheMode = CacheModes.NoCache;
        // The sheets are measured in CSS px: the person's font size and the overview mode must not change them.
        settings.TextZoom = 100;
        settings.UseWideViewPort = false;
        settings.LoadWithOverviewMode = false;
        settings.OffscreenPreRaster = true;
        _client = new Client(context.Assets!, logger);
        View.SetWebViewClient(_client);

        // Exactly one A4 sheet wide, like the paginator expects; not attached to any window (probe: enough).
        var density = context.Resources!.DisplayMetrics!.Density;
        var width = (int)Math.Ceiling(210 * CssPxPerMm * density);
        var height = (int)Math.Ceiling(297 * CssPxPerMm * density);
        View.Measure(Android.Views.View.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly),
            Android.Views.View.MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly));
        View.Layout(0, 0, width, height);
    }

    public WebView View { get; }

    /// <summary>
    /// Loads the document and waits until its page script has filled the sheets.
    /// </summary>
    /// <exception cref="ReportExportException"><see cref="ReportExportFailure.Document"/>: not paged by <paramref name="deadline"/>.</exception>
    public async Task LoadAsync(string html, TimeSpan deadline, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        View.LoadDataWithBaseURL(BaseUrl, html, "text/html", "utf-8", null);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_destroyed)
            {
                throw new ObjectDisposedException(nameof(ReportWebView));
            }

            string? paged;
            try
            {
                paged = await EvaluateAsync(PagedScript, Remaining(deadline, clock), cancellationToken);
            }
            catch (TimeoutException)
            {
                // A renderer that no longer answers counts as a document that did not get ready.
                throw new ReportExportException(ReportExportFailure.Document, nameof(TimeoutException));
            }

            if (paged == "true")
            {
                ReportHostLog.Paged(_logger, clock.ElapsedMilliseconds);
                return;
            }

            if (clock.Elapsed >= deadline)
            {
#if DEBUG
                // Only fixed words and counts: readyState, the fonts' status, how many sheets, scripts and style sheets.
                ReportHostLog.NotReady(_logger, await StateAsync());
#endif
                throw new ReportExportException(ReportExportFailure.Document, nameof(TimeoutException));
            }

            await Task.Delay(PollEvery, cancellationToken);
        }
    }

    /// <summary>Every way ends here (success, failure, time-out, the page left): on the main thread, once.</summary>
    public void Destroy()
    {
        if (_destroyed)
        {
            return;
        }

        _destroyed = true;
        ReportHostLog.Destroyed(_logger, _lifetime.ElapsedMilliseconds);
#if DEBUG
        if (_client.BlockedCount > 0)
        {
            ReportHostLog.Blocked(_logger, _client.BlockedCount);
        }
#endif
        View.StopLoading();
        View.Destroy();
    }

#if DEBUG
    private async Task<string> StateAsync()
    {
        try
        {
            return await EvaluateAsync(StateScript, StateWait, CancellationToken.None) ?? "null";
        }
        catch (TimeoutException)
        {
            return "null";
        }
    }
#endif

    /// <summary>What is left of <paramref name="deadline"/>, at least 1 ms: a negative wait throws, a zero wait gives up at once.</summary>
    private static TimeSpan Remaining(TimeSpan deadline, Stopwatch clock)
    {
        var left = deadline - clock.Elapsed;
        return left > MinimumWait ? left : MinimumWait;
    }

    /// <summary>
    /// Runs <paramref name="script"/> and waits for its answer at most <paramref name="wait"/>; a renderer that hangs
    /// would otherwise keep the caller waiting forever. A late answer only completes the abandoned task. Continues on
    /// the calling (main) thread, which the web view needs.
    /// </summary>
    /// <exception cref="TimeoutException">No answer within <paramref name="wait"/>.</exception>
    private Task<string?> EvaluateAsync(string script, TimeSpan wait, CancellationToken cancellationToken)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        View.EvaluateJavascript(script, new StringCallback(done));
        return done.Task.WaitAsync(wait, cancellationToken);
    }

    internal sealed class StringCallback(TaskCompletionSource<string?> done) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => done.TrySetResult(value?.ToString());
    }

    private sealed class Client(Android.Content.Res.AssetManager assets, ILogger logger) : WebViewClient
    {
        private int _blocked;

        public int BlockedCount => Volatile.Read(ref _blocked);

        /// <summary>No link, no redirect, no script navigation: the document stays where it is.</summary>
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request) => true;

        /// <summary>Called off the main thread: serves the five files, answers everything else with an empty 403.</summary>
        public override WebResourceResponse? ShouldInterceptRequest(WebView? view, IWebResourceRequest? request)
        {
            var url = request?.Url;
            if (request is { IsForMainFrame: true } && url?.Scheme == "data")
            {
                // The document itself: LoadDataWithBaseURL hands it to the main frame as a data: URL. Answering it
                // would replace the report with an error page (seen on the test device). Every other main-frame
                // load is a navigation and never gets here (ShouldOverrideUrlLoading).
                return null;
            }

            if (url is not null && url.Scheme == "https" && url.Host == BaseHost && url.Path is { } path
                && Files.TryGetValue(path, out var file))
            {
                try
                {
                    // MAUI packs the static web assets under wwwroot/ in the APK assets.
                    var stream = assets.Open("wwwroot" + path);
#if DEBUG
                    ReportHostLog.Served(logger, file.File);
#endif
                    return new WebResourceResponse(file.MimeType, file.MimeType.StartsWith("text/", StringComparison.Ordinal) ? "utf-8" : null, stream);
                }
                catch (Exception ex) when (ex is Java.IO.IOException or IOException)
                {
                    ReportHostLog.FileMissing(logger, file.File);
                    return Empty(404);
                }
            }

            Interlocked.Increment(ref _blocked);
#if DEBUG
            var kind = url is null || url.Scheme != "https" ? BlockedKind.OtherScheme
                : url.Host != BaseHost ? BlockedKind.OtherHost
                : BlockedKind.UnknownPath;
            var extension = System.IO.Path.GetExtension(url?.Path ?? "");
            extension = extension is ".css" or ".js" or ".woff2" or ".woff" or ".ttf" or ".ico" or ".png" or ".svg" or ".html" or ""
                ? extension
                : "other";
            ReportHostLog.BlockedOne(logger, kind, extension.Length == 0 ? "none" : extension, request?.IsForMainFrame == true);
#endif
            return Empty(403);
        }

        private static WebResourceResponse Empty(int status) =>
            new("text/plain", "utf-8", status, status == 404 ? "Not Found" : "Forbidden", null, new MemoryStream([]));
    }
}
