namespace Neapnote.DevTools.Report;

/// <summary>
/// Debug only: makes the next report export on the device fail on purpose, so the fallback states can be
/// checked without a broken Android. Registered by the Debug app only; a Release build contains no DevTools.
/// </summary>
public sealed class ReportFaultSwitch
{
    private int _next;

    /// <summary>The fault for the next export; it is used once.</summary>
    public ReportFault Next
    {
        get => (ReportFault)Volatile.Read(ref _next);
        set => Volatile.Write(ref _next, (int)value);
    }

    /// <summary>Takes the fault for this export and leaves <see cref="ReportFault.None"/>.</summary>
    public ReportFault Take() => (ReportFault)Interlocked.Exchange(ref _next, (int)ReportFault.None);
}

/// <summary>What the next export does instead of its normal way.</summary>
public enum ReportFault
{
    None,

    /// <summary>The direct PDF fails after its file was created (the fallback to the print dialog; the file goes).</summary>
    Pdf,

    /// <summary>The document does not get ready (no print dialog offered).</summary>
    Document,

    /// <summary>Handing over to the share dialog fails.</summary>
    Share,

    /// <summary>The PDF for sharing waits 10 s with its file open, time to leave the app or the page.</summary>
    Slow,
}
