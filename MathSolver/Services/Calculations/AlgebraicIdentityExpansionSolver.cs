using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Polynomial = MathSolver.Services.AlgebraicIdentityPolynomial;

namespace MathSolver.Services;

internal enum AlgebraicIdentityExpansionError
{
    None,
    MissingExpression,
    UnsupportedExpression,
    NumberOutOfRange,
    ResultOutOfRange
}

internal static class AlgebraicIdentityExpansionSolver
{
    private enum IdentityKind
    {
        SquareOfSum,
        SquareOfDifference,
        DifferenceOfSquares,
        CubeOfSum,
        CubeOfDifference,
        SumOfCubes,
        DifferenceOfCubes
    }

    private sealed record Match(IdentityKind Kind, Polynomial A, Polynomial B, bool ProductInput = false);

    internal static bool TryExpand(string? expression, CultureInfo culture,
        [NotNullWhen(true)] out AlgebraicIdentitySolution? solution, out AlgebraicIdentityExpansionError error)
    {
        solution = null;
        if (string.IsNullOrWhiteSpace(expression))
        {
            error = AlgebraicIdentityExpansionError.MissingExpression;
            return false;
        }

        error = AlgebraicIdentityExpansionError.UnsupportedExpression;
        if (!AlgebraicIdentityExpressionParser.TryParse(expression, out var parsed, out bool real, out bool literalOutOfRange))
        {
            if (literalOutOfRange)
                error = AlgebraicIdentityExpansionError.NumberOutOfRange;
            return false;
        }

        try
        {
            if (Identify(parsed) is not { } match)
                return false;

            solution = CreateSolution(match, real, culture.NumberFormat.NumberDecimalSeparator);
            error = AlgebraicIdentityExpansionError.None;
            return true;
        }
        catch (Polynomial.ComplexityLimitException)
        {
            return false;
        }
        catch (AlgebraicIdentityNumber.ResultOutOfRangeException)
        {
            error = AlgebraicIdentityExpansionError.ResultOutOfRange;
            return false;
        }
    }

    private static Match? Identify(IdentityExpression expression) => expression switch
    {
        IdentityExpression.Power { Base: IdentityExpression.Binary binomial, Exponent: 2 or 3 } power =>
            MatchBinomialPower(binomial, power.Exponent),
        IdentityExpression.Binary { Operator: '*' } product => MatchProduct(product),
        IdentityExpression.Binary { Operator: '+' or '-' } powers => MatchPowerPair(powers),
        _ => null
    };

    private static Match? MatchBinomialPower(IdentityExpression.Binary binomial, int degree)
    {
        IdentityKind? kind = (degree, binomial.Operator) switch
        {
            (2, '+') => IdentityKind.SquareOfSum,
            (2, '-') => IdentityKind.SquareOfDifference,
            (3, '+') => IdentityKind.CubeOfSum,
            (3, '-') => IdentityKind.CubeOfDifference,
            _ => null
        };
        return kind.HasValue
            ? new Match(kind.Value, Polynomial.Evaluate(binomial.Left), Polynomial.Evaluate(binomial.Right))
            : null;
    }

    private static Match? MatchPowerPair(IdentityExpression.Binary powers)
    {
        if (powers.Operator == '+')
            return TryMatchPowerPair(powers, 3, IdentityKind.SumOfCubes) ?? MatchSignedSquarePair(powers);

        // When a term is written as a cube, prefer cubes. If neither degree is explicit,
        // an expression that fits both (such as x^6 − y^6) uses the difference of squares.
        bool preferCubes = powers.Left is IdentityExpression.Power { Exponent: 3 } ||
            powers.Right is IdentityExpression.Power { Exponent: 3 };
        return preferCubes
            ? TryMatchPowerPair(powers, 3, IdentityKind.DifferenceOfCubes) ??
              TryMatchPowerPair(powers, 2, IdentityKind.DifferenceOfSquares)
            : TryMatchPowerPair(powers, 2, IdentityKind.DifferenceOfSquares) ??
              TryMatchPowerPair(powers, 3, IdentityKind.DifferenceOfCubes);
    }

    private static Match? TryMatchPowerPair(IdentityExpression.Binary powers, int degree, IdentityKind kind)
    {
        if (FindPowerBase(powers.Left, degree) is not { } a ||
            FindPowerBase(powers.Right, degree) is not { } b)
            return null;

        return new Match(kind, a, b);
    }

    private static Polynomial? FindPowerBase(IdentityExpression expression, int degree) =>
        expression is IdentityExpression.Power power && power.Exponent == degree
            ? Polynomial.Evaluate(power.Base)
            : Polynomial.Evaluate(expression).ExactMonomialRoot(degree);

