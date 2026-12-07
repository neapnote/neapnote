using System.Numerics;
using Neapnote.Core.Analysis.Statistics;

namespace Neapnote.Core.Tests.Analysis;

public class StatisticsTests
{
    [Fact]
    public void Fisher_matches_the_tea_tasting_example()
    {
        // 3 of 4 with the feature were hits, 1 of 4 without: P(X ≥ 3) = 17/70.
        Assert.Equal(17.0 / 70, FisherExact.Greater(3, 4, 1, 4), 12);
    }

    [Fact]
    public void Fisher_is_one_for_no_hit_and_small_for_a_clear_excess()
    {
        Assert.Equal(1.0, FisherExact.Greater(0, 10, 5, 50), 12);
        Assert.True(FisherExact.Greater(8, 10, 2, 100) < 1e-7);
    }

    [Fact]
    public void Fisher_matches_an_exact_rational_computation()
    {
        var random = new Random(7);
        for (var i = 0; i < 300; i++)
        {
            var with = random.Next(1, 60);
            var without = random.Next(1, 400);
            var withHit = random.Next(0, with + 1);
            var withoutHit = random.Next(0, without + 1);

            var expected = ExactGreater(withHit, with, withoutHit, without);

            Assert.Equal(expected, FisherExact.Greater(withHit, with, withoutHit, without), 1e-9 * Math.Max(1, expected) + 1e-13);
        }
    }

    [Theory]
    [InlineData(0.0, 0.5)]
    [InlineData(1.0, 0.15865525393145707)]
    [InlineData(-1.0, 0.8413447460685429)]
    [InlineData(1.959963984540054, 0.025)]
    [InlineData(3.0, 0.0013498980316301035)]
    [InlineData(4.0, 3.167124183311998e-05)]
    [InlineData(5.0, 2.866515718791939e-07)]
    public void Normal_tail_matches_reference_values(double z, double expected)
    {
        Assert.Equal(expected, NormalDistribution.UpperTail(z), Math.Max(1e-14, expected * 1e-9));
    }

    [Fact]
    public void Normal_tail_is_continuous_where_the_method_changes()
    {
        var boundary = 3 * Math.Sqrt(2);
        var below = NormalDistribution.UpperTail(boundary - 1e-9);
        var above = NormalDistribution.UpperTail(boundary + 1e-9);

        Assert.Equal(below, above, below * 1e-6);
        Assert.True(below >= above);
    }

    [Fact]
    public void Mann_whitney_without_ties()
    {
        var result = MannWhitney.Test([1, 2, 3], [4, 5, 6])!.Value;

        // U = 0, mean 4.5, variance 9/12 · 7 = 5.25.
        Assert.Equal(0, result.U);
        Assert.Equal(4.0 / Math.Sqrt(5.25), result.Z, 12);
        Assert.Equal(2 * NormalDistribution.UpperTail(4.0 / Math.Sqrt(5.25)), result.P, 12);
        Assert.Equal(0.0809, result.P, 3);
    }

    [Fact]
    public void Mann_whitney_corrects_for_ties()
    {
        var result = MannWhitney.Test([1, 1, 2], [2, 3, 3])!.Value;

        // Mid-ranks 1.5, 1.5, 3.5 | 3.5, 5.5, 5.5: U = 0.5; ties 3 × (8 − 2) = 18; variance 9/12 · (7 − 18/30) = 4.8.
        Assert.Equal(0.5, result.U);
        Assert.Equal(3.5 / Math.Sqrt(4.8), result.Z, 12);
    }

    [Fact]
    public void Mann_whitney_does_not_depend_on_input_order_and_skips_constant_data()
    {
        var a = MannWhitney.Test([3, 1, 2, 2], [5, 2, 4]);
        var b = MannWhitney.Test([2, 2, 1, 3], [4, 2, 5]);

        Assert.Equal(a, b);
        Assert.Null(MannWhitney.Test([2, 2], [2, 2, 2]));
        Assert.Null(MannWhitney.Test([], [1, 2]));
    }

