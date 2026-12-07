using System.Diagnostics;
using Android.Content;
using Android.OS;
using Android.Print;
using Android.Runtime;
using AndroidX.Activity;
using AndroidX.Activity.Result;
using AndroidX.Activity.Result.Contract;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Platform;
using Neapnote.Core.Report;
using OperationCanceledException = System.OperationCanceledException;
using PendingResult = Neapnote.App.SharedFiles.PendingResult;
#if DEBUG
using Neapnote.DevTools.Report;
#endif

namespace Neapnote.App;

/// <summary>
/// The report export on Android. Everything starts from the static report HTML in
/// memory, loaded into a <see cref="ReportWebView"/> without a window; it never lies in a file of the app.
/// <list type="bullet">
/// <item>Print: the system print dialog (<c>PrintManager</c>) over the WebView's print adapter. Done once the dialog is
/// open; how the job ended comes later, for the log.</item>
/// <item>Save CSV: the system save dialog, the bytes straight into the chosen document.</item>
/// <item>Share PDF: the same print adapter written straight into <c>cacheDir/share/</c> by
/// <c>android.print.NeapnotePdfWriter</c> (not an SDK way), then the share dialog. Every failure, also
/// <c>IllegalAccessError</c>, <c>NoSuchMethodError</c> or a time-out, ends as <see cref="ReportExportException"/>;
/// a half-written file is deleted.</item>
/// <item>Share CSV: the bytes into <c>cacheDir/share/</c>, then the share dialog.</item>
/// </list>
/// The share folder is emptied at start and before every share (<see cref="SharedFiles"/>).
/// </summary>
internal sealed class AndroidReportExport(ILogger<AndroidReportExport> logger) : IReportExport
{
    /// <summary>The page script needs about 0.2 s on the test device (probe); far beyond that, something is wrong.</summary>
    private static readonly TimeSpan PagedDeadline = TimeSpan.FromSeconds(20);

    /// <summary>The whole PDF for sharing, paging and writing (probe: about 0.5 s for 180 days).</summary>
    private static readonly TimeSpan TotalDeadline = TimeSpan.FromSeconds(30);

    /// <summary>Debug fault "slow PDF": time to leave the app or the page while the file is open.</summary>
    private static readonly TimeSpan SlowDelay = TimeSpan.FromSeconds(10);
    private const string DebugFault = "DebugFault";

    /// <summary>
    /// When the dialog closes the job is still "created"; a cancel shows a moment later (seen on the test device). The
    /// outcome is read again after this pause, for the log only.
    /// </summary>
    private static readonly TimeSpan OutcomeDelay = TimeSpan.FromSeconds(1);

    private const string WriterClass = "android/print/NeapnotePdfWriter";
    private const string WriterSignature =
        "(Landroid/print/PrintDocumentAdapter;Landroid/print/PrintAttributes;Landroid/os/ParcelFileDescriptor;"
        + "Landroid/os/CancellationSignal;Landroid/webkit/ValueCallback;)V";

    /// <summary>The share that is being made right now; cancelled when the app goes to the background.</summary>
    private static CancellationTokenSource? _running;

    private static readonly PendingResult CreateCsv = new(result => result as Android.Net.Uri);
    private static ActivityResultLauncher? _csvLauncher;

    public bool CanPrint => true;

    public bool CanSaveCsv => true;

    public bool CanSharePdf => true;

    public bool CanShareCsv => true;

    /// <summary>Must run in <c>OnCreate</c> of the activity, before it is started.</summary>
    public static void Register(ComponentActivity activity) =>
        _csvLauncher = activity.RegisterForActivityResult(new ActivityResultContracts.CreateDocument(ShareGuard.CsvContentType), CreateCsv);

    /// <summary>
    /// The activity stopped (Home, another app): a share that is still being made stops, its file goes, and nothing
    /// is handed over. From the background Android mostly does not show the app choice (Android 10+), and a file
    /// nobody received would stay until the next start. Called on the main thread from <c>MainActivity.OnStop</c>.
    /// </summary>
    public static void OnAppStopped() => Volatile.Read(ref _running)?.Cancel();

    private static CancellationTokenSource BeginShare()
    {
        var stopped = new CancellationTokenSource();
        Interlocked.Exchange(ref _running, stopped);
        return stopped;
    }

    private static void EndShare(CancellationTokenSource stopped)
    {
        Interlocked.CompareExchange(ref _running, null, stopped);
        stopped.Dispose();
    }

