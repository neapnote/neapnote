namespace Neapnote.Ui.Charts;

/// <summary>One figure of the folded details of a chart, texts finished ("Lowest", "1").</summary>
public sealed record ChartFact(string Label, string Value);

/// <summary>
/// What the day ruler needs besides the values: the plain label (no scale), the short unit (or null) and an optional
/// text per day that names what the value belongs to ("Brain fog, Fatigue"). Empty strings mean no note.
/// </summary>
public sealed record ChartRulerInfo(string Label, string? Unit, IReadOnlyList<string>? Notes);
