namespace Neapnote.Ui.Charts;

/// <summary>One column of a <see cref="ValueTable"/>: the header and one finished text per day (index 0 is the first day).</summary>
public sealed record TableColumn(string Header, IReadOnlyList<string> Cells);