    private static Match? MatchSignedSquarePair(IdentityExpression.Binary powers)
    {
        if (FindPowerBase(powers.Left, 2) is not { } a)
            return null;

        var b = powers.Right is IdentityExpression.Negated negated
            ? FindPowerBase(negated.Operand, 2)
            : Polynomial.Evaluate(powers.Right).ExactNegatedMonomialSquareRoot();
        return b is not null ? new Match(IdentityKind.DifferenceOfSquares, a, b) : null;
    }

    private static Match? MatchProduct(IdentityExpression.Binary product) =>
        TryMatchFactors(product.Left, product.Right, MatchSquareFactors) ??
        TryMatchFactors(product.Right, product.Left, MatchSquareFactors) ??
        TryMatchFactors(product.Left, product.Right, MatchCubeFactors) ??
        TryMatchFactors(product.Right, product.Left, MatchCubeFactors);

    private static Match? TryMatchFactors(IdentityExpression first, IdentityExpression second,
        Func<IdentityExpression, IdentityExpression, Match?> match)
    {
        try
        {
            return match(first, second);
        }
        catch (Polynomial.ComplexityLimitException)
        {
            // A speculative interpretation can exceed the limit while the other factor order fits.
            return null;
        }
    }

    private static Match? MatchSquareFactors(IdentityExpression first, IdentityExpression second)
    {
        if (first is not IdentityExpression.Binary { Operator: '+' or '-' } binomial)
            return null;

        var a = Polynomial.Evaluate(binomial.Left);
        var b = Polynomial.Evaluate(binomial.Right);
        var counterpart = Polynomial.Evaluate(second);
        if (binomial.Operator == '-')
            return a.Add(b).SameAs(counterpart)
                ? new Match(IdentityKind.DifferenceOfSquares, a, b, ProductInput: true)
                : null;

        if (a.Subtract(b).SameAs(counterpart))
            return new Match(IdentityKind.DifferenceOfSquares, a, b, ProductInput: true);
        if (b.Subtract(a).SameAs(counterpart))
            return new Match(IdentityKind.DifferenceOfSquares, b, a, ProductInput: true);
        return null;
    }

    private static Match? MatchCubeFactors(IdentityExpression first, IdentityExpression second)
    {
        if (first is not IdentityExpression.Binary { Operator: '+' or '-' } binomial)
            return null;
        var a = Polynomial.Evaluate(binomial.Left);
        var b = Polynomial.Evaluate(binomial.Right);
        var squares = a.Multiply(a).Add(b.Multiply(b));
        var product = a.Multiply(b);
        bool sum = binomial.Operator == '+';
        var expected = sum ? squares.Subtract(product) : squares.Add(product);
        return expected.SameAs(Polynomial.Evaluate(second))
            ? new Match(sum ? IdentityKind.SumOfCubes : IdentityKind.DifferenceOfCubes, a, b, ProductInput: true)
            : null;
    }

