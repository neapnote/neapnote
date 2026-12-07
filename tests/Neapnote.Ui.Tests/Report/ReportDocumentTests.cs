using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Report;
using Neapnote.Ui.Report;

namespace Neapnote.Ui.Tests.Report;

/// <summary>The report as one static HTML document: the same markup as the component, no circuit.</summary>
public class ReportDocumentTests : UiTestContext
{
    private async Task<ReportData> LoadAsync()
    {
        var entry = Entry.Create(new DateOnly(2026, 10, 21), new EnergyPayload { Overall = 4 }, Clock);
        EntryRepository.Entries[entry.Id] = entry;
        return await Services.GetRequiredService<ReportService>()
            .LoadAsync(new ReportRequest(90, ModuleCatalog.All.Select(m => m.Id).ToHashSet(), false, false));
    }

    [Fact]
    public async Task The_document_is_complete_html_with_both_stylesheets_and_the_page_script()
    {
        var html = await Services.GetRequiredService<ReportDocument>().RenderAsync(await LoadAsync());

        Assert.StartsWith("<!DOCTYPE html>\n<html lang=\"en\" data-theme=\"light\"", html, StringComparison.Ordinal);
        Assert.Contains("<title>Excerpt from my diary</title>", html, StringComparison.Ordinal);
        // No favicon request from the report WebView.
        Assert.Contains("<link rel=\"icon\" href=\"data:,\">", html, StringComparison.Ordinal);
        Assert.Contains($"<link rel=\"stylesheet\" href=\"{ReportDocument.AppStylesheet}\">", html, StringComparison.Ordinal);
        Assert.Contains($"<link rel=\"stylesheet\" href=\"{ReportDocument.ReportStylesheet}\">", html, StringComparison.Ordinal);
        Assert.Contains($"<script src=\"{ReportDocument.PageScript}\"></script>", html, StringComparison.Ordinal);
        Assert.EndsWith("</html>\n", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_document_holds_the_same_report_as_the_component()
    {
        var data = await LoadAsync();

        var html = await Services.GetRequiredService<ReportDocument>().RenderAsync(data);
        var component = Render<ReportView>(p => p.Add(v => v.Data, data).Add(v => v.Culture, System.Globalization.CultureInfo.GetCultureInfo("en")));

        Assert.Contains("class=\"report\"", html, StringComparison.Ordinal);
        Assert.Equal(component.FindAll(".report-block").Count, System.Text.RegularExpressions.Regex.Count(html, "class=\"report-block[ \"]"));
        Assert.DoesNotContain("blazor", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_cancelled_request_renders_nothing()
    {
        var data = await LoadAsync();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Services.GetRequiredService<ReportDocument>().RenderAsync(data, cancelled.Token));
    }
}
