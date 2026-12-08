using MathSolver.Numerics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using MathSolver.Models;

namespace MathSolver.Services;

internal abstract record IdentityExpression
{
    internal sealed record Constant(ReducedFraction Value) : IdentityExpression;
    internal sealed record Variable(char Name) : IdentityExpression;
    internal sealed record Negated(IdentityExpression Operand) : IdentityExpression;
    internal sealed record Binary(char Operator, IdentityExpression Left, IdentityExpression Right) : IdentityExpression;
    internal sealed record Power(IdentityExpression Base, int Exponent) : IdentityExpression;
}

internal static class AlgebraicIdentityExpressionParser
{
    internal const int MaximumLength = 512;
    private const int MaximumNestingDepth = 64;
    private const int MaximumExponent = 16;
    private const string SuperscriptDigits = "⁰¹²³⁴⁵⁶⁷⁸⁹";

    internal static bool CanEdit(ReadOnlySpan<char> text)
    {
        // Scan literals even when the rest of the expression is still incomplete.
        bool expectsOperand = true;
        bool negativeLiteral = false;
        int position = 0;
        while (position < text.Length)
        {
            char symbol = text[position];
            if (char.IsWhiteSpace(symbol))
            {
                position++;
                continue;
            }
            if (IsLiteralStart(symbol))
            {
                int end = ReadLiteralEnd(text, position);
                if (!(end == position + 1 && symbol is '.' or ',') &&
                    !AlgebraicIdentityNumber.TryReadLiteral(text[position..end], negativeLiteral, out _, out _, out _))
                    return false;

                position = end;
                expectsOperand = false;
                negativeLiteral = false;
                continue;
            }

            position++;
            if (symbol == '^')
            {
                // Exponents use the parser's separate grammar and limit on submission.
                while (position < text.Length && char.IsWhiteSpace(text[position]))
                    position++;
                while (position < text.Length && char.IsAsciiDigit(text[position]))
                    position++;
            }
            negativeLiteral = expectsOperand && symbol is '-' or '−';
            expectsOperand = symbol is '(' or '+' or '-' or '−' or '*' or '×';
        }
        return true;
    }

    private static bool IsLiteralStart(char symbol) => char.IsAsciiDigit(symbol) || symbol is '.' or ',';

    private static int ReadLiteralEnd(ReadOnlySpan<char> text, int position)
    {
        bool decimalPoint = false;
        while (position < text.Length)
        {
            char symbol = text[position];
            if (!char.IsAsciiDigit(symbol))
            {
                if (decimalPoint || symbol is not ('.' or ','))
                    break;
                decimalPoint = true;
            }
            position++;
        }
        return position;
    }

    internal static bool TryParse(string? text, [NotNullWhen(true)] out IdentityExpression? expression) =>
        TryParse(text, out expression, out _, out _);

    internal static bool TryParse(string? text, [NotNullWhen(true)] out IdentityExpression? expression,
        out bool real, out bool literalOutOfRange)
    {
        expression = null;
        real = false;
        literalOutOfRange = false;
        if (text is null || text.Length > MaximumLength)
            return false;

        var parser = new Parser(text);
        IdentityExpression? result = parser.ReadSum(0);
        literalOutOfRange = parser.LiteralOutOfRange;
        if (result is null || !parser.AtEnd)
            return false;

        expression = result;
        real = parser.HasDecimalLiteral;
        return true;
    }

    private sealed class Parser(string text)
    {
        private int _position;
        internal bool HasDecimalLiteral { get; private set; }
        internal bool LiteralOutOfRange { get; private set; }

        internal bool AtEnd
        {
            get
            {
                SkipWhitespace();
                return _position == text.Length;
            }
        }

        internal IdentityExpression? ReadSum(int depth)
        {
            IdentityExpression? left = ReadProduct(depth);
            while (left is not null)
            {
                char symbol = Peek();
                if (symbol is not ('+' or '-' or '−'))
                    break;

                _position++;
                IdentityExpression? right = ReadProduct(depth);
                if (right is null)
                    return null;

                left = new IdentityExpression.Binary(symbol == '+' ? '+' : '-', left, right);
            }

            return left;
        }

        private IdentityExpression? ReadProduct(int depth)
        {
            IdentityExpression? left = ReadUnary(depth);
            while (left is not null)
            {
                char symbol = Peek();
                if (symbol is '*' or '×')
                    _position++;
                else if (symbol != '(' && !char.IsAsciiLetter(symbol))
                    break;

                IdentityExpression? right = ReadUnary(depth);
                if (right is null)
                    return null;

                left = new IdentityExpression.Binary('*', left, right);
            }

            return left;
        }

        private IdentityExpression? ReadUnary(int depth, bool negativeLiteral = false)
        {
            if (depth > MaximumNestingDepth)
                return null;

            char symbol = Peek();
            if (symbol is not ('+' or '-' or '−'))
                return ReadPower(depth, negativeLiteral);

            _position++;
            IdentityExpression? operand = ReadUnary(depth + 1, negativeLiteral: symbol != '+');
            if (operand is null || symbol == '+')
                return operand;

            return new IdentityExpression.Negated(operand);
        }

        private IdentityExpression? ReadPower(int depth, bool negativeLiteral)
        {
            IdentityExpression? basis = ReadPrimary(depth, negativeLiteral);
            if (basis is null)
                return null;

            char symbol = Peek();
            string digits;
            if (symbol == '^')
            {
                _position++;
                SkipWhitespace();
                digits = "0123456789";
            }
            else if (SuperscriptDigits.Contains(symbol))
            {
                digits = SuperscriptDigits;
            }
            else
            {
                return basis;
            }

            int start = _position;
            int exponent = 0;
            while (_position < text.Length)
            {
                int digit = digits.IndexOf(text[_position]);
                if (digit < 0)
                    break;

                exponent = exponent * 10 + digit;
                if (exponent > MaximumExponent)
                    return null;

                _position++;
            }

            return _position == start ? null : new IdentityExpression.Power(basis, exponent);
        }

        private IdentityExpression? ReadPrimary(int depth, bool negativeLiteral)
        {
            char symbol = Peek();
            if (symbol == '(')
            {
                _position++;
                IdentityExpression? expression = ReadSum(depth + 1);
                if (expression is null || Peek() != ')')
                    return null;

                _position++;
                return expression;
            }

            if (char.IsAsciiLetter(symbol))
            {
                _position++;
                return new IdentityExpression.Variable(symbol);
            }

            return IsLiteralStart(symbol) ? ReadConstant(negativeLiteral) : null;
        }

        private IdentityExpression? ReadConstant(bool negativeLiteral)
        {
            int start = _position;
            _position = ReadLiteralEnd(text, start);
            if (_position == start + 1 && text[start] is '.' or ',')
                return null;
            if (!AlgebraicIdentityNumber.TryReadLiteral(text.AsSpan(start, _position - start), negativeLiteral,
                out var numerator, out int scale, out bool real))
            {
                LiteralOutOfRange = true;
                return null;
            }
            HasDecimalLiteral |= real;
            // Validate the signed literal but let ReadUnary apply its sign after exponentiation.
            return new IdentityExpression.Constant(new ReducedFraction(BigInteger.Abs(numerator), SmallDecimalPowers.Get(scale)));
        }

        private char Peek()
        {
            SkipWhitespace();
            return _position < text.Length ? text[_position] : '\0';
        }

        private void SkipWhitespace()
        {
            while (_position < text.Length && char.IsWhiteSpace(text[_position]))
                _position++;
        }
    }
}
