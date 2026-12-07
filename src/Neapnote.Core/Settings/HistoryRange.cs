namespace Neapnote.Core.Settings;

/// <summary>The period the history charts cover, counted back from today. Remembered as a suggestion for the next visit.</summary>
public enum HistoryRange
{
    /// <summary>30 days. The default; its value must stay 0 so that stored settings without it get it.</summary>
    Days30 = 0,

    Days7 = 1,

    Days90 = 2,
}

public static class HistoryRanges
{
    /// <summary>The choices in the order they are offered.</summary>
    public static IReadOnlyList<HistoryRange> All { get; } = [HistoryRange.Days7, HistoryRange.Days30, HistoryRange.Days90];

    public static int Days(this HistoryRange range) => range switch
    {
        HistoryRange.Days7 => 7,
        HistoryRange.Days30 => 30,
        HistoryRange.Days90 => 90,
        _ => 30, // an undefined stored value behaves like the default
    };
}