    [Fact]
    public void Benjamini_hochberg_adjusts_and_keeps_the_order_monotone()
    {
        var q = BenjaminiHochberg.Adjust([0.01, 0.04, 0.03, 0.005]);

        Assert.Equal([0.02, 0.04, 0.04, 0.02], q.Select(v => Math.Round(v, 12)));
        Assert.Equal([0.05, 0.05], BenjaminiHochberg.Adjust([0.05, 0.05]));
        Assert.Equal([1.0], BenjaminiHochberg.Adjust([1.0]));
        Assert.Empty(BenjaminiHochberg.Adjust([]));
    }

    [Fact]
    public void Cohens_d_uses_the_pooled_deviation()
    {
        Assert.Equal(-1.0, Descriptive.CohensD([1, 2, 3], [2, 3, 4])!.Value, 12);
        Assert.Null(Descriptive.CohensD([1], [2, 3]));
        Assert.Null(Descriptive.CohensD([2, 2], [2, 2]));
    }

    private static double ExactGreater(int withHit, int with, int withoutHit, int without)
    {
        var total = with + without;
        var hits = withHit + withoutHit;
        BigInteger sum = 0;
        for (var x = withHit; x <= Math.Min(with, hits); x++)
        {
            sum += Choose(hits, x) * Choose(total - hits, with - x);
        }

        var denominator = Choose(total, with);
        // Scale before dividing so the quotient keeps its precision.
        return (double)(sum * BigInteger.Pow(10, 30) / denominator) / 1e30;
    }

    private static BigInteger Choose(int n, int k)
    {
        if (k < 0 || k > n)
        {
            return 0;
        }

        BigInteger result = 1;
        for (var i = 1; i <= k; i++)
        {
            result = result * (n - k + i) / i;
        }

        return result;
    }
}

public class BinomialTests
{
    [Fact]
    public void Binomial_matches_hand_computed_values()
    {
        // n = 4, p = 1/4: P(X ≥ 3) = 4 · (1/4)³ · 3/4 + (1/4)⁴ = 13/256.
        Assert.Equal(13.0 / 256, Binomial.Greater(3, 4, 0.25), 14);
        Assert.Equal(1.0, Binomial.Greater(0, 10, 0.3));
        Assert.Equal(Math.Pow(0.2, 6), Binomial.Greater(6, 6, 0.2), 15);
        Assert.Equal(0.0, Binomial.Greater(1, 5, 0));
        Assert.Equal(1.0, Binomial.Greater(5, 5, 1));
    }

    [Fact]
    public void Binomial_at_one_half_matches_exact_counting()
    {
        for (var n = 1; n <= 40; n++)
        {
            for (var x = 0; x <= n; x++)
            {
                System.Numerics.BigInteger count = 0;
                for (var k = x; k <= n; k++)
                {
                    count += Choose(n, k);
                }

                var expected = (double)count / Math.Pow(2, n);
                Assert.Equal(expected, Binomial.Greater(x, n, 0.5), 1e-12);
            }
        }
    }

    private static System.Numerics.BigInteger Choose(int n, int k)
    {
        System.Numerics.BigInteger r = 1;
        for (var i = 1; i <= k; i++)
        {
            r = r * (n - k + i) / i;
        }

        return r;
    }

    [Fact]
    public void Log_factorials_beyond_the_first_table_are_exact_and_stay()
    {
        var sum = 0.0;
        for (var i = 2; i <= 40_000; i++)
        {
            sum += Math.Log(i);
        }

        Assert.Equal(sum, LogFactorial.Of(40_000), 6);
        Assert.Equal(LogFactorial.Of(10) + Math.Log(11), LogFactorial.Of(11), 12);
        Assert.Equal(LogFactorial.Of(40_000) - LogFactorial.Of(39_999), Math.Log(40_000), 9);
        Assert.Equal(0.0, Binomial.Greater(40_000, 40_000, 0.1), 12);
    }
}
