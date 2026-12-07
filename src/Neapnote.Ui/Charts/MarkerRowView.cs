using Neapnote.Core.History;

namespace Neapnote.Ui.Charts;

/// <summary>
/// A marker row with its texts already resolved (label, and the sentence a screen reader gets). <see cref="Help"/> is the
/// help key of the label, or null. <see cref="YesNo"/> rows answer a question: the ruler says "Yes" or "No" for them.
/// </summary>
/// <param name="Notes">Per day, the text the day ruler shows below the row (the preview of a note), or null.</param>
public sealed record MarkerRowView(
    string Label, IReadOnlyList<Mark> Marks, string Summary, string? Help = null, bool YesNo = false, IReadOnlyList<string?>? Notes = null);
