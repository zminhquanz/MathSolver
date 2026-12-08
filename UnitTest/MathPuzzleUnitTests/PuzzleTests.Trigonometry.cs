using System.Numerics;
using MathSolver.Models;
using MathSolver.Numerics;
using MathSolver.Services;
using MathSolver.Services.Core;

namespace MathSolver.Tests;

internal static partial class PuzzleTests
{
    internal static void CheckGrade9Trigonometry()
    {
        var engine = RationalExpressionEngine.Shared;
        Require(engine.TryEvaluateTrigonometry("2sin30° + cos(60) - cot(45)", out var result, out _) &&
            result!.Result == new ReducedFraction(1, 2) && !result.IsApproximate,
            "Degree shorthand, implicit coefficient and exact special-angle fractions");
        Require(engine.TryEvaluateTrigonometry("tan((90 − 30) / 2)", out result, out _) &&
            result!.ExactDisplay == null && result.IsApproximate &&
            result.Steps.Any(line => line.Contains("√3/3", StringComparison.Ordinal)),
            "Angle arithmetic, exact special-angle step and approximate numeric value");
        Require(engine.TryEvaluateTrigonometry("sin(45°)", out result, out _) &&
            result!.ExactDisplay == "√2/2", "Display the exact radical for a single trigonometric term");
        Require(engine.TryEvaluateTrigonometry("sin(30)^2 + 3 / 4", out result, out _) &&
            result!.Result == new ReducedFraction(1, 1) && !result.IsApproximate, "Respect operator precedence");
        Require(!engine.TryEvaluateTrigonometry("tan(90)", out _, out var error) &&
            error == RationalExpressionError.AcuteAngleRequired, "Reject an angle outside the acute interval");
        Require(engine.TryEvaluateTrigonometry("1 / 2", out result, out _) &&
            Grade9Trigonometry.TryFindAngle(TrigFunction.Sin, result!.Result, result.IsApproximate, out var angle) &&
            angle.Exact == "30", "Find an exact angle from a rational ratio");
        Require(!Grade9Trigonometry.TryFindAngle(TrigFunction.Cos, new ReducedFraction(1, 1), false, out _),
            "Reject endpoint ratios which do not produce acute angles");

        Require(Grade9Trigonometry.TrySolveTriangle(
            TriangleKnown.Opposite, new ReducedFraction(3, 1), false,
            TriangleKnown.Adjacent, new ReducedFraction(4, 1), false, out var triangle) &&
            triangle!.Hypotenuse.Exact == "5" && Math.Abs(triangle.Angle.Number - 36.86989764584402129685561256m) < 1e-24m,
            "Solve an exact Pythagorean triple and an approximate angle");
        Require(Grade9Trigonometry.TrySolveTriangle(
            TriangleKnown.Hypotenuse, new ReducedFraction(10, 1), false,
            TriangleKnown.Angle, new ReducedFraction(30, 1), false, out triangle) &&
            triangle!.Opposite.Exact == "5" && triangle.Adjacent.Exact == "5√3" &&
            Math.Abs(triangle.Adjacent.Number - 8.66025403784438646763723171m) < 1e-24m,
            "Solve from an angle and the hypotenuse");
        Require(!Grade9Trigonometry.TrySolveTriangle(
            TriangleKnown.Opposite, new ReducedFraction(5, 1), false,
            TriangleKnown.Hypotenuse, new ReducedFraction(4, 1), false, out _),
            "Reject a triangle when the hypotenuse is shorter than a leg");

        Require(engine.TryEvaluateTrigonometry("0.99999999999999999999", out result, out _) &&
            Grade9Trigonometry.TryFindAngle(TrigFunction.Cos, result!.Result, false, out angle) &&
            angle.Number is > 8.1028468454e-9m and < 8.1028468455e-9m,
            "Do not round a valid cosine ratio up to 1");
        Require(Grade9Trigonometry.TrySolveTriangle(
            TriangleKnown.Opposite, TrigonometryDecimalMath.ToFraction(0.99999999999999999999m), false,
            TriangleKnown.Hypotenuse, new ReducedFraction(1, 1), false, out triangle) &&
            triangle!.Adjacent.Number is > 1.4142135623e-10m and < 1.4142135624e-10m,
            "Keep a nonzero leg when the given lengths differ beyond binary64 precision");
        Require(engine.TryEvaluateTrigonometry("sin(18) + √(2) + 2^(1/3)", out result, out _) &&
            result!.IsApproximate &&
            Math.Abs(TrigonometryDecimalMath.ToDecimal(result.Result) - 2.983151606642915637671192748m) < 1e-23m,
            "Keep decimal precision across approximate trigonometric, root, and power terms");

        for (int degrees = 1; degrees < 90; degrees++)
        {
            var input = new ReducedFraction(degrees, 1);
            decimal sin = Math.Min(1m, TrigonometryDecimalMath.SinDegrees(degrees));
            decimal cos = Math.Min(1m, TrigonometryDecimalMath.SinDegrees(90 - degrees));
            Require(Grade9Trigonometry.TryGetRatios(input, true, out var ratios) &&
                ratios.SequenceEqual(new TrigValue[] { new(sin), new(cos), new(sin / cos), new(cos / sin) }),
                $"Integer angle {degrees} must match the decimal series and retain its approximate status");
        }

        foreach (var input in new ReducedFraction[] { new(30, 1), new(45, 1), new(60, 1), new(99, 8) })
        {
            Require(Grade9Trigonometry.TryGetRatios(input, false, out var ratios) &&
                Enum.GetValues<TrigFunction>().Select((function, index) =>
                    Grade9Trigonometry.TryGetRatio(function, input, false, out var ratio) && ratio == ratios[index]).All(valid => valid),
                "Grouped and individual ratios must agree, including exact-value metadata");
        }

        var thirty = new ReducedFraction(30, 1);
        Require(Grade9Trigonometry.TryGetRatios(thirty, false, out var special) &&
            special[0].Exact == "1/2" && special[1].Exact == "√3/2" &&
            special[2].Exact == "√3/3" && special[3].Exact == "√3",
            "Preserve all four exact values at 30 degrees");
        special[0] = default;
        Require(Grade9Trigonometry.TryGetRatios(thirty, false, out special) && special[0].Exact == "1/2",
            "A caller may change its ratio array without affecting later requests");

        Require(Grade9Trigonometry.TrySolveTriangle(
            TriangleKnown.Hypotenuse, new(10, 1), false, TriangleKnown.Adjacent, new(5, 1), false, out triangle) &&
            triangle!.Angle.Exact == "60" && triangle.Complement.Exact == "30",
            "Recognize the exact angles when the adjacent leg is half the hypotenuse");
        Require(Grade9Trigonometry.TrySolveTriangle(
            TriangleKnown.Opposite, new(5, 1), false, TriangleKnown.Hypotenuse, new(10, 1), false, out triangle) &&
            triangle!.Angle.Exact == "30" && triangle.Complement.Exact == "60",
            "Recognize the exact angles when the opposite leg is half the hypotenuse");

        var tinyLeg = new ReducedFraction(BigInteger.One, BigInteger.Pow(10, 25));
        foreach (bool tinyOpposite in new[] { false, true })
        {
            Require(Grade9Trigonometry.TrySolveTriangle(
                TriangleKnown.Opposite, tinyOpposite ? tinyLeg : new(1, 1), false,
                TriangleKnown.Adjacent, tinyOpposite ? new(1, 1) : tinyLeg, false, out triangle),
                "Solve with a very small opposite or adjacent leg");
            decimal smallAngle = tinyOpposite ? triangle!.Angle.Number : triangle!.Complement.Number;
            decimal largeAngle = tinyOpposite ? triangle.Complement.Number : triangle.Angle.Number;
            Require(smallAngle == 5.7295779513082320876798e-24m && largeAngle == 90m - smallAngle,
                "Compute the small angle directly and derive its complement");
        }

        for (int exponent = 0; exponent <= 120; exponent++)
            Require(SmallDecimalPowers.Get(exponent) == BigInteger.Pow(10, exponent), $"Exact decimal power 10^{exponent}");

        var roots = new PowerRootEngine();
        var largeRoot = (BigInteger.One << 159) + 123456789;
        foreach (int degree in new[] { 2, 3, 4 })
        {
            BigInteger power = BigInteger.Pow(largeRoot, degree);
            Require(roots.TryGetExactIntegerRoot(power, degree, out var root) && root == largeRoot &&
                !roots.TryGetExactIntegerRoot(power - 1, degree, out _) &&
                !roots.TryGetExactIntegerRoot(power + 1, degree, out _),
                $"Preserve large perfect powers and reject their neighbors for degree {degree}");
        }

        for (int value = 0; value < 64; value++)
        {
            BigInteger basis = largeRoot + value;
            Require(roots.TryGetExactIntegerRoot(basis * basis, 2, out var squareRoot) && squareRoot == basis &&
                roots.TryGetExactIntegerRoot(basis * basis * basis, 3, out var cubeRoot) && cubeRoot == basis,
                $"Preserve square and cube roots across modular residue classes ({value})");
        }

        foreach (int rootBits in new[] { 16, 32, 33, 64, 65, 129, 1024 })
        {
            var basis = (BigInteger.One << rootBits) - 1;
            BigInteger square = basis * basis;
            Require(roots.TryGetExactIntegerRoot(square, 2, out var root) && root == basis,
                $"Recognize an exact square with a {rootBits}-bit root");
            foreach (int delta in new[] { -64, -1, 1, 64 })
                Require(!roots.TryGetExactIntegerRoot(square + delta, 2, out root) && root.IsZero,
                    $"Reject a near-square at offset {delta} with a {rootBits}-bit root");
        }
    }
}
