namespace Neapnote.Core.Analysis.Statistics;

/// <summary>Exact binomial test, one-sided "greater", in log space.</summary>
public static class Binomial
{
    /// <summary>P(X ≥ <paramref name="hits"/>) for X ~ Bin(<paramref name="trials"/>, <paramref name="share"/>).</summary>
    public static double Greater(int hits, int trials, double share)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(hits, trials);
        if (share < 0 || share > 1 || double.IsNaN(share))
        {
            throw new ArgumentOutOfRangeException(nameof(share));
        }

        if (hits == 0 || share >= 1)
        {
            return 1;
        }

        if (share <= 0)
        {
            return 0;
        }

        var (logShare, logRest) = (Math.Log(share), Math.Log(1 - share));
        var p = 0.0;
        for (var k = hits; k <= trials; k++)
        {
            p += Math.Exp(LogFactorial.Choose(trials, k) + k * logShare + (trials - k) * logRest);
        }

        return Math.Min(1, p);
    }
}
