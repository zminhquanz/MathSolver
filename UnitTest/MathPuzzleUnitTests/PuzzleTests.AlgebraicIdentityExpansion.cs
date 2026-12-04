using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using MathSolver.Numerics;
using MathSolver.Services;

namespace MathSolver.Tests;

internal static partial class PuzzleTests
{
    internal static void CheckAlgebraicIdentityExpansion()
    {
        var english = CultureInfo.GetCultureInfo("en-US");
        var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        var cases = new (string Input, AlgebraicIdentityDefinition Identity, string Answer)[]
        {
            ("(4x + 2) ^ 2", AlgebraicIdentityCatalog.SquareOfSum, "16x² + 16x + 4"),
            ("(4x − 2)²", AlgebraicIdentityCatalog.SquareOfDifference, "16x² − 16x + 4"),
            ("(4x - 2)(2 + 4x)", AlgebraicIdentityCatalog.DifferenceOfSquares, "16x² − 4"),
            ("(2x + 3)³", AlgebraicIdentityCatalog.CubeOfSum, "8x³ + 36x² + 54x + 27"),
            ("(2x - 3)^3", AlgebraicIdentityCatalog.CubeOfDifference, "8x³ − 36x² + 54x − 27"),
            ("(2x + 3)(4x² − 6x + 9)", AlgebraicIdentityCatalog.SumOfCubes, "8x³ + 27"),
            ("(4x² + 6x + 9) × (2x − 3)", AlgebraicIdentityCatalog.DifferenceOfCubes, "8x³ − 27"),
            ("16x² - 4", AlgebraicIdentityCatalog.DifferenceOfSquares, "16x² − 4"),
            ("(x + 2)(−x + 2)", AlgebraicIdentityCatalog.DifferenceOfSquares, "−x² + 4"),
            ("x² + (−4)", AlgebraicIdentityCatalog.DifferenceOfSquares, "x² − 4"),
            ("x² + (−4y²)", AlgebraicIdentityCatalog.DifferenceOfSquares, "x² − 4y²"),
            ("8x³ + 27", AlgebraicIdentityCatalog.SumOfCubes, "8x³ + 27"),
            ("(2x)^3 - 3³", AlgebraicIdentityCatalog.DifferenceOfCubes, "8x³ − 27"),
            ("((x^10)^4 + (x^10)^2 + 1)((x^10)^2 − 1)", AlgebraicIdentityCatalog.DifferenceOfCubes, "x^60 − 1"),
            ("(x^2+y)^2", AlgebraicIdentityCatalog.SquareOfSum, "x^4 + 2x²y + y²"),
            ("((x+1)+(x-1))²", AlgebraicIdentityCatalog.SquareOfSum, "4x²"),
            ("(x + (-x))²", AlgebraicIdentityCatalog.SquareOfSum, "0"),
            ("(2x - 2x)^3", AlgebraicIdentityCatalog.CubeOfDifference, "0"),
            ("(−x + 2)^2", AlgebraicIdentityCatalog.SquareOfSum, "x² − 4x + 4"),
        };

        foreach (var (input, identity, answer) in cases)
        {
            Require(AlgebraicIdentityExpansionSolver.TryExpand(input, english, out var solution, out var error) &&
                solution is not null && error == AlgebraicIdentityExpansionError.None &&
                solution.TitleKey == identity.TitleKey && solution.Formula == identity.Formula &&
                solution.Answer == answer && solution.Substitution.Contains(" = ", StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(solution.Simplification),
                $"Expected {identity.TitleKey} and {answer} for {input}, found {solution} ({error}).");
            Require(solution!.Methods.Count == 2 &&
                solution.Methods[0].Steps[0].MathLines[0].StartsWith("a = ", StringComparison.Ordinal) &&
                solution.Methods[1].Steps[^1].MathLines[^1].EndsWith(" = " + answer, StringComparison.Ordinal),
                $"Expected identification and a distributive derivation of {answer} for {input}.");
            var equations = solution.Methods.SelectMany(method => method.Steps)
                .Where(step => step.TitleKey != "Identify").SelectMany(step => step.MathLines);
            foreach (string equation in equations)
            {
                // The displayed polynomial may contain exponents above the parser's input limit of 16.
                if (Regex.IsMatch(equation, @"\^(?:1[7-9]|[2-9][0-9])"))
                    continue;

                AlgebraicIdentityPolynomial? first = null;
                foreach (string expression in equation.Split(" = "))
                {
                    Require(AlgebraicIdentityExpressionParser.TryParse(expression, out var parsed),
                        $"Could not read a worked equation for {input}: {equation}");
                    var polynomial = AlgebraicIdentityPolynomial.Evaluate(parsed!);
                    first ??= polynomial;
                    Require(first.SameAs(polynomial), $"Incorrect worked equation for {input}: {equation}");
                }
            }
        }

        Require(AlgebraicIdentityExpansionSolver.TryExpand("(5x − 3)^3", english, out var cube, out _) &&
            cube is not null && cube.Methods[0].Steps.SelectMany(step => step.MathLines)
                .Contains("3 × (5x)² × 3 = 225x²") &&
            cube.Methods[1].Steps.SelectMany(step => step.MathLines)
                .Contains("(5x − 3) × (5x − 3) = 25x² − 30x + 9") &&
            cube.Methods[1].Steps.SelectMany(step => step.MathLines).Contains("−15x − 15x = −30x"),
            "A detailed cube solution must show the cross term, like terms and the intermediate square.");

        Require(AlgebraicIdentityExpansionSolver.TryExpand("8x³ + 27", english, out var factored, out _) &&
            factored is not null && factored.Methods[0].Steps.SelectMany(step => step.MathLines)
                .Contains("8x³ + 27 = (2x + 3) × (4x² − 6x + 9)"),
            "A sum of cubes entered in expanded form must show its factored form.");

        Require(AlgebraicIdentityExpansionSolver.TryExpand("(0,5x + .2)²", vietnamese, out var decimalResult, out _) &&
            decimalResult is not null && decimalResult.Answer == "0,25x² + 0,2x + 0,04" &&
            decimalResult.ResultTerms is [{ Variables: "xx", Integer: null, Real: { } squared }, ..] &&
            squared == OctoDouble.FromDecimal(0.25m),
            "Exact coefficients should use the selected decimal notation.");

        Require(!AlgebraicIdentityExpansionSolver.TryExpand("  ", english, out _, out var missing) &&
            missing == AlgebraicIdentityExpansionError.MissingExpression, "Empty input needs a distinct error.");
        foreach (string input in new[] { "x + 2", "(x + 2)^4", "(x+2)(x-3)", "x^2 + 9", "7x³ - 6",
                     "((x+1)^2", "4 x / 2", "(1 2 + x)^2", new string('x', 513) })
        {
            Require(!AlgebraicIdentityExpansionSolver.TryExpand(input, english, out var unsupported, out var error) &&
                unsupported is null && error == AlgebraicIdentityExpansionError.UnsupportedExpression,
                $"Unsupported input should be rejected without a partial answer: {input}");
        }
        Require(!AlgebraicIdentityExpansionSolver.TryExpand("(170141183460469231731687303715884105728x + 1)^2",
            english, out _, out var integerRange) && integerRange == AlgebraicIdentityExpansionError.NumberOutOfRange,
            "A positive coefficient above Int128.MaxValue must be rejected with a range error.");
        Require(AlgebraicIdentityExpansionSolver.TryExpand("(-170141183460469231731687303715884105728x + 1)^2",
            english, out var negativeBoundary, out _) &&
            negativeBoundary.ResultTerms[0].Integer == BigInteger.Pow((BigInteger)Int128.MinValue, 2),
            "Int128.MinValue must work as a negative coefficient with a BigInteger result.");
        Require(!AlgebraicIdentityExpansionSolver.TryExpand("(x + 79228162514264337593543950336.0)^2",
            english, out _, out var decimalRange) && decimalRange == AlgebraicIdentityExpansionError.NumberOutOfRange,
            "A literal above Decimal.MaxValue must be rejected.");
        Require(!AlgebraicIdentityExpansionSolver.TryExpand("(x + (79228162514264337593543950335.0)^16)^2",
            english, out _, out var resultRange) && resultRange == AlgebraicIdentityExpansionError.ResultOutOfRange,
            "A decimal result above the OctoDouble range must report its own error.");

        var scaledRatio = AlgebraicIdentityNumber.CreateResult("x", -(BigInteger.One << 1600),
            BigInteger.One << 1500, real: true);
        Require(scaledRatio.Real == OctoDouble.FromBigInteger(-(BigInteger.One << 100)),
            "Forming the OctoDouble result must not overflow independently on the numerator or denominator.");

        foreach (string draft in new[] { "", "(4x + ", "(0,5x + .", "(4x + 2)^",
                     "(-170141183460469231731687303715884105728x + 1)^2",
                     "(x + " + Int128.MaxValue.ToString(CultureInfo.InvariantCulture), "(x + 2)²" })
            Require(AlgebraicIdentityExpressionParser.CanEdit(draft), $"Editing should permit {draft}.");
        foreach (string draft in new[] { "(170141183460469231731687303715884105728x + ",
                     "(x − 170141183460469231731687303715884105728",
                     "(x + 79228162514264337593543950336.0",
                     "(x + ." + new string('0', 28) + "1",
                     "(x + ) + 170141183460469231731687303715884105728" })
            Require(!AlgebraicIdentityExpressionParser.CanEdit(draft), $"Editing should reject {draft}.");
    }
}
