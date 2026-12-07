using Bunit;
using Neapnote.Core.History;
using Neapnote.Ui.Charts;

namespace Neapnote.Ui.Tests.Report;

/// <summary>The report modes of shared components leave the app's default unchanged.</summary>
public class ReportModesTests : UiTestContext
{
    private static MarkerRowView Row(int i) => new($"Row {i}", [Mark.Yes, Mark.None, Mark.No], $"Row {i}: summary", YesNo: true);

    [Fact]
    public void Marker_rows_fold_from_five_rows_by_default()
    {
        var cut = Render<MarkerRows>(p => p.Add(m => m.Rows, [.. Enumerable.Range(1, 6).Select(Row)]).Add(m => m.Days, 3));

        Assert.Equal(MarkerRows.ShownWhenCollapsed, cut.FindAll(".markers__row").Count);
        Assert.Single(cut.FindAll(".markers__more"));
    }

    [Fact]
    public void Marker_rows_show_every_row_and_the_side_column_in_the_report()
    {
        var cut = Render<MarkerRows>(p => p
            .Add(m => m.Rows, [.. Enumerable.Range(1, 6).Select(Row)])
            .Add(m => m.Days, 3)
            .Add(m => m.ShowAll, true)
            .Add(m => m.RowSide, row => b => b.AddMarkupContent(0, $"<p class=\"side\">{row.Label}</p>")));

        Assert.Equal(6, cut.FindAll(".markers__row").Count);
        Assert.Empty(cut.FindAll(".markers__more"));
        Assert.Equal("Row 1", cut.FindAll(".markers__row")[0].FirstElementChild!.TextContent);
        Assert.Empty(cut.FindAll(".markers__hint"));
    }
}
