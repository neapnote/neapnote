using System.Globalization;

namespace Neapnote.Core.CheckIn;

/// <summary>Navigation between the days of the Today screen. The selectable days end at today.</summary>
public static class CheckInDay
{
    public const string QueryFormat = "yyyy-MM-dd";

    /// <summary>The earliest selectable day; nobody back-fills further than this.</summary>
    public static readonly DateOnly Earliest = new(2000, 1, 1);

    /// <summary>The day from the <c>?day=</c> query value; missing, malformed or future values mean today.</summary>
    public static DateOnly Resolve(string? query, DateOnly today)
    {
        if (!DateOnly.TryParseExact(query, QueryFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return today;
        }

        return Clamp(day, today);
    }

    public static DateOnly Clamp(DateOnly day, DateOnly today) =>
        day > today ? today : day < Earliest ? Earliest : day;

    public static DateOnly? Previous(DateOnly day) => day > Earliest ? day.AddDays(-1) : null;

    public static DateOnly? Next(DateOnly day, DateOnly today) => day < today ? day.AddDays(1) : null;

    public static string ToQuery(DateOnly day) => day.ToString(QueryFormat, CultureInfo.InvariantCulture);
}
