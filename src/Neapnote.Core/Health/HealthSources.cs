namespace Neapnote.Core.Health;

/// <summary>Choice of the preferred source per kind.</summary>
public static class HealthSources
{
    /// <summary>
    /// The source to prefer for each kind: the chosen one if set, otherwise ("automatic") the source with the most
    /// days of data; on a tie the ordinal first package name, so the result is stable. Kinds without data are left out.
    /// </summary>
    /// <param name="chosen">Explicit choices from <c>app.health</c>; a kind missing here is automatic.</param>
    /// <param name="originDays">Per kind: days with data per origin (<c>IHealthSampleRepository.GetOriginDaysAsync</c>).</param>
    public static IReadOnlyDictionary<HealthDataKind, string> Resolve(
        IReadOnlyDictionary<HealthDataKind, string> chosen,
        IReadOnlyDictionary<HealthDataKind, IReadOnlyDictionary<string, int>> originDays)
    {
        var result = new Dictionary<HealthDataKind, string>();
        foreach (var kind in HealthKinds.All)
        {
            if (chosen.TryGetValue(kind, out var origin))
            {
                result[kind] = origin;
            }
            else if (Automatic(originDays.GetValueOrDefault(kind)) is { } automatic)
            {
                result[kind] = automatic;
            }
        }

        return result;
    }

    /// <summary>The source with the most days, or <c>null</c> without data.</summary>
    public static string? Automatic(IReadOnlyDictionary<string, int>? originDays) =>
        originDays is null || originDays.Count == 0
            ? null
            : originDays.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).First().Key;
}
