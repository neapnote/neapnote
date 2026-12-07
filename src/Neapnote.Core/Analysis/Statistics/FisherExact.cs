namespace Neapnote.Core.Analysis.Statistics;

/// <summary>
/// Fisher's exact test on a 2×2 table, one-sided "greater" (only a higher crash rate after days with
/// a feature is ever shown, so the direction is fixed in advance). Computed in log space, no library.
/// </summary>
public static class FisherExact
{
    /// <summary>
    /// P(X ≥ <paramref name="withHit"/>) for X hypergeometric: of <paramref name="with"/> days with the feature and
    /// <paramref name="without"/> days without, <paramref name="withHit"/> resp. <paramref name="withoutHit"/> were
    /// followed by a crash.
    /// </summary>
    public static double Greater(int withHit, int with, int withoutHit, int without)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(withHit);
        ArgumentOutOfRangeException.ThrowIfNegative(withoutHit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(withHit, with);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(withoutHit, without);

        var total = with + without;
        var hits = withHit + withoutHit;
        var max = Math.Min(with, hits);
        var denominator = LogFactorial.Choose(total, with);
        var p = 0.0;
        for (var x = withHit; x <= max; x++)
        {
            p += Math.Exp(LogFactorial.Choose(hits, x) + LogFactorial.Choose(total - hits, with - x) - denominator);
        }

        return Math.Min(1.0, p);
    }
}

/// <summary>
/// ln(n!) from a table of summed logarithms (the BCL has no lgamma) that grows on demand (doubling), so large n cost
/// one lookup after the first call instead of a sum per call. Thread-safe: readers see either the old or the new table,
/// both correct.
/// </summary>
public static class LogFactorial
{
    private const int InitialSize = 4096;

    private static readonly Lock Growing = new();

    private static double[] _table = Build(InitialSize, []);

    public static double Of(int n)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(n);
        var table = Volatile.Read(ref _table);
        if (n < table.Length)
        {
            return table[n];
        }

        lock (Growing)
        {
            table = _table;
            if (n >= table.Length)
            {
                table = Build(Math.Max(n + 1, table.Length * 2), table);
                Volatile.Write(ref _table, table);
            }
        }

        return table[n];
    }

    /// <summary>ln of the binomial coefficient; −∞ outside 0 ≤ k ≤ n.</summary>
    public static double Choose(int n, int k) =>
        k < 0 || k > n ? double.NegativeInfinity : Of(n) - Of(k) - Of(n - k);

    /// <summary>A table of <paramref name="size"/> entries that continues <paramref name="known"/>.</summary>
    private static double[] Build(int size, double[] known)
    {
        var table = new double[size];
        known.CopyTo(table, 0);
        for (var i = Math.Max(2, known.Length); i < size; i++)
        {
            table[i] = table[i - 1] + Math.Log(i);
        }

        return table;
    }
}
