using System.Globalization;
using Neapnote.Ui.Localization;

namespace Neapnote.App;

/// <summary>
/// Blazor renders on the Android main thread, whose culture stays the device language from the start; the default
/// culture of new threads does not reach it. The Ui formats with the chosen language itself; this
/// puts the main thread on it too, as a safety net for anything formatted implicitly.
/// </summary>
internal static class MainThreadCulture
{
    public static void Follow(CultureService culture)
    {
        Apply(culture.Current);
        culture.Changed += () => Apply(culture.Current);
    }

    private static void Apply(CultureInfo current) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            CultureInfo.CurrentCulture = current;
            CultureInfo.CurrentUICulture = current;
        });
}
