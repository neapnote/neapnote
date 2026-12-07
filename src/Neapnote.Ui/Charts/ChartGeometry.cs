using System.Globalization;
using System.Text;
using Neapnote.Core.CheckIn;
using Neapnote.Core.History;

namespace Neapnote.Ui.Charts;

/// <summary>A crash stretch behind a chart, in view-box units. Neighbouring and overlapping crashes are merged.</summary>
public readonly record struct ChartBand(double X, double Width);

/// <summary>An axis tick: its value and its place in the view box.</summary>
public readonly record struct ChartTick(double Value, double Y);

/// <summary>The path data of a bar chart. <see cref="Zero"/> holds the baseline strokes of true zeros.</summary>
public readonly record struct BarPaths(string Fill, string Zero);

/// <summary>
/// The geometry of the history charts as pure functions. The view box has one slot of
/// <see cref="Slot"/> units per day, so the x position is the day's index and never depends on hours (23- and 25-hour
/// days stay equally wide). All numbers are written culture-invariant: a path with "1,5" would be broken under de.
/// </summary>
public static class ChartGeometry
{
    public const double Slot = 10;
    public const double Height = 100;
    public const double Top = 4;
    public const double Bottom = 96;

    /// <summary>The bars take 7 of the 10 units of a slot, centred.</summary>
    private const double BarInset = 1.5;

    /// <summary>A bar of a positive value never gets thinner than this, so a small value does not vanish.</summary>
    private const double MinBarHeight = 2;

    /// <summary>The vertical centre of a marker strip.</summary>
    public const double MarkerY = Height / 2;

    public static double Width(int days) => days * Slot;

    /// <summary>The horizontal centre of the day at <paramref name="index"/>.</summary>
    public static double X(int index) => (index * Slot) + (Slot / 2);

    /// <summary>The vertical place of a value on an axis from <paramref name="min"/> to <paramref name="max"/>; larger is higher up.</summary>
    public static double Y(double value, double min, double max) =>
        max <= min ? Bottom : Bottom - ((value - min) / (max - min) * (Bottom - Top));

