namespace Neapnote.Core.Analysis.Statistics;

/// <summary>Means, spreads and effect sizes; values are never null here (gaps are left out before).</summary>
public static class Descriptive
{
    public static double Mean(IReadOnlyList<double> values)
    {
        ArgumentOutOfRangeException.ThrowIfZero(values.Count);
        var sum = 0.0;
        foreach (var v in values)
        {
            sum += v;
        }

        return sum / values.Count;
    }

    /// <summary>Sample standard deviation (n − 1); <c>null</c> below two values.</summary>
    public static double? StandardDeviation(IReadOnlyList<double> values)
    {
        if (values.Count < 2)
        {
            return null;
        }

        var mean = Mean(values);
        var sum = 0.0;
        foreach (var v in values)
        {
            sum += (v - mean) * (v - mean);
        }

        return Math.Sqrt(sum / (values.Count - 1));
    }

    /// <summary>
    /// Cohen's d with the pooled standard deviation, positive when <paramref name="first"/> is higher. <c>null</c> when a
    /// group has fewer than two values or there is no spread.
    /// </summary>
    public static double? CohensD(IReadOnlyList<double> first, IReadOnlyList<double> second)
    {
        if (first.Count < 2 || second.Count < 2)
        {
            return null;
        }

        var s1 = StandardDeviation(first)!.Value;
        var s2 = StandardDeviation(second)!.Value;
        var pooled = Math.Sqrt(((first.Count - 1) * s1 * s1 + (second.Count - 1) * s2 * s2) / (first.Count + second.Count - 2));
        return pooled > 0 ? (Mean(first) - Mean(second)) / pooled : null;
    }
}
