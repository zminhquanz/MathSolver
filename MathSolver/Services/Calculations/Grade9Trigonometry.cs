using System.Numerics;
using MathSolver.Models;
using MathSolver.Services.Core;
using static MathSolver.Services.TrigonometryDecimalMath;

namespace MathSolver.Services;

internal enum TrigFunction { Sin, Cos, Tan, Cot }
internal enum TriangleKnown { Angle, Opposite, Adjacent, Hypotenuse }

internal readonly record struct TrigValue(decimal Number, string? Exact = null, ReducedFraction? Rational = null,
    int Radicand = 0, ReducedFraction? RadicalCoefficient = null);
internal sealed record RightTriangleResult(TrigValue Angle, TrigValue Complement, TrigValue Opposite,
    TrigValue Adjacent, TrigValue Hypotenuse, IReadOnlyList<string> Formulas);

internal static class Grade9Trigonometry
{
    private static readonly PowerRootEngine Roots = new();
    private static readonly ReducedFraction Half = new(1, 2);
    private static readonly ReducedFraction One = new(1, 1);

    internal static bool IsAcute(ReducedFraction degrees) =>
        degrees.Numerator.Sign > 0 && degrees.Numerator < 90 * degrees.Denominator;

    internal static bool TryGetRatios(ReducedFraction degrees, bool approximate, out TrigValue[] ratios)
    {
        ratios = [];
        if (!IsAcute(degrees)) return false;

        int exactAngle = GetSpecialAngle(degrees, approximate);
        if (exactAngle != 0)
        {
            ratios = SpecialRatios.Get(exactAngle).ToArray();
            return true;
        }

        var (sin, cos) = GetNumericPair(degrees);
        if (sin <= 0 || cos <= 0 ||
            !TryGetNumericRatio(TrigFunction.Tan, sin, cos, out var tan) ||
            !TryGetNumericRatio(TrigFunction.Cot, sin, cos, out var cot))
            return false;

        ratios = [new(sin), new(cos), tan, cot];
        return true;
    }

    internal static bool TryGetRatio(TrigFunction function, ReducedFraction degrees, bool approximate, out TrigValue result)
    {
        result = default;
        if (!IsAcute(degrees)) return false;

        int exactAngle = GetSpecialAngle(degrees, approximate);
        if (exactAngle != 0)
        {
            result = SpecialRatios.Get(exactAngle)[(int)function];
            return true;
        }

        var (sin, cos) = GetNumericPair(degrees);
        return TryGetNumericRatio(function, sin, cos, out result);
    }

    private static int GetSpecialAngle(ReducedFraction degrees, bool approximate) =>
        !approximate && degrees.Denominator.IsOne &&
        (degrees.Numerator == 30 || degrees.Numerator == 45 || degrees.Numerator == 60)
            ? (int)degrees.Numerator : 0;

    private static class SpecialRatios
    {
        private const int RatiosPerAngle = 4;
        private static readonly TrigValue[] Values = Build();

        internal static ReadOnlySpan<TrigValue> Get(int angle) =>
            Values.AsSpan((angle - 30) / 15 * RatiosPerAngle, RatiosPerAngle);

        private static TrigValue[] Build()
        {
            TrigValue half = Exact(Half);
            TrigValue one = Exact(One);
            TrigValue sqrt2Over2 = Radical(2, Half);
            TrigValue sqrt3Over2 = Radical(3, Half);
            TrigValue sqrt3Over3 = Radical(3, new(1, 3));
            TrigValue sqrt3 = Radical(3, One);

            // Each 30°, 45°, 60° row uses TrigFunction order.
            return [
                half, sqrt3Over2, sqrt3Over3, sqrt3,
                sqrt2Over2, sqrt2Over2, one, one,
                sqrt3Over2, half, sqrt3, sqrt3Over3
            ];
        }
    }

    private static (decimal Sin, decimal Cos) GetNumericPair(ReducedFraction degrees) =>
        degrees.Denominator.IsOne
            ? GetIntegerDegreePair((int)degrees.Numerator)
            : (Math.Min(1m, SinDegrees(ToDecimal(degrees))), Math.Min(1m, SinDegrees(ToDecimal(Complement(degrees)))));

    private static bool TryGetNumericRatio(TrigFunction function, decimal sin, decimal cos, out TrigValue result)
    {
        try
        {
            result = function switch
            {
                TrigFunction.Sin => new(sin),
                TrigFunction.Cos => new(cos),
                TrigFunction.Tan when cos > 0 => new(sin / cos),
                TrigFunction.Cot when sin > 0 => new(cos / sin),
                _ => default
            };
            return result.Number > 0;
        }
        catch (OverflowException)
        {
            result = default;
            return false;
        }
    }

