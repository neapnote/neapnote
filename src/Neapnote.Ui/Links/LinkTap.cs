namespace Neapnote.Ui.Links;

/// <summary>
/// The tap on a project address, shared by the inline link and the row: a second tap while the first is still on its
/// way does nothing, and what did not open (copied, or neither) stays as <see cref="Outcome"/> for the status line.
/// </summary>
public sealed class LinkTap(LinkOpener opener)
{
    private bool _opening;

    /// <summary>Null after an opened address or before the first tap.</summary>
    public LinkOutcome? Outcome { get; private set; }

    public async Task OpenAsync(string address, bool mail)
    {
        if (_opening)
        {
            return;
        }

        _opening = true;
        try
        {
            var outcome = await opener.OpenAsync(address, mail);
            Outcome = outcome == LinkOutcome.Opened ? null : outcome;
        }
        finally
        {
            _opening = false;
        }
    }
}
