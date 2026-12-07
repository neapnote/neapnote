using Neapnote.Core.Modules;

namespace Neapnote.Core.Analysis;

/// <summary>
/// Features marked as not relevant ("irrelevant"): a filter of what the page shows, applied after the
/// analysis. The family, the tests and the companion rule stay as they are; a pair that the companion rule left out does
/// not move up when the pair that displaced it is hidden. Hiding never changes the cached result.
/// </summary>
public static class AnalysisVisibility
{
    /// <summary>Keys longer than this are not features; such a stored value is dropped.</summary>
    public const int MaxKeyLength = 200;

    /// <summary>More keys than features exist; a damaged or foreign value cannot grow the preferences without bound.</summary>
    public const int MaxKeys = 500;

    /// <summary>The stored form: without empty or overlong keys, distinct, sorted by ordinal.</summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string?>? keys) =>
        keys is null
            ? []
            : keys.Where(k => !string.IsNullOrWhiteSpace(k) && k.Length <= MaxKeyLength).Select(k => k!)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(MaxKeys).ToList();

    /// <summary>Whether the hint names <paramref name="key"/> (either quarter of a number, or one half of a pair).</summary>
    public static bool Touches(AnalysisHint hint, string key) =>
        hint.First.Feature.Key == key || hint.Second?.Feature.Key == key;

    /// <summary>A hint is hidden when one of its features is: a pair disappears with either half.</summary>
    public static bool IsHidden(AnalysisHint hint, IReadOnlySet<string> hidden) =>
        hidden.Contains(hint.First.Feature.Key) || (hint.Second is { } second && hidden.Contains(second.Feature.Key));

    /// <summary>The hints still shown, in their order. Nothing takes the place of a hidden one.</summary>
    public static IReadOnlyList<AnalysisHint> Hints(IReadOnlyList<AnalysisHint> hints, IReadOnlySet<string> hidden) =>
        hidden.Count == 0 ? hints : hints.Where(h => !IsHidden(h, hidden)).ToList();

    /// <summary>
    /// The review without hidden features: rows, "new" and "only on crash days". The row limit of the page counts the rows
    /// that remain.
    /// </summary>
    public static CrashReview Review(CrashReview review, IReadOnlySet<string> hidden) =>
        hidden.Count == 0
            ? review
            : review with
            {
                Rows = review.Rows.Where(r => !hidden.Contains(r.Key)).ToList(),
                New = review.New.Where(f => !hidden.Contains(f.Key)).ToList(),
                OnlyCrashDays = review.OnlyCrashDays.Where(f => !hidden.Contains(f.Key)).ToList(),
            };

    /// <summary>
    /// The feature a stored key stands for, for its name in the list of hidden features, also when the feature is not in the
    /// current result (module off, Health Connect off, tag deleted). <c>null</c> for a key that is no feature key.
    /// Keys: <c>module.field</c> (a number), <c>module.field:option</c> (yes/no), <c>hc.field</c> (a number).
    /// </summary>
    public static AnalysisFeature? FeatureOf(string key)
    {
        var colon = key.IndexOf(':');
        var path = colon < 0 ? key : key[..colon];
        var option = colon < 0 ? null : key[(colon + 1)..];
        var dot = path.IndexOf('.');
        if (dot <= 0 || dot == path.Length - 1 || path.IndexOf('.', dot + 1) >= 0 || option is "")
        {
            return null;
        }

        var (head, field) = (path[..dot], path[(dot + 1)..]);
        if (head == "hc")
        {
            return option is null ? new AnalysisFeature(key, null, FeatureOrigin.Health, field, null, true, key, false) : null;
        }

        return ModuleKeys.TryParse(head, out var module)
            ? new AnalysisFeature(key, module, FeatureOrigin.Entry, field, option, Continuous: option is null, key, false)
            : null;
    }
}