    internal static bool TryFindAngle(TrigFunction function, ReducedFraction ratio, bool approximate, out TrigValue result)
    {
        result = default;
        if (ratio.Numerator.Sign <= 0 ||
            (function is TrigFunction.Sin or TrigFunction.Cos && ratio.Numerator >= ratio.Denominator))
            return false;

        int exact = (function, approximate) switch
        {
            (TrigFunction.Sin, false) when ratio == Half => 30,
            (TrigFunction.Cos, false) when ratio == Half => 60,
            (TrigFunction.Tan or TrigFunction.Cot, false) when ratio == One => 45,
            _ => 0
        };
        if (exact != 0)
        {
            result = Exact(new(exact, 1));
            return true;
        }

        if (function is TrigFunction.Sin or TrigFunction.Cos)
        {
            // Evaluate (1 − r)(1 + r) before rounding r to decimal, especially near 1.
            var numerator = ratio.Numerator;
            var denominator = ratio.Denominator;
            decimal complement = Sqrt(new((denominator - numerator) * (denominator + numerator), denominator * denominator));
            decimal known = ToDecimal(ratio);
            result = new(function == TrigFunction.Sin ? AngleDegrees(known, complement) : AngleDegrees(complement, known));
        }
        else
        {
            bool ratioExceedsOne = ratio.Numerator > ratio.Denominator;
            decimal magnitude = ToDecimal(ratioExceedsOne ? new(ratio.Denominator, ratio.Numerator) : ratio);
            bool useComplement = (function == TrigFunction.Tan) == ratioExceedsOne;
            result = new(useComplement ? AngleDegrees(1m, magnitude) : AngleDegrees(magnitude, 1m));
        }
        return result.Number is > 0 and < 90;
    }

    internal static bool TrySolveTriangle(TriangleKnown first, ReducedFraction firstValue, bool firstApproximate,
        TriangleKnown second, ReducedFraction secondValue, bool secondApproximate, out RightTriangleResult? result)
    {
        try
        {
            return SolveTriangle(first, firstValue, firstApproximate, second, secondValue, secondApproximate, out result);
        }
        catch (OverflowException)
        {
            result = null;
            return false;
        }
    }

    private static bool SolveTriangle(TriangleKnown first, ReducedFraction firstValue, bool firstApproximate,
        TriangleKnown second, ReducedFraction secondValue, bool secondApproximate, out RightTriangleResult? result)
    {
        result = null;
        if (first == second || firstValue.Numerator.Sign <= 0 || secondValue.Numerator.Sign <= 0)
            return false;
        if (first > second)
            return SolveTriangle(second, secondValue, secondApproximate, first, firstValue, firstApproximate, out result);

        var given1 = firstApproximate ? new TrigValue(ToDecimal(firstValue)) : Exact(firstValue);
        var given2 = secondApproximate ? new TrigValue(ToDecimal(secondValue)) : Exact(secondValue);
        if (given1.Number <= 0 || given2.Number <= 0) return false;

        TrigValue angle, complementary, opposite, adjacent, hypotenuse;
        var formulas = new List<string>();
        if (first == TriangleKnown.Angle)
        {
            if (!TryGetRatios(firstValue, firstApproximate, out var ratios)) return false;
            angle = given1;
            var complement = Complement(firstValue);
            complementary = firstApproximate ? new(ToDecimal(complement)) : Exact(complement);
            (TrigValue sin, TrigValue cos, TrigValue tan, TrigValue cot) = (ratios[0], ratios[1], ratios[2], ratios[3]);
            switch (second)
            {
                case TriangleKnown.Opposite:
                    opposite = given2;
                    adjacent = Multiply(given2, cot);
                    hypotenuse = Divide(given2, sin);
                    formulas.AddRange(new[] { "b = a × cot α", "c = a ÷ sin α" });
                    break;
                case TriangleKnown.Adjacent:
                    adjacent = given2;
                    opposite = Multiply(given2, tan);
                    hypotenuse = Divide(given2, cos);
                    formulas.AddRange(new[] { "a = b × tan α", "c = b ÷ cos α" });
                    break;
                default:
                    hypotenuse = given2;
                    opposite = Multiply(given2, sin);
                    adjacent = Multiply(given2, cos);
                    formulas.AddRange(new[] { "a = c × sin α", "b = c × cos α" });
                    break;
            }
        }
        else
        {
            if (second == TriangleKnown.Adjacent)
            {
                opposite = given1;
                adjacent = given2;
                hypotenuse = Pythagoras(firstValue, secondValue, subtract: false, firstApproximate || secondApproximate);
                formulas.AddRange(new[] { "c = √(a² + b²)", "tan α = a/b" });
            }
            else
            {
                if (firstValue.Numerator * secondValue.Denominator >= secondValue.Numerator * firstValue.Denominator)
                    return false;
                hypotenuse = given2;
                TrigValue missing = Pythagoras(secondValue, firstValue, subtract: true, firstApproximate || secondApproximate);
                if (first == TriangleKnown.Opposite)
                {
                    opposite = given1;
                    adjacent = missing;
                    formulas.AddRange(new[] { "b = √(c² − a²)", "sin α = a/c" });
                }
                else
                {
                    opposite = missing;
                    adjacent = given1;
                    formulas.AddRange(new[] { "a = √(c² − b²)", "cos α = b/c" });
                }
            }

            if (opposite.Number <= 0 || adjacent.Number <= 0) return false;
            (angle, complementary) = GetAnglesFromSides(opposite, adjacent, hypotenuse);
        }

        if (opposite.Number <= 0 || adjacent.Number <= 0 || hypotenuse.Number <= 0 ||
            angle.Number is <= 0 or >= 90 || complementary.Number is <= 0 or >= 90)
            return false;
        formulas.Add("β = 90° − α");
        result = new(angle, complementary, opposite, adjacent, hypotenuse, formulas);
        return true;
    }