    private static void ThrowIfStopped(CancellationTokenSource stopped)
    {
        if (stopped.IsCancellationRequested)
        {
            throw new ReportExportException(ReportExportFailure.Background, "Stopped");
        }
    }

    public Task<ReportPrintJob> PrintAsync(string jobName, string html, CancellationToken cancellationToken = default) =>
        MainThread.InvokeOnMainThreadAsync(() => PrintOnMainAsync(jobName, html, cancellationToken));

    public async Task<bool> SaveCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        if (!ReportFiles.IsCsv(fileName))
        {
            throw new ArgumentException("Only the report's CSV may be saved here.", nameof(fileName));
        }

        ThrowFault(TakeFault());
        var uri = await SharedFiles.LaunchAsync(CreateCsv, () => _csvLauncher, new Java.Lang.String(fileName));
        if (uri is null)
        {
            return false;
        }

        await Task.Run(() => SharedFiles.WriteDocument(uri, content, "CSV"), cancellationToken);
        return true;
    }

    public Task SharePdfAsync(string fileName, string html, CancellationToken cancellationToken = default)
    {
        if (!ShareGuard.IsReportShareAllowed(fileName, ShareGuard.PdfContentType))
        {
            throw new ArgumentException("Only the report's PDF may be shared here.", nameof(fileName));
        }

        return MainThread.InvokeOnMainThreadAsync(() => SharePdfOnMainAsync(fileName, html, cancellationToken));
    }

    public async Task ShareCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        if (!ShareGuard.IsReportShareAllowed(fileName, ShareGuard.CsvContentType))
        {
            throw new ArgumentException("Only the report's CSV may be shared here.", nameof(fileName));
        }

        var fault = TakeFault();
        if (fault is Fault.Pdf or Fault.Document)
        {
            ThrowFault(fault);
        }

        var stopped = BeginShare();
        Java.IO.File? file = null;
        try
        {
            var uri = await Task.Run(() =>
            {
                file = SharedFiles.NewShareFile(fileName);
                File.WriteAllBytes(file.AbsolutePath, content);
                return SharedFiles.UriFor(file);
            }, cancellationToken);
            ThrowFault(fault == Fault.Share ? fault : Fault.None);
            ThrowIfStopped(stopped);
            await SharedFiles.StartShareAsync(uri, fileName, ShareGuard.CsvContentType);
        }
        catch (ReportExportException)
        {
            Delete(file);
            throw;
        }
        catch (OperationCanceledException)
        {
            Delete(file);
            throw;
        }
        catch (Exception ex)
        {
            Delete(file);
            throw new ReportExportException(ReportExportFailure.Share, ErrorType(ex));
        }
        finally
        {
            EndShare(stopped);
        }
    }

    private async Task<ReportPrintJob> PrintOnMainAsync(string jobName, string html, CancellationToken cancellationToken)
    {
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("No activity for the print dialog.");
        var fault = TakeFault();
        var web = new ReportWebView(activity, logger);
        var handedOver = false;
        try
        {
            ThrowFault(fault == Fault.Document ? fault : Fault.None);
            await web.LoadAsync(html, PagedDeadline, cancellationToken);
            ThrowFault(fault is Fault.Pdf or Fault.Share ? Fault.Pdf : Fault.None);
            if (fault == Fault.Slow)
            {
                await Task.Delay(SlowDelay, cancellationToken);
            }

            var finished = new TaskCompletionSource<ReportPrintOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
            var manager = (PrintManager)activity.GetSystemService(Context.PrintService)!;
            PrintJob? job = null;
            // The WebView lives as long as the dialog needs its adapter and goes when the job leaves the dialog.
            var adapter = new FinishingAdapter(web.View.CreatePrintDocumentAdapter(jobName), () =>
            {
                // The WebView goes at once; the page has been free since the dialog opened. Only the log waits.
                web.Destroy();
                _ = ReadOutcomeLaterAsync(job, finished);
            });
            using var attributes = Attributes(withResolution: false);
            job = manager.Print(jobName, adapter, attributes);
            handedOver = true;
            return new ReportPrintJob(finished.Task);
        }
        catch (Exception ex) when (ex is not (ReportExportException or OperationCanceledException))
        {
            throw new ReportExportException(ReportExportFailure.Pdf, ErrorType(ex));
        }
        finally
        {
            if (!handedOver)
            {
                web.Destroy();
            }
        }
    }

    private async Task SharePdfOnMainAsync(string fileName, string html, CancellationToken cancellationToken)
    {
        var stopped = BeginShare();
        try
        {
            await SharePdfOnMainAsync(fileName, html, stopped, cancellationToken);
        }
        finally
        {
            EndShare(stopped);
        }
    }

    private async Task SharePdfOnMainAsync(string fileName, string html, CancellationTokenSource stopped,
        CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopped.Token);
        deadline.CancelAfter(TotalDeadline);
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("No activity for the share dialog.");
        var fault = TakeFault();
        Java.IO.File? file = null;
        ReportWebView? web = null;
        var written = false;
        try
        {
            web = new ReportWebView(activity, logger);
            try
            {
                ThrowFault(fault == Fault.Document ? fault : Fault.None);
                await web.LoadAsync(html, PagedDeadline, deadline.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && !stopped.IsCancellationRequested)
            {
                throw new ReportExportException(ReportExportFailure.Document, nameof(TimeoutException));
            }

            file = SharedFiles.NewShareFile(fileName);
            await WriteAsync(web.View, file, fault == Fault.Slow ? SlowDelay : TimeSpan.Zero, deadline.Token);
            // After the file exists: the fallback must delete it.
            ThrowFault(fault == Fault.Pdf ? fault : Fault.None);
            var bytes = file.Length();
            if (bytes == 0)
            {
                throw new ReportExportException(ReportExportFailure.Pdf, "EmptyFile");
            }

            written = true;
            ReportHostLog.PdfWritten(logger, bytes, clock.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (stopped.IsCancellationRequested)
        {
            throw new ReportExportException(ReportExportFailure.Background, "Stopped");
        }
        catch (OperationCanceledException)
        {
            throw new ReportExportException(ReportExportFailure.Pdf, nameof(TimeoutException));
        }
        catch (Exception ex) when (ex is not ReportExportException)
        {
            throw new ReportExportException(ReportExportFailure.Pdf, ErrorType(ex));
        }
        finally
        {
            web?.Destroy();
            if (!written)
            {
                Delete(file);
            }
        }

        try
        {
            ThrowFault(fault == Fault.Share ? fault : Fault.None);
            ThrowIfStopped(stopped);
            await SharedFiles.StartShareAsync(SharedFiles.UriFor(file!), fileName, ShareGuard.PdfContentType);
        }
        catch (ReportExportException)
        {
            Delete(file);
            throw;
        }
        catch (Exception ex)
        {
            Delete(file);
            throw new ReportExportException(ReportExportFailure.Share, ErrorType(ex));
        }
    }

    /// <summary>Runs the WebView's print adapter into <paramref name="file"/> through the helper in android.print.</summary>
    private static async Task WriteAsync(Android.Webkit.WebView view, Java.IO.File file, TimeSpan delay,
        CancellationToken cancellationToken)
    {
        var adapter = view.CreatePrintDocumentAdapter("neapnote-report");
        using var attributes = Attributes(withResolution: true);
        using var target = ParcelFileDescriptor.Open(file,
            ParcelFileMode.Create | ParcelFileMode.Truncate | ParcelFileMode.ReadWrite)!;
        if (delay > TimeSpan.Zero)
        {
            // Debug fault "slow PDF" only: the file exists and is empty, as it would be mid-write.
            await Task.Delay(delay, cancellationToken);
        }

        // Neither is disposed here: after a time-out the Java side may still call back or look at the signal.
        var cancel = new CancellationSignal();
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var callback = new ReportWebView.StringCallback(done);
        using var registration = cancellationToken.Register(() => MainThread.BeginInvokeOnMainThread(cancel.Cancel));

        var type = JNIEnv.FindClass(WriterClass);
        try
        {
            var method = JNIEnv.GetStaticMethodID(type, "write", WriterSignature);
            JNIEnv.CallStaticVoidMethod(type, method,
                new JValue(adapter), new JValue(attributes), new JValue(target), new JValue(cancel), new JValue(callback));
        }
        finally
        {
            JNIEnv.DeleteGlobalRef(type);
        }

        if (await done.Task.WaitAsync(cancellationToken) is { } failure)
        {
            throw new ReportExportException(ReportExportFailure.Pdf, failure);
        }
    }

    /// <summary>
    /// The fault the DevTools page chose for this export (Debug only); used once. A Release build has no
    /// DevTools and always gets <see cref="Fault.None"/>.
    /// </summary>
    private static Fault TakeFault()
    {
#if DEBUG
        var chosen = IPlatformApplication.Current?.Services.GetService<ReportFaultSwitch>()?.Take() ?? ReportFault.None;
        return chosen switch
        {
            ReportFault.Pdf => Fault.Pdf,
            ReportFault.Document => Fault.Document,
            ReportFault.Share => Fault.Share,
            ReportFault.Slow => Fault.Slow,
            _ => Fault.None,
        };
#else
        return Fault.None;
#endif
    }

    private static void ThrowFault(Fault fault)
    {
        switch (fault)
        {
            case Fault.Pdf:
                throw new ReportExportException(ReportExportFailure.Pdf, DebugFault);
            case Fault.Document:
                throw new ReportExportException(ReportExportFailure.Document, DebugFault);
            case Fault.Share:
                throw new ReportExportException(ReportExportFailure.Share, DebugFault);
            default:
                return;
        }
    }

    private enum Fault
    {
        None,
        Pdf,
        Document,
        Share,
        Slow,
    }

    /// <summary>A4 without margins (the sheets bring their own), in colour.</summary>
    private static PrintAttributes Attributes(bool withResolution)
    {
        var builder = new PrintAttributes.Builder()
            .SetMediaSize(PrintAttributes.MediaSize.IsoA4!)!
            .SetMinMargins(PrintAttributes.Margins.NoMargins!)!
            .SetColorMode(PrintColorMode.Color)!;
        if (withResolution)
        {
            builder = builder.SetResolution(new PrintAttributes.Resolution("pdf", "pdf", 600, 600))!;
        }

        return builder.Build()!;
    }

    private async Task ReadOutcomeLaterAsync(PrintJob? job, TaskCompletionSource<ReportPrintOutcome> finished)
    {
        try
        {
            await Task.Delay(OutcomeDelay);
#if DEBUG
            // The raw PrintJobInfo state (1 created, 2 queued, 3 started, 4 blocked, 5 completed, 6 failed, 7 cancelled).
            ReportHostLog.PrintJobState(logger, job?.Info?.State is { } state ? (int)state : -1);
#endif
            finished.TrySetResult(Outcome(job));
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or InvalidOperationException)
        {
            finished.TrySetException(new ReportExportException(ReportExportFailure.Pdf, ErrorType(ex)));
        }
    }

    /// <summary>Cancelled and failed as Android says; every other state means the dialog was left without cancelling.</summary>
    private static ReportPrintOutcome Outcome(PrintJob? job)
    {
        if (job is null)
        {
            return ReportPrintOutcome.Unknown;
        }

        if (job.IsCancelled)
        {
            return ReportPrintOutcome.Cancelled;
        }

        if (job.IsFailed)
        {
            return ReportPrintOutcome.Failed;
        }

        return ReportPrintOutcome.Submitted;
    }

    /// <summary>The Java class name for a Java failure (e.g. <c>java.lang.IllegalAccessError</c>), else the .NET type.</summary>
    private static string ErrorType(Exception ex) =>
        ex is Java.Lang.Throwable java ? java.Class?.Name ?? ex.GetType().Name : ex.GetType().Name;

    private static void Delete(Java.IO.File? file)
    {
        try
        {
            file?.Delete();
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or IOException)
        {
            // The folder is emptied at the next start or share anyway.
        }
    }

    /// <summary>Passes everything to the WebView's adapter and says when the job has left the dialog.</summary>
    private sealed class FinishingAdapter(PrintDocumentAdapter inner, Action finished) : PrintDocumentAdapter
    {
        public override void OnStart() => inner.OnStart();

        public override void OnLayout(PrintAttributes? oldAttributes, PrintAttributes? newAttributes,
            CancellationSignal? cancellationSignal, LayoutResultCallback? callback, Bundle? extras) =>
            inner.OnLayout(oldAttributes, newAttributes, cancellationSignal, callback, extras);

        public override void OnWrite(PageRange[]? pages, ParcelFileDescriptor? destination,
            CancellationSignal? cancellationSignal, WriteResultCallback? callback) =>
            inner.OnWrite(pages, destination, cancellationSignal, callback);

        public override void OnFinish()
        {
            try
            {
                inner.OnFinish();
            }
            finally
            {
                finished();
            }
        }
    }
}
