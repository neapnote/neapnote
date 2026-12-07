using Microsoft.JSInterop;
using Neapnote.Core.Platform;
using Neapnote.Core.Report;

namespace Neapnote.DevHost.Platform;

/// <summary>
/// The report export of the DevHost (report.js): the browser's print dialog for the report document and a CSV download.
/// A browser has no share dialog for a file: sharing exists only on Android. Scoped: it needs the circuit.
/// </summary>
internal sealed class BrowserReportExport(IJSRuntime js) : IReportExport
{
    public bool CanPrint => true;

    public bool CanSaveCsv => true;

    public bool CanSharePdf => false;

    public bool CanShareCsv => false;

    public async Task<ReportPrintJob> PrintAsync(string jobName, string html, CancellationToken cancellationToken = default)
    {
        await using var module = await ImportAsync(cancellationToken);
        await module.InvokeVoidAsync("print", cancellationToken, jobName, html);
        // The browser does not tell how its dialog ended.
        return ReportPrintJob.Unknown;
    }

    public async Task<bool> SaveCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        if (!ReportFiles.IsCsv(fileName))
        {
            throw new ArgumentException("Only the report's CSV may be saved here.", nameof(fileName));
        }

        await using var module = await ImportAsync(cancellationToken);
        return await module.InvokeAsync<bool>("saveCsv", cancellationToken, fileName, content);
    }

    public Task SharePdfAsync(string fileName, string html, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task ShareCsvAsync(string fileName, byte[] content, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    private ValueTask<IJSObjectReference> ImportAsync(CancellationToken cancellationToken) =>
        js.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/report.js");
}
