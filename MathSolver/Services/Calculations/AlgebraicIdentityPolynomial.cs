using System.Numerics;
using System.Text;
using MathSolver.Models;
using MathSolver.Services.Core;

namespace MathSolver.Services;

// A term key contains its variables in sorted order, once per power (for example, xxy is x²y).
internal sealed class AlgebraicIdentityPolynomial
{
    private const int MaximumDegree = 64;
    private const int MaximumTerms = 128;
    private const int MaximumCoefficientBits = 4096;
    private static readonly PowerRootEngine Roots = new();
    private static readonly ReducedFraction One = new(BigInteger.One, BigInteger.One);
    private readonly Dictionary<string, ReducedFraction> _terms = new(StringComparer.Ordinal);

    internal sealed class ComplexityLimitException : Exception;

    internal static AlgebraicIdentityPolynomial Evaluate(IdentityExpression expression) => expression switch
    {
        IdentityExpression.Constant constant => FromTerm(string.Empty, constant.Value),
        IdentityExpression.Variable variable => FromTerm(variable.Name.ToString(), One),
        IdentityExpression.Negated negated => Evaluate(negated.Operand).Scale(-1),
        IdentityExpression.Binary { Operator: '+' } sum => Evaluate(sum.Left).Add(Evaluate(sum.Right)),
        IdentityExpression.Binary { Operator: '-' } difference => Evaluate(difference.Left).Subtract(Evaluate(difference.Right)),
        IdentityExpression.Binary { Operator: '*' } product => Evaluate(product.Left).Multiply(Evaluate(product.Right)),
        IdentityExpression.Power power => Evaluate(power.Base).Power(power.Exponent),
        _ => throw new InvalidOperationException("Unsupported identity expression node.")
    };

    internal AlgebraicIdentityPolynomial Add(AlgebraicIdentityPolynomial other) => Add(other, 1);

    internal AlgebraicIdentityPolynomial Subtract(AlgebraicIdentityPolynomial other) => Add(other, -1);

    private AlgebraicIdentityPolynomial Add(AlgebraicIdentityPolynomial other, int sign)
    {
        var sum = new AlgebraicIdentityPolynomial();
        foreach (var (key, coefficient) in _terms)
            sum._terms.Add(key, coefficient);
        foreach (var (key, coefficient) in other._terms)
            sum.Accumulate(key, Signed(coefficient, sign));
        return sum;
    }

    internal AlgebraicIdentityPolynomial Scale(int scale)
    {
        var scaled = new AlgebraicIdentityPolynomial();
        foreach (var (key, coefficient) in _terms)
            scaled.Accumulate(key, new ReducedFraction(coefficient.Numerator * scale, coefficient.Denominator));
        return scaled;
    }

    internal AlgebraicIdentityPolynomial Multiply(AlgebraicIdentityPolynomial other)
    {
        var product = new AlgebraicIdentityPolynomial();
        foreach (var (leftKey, left) in _terms)
        foreach (var (rightKey, right) in other._terms)
        {
            if (leftKey.Length + rightKey.Length > MaximumDegree)
                throw new ComplexityLimitException();

            string key = MergeVariables(leftKey, rightKey);
            product.Accumulate(key,
                new ReducedFraction(left.Numerator * right.Numerator, left.Denominator * right.Denominator));
        }
        return product;
    }

    private AlgebraicIdentityPolynomial Power(int exponent)
    {
        if (exponent == 0)
            return FromTerm(string.Empty, One);
        if (exponent == 1)
            return this;

        var halfPower = Power(exponent / 2);
        var square = halfPower.Multiply(halfPower);
        return exponent % 2 == 0 ? square : square.Multiply(this);
    }

    internal bool SameAs(AlgebraicIdentityPolynomial other) =>
        _terms.Count == other._terms.Count &&
        _terms.All(pair => other._terms.TryGetValue(pair.Key, out var coefficient) && coefficient == pair.Value);

    internal AlgebraicIdentityResultTerm[] GetResultTerms(bool real) =>
        _terms.Count == 0
            ? [AlgebraicIdentityNumber.CreateResult(string.Empty, BigInteger.Zero, BigInteger.One, real)]
            : OrderedTerms().Select(term => AlgebraicIdentityNumber.CreateResult(
                term.Key, term.Value.Numerator, term.Value.Denominator, real)).ToArray();

    internal static IEnumerable<(AlgebraicIdentityPolynomial[] Terms, AlgebraicIdentityPolynomial Sum)>
        GroupLikeTerms(IEnumerable<AlgebraicIdentityPolynomial> addends)
    {
        var groups = addends.SelectMany(addend => addend._terms).GroupBy(term => term.Key, StringComparer.Ordinal)
            .OrderByDescending(group => group.Key.Length).ThenBy(group => group.Key, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var terms = group.Select(term => FromTerm(term.Key, term.Value)).ToArray();
            if (terms.Length > 1)
                yield return (terms, terms.Aggregate((sum, term) => sum.Add(term)));
        }
    }

    internal AlgebraicIdentityPolynomial? ExactNegatedMonomialSquareRoot() =>
        _terms.Count == 1 && _terms.Single().Value.Numerator.Sign < 0 ? Scale(-1).ExactMonomialRoot(2) : null;

