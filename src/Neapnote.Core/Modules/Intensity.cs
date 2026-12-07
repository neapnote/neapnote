namespace Neapnote.Core.Modules;

/// <summary>
/// Intensity of a symptom or a pain region. Always stored as 0–10 (0 = none), independent of how it was entered.
/// </summary>
public static class Intensity
{
    public const int None = 0;
    public const int Mild = 3;
    public const int Moderate = 6;
    public const int Severe = 9;

    public static ValueRange Range => ValueRanges.Scale;

    /// <summary>Minimal shows three buttons (mild/moderate/severe), higher levels a 0–10 slider.</summary>
    public static IntensityInput InputFor(DetailLevel level) =>
        level == DetailLevel.Minimal ? IntensityInput.Buttons : IntensityInput.Slider;

    /// <summary>The stored value for a button.</summary>
    public static int ToValue(IntensityBand band) => band switch
    {
        IntensityBand.None => None,
        IntensityBand.Mild => Mild,
        IntensityBand.Moderate => Moderate,
        IntensityBand.Severe => Severe,
        _ => throw new ArgumentOutOfRangeException(nameof(band)),
    };

    /// <summary>
    /// The button closest to a stored value, e.g. to highlight a slider value after switching to Minimal.
    /// 1–4 → mild, 5–7 → moderate, 8–10 → severe.
    /// </summary>
    public static IntensityBand ToBand(int value) => value switch
    {
        < 0 or > 10 => throw new ArgumentOutOfRangeException(nameof(value)),
        0 => IntensityBand.None,
        <= 4 => IntensityBand.Mild,
        <= 7 => IntensityBand.Moderate,
        _ => IntensityBand.Severe,
    };
}

public enum IntensityInput
{
    Buttons,
    Slider,
}

public enum IntensityBand
{
    None,
    Mild,
    Moderate,
    Severe,
}
