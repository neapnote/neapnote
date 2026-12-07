namespace Neapnote.Ui.Components;

/// <summary>
/// Remembers which tag pickers the person has expanded, for the lifetime of the session only (never stored).
/// Keyed by module and field, so the choice also holds when another day is opened.
/// </summary>
public sealed class TagPickerSession
{
    private readonly HashSet<string> _expanded = [];

    public bool IsExpanded(string key) => _expanded.Contains(key);

    public void SetExpanded(string key, bool expanded)
    {
        if (expanded)
        {
            _expanded.Add(key);
        }
        else
        {
            _expanded.Remove(key);
        }
    }

    /// <summary>Collapses every picker again, e.g. after a restore replaced all data.</summary>
    public void Reset() => _expanded.Clear();
}
