namespace Neapnote.Core.Settings;

/// <summary>
/// How far the own picture is toned down towards the theme's background. The floor keeps text that sits directly on
/// the background (titles, muted notes) readable on any picture; cards are opaque anyway.
/// </summary>
public static class WallpaperDimming
{
    public const int Min = 40;
    public const int Max = 90;
    public const int Step = 10;
    public const int Default = 60;

    /// <summary>Clamps to <see cref="Min"/>–<see cref="Max"/> and rounds to the nearest <see cref="Step"/>.</summary>
    public static int Normalize(int percent)
    {
        var clamped = Math.Clamp(percent, Min, Max);
        return (int)Math.Round(clamped / (double)Step, MidpointRounding.AwayFromZero) * Step;
    }
}
