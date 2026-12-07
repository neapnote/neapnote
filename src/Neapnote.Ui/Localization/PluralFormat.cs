using System.Globalization;

namespace Neapnote.Ui.Localization;

/// <summary>
/// Formats a resource value with its arguments in a culture. Besides the usual placeholders it knows
/// <c>{0:plural:# dan|# dana|# dana}</c>: one form per plural category of the culture (<see cref="PluralRules"/>),
/// "#" stands for the argument as it would be printed without the plural part. Values without it format exactly
/// like <see cref="string.Format(IFormatProvider, string, object[])"/>.
/// </summary>
public static class PluralFormat
{
    public const string Prefix = "plural:";

    /// <remarks>
    /// An argument that is no number (e.g. an already formatted duration) takes the last form, so a wrong value from
    /// the code never breaks the page; <c>PluralKeyTests</c> calls every plural key with the values the Ui passes.
    /// </remarks>
    /// <exception cref="FormatException">A plural part with the wrong number of forms (caught by <c>ResourceTests</c>).</exception>
    public static string Format(CultureInfo culture, string format, params object?[] arguments) =>
        string.Format(new Provider(culture), format, arguments);

    /// <summary>The forms of a plural part (the text after <see cref="Prefix"/>), checked against the culture.</summary>
    /// <exception cref="FormatException">Not exactly one non-empty form per category.</exception>
    public static IReadOnlyList<string> Forms(string spec, CultureInfo culture)
    {
        var forms = spec.Split('|');
        var expected = PluralRules.Categories(culture).Count;
        if (forms.Length != expected || forms.Any(f => f.Trim().Length == 0))
        {
            // The message names only counts, never the text.
            throw new FormatException($"A plural part needs {expected} non-empty forms, found {forms.Length}.");
        }

        return forms;
    }

    private static decimal? Number(object? argument, CultureInfo culture) => argument switch
    {
        int or long or short or byte or sbyte or uint or ulong or ushort or decimal => Convert.ToDecimal(argument, culture),
        double d when double.IsFinite(d) => (decimal)d,
        float f when float.IsFinite(f) => (decimal)f,
        string s when decimal.TryParse(s, NumberStyles.Number, culture, out var parsed) => parsed,
        _ => null,
    };

    private sealed class Provider(CultureInfo culture) : IFormatProvider, ICustomFormatter
    {
        public object? GetFormat(Type? formatType) => formatType == typeof(ICustomFormatter) ? this : culture.GetFormat(formatType);

        public string Format(string? format, object? arg, IFormatProvider? formatProvider)
        {
            if (format is null || !format.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return arg is IFormattable formattable ? formattable.ToString(format, culture) : arg?.ToString() ?? "";
            }

            var forms = Forms(format[Prefix.Length..], culture);
            var number = Number(arg, culture);
            var index = number is { } n ? PluralRules.Categories(culture).ToList().IndexOf(PluralRules.Category(culture, n)) : forms.Count - 1;
            var text = arg is IFormattable plain ? plain.ToString(null, culture) : arg?.ToString() ?? "";
            return forms[index].Replace("#", text, StringComparison.Ordinal);
        }
    }
}
