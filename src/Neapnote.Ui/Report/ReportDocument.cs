using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Report;
using Neapnote.Ui.Localization;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Report;

/// <summary>
/// The report as one static HTML document: <see cref="ReportView"/> rendered without a circuit
/// by <see cref="HtmlRenderer"/>, with the app's and the report's stylesheet and the page script that fills the A4 sheets.
/// One source for everything: the preview on /report shows exactly this document (iframe), printing prints it, and the
/// PDF for sharing loads it into a WebView without a window. The text stays in memory; nothing is written.
/// Paths are relative to the app's root, so the document works wherever that root is its base.
/// </summary>
public sealed class ReportDocument(IServiceProvider services, ILoggerFactory loggers, CultureService culture,
    IStringLocalizer<Strings> l)
{
    public const string AppStylesheet = "_content/Neapnote.Ui/css/app.css";
    public const string ReportStylesheet = "_content/Neapnote.Ui/css/report.css";
    public const string PageScript = "_content/Neapnote.Ui/js/reportpages.js";

    /// <summary>Renders the whole document for <paramref name="data"/> in the app's language.</summary>
    public async Task<string> RenderAsync(ReportData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var language = culture.Current;
        await using var renderer = new HtmlRenderer(services, loggers);
        var body = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<ReportView>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(ReportView.Data)] = data,
                [nameof(ReportView.Culture)] = language,
            }));
            return output.ToHtmlString();
        });
        cancellationToken.ThrowIfCancellationRequested();
        return Wrap(body, language);
    }

    private string Wrap(string body, CultureInfo language)
    {
        var html = new StringBuilder(body.Length + 1024);
        html.Append("<!DOCTYPE html>\n<html lang=\"").Append(WebUtility.HtmlEncode(language.TwoLetterISOLanguageName))
            .Append("\" data-theme=\"light\" class=\"report-document\">\n<head>\n<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
            .Append("<title>").Append(WebUtility.HtmlEncode(l["Report_Title"].Value)).Append("</title>\n")
            // No favicon: otherwise the WebView of the report asks for /favicon.ico with every export.
            .Append("<link rel=\"icon\" href=\"data:,\">\n")
            .Append("<link rel=\"stylesheet\" href=\"").Append(AppStylesheet).Append("\">\n")
            .Append("<link rel=\"stylesheet\" href=\"").Append(ReportStylesheet).Append("\">\n")
            .Append("</head>\n<body>\n")
            .Append(body)
            .Append("\n<script src=\"").Append(PageScript).Append("\"></script>\n</body>\n</html>\n");
        return html.ToString();
    }
}
