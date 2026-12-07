namespace Neapnote.Core.Analysis.Statistics;

/// <param name="U">U of the first group.</param>
/// <param name="Z">Standardised distance from the mean of U, with continuity correction (≥ 0).</param>
/// <param name="P">Two-sided p from the normal approximation with tie correction.</param>
public readonly record struct MannWhitneyResult(double U, double Z, double P);

/// <summary>
/// Mann-Whitney U with mid-ranks, tie correction and continuity correction, two-sided. Only
/// descriptive in the analysis: it never decides about a hint and is not part of the Benjamini-Hochberg family.
/// </summary>
public static class MannWhitney
{
    /// <summary><c>null</c> when a group is empty or all values are equal (no variance, no test).</summary>
    public static MannWhitneyResult? Test(IReadOnlyList<double> first, IReadOnlyList<double> second)
    {
        int n1 = first.Count, n2 = second.Count, n = n1 + n2;
        if (n1 == 0 || n2 == 0)
        {
            return null;
        }

        var all = new (double Value, bool First)[n];
        for (var i = 0; i < n1; i++)
        {
            all[i] = (first[i], true);
        }

        for (var i = 0; i < n2; i++)
        {
            all[n1 + i] = (second[i], false);
        }

        // A stable order (value, then group) keeps the result independent of the input order.
        Array.Sort(all, (a, b) => a.Value != b.Value ? a.Value.CompareTo(b.Value) : a.First.CompareTo(b.First));

        double rankSumFirst = 0, tieTerm = 0;
        for (var i = 0; i < n;)
        {
            var j = i;
            while (j + 1 < n && all[j + 1].Value == all[i].Value)
            {
                j++;
            }

            var midRank = (i + j) / 2.0 + 1;
            for (var k = i; k <= j; k++)
            {
                if (all[k].First)
                {
                    rankSumFirst += midRank;
                }
            }

            double t = j - i + 1;
            tieTerm += t * t * t - t;
            i = j + 1;
        }

        var u = rankSumFirst - n1 * (n1 + 1) / 2.0;
        var mean = n1 * (double)n2 / 2;
        var variance = n1 * (double)n2 / 12 * (n + 1 - tieTerm / (n * (double)(n - 1)));
        if (variance <= 0)
        {
            return null;
        }

        var z = Math.Max(0, Math.Abs(u - mean) - 0.5) / Math.Sqrt(variance);
        return new MannWhitneyResult(u, z, Math.Min(1, 2 * NormalDistribution.UpperTail(z)));
    }
}