    public static string Number(double value) =>
        (Math.Abs(value) < 0.005 ? 0 : value).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>
    /// One sub-path per stretch of consecutive values, so a line never connects over a gap. A single value between
    /// gaps becomes a zero-length stretch that the round line cap draws as a dot.
    /// </summary>
    public static string LinePath(IReadOnlyList<double?> values, double min, double max)
    {
        var path = new StringBuilder();
        var open = false;
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] is not { } value)
            {
                open = false;
                continue;
            }

            var x = Number(X(i));
            var y = Number(Y(value, min, max));
            var next = i + 1 < values.Count && values[i + 1] is not null;
            if (!open)
            {
                Append(path, $"M{x} {y}");
                open = true;
                if (!next)
                {
                    Append(path, $"L{x} {y}");
                }
            }
            else
            {
                Append(path, $"L{x} {y}");
            }
        }

        return path.ToString();
    }

    /// <summary>A dot for every value, as zero-length strokes (round caps), so the dot is round at any stretch of the box.</summary>
    public static string PointsPath(IReadOnlyList<double?> values, double min, double max)
    {
        var path = new StringBuilder();
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] is { } value)
            {
                var x = Number(X(i));
                var y = Number(Y(value, min, max));
                Append(path, $"M{x} {y}L{x} {y}");
            }
        }

        return path.ToString();
    }

    /// <summary>
    /// Values moved onto the axis: a measured value outside a fixed axis (a resting heart rate of 38 on 40–100) sits on
    /// the edge, so the line stays inside the chart. <see cref="OutsidePath"/> marks those days.
    /// </summary>
    public static IReadOnlyList<double?> Clamp(IReadOnlyList<double?> values, double min, double max) =>
        [.. values.Select(v => v is { } value ? Math.Clamp(value, min, max) : (double?)null)];

    public static bool HasOutside(IReadOnlyList<double?> values, double min, double max) =>
        values.Any(v => v is { } value && (value < min || value > max));

    /// <summary>A mark on the edge for every value outside the axis, as zero-length strokes (drawn as a ring).</summary>
    public static string OutsidePath(IReadOnlyList<double?> values, double min, double max)
    {
        var path = new StringBuilder();
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] is { } value && (value < min || value > max))
            {
                var x = Number(X(i));
                var y = Number(value < min ? Bottom : Top);
                Append(path, $"M{x} {y}L{x} {y}");
            }
        }

        return path.ToString();
    }

    /// <summary>
    /// Bars on a zero baseline. A true zero gets a stroke on the baseline, a gap draws nothing (a gap is not 0).
    /// </summary>
    public static BarPaths Bars(IReadOnlyList<double?> values, double max)
    {
        var fill = new StringBuilder();
        var zero = new StringBuilder();
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] is not { } value)
            {
                continue;
            }

            var left = Number((i * Slot) + BarInset);
            var right = Number(((i + 1) * Slot) - BarInset);
            if (value <= 0)
            {
                Append(zero, $"M{left} {Number(Bottom)}H{right}");
                continue;
            }

            var top = Math.Min(Y(value, 0, max), Bottom - MinBarHeight);
            Append(fill, $"M{left} {Number(Bottom)}V{Number(top)}H{right}V{Number(Bottom)}Z");
        }

        return new BarPaths(fill.ToString(), zero.ToString());
    }

    /// <summary>
    /// A round upper limit for a bar axis (1, 2, 4, 6, 8, 10, … times a power of ten) with a whole half, so the middle
    /// tick reads cleanly. Counts (<paramref name="whole"/>) never get a limit below 2.
    /// </summary>
    public static double NiceMax(double max, bool whole)
    {
        if (max <= 0)
        {
            return whole ? 2 : 1;
        }

        var exponent = Math.Floor(Math.Log10(max));
        var scale = Math.Pow(10, exponent);
        var fraction = max / scale;
        var nice = new[] { 1, 2, 4, 6, 8, 10 }.First(n => fraction <= n + 1e-9) * scale;
        return whole ? Math.Max(2, nice) : nice;
    }

    /// <summary>Three ticks: lowest, middle, highest.</summary>
    public static IReadOnlyList<ChartTick> Ticks(double min, double max) =>
        [.. new[] { min, (min + max) / 2, max }.Select(v => new ChartTick(v, Y(v, min, max)))];

    /// <summary>The horizontal guide lines, one stroke per tick, across <paramref name="days"/> days.</summary>
    public static string GridPath(IEnumerable<ChartTick> ticks, int days)
    {
        var path = new StringBuilder();
        foreach (var tick in ticks)
        {
            Append(path, $"M0 {Number(tick.Y)}H{Number(Width(days))}");
        }

        return path.ToString();
    }

    /// <summary>
    /// The crash stretches that fall into the period, clipped to it and merged where they touch or overlap. Whole days
    /// only, counted by day number.
    /// </summary>
    public static IReadOnlyList<ChartBand> Bands(IEnumerable<CrashSpan> spans, DateOnly from, int days)
    {
        var ranges = spans
            .Select(s => (First: Math.Max(0, s.FirstDay.DayNumber - from.DayNumber), Last: Math.Min(days - 1, s.LastDay.DayNumber - from.DayNumber)))
            .Where(r => r.Last >= r.First)
            .OrderBy(r => r.First)
            .ToList();

        var bands = new List<ChartBand>();
        var merged = new List<(int First, int Last)>();
        foreach (var range in ranges)
        {
            if (merged.Count > 0 && range.First <= merged[^1].Last + 1)
            {
                merged[^1] = (merged[^1].First, Math.Max(merged[^1].Last, range.Last));
            }
            else
            {
                merged.Add(range);
            }
        }

        foreach (var (first, last) in merged)
        {
            bands.Add(new ChartBand(first * Slot, (last - first + 1) * Slot));
        }

        return bands;
    }

    /// <summary>Dots for the days with the given mark, as zero-length strokes on the centre line of a marker strip.</summary>
    public static string MarkerPath(IReadOnlyList<Mark> marks, Mark which)
    {
        var path = new StringBuilder();
        for (var i = 0; i < marks.Count; i++)
        {
            if (marks[i] == which)
            {
                var x = Number(X(i));
                Append(path, $"M{x} {Number(MarkerY)}L{x} {Number(MarkerY)}");
            }
        }

        return path.ToString();
    }

    private static void Append(StringBuilder path, string segment)
    {
        if (path.Length > 0)
        {
            path.Append(' ');
        }

        path.Append(segment);
    }
}
