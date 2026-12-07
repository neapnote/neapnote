using System.Globalization;
using Microsoft.Extensions.Localization;

namespace Neapnote.Ui.Localization;

/// <summary>
/// Resolves texts in <see cref="CultureService.Current"/> instead of whatever culture the current thread happens to
/// carry. Blazor circuits and the Android host do not agree on the thread culture, and this keeps the language
/// switch independent of both.
/// </summary>
internal sealed class CultureScopedLocalizer<T> : IStringLocalizer<T>
{
    private readonly IStringLocalizer _inner;
    private readonly CultureService _culture;

    public CultureScopedLocalizer(IStringLocalizerFactory factory, CultureService culture)
    {
        _inner = factory.Create(typeof(T));
        _culture = culture;
    }

    public LocalizedString this[string name] => InCulture(l => l[name]);

    /// <summary>Formats with <see cref="PluralFormat"/>, so a value may choose its plural form per culture.</summary>
    public LocalizedString this[string name, params object[] arguments] => InCulture(l =>
    {
        var raw = l[name];
        return new LocalizedString(name, PluralFormat.Format(_culture.Current, raw.Value, arguments), raw.ResourceNotFound,
            raw.SearchedLocation);
    });

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) =>
        InCulture(l => l.GetAllStrings(includeParentCultures).ToList());

    private TResult InCulture<TResult>(Func<IStringLocalizer, TResult> lookup)
    {
        var previousUi = CultureInfo.CurrentUICulture;
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentUICulture = _culture.Current;
            CultureInfo.CurrentCulture = _culture.Current;
            return lookup(_inner);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUi;
            CultureInfo.CurrentCulture = previous;
        }
    }
}
