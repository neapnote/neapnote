namespace Neapnote.Core.Platform;

/// <summary>The space the system bars and display cutouts take, in CSS pixels.</summary>
public readonly record struct SystemInsets(double Top, double Right, double Bottom, double Left)
{
    public static SystemInsets None { get; } = new(0, 0, 0, 0);
}

/// <summary>
/// Window insets of the host (edge-to-edge). The Ui turns them into the CSS variables <c>--safe-*</c>. The browser
/// host has none and reports zeros, so the CSS falls back to <c>env(safe-area-inset-*)</c> there.
/// </summary>
public interface ISystemInsets
{
    SystemInsets Current { get; }

    /// <summary>Raised when <see cref="Current"/> changes; may come from any thread.</summary>
    event Action? Changed;
}

public sealed class NoSystemInsets : ISystemInsets
{
    public SystemInsets Current => SystemInsets.None;

    public event Action? Changed
    {
        add { }
        remove { }
    }
}

/// <summary>Lets the Ui tell the host whether the UI is dark, so the system bar icons stay readable.</summary>
public interface ISystemBarsService
{
    /// <param name="isDark">The UI is dark, so the bar icons must be light.</param>
    void SetDarkAppearance(bool isDark);
}

public sealed class NoSystemBars : ISystemBarsService
{
    public void SetDarkAppearance(bool isDark)
    {
    }
}

/// <summary>Insets as the platform reports them, in physical pixels.</summary>
public readonly record struct RawInsets(int Top, int Right, int Bottom, int Left);

/// <param name="Css">What the Ui gets, in CSS pixels.</param>
/// <param name="ContentPaddingBottomPx">Space the host keeps free at the bottom of the window for the keyboard.</param>
public readonly record struct InsetsResult(SystemInsets Css, int ContentPaddingBottomPx);

/// <summary>Turns platform insets into CSS insets and the keyboard padding (platform-free so that it can be tested).</summary>
public static class InsetsCalculator
{
    /// <summary>
    /// With a visible keyboard the host pads the window bottom by the keyboard height and the bottom safe area is 0
    /// (the keyboard covers the navigation bar). Otherwise the navigation bar inset is the bottom safe area.
    /// </summary>
    public static InsetsResult Compute(RawInsets bars, int keyboardBottomPx, bool keyboardVisible, double density)
    {
        if (density <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(density));
        }

        var keyboard = keyboardVisible && keyboardBottomPx > 0;
        var bottom = keyboard ? 0 : Math.Max(0, bars.Bottom);
        var css = new SystemInsets(
            Math.Round(Math.Max(0, bars.Top) / density, 2),
            Math.Round(Math.Max(0, bars.Right) / density, 2),
            Math.Round(bottom / density, 2),
            Math.Round(Math.Max(0, bars.Left) / density, 2));
        return new InsetsResult(css, keyboard ? keyboardBottomPx : 0);
    }
}
