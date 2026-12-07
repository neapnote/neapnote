namespace Neapnote.Core.Analysis.Statistics;

/// <summary>Benjamini-Hochberg adjusted p-values (q-values) over one family of hypotheses.</summary>
public static class BenjaminiHochberg
{
    /// <summary>q for each p, in the input order. Equal p-values keep their input order (deterministic).</summary>
    public static double[] Adjust(IReadOnlyList<double> p)
    {
        var m = p.Count;
        var order = Enumerable.Range(0, m).OrderBy(i => p[i]).ThenBy(i => i).ToArray();
        var q = new double[m];
        var running = 1.0;
        for (var rank = m; rank >= 1; rank--)
        {
            var index = order[rank - 1];
            running = Math.Min(running, p[index] * m / rank);
            q[index] = Math.Min(1, running);
        }

        return q;
    }
}
