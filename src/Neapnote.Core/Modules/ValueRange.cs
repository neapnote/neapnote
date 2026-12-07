namespace Neapnote.Core.Modules;

/// <summary>An inclusive integer range.</summary>
public readonly record struct ValueRange(int Min, int Max)
{
    public bool Contains(int value) => value >= Min && value <= Max;
}

public static class ValueRanges
{
    public static readonly ValueRange Scale = new(0, 10);
    public static readonly ValueRange EmojiScale = new(1, 5);
    public static readonly ValueRange DayMinutes = new(0, 24 * 60);
    public static readonly ValueRange Awakenings = new(0, 30);
    public static readonly ValueRange FluidMilliliters = new(0, 10_000);
    public static readonly ValueRange MealCount = new(0, 10);
}

/// <summary>Maximum lengths of free-text fields, in UTF-16 code units.</summary>
public static class TextLimits
{
    public const int Note = 10_000;
    public const int Short = 500;
    public const int DoseNote = 100;
}
