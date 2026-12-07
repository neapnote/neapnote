namespace Neapnote.Ui.Components;

/// <summary>One tap on minus or plus of a slider.</summary>
public static class ScaleStep
{
    /// <summary>The next lower value of the grid that starts at <paramref name="min"/>; a value above the range goes to <paramref name="max"/>.</summary>
    public static int Down(int value, int min, int max, int step)
    {
        if (value > max)
        {
            return max;
        }

        var offset = value - min;
        var rest = Mod(offset, step);
        return Math.Clamp(min + offset - (rest == 0 ? step : rest), min, max);
    }

    /// <summary>The next higher value of the grid that starts at <paramref name="min"/>.</summary>
    public static int Up(int value, int min, int max, int step)
    {
        var offset = value - min;
        return Math.Clamp(min + offset - Mod(offset, step) + step, min, max);
    }

    private static int Mod(int value, int step) => ((value % step) + step) % step;
}
