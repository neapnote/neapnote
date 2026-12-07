using System.Text.RegularExpressions;

namespace Neapnote.Core.Platform;

/// <summary>
/// A plain-text copy of the language choice, so that the start (loading, errors) can be shown in it before the
/// encrypted settings are open. It holds nothing else; <c>AppPreferences.Culture</c> stays
/// authoritative and overwrites the hint once loaded.
/// </summary>
public interface IStartupCultureHint
{
    /// <summary>The stored choice, or <c>null</c> when there is none or it is not a plausible culture name.</summary>
    string? Read();

    /// <summary>Stores the choice; <c>null</c> removes it (the person follows the system language).</summary>
    void Write(string? culture);
}

/// <summary>Default for hosts that open their settings without delay (the browser).</summary>
public sealed class NoStartupCultureHint : IStartupCultureHint
{
    public string? Read() => null;

    public void Write(string? culture)
    {
    }
}

public static partial class StartupCultureHint
{
    /// <summary>
    /// Keeps a value only if it looks like a culture name (<c>de</c>, <c>de-AT</c>, <c>sr-Latn-RS</c>); anything
    /// else, read from a file that may be damaged, counts as no choice.
    /// </summary>
    public static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: > 0 and <= 35 } && CultureName().IsMatch(trimmed) ? trimmed : null;
    }

    [GeneratedRegex(@"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$")]
    private static partial Regex CultureName();
}