    private static (TrigValue Angle, TrigValue Complement) GetAnglesFromSides(
        TrigValue opposite, TrigValue adjacent, TrigValue hypotenuse)
    {
        if (opposite.Rational is { } a && adjacent.Rational is { } b && a == b)
        {
            TrigValue fortyFive = Exact(new(45, 1));
            return (fortyFive, fortyFive);
        }
        if (hypotenuse.Rational is { } c)
        {
            if (opposite.Rational is { } shortOpposite && DoubleEquals(shortOpposite, c))
                return (Exact(new(30, 1)), Exact(new(60, 1)));
            if (adjacent.Rational is { } shortAdjacent && DoubleEquals(shortAdjacent, c))
                return (Exact(new(60, 1)), Exact(new(30, 1)));
        }

        bool oppositeIsShorter = opposite.Number <= adjacent.Number;
        decimal smallerAngle = AngleDegrees(Math.Min(opposite.Number, adjacent.Number), Math.Max(opposite.Number, adjacent.Number));
        var small = new TrigValue(smallerAngle);
        var large = new TrigValue(90m - smallerAngle);
        return oppositeIsShorter ? (small, large) : (large, small);
    }

    internal static ReducedFraction Complement(ReducedFraction degrees) =>
        new(90 * degrees.Denominator - degrees.Numerator, degrees.Denominator);

    private static bool DoubleEquals(ReducedFraction half, ReducedFraction whole) =>
        2 * half.Numerator * whole.Denominator == whole.Numerator * half.Denominator;

    private static TrigValue Exact(ReducedFraction value) => new(ToDecimal(value), value.ToString(), value);

    private static TrigValue Radical(int radicand, ReducedFraction coefficient)
    {
        string numerator = coefficient.Numerator.IsOne ? $"√{radicand}" : $"{coefficient.Numerator}√{radicand}";
        string exact = coefficient.Denominator.IsOne ? numerator : $"{numerator}/{coefficient.Denominator}";
        var squared = new ReducedFraction(coefficient.Numerator * coefficient.Numerator * radicand,
            coefficient.Denominator * coefficient.Denominator);
        return new(Sqrt(squared), exact, Radicand: radicand, RadicalCoefficient: coefficient);
    }

    private static TrigValue Multiply(TrigValue side, TrigValue ratio)
    {
        if (side.Rational is not { } a) return new(side.Number * ratio.Number);
        if (ratio.Rational is { } b) return Exact(new(a.Numerator * b.Numerator, a.Denominator * b.Denominator));
        if (ratio.RadicalCoefficient is { } factor)
            return Radical(ratio.Radicand, new(a.Numerator * factor.Numerator, a.Denominator * factor.Denominator));
        return new(side.Number * ratio.Number);
    }

    private static TrigValue Divide(TrigValue side, TrigValue ratio)
    {
        if (side.Rational is not { } a) return new(side.Number / ratio.Number);
        if (ratio.Rational is { } b) return Exact(new(a.Numerator * b.Denominator, a.Denominator * b.Numerator));
        if (ratio.RadicalCoefficient is { } factor)
            return Radical(ratio.Radicand, new(a.Numerator * factor.Denominator, a.Denominator * factor.Numerator * ratio.Radicand));
        return new(side.Number / ratio.Number);
    }

    private static TrigValue Pythagoras(ReducedFraction first, ReducedFraction second, bool subtract, bool approximate)
    {
        BigInteger left = first.Numerator * second.Denominator;
        BigInteger right = second.Numerator * first.Denominator;
        BigInteger numerator = subtract ? (left - right) * (left + right) : left * left + right * right;
        BigInteger denominator = first.Denominator * second.Denominator;
        if (!approximate && Roots.TryGetExactIntegerRoot(numerator, 2, out var root))
            return Exact(new(root, denominator));
        return new(Sqrt(new(numerator, denominator * denominator)));
    }
}
