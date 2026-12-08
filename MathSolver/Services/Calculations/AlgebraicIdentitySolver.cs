using MathSolver.Numerics;
using System.Globalization;
using System.Numerics;

namespace MathSolver.Services;

internal enum AlgebraicIdentityInputError
{
    None,
    MissingA,
    MissingB,
    InvalidA,
    InvalidB
}

internal sealed record AlgebraicIdentitySolution(
    string TitleKey, string Formula, string Substitution, string Simplification, string Answer)
{
    internal IReadOnlyList<AlgebraicIdentityMethod> Methods { get; init; } = [];
    internal IReadOnlyList<AlgebraicIdentityResultTerm> ResultTerms { get; init; } = [];
}

internal sealed record AlgebraicIdentityMethod(string TitleKey, IReadOnlyList<AlgebraicIdentityStep> Steps);
internal sealed record AlgebraicIdentityStep(string TitleKey, params string[] MathLines);

internal static class AlgebraicIdentitySolver
{
    internal static bool TrySolve(string? a, string? b, CultureInfo culture,
        out AlgebraicIdentitySolution[] solutions, out AlgebraicIdentityInputError error)
    {
        solutions = [];
        if (string.IsNullOrWhiteSpace(a))
        {
            error = AlgebraicIdentityInputError.MissingA;
            return false;
        }
        if (!AlgebraicIdentityNumber.TryReadCoefficient(a, out BigInteger aDigits, out int aPlaces, out bool realA))
        {
            error = AlgebraicIdentityInputError.InvalidA;
            return false;
        }
        if (string.IsNullOrWhiteSpace(b))
        {
            error = AlgebraicIdentityInputError.MissingB;
            return false;
        }
        if (!AlgebraicIdentityNumber.TryReadCoefficient(b, out BigInteger bDigits, out int bPlaces, out bool realB))
        {
            error = AlgebraicIdentityInputError.InvalidB;
            return false;
        }

        // Use a common scale so addition and multiplication remain exact, including long decimals.
        int places = Math.Max(aPlaces, bPlaces);
        BigInteger scale = SmallDecimalPowers.Get(places);
        BigInteger scaledA = aDigits * SmallDecimalPowers.Get(places - aPlaces);
        BigInteger scaledB = bDigits * SmallDecimalPowers.Get(places - bPlaces);
        solutions = Solve(scaledA, scaledB, scale, realA || realB, culture.NumberFormat.NumberDecimalSeparator);
        error = AlgebraicIdentityInputError.None;
        return true;
    }

    private static AlgebraicIdentitySolution[] Solve(BigInteger a, BigInteger b, BigInteger scale,
        bool real, string decimalSeparator)
    {
        BigInteger sum = a + b;
        BigInteger difference = a - b;
        BigInteger aSquared = a * a;
        BigInteger bSquared = b * b;
        BigInteger product = a * b;
        BigInteger twiceProduct = 2 * product;
        BigInteger threeASquaredB = 3 * aSquared * b;
        BigInteger threeABSquared = 3 * a * bSquared;
        BigInteger aCubed = aSquared * a;
        BigInteger bCubed = bSquared * b;
        BigInteger sumOfCubesFactor = aSquared - product + bSquared;
        BigInteger differenceOfCubesFactor = aSquared + product + bSquared;

        BigInteger squaredScale = scale * scale;
        BigInteger cubedScale = squaredScale * scale;
        string Format(BigInteger value, BigInteger divisor) =>
            RationalDecimalFormatter.Format(value, divisor, maxRepeatingDecimalPlaces: 0)
                .Replace(".", decimalSeparator, StringComparison.Ordinal).Replace('-', '−');
        string Operand(BigInteger value, BigInteger divisor)
        {
            string text = Format(value, divisor);
            return value.Sign < 0 ? $"({text})" : text;
        }

        string left = Operand(a, scale);
        string right = Operand(b, scale);
        string sumTerm = Operand(sum, scale);
        string differenceTerm = Operand(difference, scale);
        string aSquare = Format(aSquared, squaredScale);
        string bSquare = Format(bSquared, squaredScale);
        string doubleProduct = Operand(twiceProduct, squaredScale);
        string aCube = Operand(aCubed, cubedScale);
        string bCube = Operand(bCubed, cubedScale);
        string firstCrossTerm = Operand(threeASquaredB, cubedScale);
        string secondCrossTerm = Operand(threeABSquared, cubedScale);

        AlgebraicIdentitySolution Row(AlgebraicIdentityDefinition definition, string substitution,
            string simplification, BigInteger answer, BigInteger divisor)
        {
            var result = AlgebraicIdentityNumber.CreateResult(string.Empty, answer, divisor, real);
            string sign = result.Sign < 0 ? "−" : string.Empty;
            return new(definition.TitleKey, definition.Formula, substitution, simplification,
                sign + result.FormatMagnitude(answer, divisor, decimalSeparator))
            {
                ResultTerms = new[] { result }
            };
        }

        return
        [
            Row(AlgebraicIdentityCatalog.SquareOfSum,
                $"({left} + {right})² = {left}² + 2 × {left} × {right} + {right}²",
                $"{aSquare} + {doubleProduct} + {bSquare}", sum * sum, squaredScale),
            Row(AlgebraicIdentityCatalog.SquareOfDifference,
                $"({left} − {right})² = {left}² − 2 × {left} × {right} + {right}²",
                $"{aSquare} − {doubleProduct} + {bSquare}", difference * difference, squaredScale),
            Row(AlgebraicIdentityCatalog.DifferenceOfSquares,
                $"{left}² − {right}² = ({left} − {right}) × ({left} + {right})",
                $"{differenceTerm} × {sumTerm}", difference * sum, squaredScale),
            Row(AlgebraicIdentityCatalog.CubeOfSum,
                $"({left} + {right})³ = {left}³ + 3 × {left}² × {right} + 3 × {left} × {right}² + {right}³",
                $"{aCube} + {firstCrossTerm} + {secondCrossTerm} + {bCube}", sum * sum * sum, cubedScale),
            Row(AlgebraicIdentityCatalog.CubeOfDifference,
                $"({left} − {right})³ = {left}³ − 3 × {left}² × {right} + 3 × {left} × {right}² − {right}³",
                $"{aCube} − {firstCrossTerm} + {secondCrossTerm} − {bCube}", difference * difference * difference, cubedScale),
            Row(AlgebraicIdentityCatalog.SumOfCubes,
                $"{left}³ + {right}³ = ({left} + {right}) × ({left}² − {left} × {right} + {right}²)",
                $"{sumTerm} × {Operand(sumOfCubesFactor, squaredScale)}", sum * sumOfCubesFactor, cubedScale),
            Row(AlgebraicIdentityCatalog.DifferenceOfCubes,
                $"{left}³ − {right}³ = ({left} − {right}) × ({left}² + {left} × {right} + {right}²)",
                $"{differenceTerm} × {Operand(differenceOfCubesFactor, squaredScale)}", difference * differenceOfCubesFactor, cubedScale)
        ];
    }
}