    private static AlgebraicIdentitySolution CreateSolution(Match match, bool real, string decimalSeparator)
    {
        var a = match.A;
        var b = match.B;
        var aSquared = a.Multiply(a);
        var bSquared = b.Multiply(b);
        var ab = a.Multiply(b);
        string left = Term(a);
        string right = Term(b);
        string leftBase = a.FormatOperand(decimalSeparator, asPowerBase: true);
        string rightBase = b.FormatOperand(decimalSeparator, asPowerBase: true);
        string leftSquare = leftBase + "²";
        string rightSquare = rightBase + "²";

        string Term(Polynomial value) => value.FormatOperand(decimalSeparator);
        AlgebraicIdentitySolution Row(AlgebraicIdentityDefinition definition, string substitution,
            string simplification, Polynomial answer, params (string Expression, Polynomial Value)[] terms)
        {
            var resultTerms = answer.GetResultTerms(real);
            var solution = new AlgebraicIdentitySolution(definition.TitleKey, definition.Formula,
                substitution, simplification, answer.Format(decimalSeparator, resultTerms));
            return solution with
            {
                ResultTerms = resultTerms,
                Methods = DescribeMethods(match, solution, aSquared, bSquared, ab, terms, decimalSeparator)
            };
        }
        string Relate(string powers, string factors) => match.ProductInput
            ? $"{factors} = {powers}"
            : $"{powers} = {factors}";

        switch (match.Kind)
        {
            case IdentityKind.SquareOfSum:
            {
                var twiceAb = ab.Scale(2);
                return Row(AlgebraicIdentityCatalog.SquareOfSum,
                    $"({left} + {right})² = {leftSquare} + 2 × {left} × {right} + {rightSquare}",
                    $"{Term(aSquared)} + {Term(twiceAb)} + {Term(bSquared)}",
                    aSquared.Add(twiceAb).Add(bSquared),
                    (leftSquare, aSquared), ($"2 × {left} × {right}", twiceAb), (rightSquare, bSquared));
            }
            case IdentityKind.SquareOfDifference:
            {
                var twiceAb = ab.Scale(2);
                return Row(AlgebraicIdentityCatalog.SquareOfDifference,
                    $"({left} − {right})² = {leftSquare} − 2 × {left} × {right} + {rightSquare}",
                    $"{Term(aSquared)} − {Term(twiceAb)} + {Term(bSquared)}",
                    aSquared.Subtract(twiceAb).Add(bSquared),
                    (leftSquare, aSquared), ($"2 × {left} × {right}", twiceAb), (rightSquare, bSquared));
            }
            case IdentityKind.DifferenceOfSquares:
                return Row(AlgebraicIdentityCatalog.DifferenceOfSquares,
                    Relate($"{leftSquare} − {rightSquare}", $"({left} − {right}) × ({left} + {right})"),
                    $"{Term(aSquared)} − {Term(bSquared)}", aSquared.Subtract(bSquared),
                    (leftSquare, aSquared), (rightSquare, bSquared));
        }

        var aCubed = aSquared.Multiply(a);
        var bCubed = bSquared.Multiply(b);
        string leftCube = leftBase + "³";
        string rightCube = rightBase + "³";
        switch (match.Kind)
        {
            case IdentityKind.CubeOfSum:
            {
                var first = ab.Multiply(a).Scale(3);
                var second = ab.Multiply(b).Scale(3);
                return Row(AlgebraicIdentityCatalog.CubeOfSum,
                    $"({left} + {right})³ = {leftCube} + 3 × {leftSquare} × {right} + 3 × {left} × {rightSquare} + {rightCube}",
                    $"{Term(aCubed)} + {Term(first)} + {Term(second)} + {Term(bCubed)}",
                    aCubed.Add(first).Add(second).Add(bCubed),
                    (leftCube, aCubed), ($"3 × {leftSquare} × {right}", first),
                    ($"3 × {left} × {rightSquare}", second), (rightCube, bCubed));
            }
            case IdentityKind.CubeOfDifference:
            {
                var first = ab.Multiply(a).Scale(3);
                var second = ab.Multiply(b).Scale(3);
                return Row(AlgebraicIdentityCatalog.CubeOfDifference,
                    $"({left} − {right})³ = {leftCube} − 3 × {leftSquare} × {right} + 3 × {left} × {rightSquare} − {rightCube}",
                    $"{Term(aCubed)} − {Term(first)} + {Term(second)} − {Term(bCubed)}",
                    aCubed.Subtract(first).Add(second).Subtract(bCubed),
                    (leftCube, aCubed), ($"3 × {leftSquare} × {right}", first),
                    ($"3 × {left} × {rightSquare}", second), (rightCube, bCubed));
            }
            case IdentityKind.SumOfCubes:
                return Row(AlgebraicIdentityCatalog.SumOfCubes,
                    Relate($"{leftCube} + {rightCube}", $"({left} + {right}) × ({leftSquare} − {left} × {right} + {rightSquare})"),
                    $"{Term(aCubed)} + {Term(bCubed)}", aCubed.Add(bCubed),
                    (leftCube, aCubed), (rightCube, bCubed));
            case IdentityKind.DifferenceOfCubes:
                return Row(AlgebraicIdentityCatalog.DifferenceOfCubes,
                    Relate($"{leftCube} − {rightCube}", $"({left} − {right}) × ({leftSquare} + {left} × {right} + {rightSquare})"),
                    $"{Term(aCubed)} − {Term(bCubed)}", aCubed.Subtract(bCubed),
                    (leftCube, aCubed), (rightCube, bCubed));
            default:
                throw new InvalidOperationException("Unknown algebraic identity.");
        }
    }

