using System.Globalization;
using System.Numerics;
using MathSolver.Numerics;
using MathSolver.Services;

namespace MathSolver.Tests;

internal static partial class PuzzleTests
{
    internal static void CheckAlgebraicIdentities()
    {
        var english = CultureInfo.GetCultureInfo("en-US");
        var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        var integer = Solve("3", "2", english);
        Require(integer.Select(row => row.Answer).SequenceEqual(["25", "1", "5", "125", "1", "35", "19"]),
            "All seven identities should be solved in the textbook order.");
        Require(integer[3].ResultTerms.Single() is { Integer: { } cubeValue, Real: null } && cubeValue == 125,
            "Integer inputs must produce a BigInteger result.");
        Require(integer[0].TitleKey == "Formula.AlgebraicIdentities.SquareOfSum" &&
            integer[6].TitleKey == "Formula.AlgebraicIdentities.DifferenceOfCubes", "Identity titles should match the reference tab.");
        Require(integer[2].Formula == "a² − b² = (a − b)(a + b)" && integer[2].Simplification == "1 × 5",
            "The difference of squares should show the evaluated factors.");
        Require(integer[5].Simplification == "5 × 7" && integer[6].Simplification == "1 × 19",
            "The sum and the difference of cubes must use the correct signs for the cross term.");

        var signed = Solve(" 2,5 ", "−.5", vietnamese);
        Require(signed.Select(row => row.Answer).SequenceEqual(["4", "9", "6", "8", "27", "15,5", "15,75"]),
            "Signed decimal results should remain exact and use the selected language's decimal separator.");
        Require(signed[6].ResultTerms.Single() is { Integer: null, Real: { } realDifference } &&
            realDifference == OctoDouble.FromDecimal(15.75m) && signed[0].ResultTerms.Single().Real == new OctoDouble(4),
            "A decimal input must produce an OctoDouble result even if the answer is a whole number.");
        Require(signed[0].Substitution.Contains("(−0,5)²", StringComparison.Ordinal) &&
            signed[0].Simplification == "6,25 + (−2,5) + 0,25", "Negative substitutions must retain their signs unambiguously.");
        foreach (var row in integer.Concat(signed))
        {
            var expected = RationalExpressionEngine.Shared.EvaluateComposite(row.Answer).Result;
            var writtenSteps = row.Substitution.Split(" = ").Append(row.Simplification).ToArray();
            Require(writtenSteps.Length == 3 &&
                writtenSteps.All(step => RationalExpressionEngine.Shared.EvaluateComposite(step).Result == expected),
                $"Every worked line of {row.TitleKey} should evaluate to the displayed answer.");
        }
        Require(Solve("−2.5", "+.5", english)[3].Answer == "−8" &&
            Solve("0", "0", english).All(row => row.Answer == "0"), "Negative odd powers and zero must be exact.");
        Require(Solve("2.", "-0,000", english)[0].Answer == "4", "Trailing separators and signed zero should parse.");
        Require(Solve("000" + Int128.MaxValue, "0", english)[0].ResultTerms.Single().Integer ==
            BigInteger.Pow((BigInteger)Int128.MaxValue, 2), "Leading zeroes must not change the range check.");

        string large = Int128.MaxValue.ToString(CultureInfo.InvariantCulture);
        string cube = BigInteger.Pow(BigInteger.Parse(large, CultureInfo.InvariantCulture), 3).ToString(CultureInfo.InvariantCulture);
        Require(Solve(large, "0", english)[3].Answer == cube, "A large input should not overflow a fixed-precision type.");
        string tiny = "." + new string('0', 27) + "1";
        Require(Solve(tiny, "0", english)[3].Answer == "0." + new string('0', 83) + "1",
            "A tiny decimal cube should retain all significant digits.");
        string minimum = Int128.MinValue.ToString(CultureInfo.InvariantCulture);
        Require(Solve(minimum, "0", english)[3].Answer ==
            BigInteger.Pow((BigInteger)Int128.MinValue, 3).ToString(CultureInfo.InvariantCulture).Replace('-', '−'),
            "Int128.MinValue must be accepted and its cube must remain exact.");
        string maximumDecimal = decimal.MaxValue.ToString(CultureInfo.InvariantCulture);
        Require(Solve(maximumDecimal + ".0", "0", english)[3].Answer ==
            BigInteger.Pow(BigInteger.Parse(maximumDecimal, CultureInfo.InvariantCulture), 3).ToString(CultureInfo.InvariantCulture),
            "Decimal.MaxValue must be accepted and its cube must exceed the input range safely.");

        string Display(string equation, CultureInfo culture, bool full = false) =>
            MathNumberDisplay.Format(equation, culture.NumberFormat.NumberDecimalSeparator, full);
        Require(Display("−123456789012345678", english) == "−123456789012345678" &&
            Display("1234567890,12345678", vietnamese) == "1234567890,12345678",
            "Numbers with exactly 18 digits should remain unchanged.");
        Require(Display("1000000000000000000x²", english) == "(10¹⁸)x²" &&
            Display("a = 0,000000000000000001", vietnamese) == "a = 10⁻¹⁸",
            "Exact powers of ten, including tiny decimals and polynomial coefficients, need no approximation marker.");
        Require(Display("a = 1234567890123456789", english) == "a ≈ 1.23456789012 × 10¹⁸" &&
            Display("−1234567890,123456789", vietnamese) == "≈ −1,23456789012 × 10⁹",
            "The compact view should flag discarded digits and retain the localized decimal separator.");
        Require(Display(cube, english, full: true) == cube && Display(cube, english).Length < cube.Length,
            "The full display preference should retain the exact BigInteger answer.");
        const string expansionDraft = "(1234567890123456789x + ,0000000000000000001";
        Require(MathNumberDisplay.FormatInput(expansionDraft, ",", false) == "≈ ((1,23456789012 × 10¹⁸)x + 10⁻¹⁹" &&
            MathNumberDisplay.FormatInput(expansionDraft, ",", true) == expansionDraft,
            "Incomplete algebraic inputs should abbreviate individual numbers and preserve the exact draft in full mode.");

        CheckError(null, "1", AlgebraicIdentityInputError.MissingA);
        CheckError("1", " ", AlgebraicIdentityInputError.MissingB);
        CheckError("1/2", "1", AlgebraicIdentityInputError.InvalidA);
        Require(Solve("1,000,000,000", "1,000.50", english)[0].Answer ==
            Solve("1000000000", "1000.50", english)[0].Answer,
            "Grouped coefficient input should retain its numeric value and support decimal fractions.");
        CheckError("1", "1,00.50", AlgebraicIdentityInputError.InvalidB);
        CheckError("1", "1 000", AlgebraicIdentityInputError.InvalidB);
        CheckError("1", "+.", AlgebraicIdentityInputError.InvalidB);
        CheckError(((BigInteger)Int128.MaxValue + 1).ToString(CultureInfo.InvariantCulture), "1", AlgebraicIdentityInputError.InvalidA);
        CheckError("1", ((BigInteger)Int128.MinValue - 1).ToString(CultureInfo.InvariantCulture), AlgebraicIdentityInputError.InvalidB);
        CheckError("79228162514264337593543950336.0", "1", AlgebraicIdentityInputError.InvalidA);
        CheckError("1", "." + new string('0', 28) + "1", AlgebraicIdentityInputError.InvalidB);

        foreach (string draft in new[] { "", "-", "+", "−.", ",", "2.", large, minimum, maximumDecimal + ".0", tiny })
            Require(AlgebraicIdentityNumber.CanEditCoefficient(draft), $"Editing should permit the coefficient draft {draft}.");
        foreach (string draft in new[] { "170141183460469231731687303715884105728", "−170141183460469231731687303715884105729",
                     "79228162514264337593543950336.0", "." + new string('0', 28) + "1", "1,2.3", "2x" })
            Require(!AlgebraicIdentityNumber.CanEditCoefficient(draft), $"Editing should reject the coefficient draft {draft}.");

        foreach (var (previous, next, expected, cursor) in new[]
        {
            ("100", "1000", "1,000", 5), ("1,000", "1,0000", "10,000", 6),
            ("12,345", "12,45", "1,245", 3), ("1,234", "1234", "1,234", 1),
            ("1,234", "1,234,567", "1,234,567", 9), ("1,000", "1,000,", "1,000.", 6),
            ("", "0,125", "0.125", 5), ("", "-1,000.50", "-1,000.50", 9),
            ("", "−170,141,183,460,469,231,731,687,303,715,884,105,728",
                "-170,141,183,460,469,231,731,687,303,715,884,105,728", 52)
        })
        {
            Require(AlgebraicIdentityNumber.TryFormatCoefficientEdit(previous, next, out string formatted, out int caret) &&
                formatted == expected && caret == cursor, $"Wrong coefficient edit or caret for {previous} -> {next}.");
        }
        Require(!AlgebraicIdentityNumber.TryFormatCoefficientEdit("", "170,141,183,460,469,231,731,687,303,715,884,105,728",
            out _, out _), "Grouping must not bypass the positive Int128 limit.");

        static AlgebraicIdentitySolution[] Solve(string a, string b, CultureInfo culture)
        {
            Require(AlgebraicIdentitySolver.TrySolve(a, b, culture, out var solutions, out var error) &&
                error == AlgebraicIdentityInputError.None && solutions.Length == 7, $"Expected seven solutions for {a}, {b}.");
            return solutions;
        }

        void CheckError(string? a, string? b, AlgebraicIdentityInputError expected)
        {
            Require(!AlgebraicIdentitySolver.TrySolve(a, b, english, out var solutions, out var error) &&
                error == expected && solutions.Length == 0, $"Expected {expected} for {a}, {b}.");
        }
    }
}
