using System.Numerics;

namespace MathSolver.Numerics;

internal static class SmallDecimalPowers
{
    private static readonly BigInteger[] Powers = BuildPowers();

    internal static BigInteger Get(int exponent) =>
        (uint)exponent < (uint)Powers.Length ? Powers[exponent] : BigInteger.Pow(10, exponent);

    private static BigInteger[] BuildPowers()
    {
        // System.Decimal supports scales from 0 through 28.
        var powers = new BigInteger[29];
        powers[0] = BigInteger.One;
        for (int i = 1; i < powers.Length; i++)
            powers[i] = powers[i - 1] * 10;
        return powers;
    }
}
