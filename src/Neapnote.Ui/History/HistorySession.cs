using Neapnote.Core.Settings;

namespace Neapnote.Ui.History;

/// <summary>
/// What the history page remembers while the app runs, so the shown month survives a trip to Today and back. Only the
/// choice is kept, never data; the entries live in the page and vanish with it.
/// </summary>
public sealed class HistorySession
{
    /// <summary>The first day of the month shown last; null until the person changed it.</summary>
    public DateOnly? Month { get; set; }

    /// <summary>
    /// The period of the charts chosen in this run. It wins over the stored suggestion, so a choice holds even when
    /// saving it failed.
    /// </summary>
    public HistoryRange? Range { get; set; }

    /// <summary>The symptom whose strength is drawn as a further line; never stored.</summary>
    public string? Symptom { get; set; }

    /// <summary>Forgets every choice, e.g. after a restore replaced all data.</summary>
    public void Reset()
    {
        Month = null;
        Range = null;
        Symptom = null;
    }
}
