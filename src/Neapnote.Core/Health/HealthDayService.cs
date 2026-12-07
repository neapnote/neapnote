using Neapnote.Core.Storage;

namespace Neapnote.Core.Health;

/// <summary>
/// The Health Connect values of one day for the cards of "Today", read from the stored day values.
/// The cards of a day share one read, kept until <see cref="HealthValueChanges"/> moves on. Core does not log; the
/// caller handles failures and logs only their type.
/// </summary>
public sealed class HealthDayService(HealthDayStore store, HealthValueChanges changes)
{
    private readonly SharedLoad<DateOnly, HealthDay> _day = new(changes);

    /// <summary>Whether the day values are being computed again; a day may lack values until it is done.</summary>
    public bool IsRebuilding => store.IsRebuilding;

    public Task<HealthDay> GetDayAsync(DateOnly day, CancellationToken cancellationToken = default) =>
        _day.GetAsync(day, ct => LoadAsync(day, ct), cancellationToken);

    private async Task<HealthDay> LoadAsync(DateOnly day, CancellationToken cancellationToken) =>
        (await store.GetRangeAsync(day, day, cancellationToken)).Days.FirstOrDefault() ?? new HealthDay(day);
}