    internal AlgebraicIdentityPolynomial? ExactMonomialRoot(int degree)
    {
        if (_terms.Count == 0)
            return this;
        if (_terms.Count != 1)
            return null;

        var (key, coefficient) = _terms.Single();
        var rootKey = new StringBuilder(key.Length / degree);
        foreach (var (variable, power) in VariablePowers(key))
        {
            if (power % degree != 0)
                return null;
            rootKey.Append(variable, power / degree);
        }

        bool isNegative = coefficient.Numerator.Sign < 0;
        if ((isNegative && degree % 2 == 0) ||
            !Roots.TryGetExactIntegerRoot(BigInteger.Abs(coefficient.Numerator), degree, out BigInteger numerator) ||
            !Roots.TryGetExactIntegerRoot(coefficient.Denominator, degree, out BigInteger denominator))
            return null;

        return FromTerm(rootKey.ToString(), new ReducedFraction(isNegative ? -numerator : numerator, denominator));
    }

    internal string Format(string decimalSeparator, IReadOnlyList<AlgebraicIdentityResultTerm>? resultTerms = null)
    {
        if (_terms.Count == 0)
            return "0";

        var text = new StringBuilder();
        int index = 0;
        foreach (var (key, coefficient) in OrderedTerms())
        {
            var result = resultTerms?[index++];
            bool isNegative = (result?.Sign ?? coefficient.Numerator.Sign) < 0;
            if (text.Length > 0)
                text.Append(isNegative ? " − " : " + ");
            else if (isNegative)
                text.Append('−');

            BigInteger magnitude = BigInteger.Abs(coefficient.Numerator);
            if (key.Length == 0 || magnitude != coefficient.Denominator)
                text.Append(result?.FormatMagnitude(magnitude, coefficient.Denominator, decimalSeparator) ??
                    RationalDecimalFormatter.Format(magnitude, coefficient.Denominator, 0)
                        .Replace(".", decimalSeparator, StringComparison.Ordinal));

            foreach (var (variable, power) in VariablePowers(key))
            {
                text.Append(variable);
                if (power > 1)
                    text.Append(FormatPower(power));
            }
        }
        return text.ToString();
    }

    private IOrderedEnumerable<KeyValuePair<string, ReducedFraction>> OrderedTerms() =>
        _terms.OrderByDescending(pair => pair.Key.Length).ThenBy(pair => pair.Key, StringComparer.Ordinal);

    internal string FormatOperand(string decimalSeparator, bool asPowerBase = false)
    {
        string text = Format(decimalSeparator);
        bool needsParentheses = _terms.Count > 1 || text[0] == '−' ||
            (asPowerBase && _terms.Count == 1 && _terms.Single().Key.Length > 0 && text.Length > 1);
        return needsParentheses ? $"({text})" : text;
    }

    internal static string FormatPower(int power) => power switch
    {
        2 => "²",
        3 => "³",
        _ => "^" + power.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };

    private static AlgebraicIdentityPolynomial FromTerm(string key, ReducedFraction coefficient)
    {
        var polynomial = new AlgebraicIdentityPolynomial();
        polynomial.Accumulate(key, coefficient);
        return polynomial;
    }

    private static ReducedFraction Signed(ReducedFraction coefficient, int sign) =>
        sign == 1 ? coefficient : new ReducedFraction(-coefficient.Numerator, coefficient.Denominator);

    private void Accumulate(string key, ReducedFraction coefficient)
    {
        if (_terms.TryGetValue(key, out var existing))
        {
            coefficient = new ReducedFraction(
                existing.Numerator * coefficient.Denominator + coefficient.Numerator * existing.Denominator,
                existing.Denominator * coefficient.Denominator);
        }
        if (coefficient.Numerator.IsZero)
        {
            _terms.Remove(key);
            return;
        }
        if (coefficient.Numerator.GetBitLength() > MaximumCoefficientBits ||
            coefficient.Denominator.GetBitLength() > MaximumCoefficientBits)
            throw new ComplexityLimitException();
        _terms[key] = coefficient;
        if (_terms.Count > MaximumTerms)
            throw new ComplexityLimitException();
    }

    private static string MergeVariables(string left, string right)
    {
        if (left.Length == 0 || right.Length == 0)
            return left + right;

        Span<char> merged = stackalloc char[left.Length + right.Length];
        int i = 0;
        int j = 0;
        while (i < left.Length && j < right.Length)
        {
            int offset = i + j;
            merged[offset] = left[i] <= right[j] ? left[i++] : right[j++];
        }
        left.AsSpan(i).CopyTo(merged[(i + j)..]);
        right.AsSpan(j).CopyTo(merged[(i + j)..]);
        return new string(merged);
    }

    private static IEnumerable<(char Variable, int Power)> VariablePowers(string key)
    {
        for (int start = 0; start < key.Length;)
        {
            int end = start + 1;
            while (end < key.Length && key[end] == key[start])
                end++;
            yield return (key[start], end - start);
            start = end;
        }
    }
}