    private static AlgebraicIdentityMethod[] DescribeMethods(Match match, AlgebraicIdentitySolution solution,
        Polynomial aSquared, Polynomial bSquared, Polynomial ab,
        (string Expression, Polynomial Value)[] terms, string separator)
    {
        var a = match.A;
        var b = match.B;
        bool factorization = !match.ProductInput &&
            match.Kind is IdentityKind.DifferenceOfSquares or IdentityKind.SumOfCubes or IdentityKind.DifferenceOfCubes;
        var identity = new List<AlgebraicIdentityStep>
        {
            new("Identify", $"a = {a.Format(separator)}", $"b = {b.Format(separator)}"),
            new("Apply", solution.Formula, solution.Substitution)
        };
        var primary = new AlgebraicIdentityMethod(factorization ? "Factorization" : "Identity", identity);
        if (!factorization)
        {
            identity.Add(new("EvaluateTerms", terms.Select(term => $"{term.Expression} = {term.Value.Format(separator)}").ToArray()));
            if (solution.Simplification != solution.Answer)
                identity.Add(new("Combine", $"{solution.Simplification} = {solution.Answer}"));
        }

        try
        {
            var negativeB = b.Scale(-1);
            Polynomial[] sum = [a, b];
            Polynomial[] difference = [a, negativeB];
            var distribution = new List<AlgebraicIdentityStep>();
            switch (match.Kind)
            {
                case IdentityKind.SquareOfSum:
                    Distribute(sum, sum, solution.Answer, separator, distribution);
                    break;
                case IdentityKind.SquareOfDifference:
                    Distribute(difference, difference, solution.Answer, separator, distribution);
                    break;
                case IdentityKind.CubeOfSum:
                case IdentityKind.CubeOfDifference:
                {
                    bool isSum = match.Kind == IdentityKind.CubeOfSum;
                    var binomial = isSum ? sum : difference;
                    string factor = FormatGroup(binomial, separator);
                    distribution.Add(new("RepeatFactors", $"{factor}³ = {factor} × {factor} × {factor}"));
                    var crossTerm = ab.Scale(isSum ? 2 : -2);
                    Polynomial[] square = [aSquared, crossTerm, bSquared];
                    string squareResult = aSquared.Add(crossTerm).Add(bSquared).Format(separator);
                    Distribute(binomial, binomial, squareResult, separator, distribution);
                    Distribute(square, binomial, solution.Answer, separator, distribution);
                    break;
                }
                default:
                {
                    (Polynomial[] first, Polynomial[] second) = match.Kind switch
                    {
                        IdentityKind.DifferenceOfSquares => (difference, sum),
                        IdentityKind.SumOfCubes => (sum, new[] { aSquared, ab.Scale(-1), bSquared }),
                        _ => (difference, new[] { aSquared, ab, bSquared })
                    };
                    if (factorization)
                    {
                        if (match.Kind != IdentityKind.DifferenceOfSquares)
                        {
                            identity.Add(new("EvaluateTerms",
                                $"{a.FormatOperand(separator, asPowerBase: true)}² = {aSquared.Format(separator)}",
                                $"{a.FormatOperand(separator)} × {b.FormatOperand(separator)} = {ab.Format(separator)}",
                                $"{b.FormatOperand(separator, asPowerBase: true)}² = {bSquared.Format(separator)}"));
                        }
                        string factors = $"{FormatGroup(first, separator)} × {FormatGroup(second, separator)}";
                        identity.Add(new("Factor", $"{solution.Answer} = {factors}"));
                    }
                    Distribute(first, second, solution.Answer, separator, distribution);
                    break;
                }
            }
            return [primary, new(factorization ? "VerifyFactors" : "Distribute", distribution)];
        }
        catch (Polynomial.ComplexityLimitException)
        {
            // The identity may fit even if an intermediate term of the alternate method exceeds the solver limits.
            return [primary];
        }
    }

    private static string FormatGroup(Polynomial[] terms, string separator) =>
        $"({FormatSum(terms, separator)})";

    private static string FormatSum(IEnumerable<Polynomial> terms, string separator)
    {
        var operands = terms.Select(term => term.FormatOperand(separator)).ToArray();
        string sum = UnwrapNegative(operands[0]);
        foreach (string operand in operands.Skip(1))
        {
            string signed = UnwrapNegative(operand);
            sum += signed[0] == '−' ? $" − {signed[1..]}" : $" + {signed}";
        }
        return sum;

        static string UnwrapNegative(string operand) =>
            operand.StartsWith("(−", StringComparison.Ordinal) && operand.IndexOf(' ') < 0 ? operand[1..^1] : operand;
    }

    private static void Distribute(Polynomial[] left, Polynomial[] right, string answer, string separator,
        List<AlgebraicIdentityStep> steps)
    {
        string leftGroup = FormatGroup(left, separator);
        string rightGroup = FormatGroup(right, separator);
        var products = new List<Polynomial>(left.Length * right.Length);
        var lines = new List<string>(left.Length);
        foreach (var term in left)
        {
            string multiplier = term.FormatOperand(separator);
            var row = right.Select(term.Multiply).ToArray();
            products.AddRange(row);
            string individualProducts = string.Join(" + ",
                right.Select(factor => $"{multiplier} × {factor.FormatOperand(separator)}"));
            lines.Add($"{multiplier} × {rightGroup} = {individualProducts} = {FormatSum(row, separator)}");
        }
        steps.Add(new("MultiplyTerms", lines.ToArray()));
        string source = $"{leftGroup} × {rightGroup}";
        string unsimplified = FormatSum(products, separator);
        var reduction = new List<string>();
        if (unsimplified != answer)
            reduction.Add($"{source} = {unsimplified}");
        reduction.AddRange(Polynomial.GroupLikeTerms(products)
            .Select(group => $"{FormatSum(group.Terms, separator)} = {group.Sum.Format(separator)}"));
        reduction.Add($"{source} = {answer}");
        steps.Add(new("Combine", reduction.ToArray()));
    }
}
