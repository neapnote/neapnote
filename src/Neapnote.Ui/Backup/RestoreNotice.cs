using Neapnote.Core.Backup;

namespace Neapnote.Ui.Backup;

/// <summary>What a restore did, for the one-time notice on Today. <paramref name="Merged"/> tells merge from replace.</summary>
/// <param name="Entries">Entries written: all of them after replacing, the added ones after merging.</param>
/// <param name="HealthDays">Days with health values from the file: all of them after replacing, new ones after merging.</param>
public sealed record RestoreOutcome(bool Merged, int Entries, int Skipped = 0, int HealthDays = 0);

/// <summary>The result of the restore that just happened, for the one-time notice on Today.</summary>
public sealed class RestoreNotice
{
    private RestoreOutcome? _outcome;

    public void Set(RestoreResult result) =>
        _outcome = new RestoreOutcome(Merged: false, result.EntriesWritten, HealthDays: result.HealthDays);

    public void Set(MergeSummary summary) =>
        _outcome = new RestoreOutcome(Merged: true, summary.Added, summary.Skipped, summary.HealthDaysAdded);

    /// <summary>The outcome once; null afterwards.</summary>
    public RestoreOutcome? Take()
    {
        var outcome = _outcome;
        _outcome = null;
        return outcome;
    }
}
