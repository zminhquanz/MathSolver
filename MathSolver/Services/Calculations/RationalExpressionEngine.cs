using MathSolver.Models;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Value = MathSolver.Models.ReducedFraction;

namespace MathSolver.Services;

/// <summary>
/// Exact rational parser shared by fraction calculations and quiz generation/grading.
/// Each call owns its parser and optional worked-step trace; the shared instance is stateless.
/// </summary>
public sealed class RationalExpressionEngine
{
    public static RationalExpressionEngine Shared { get; } = new();
    public const int MaximumLength = 256;
    internal const char FractionBar = '⁄';
    private const int MaximumValueBits = 16384;
    private static readonly Core.PowerRootEngine Roots = new();

    public RationalExpressionResult Evaluate(string? text, bool preferDecimalNotation = false, bool allowMathTemplates = false,
        bool includeWorkedSteps = false)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new RationalExpressionException(RationalExpressionError.Empty);
        if (text.Length > MaximumLength) throw new RationalExpressionException(RationalExpressionError.TooLong);
        var steps = new List<string>();
        List<WorkedOperation>? workedSteps = includeWorkedSteps ? [] : null;
        var parser = new Parser(text, preferDecimalNotation: preferDecimalNotation, steps: steps,
            allowMathTemplates: allowMathTemplates, workedSteps: workedSteps);
        if (!parser.TryReadExpression(out var value) || !parser.AtEnd)
            throw new RationalExpressionException(parser.Error);
        return new(FormatForDisplay(text), value, parser.HasOperation, steps.AsReadOnly())
        {
            IsApproximate = parser.IsApproximate,
            // Order independent operations by priority, keeping each derivation together.
            WorkedSteps = workedSteps is null ? [] : Array.AsReadOnly(workedSteps
                .OrderByDescending(entry => entry.Depth)
                .ThenByDescending(entry => entry.Precedence)
                .SelectMany(entry => entry.Steps)
                .ToArray())
        };
    }

    internal static string FormatForDisplay(string text)
    {
        string normalized = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Replace('*', '×').Replace('x', '×').Replace('X', '×').Replace('·', '×').Replace(':', '÷').Replace('-', '−');
        return Regex.Replace(normalized, @"\s*×\s*", " × ").Trim();
    }

    public static string FormatApproximation(Value value)
    {
        if (value.Numerator.IsZero) return "0";
        double logarithm = BigInteger.Log10(BigInteger.Abs(value.Numerator)) - BigInteger.Log10(value.Denominator);
        if (logarithm is >= -300 and <= 300)
            return (value.Numerator.Sign * Math.Pow(10, logarithm)).ToString("G12", CultureInfo.CurrentCulture);

        int exponent = (int)Math.Floor(logarithm);
        double mantissa = value.Numerator.Sign * Math.Pow(10, logarithm - exponent);
        return mantissa.ToString("G12", CultureInfo.CurrentCulture) + "e" + exponent.ToString(CultureInfo.InvariantCulture);
    }

    public bool TryEvaluate(string? text, out ReducedFraction value, out bool hasOperation, bool preferDecimalNotation = false)
    {
        value = default;
        hasOperation = false;
        if (string.IsNullOrEmpty(text) || text.Length > MaximumLength) return false;
        var parser = new Parser(text, preferDecimalNotation: preferDecimalNotation);
        if (!parser.TryReadExpression(out var result) || !parser.AtEnd) return false;
        value = result;
        hasOperation = parser.HasOperation;
        return true;
    }

    internal bool TryGetStructure(string text, out string structure, bool fractionLiterals, bool preferDecimalNotation = false)
    {
        structure = string.Empty;
        if (text.Length is 0 or > MaximumLength) return false;
        var parser = new Parser(text, trackStructure: true, fractionLiterals: fractionLiterals, preferDecimalNotation: preferDecimalNotation);
        if (!parser.TryReadExpression(out _) || !parser.AtEnd) return false;
        structure = parser.Structure;
        return true;
    }

    private static string Operand(Value value) => value.Numerator.Sign < 0 ? "(" + value + ")" : value.ToString();

    internal static string FormatStackedFraction(string numerator, string denominator) =>
        $"(({numerator}){FractionBar}({denominator}))";

    internal static string FormatStackedMixedNumber(string whole, string numerator, string denominator) =>
        $"({whole} {numerator}{FractionBar}{denominator})";

    internal RationalExpressionResult EvaluateMixedNumbers(
        (Int128 Whole, Int128 Numerator, Int128 Denominator) left,
        (Int128 Whole, Int128 Numerator, Int128 Denominator) right,
        FractionOperation operation)
    {
        static string Format((Int128 Whole, Int128 Numerator, Int128 Denominator) operand) =>
            FormatStackedMixedNumber(operand.Whole.ToString(CultureInfo.InvariantCulture),
                operand.Numerator.ToString(CultureInfo.InvariantCulture),
                operand.Denominator.ToString(CultureInfo.InvariantCulture));

        char symbol = operation switch
        {
            FractionOperation.Add => '+',
            FractionOperation.Subtract => '−',
            FractionOperation.Multiply => '×',
            FractionOperation.Divide => '÷',
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        return Evaluate($"{Format(left)} {symbol} {Format(right)}", allowMathTemplates: true, includeWorkedSteps: true);
    }

    internal static string FormatMixedResult(Value value)
    {
        BigInteger magnitude = BigInteger.Abs(value.Numerator);
        if (value.Denominator.IsOne || magnitude < value.Denominator) return value.ToString();

        BigInteger whole = BigInteger.DivRem(magnitude, value.Denominator, out BigInteger remainder);
        string sign = value.Numerator.Sign < 0 ? "-" : string.Empty;
        return FormattableString.Invariant($"{sign}{whole} {remainder}/{value.Denominator}");
    }

    private readonly record struct WorkedOperation(int Depth, int Precedence, IReadOnlyList<RationalExpressionStep> Steps);

    private static void AppendBinarySteps(List<RationalExpressionStep> steps, char operation, Value left, Value right, Value result)
    {
        string expression = $"{left} {operation} {right}";
        if (operation is '+' or '−')
        {
            BigInteger denominator = Core.FractionCalculationEngine.LeastCommonMultiple(left.Denominator, right.Denominator);
            BigInteger leftNumerator = left.Numerator;
            BigInteger rightNumerator = right.Numerator;
            if (left.Denominator != right.Denominator)
            {
                var scaleLines = new List<string>();
                leftNumerator = ScaleNumerator(left, denominator, scaleLines);
                rightNumerator = ScaleNumerator(right, denominator, scaleLines);
                steps.Add(new(RationalExpressionStepKind.CommonDenominator, scaleLines.AsReadOnly())
                {
                    DescriptionArguments = [left.Denominator.ToString(), right.Denominator.ToString(), denominator.ToString()]
                });
                expression = $"{FormatRawFraction(leftNumerator, denominator)} {operation} {FormatRawFraction(rightNumerator, denominator)}";
            }

            BigInteger numerator = operation == '+' ? leftNumerator + rightNumerator : leftNumerator - rightNumerator;
            if (!denominator.IsOne)
            {
                string combined = FormatStackedFraction($"{leftNumerator} {operation} {rightNumerator}", denominator.ToString());
                expression += $" = {combined}";
            }
            var kind = operation == '+' ? RationalExpressionStepKind.Add : RationalExpressionStepKind.Subtract;
            steps.Add(new(kind, new[] { $"{expression} = {FormatRawFraction(numerator, denominator)}" }));
            AppendReductionSteps(steps, numerator, denominator, result);
            return;
        }

        if (operation == '÷')
        {
            right = new Value(right.Denominator, right.Numerator);
            string product = $"{left} × {right}";
            steps.Add(new(RationalExpressionStepKind.Divide, new[] { $"{expression} = {product}" }));
            expression = product;
        }

        BigInteger productNumerator = left.Numerator * right.Numerator;
        BigInteger productDenominator = left.Denominator * right.Denominator;
        if (!productDenominator.IsOne)
        {
            string combined = FormatStackedFraction(
                $"{left.Numerator} × {right.Numerator}",
                $"{left.Denominator} × {right.Denominator}");
            expression += $" = {combined}";
        }
        steps.Add(new(RationalExpressionStepKind.Multiply,
            new[] { $"{expression} = {FormatRawFraction(productNumerator, productDenominator)}" }));
        AppendReductionSteps(steps, productNumerator, productDenominator, result);
    }

    private static BigInteger ScaleNumerator(Value fraction, BigInteger denominator, List<string> lines)
    {
        BigInteger factor = denominator / fraction.Denominator;
        if (factor.IsOne) return fraction.Numerator;

        BigInteger numerator = fraction.Numerator * factor;
        string scaled = FormatStackedFraction($"{fraction.Numerator} × {factor}", $"{fraction.Denominator} × {factor}");
        lines.Add($"{denominator} ÷ {fraction.Denominator} = {factor}");
        lines.Add($"{fraction} = {scaled} = {FormatRawFraction(numerator, denominator)}");
        return numerator;
    }

    private static void AppendReductionSteps(List<RationalExpressionStep> steps, BigInteger numerator, BigInteger denominator, Value result)
    {
        if (denominator.Sign < 0)
        {
            string original = FormatStackedFraction(numerator.ToString(), denominator.ToString());
            numerator = -numerator;
            denominator = -denominator;
            steps.Add(new(RationalExpressionStepKind.NormalizeDenominator,
                new[] { $"{original} = {FormatRawFraction(numerator, denominator)}" }));
        }
        if (numerator == result.Numerator && denominator == result.Denominator) return;

        BigInteger divisor = denominator / result.Denominator;
        string reduced = FormatStackedFraction($"{numerator} ÷ {divisor}", $"{denominator} ÷ {divisor}");
        steps.Add(new(RationalExpressionStepKind.Simplify,
            new[] { $"{FormatRawFraction(numerator, denominator)} = {reduced} = {result}" })
        {
            DescriptionArguments = [divisor.ToString()]
        });
    }

    private static string FormatRawFraction(BigInteger numerator, BigInteger denominator) =>
        denominator.IsOne ? numerator.ToString() : $"{numerator}/{denominator}";

    private sealed class Parser(string text, bool trackStructure = false, bool fractionLiterals = true,
        bool preferDecimalNotation = false, List<string>? steps = null, bool allowMathTemplates = false,
        List<WorkedOperation>? workedSteps = null)
    {
        private int _position;
        private int _depth;
        internal RationalExpressionError Error { get; private set; } = RationalExpressionError.InvalidExpression;

        private bool CheckSize(Value value)
        {
            if (value.Numerator.GetBitLength() <= MaximumValueBits &&
                value.Denominator.GetBitLength() <= MaximumValueBits) return true;
            Error = RationalExpressionError.TooLarge;
            return false;
        }

        internal bool HasOperation { get; private set; }
        internal bool IsApproximate { get; private set; }
        internal string Structure { get; private set; } = string.Empty;

        internal bool AtEnd
        {
            get
            {
                SkipSpaces();
                return _position == text.Length;
            }
        }

        internal bool TryReadExpression(out Value value)
        {
            value = default;
            if (!TryReadTerm(out value))
                return false;

            while (true)
            {
                SkipSpaces();
                if (_position == text.Length || text[_position] is not ('+' or '-' or '−'))
                    return true;

                char operation = text[_position++];
                string leftStructure = Structure;
                if (!TryReadTerm(out Value right))
                    return false;

                if (trackStructure)
                    Structure = $"{(operation == '+' ? '+' : '-')}({leftStructure},{Structure})";

                HasOperation = true;
                Value left = value;
                value = operation == '+'
                    ? new Value(value.Numerator * right.Denominator +
                                   right.Numerator * value.Denominator,
                        value.Denominator * right.Denominator)
                    : new Value(value.Numerator * right.Denominator -
                                   right.Numerator * value.Denominator,
                        value.Denominator * right.Denominator);
                if (!CheckSize(value)) return false;
                RecordBinary(operation == '+' ? '+' : '−', left, right, value);
            }
        }

        private bool TryReadTerm(out Value value)
        {
            value = default;
            if (!TryReadFactor(out value))
                return false;

            while (true)
            {
                SkipSpaces();
                if (_position == text.Length ||
                    (text[_position] is not ('×' or '*' or 'x' or 'X' or '·' or '÷' or '/' or ':') &&
                     !(allowMathTemplates && text[_position] == FractionBar)))
                    return true;

                char operation = text[_position++];
                bool divides = operation is '÷' or '/' or ':' or FractionBar;
                string leftStructure = Structure;
                if (!TryReadFactor(out Value right))
                    return false;

                if (trackStructure)
                    Structure = $"{(divides ? '/' : '*')}({leftStructure},{Structure})";

                HasOperation = true;
                Value left = value;
                if (divides)
                {
                    if (right.Numerator.IsZero)
                    {
                        Error = RationalExpressionError.DivisionByZero;
                        return false;
                    }
                    value = new Value(value.Numerator * right.Denominator,
                        value.Denominator * right.Numerator);
                }
                else
                {
                    value = new Value(value.Numerator * right.Numerator,
                        value.Denominator * right.Denominator);
                }
                if (!CheckSize(value)) return false;
                if (operation == FractionBar)
                    RecordFraction(left, right, value);
                else
                    RecordBinary(divides ? '÷' : '×', left, right, value);
            }
        }

        private void RecordBinary(char operation, Value left, Value right, Value result)
        {
            steps?.Add($"{Operand(left)} {operation} {Operand(right)} = {result}");
            if (workedSteps is null) return;
            var derivation = new List<RationalExpressionStep>();
            AppendBinarySteps(derivation, operation, left, right, result);
            workedSteps.Add(new(_depth, operation is '+' or '−' ? 1 : 2, derivation));
        }

        private void RecordFraction(Value numerator, Value denominator, Value result)
        {
            if (workedSteps is null) return;
            var derivation = new List<RationalExpressionStep>();
            if (numerator.Denominator.IsOne && denominator.Denominator.IsOne)
            {
                AppendReductionSteps(derivation, numerator.Numerator, denominator.Numerator, result);
            }
            else
            {
                string expression = FormatStackedFraction(numerator.ToString(), denominator.ToString());
                derivation.Add(new(RationalExpressionStepKind.ComplexFraction,
                    new[] { $"{expression} = {numerator} ÷ {denominator}" }));
                AppendBinarySteps(derivation, '÷', numerator, denominator, result);
            }
            if (derivation.Count != 0) workedSteps.Add(new(_depth, 3, derivation));
        }

        private bool TryReadFactor(out Value value)
        {
            value = default;
            SkipSpaces();
            if (_position == text.Length)
                return false;

            bool negative = false;
            if (text[_position] is '+' or '-' or '−')
            {
                negative = text[_position] is '-' or '−';
                _position++;
                SkipSpaces();
            }

            bool isNumber = false;
            if (allowMathTemplates && _position < text.Length && text[_position] is '√' or '∛')
            {
                if (!TryReadRoot(out value)) return false;
            }
            else if (_position < text.Length && text[_position] is '(' or '[' or '{')
            {
                char closing = text[_position] switch { '(' => ')', '[' => ']', _ => '}' };
                if (++_depth > 20)
                    return false;
                _position++;
                if (!TryReadExpression(out value))
                    return false;
                SkipSpaces();
                if (_position == text.Length || text[_position++] != closing)
                    return false;
                _depth--;
            }
            else
            {
                if (!TryReadNumber(out value)) return false;
                bool mixed = false;
                if (allowMathTemplates && value.Denominator.IsOne && !TryReadMixed(ref value, negative, out mixed))
                    return false;
                isNumber = !mixed;
            }

            // A slash directly following a numeric value can represent a fraction
            // literal. Treating the first slash as part of the factor also makes
            // expressions such as 1/2 ÷ 3/4 unambiguous while retaining ordinary
            // left-to-right division semantics for 24/4/2.
            if (isNumber && fractionLiterals)
            {
                int slashPosition = _position;
                SkipSpaces();
                if (_position < text.Length && text[_position] == '/')
                {
                    _position++;
                    SkipSpaces();
                    string numeratorStructure = Structure;
                    if (!TryReadNumber(out Value denominator) ||
                        !denominator.Denominator.IsOne ||
                        denominator.Numerator.IsZero)
                    {
                        _position = slashPosition;
                        Structure = numeratorStructure;
                    }
                    else
                    {
                        HasOperation = true;
                        Value numerator = value;
                        value = new Value(value.Numerator,
                            value.Denominator * denominator.Numerator);
                        if (workedSteps is not null)
                        {
                            // A leading sign applies to the complete fraction.
                            if (negative) numerator = new Value(-numerator.Numerator, numerator.Denominator);
                            RecordFraction(numerator, denominator, negative ? new Value(-value.Numerator, value.Denominator) : value);
                        }
                        if (trackStructure)
                            Structure = $"/({numeratorStructure},{Structure})";
                    }
                }
            }

            if (negative)
            {
                value = new Value(-value.Numerator, value.Denominator);
                if (trackStructure) Structure = $"neg({Structure})";
            }

            SkipSpaces();
            if (_position < text.Length && text[_position] is '%' or '²' or '³')
            {
                char suffix = text[_position++];
                Value operand = value;
                if (trackStructure) Structure = $"{suffix}({Structure})";
                HasOperation = true;
                value = suffix switch
                {
                    '%' => new Value(value.Numerator, value.Denominator * 100),
                    '²' => new Value(value.Numerator * value.Numerator,
                        value.Denominator * value.Denominator),
                    _ => new Value(value.Numerator * value.Numerator * value.Numerator,
                        value.Denominator * value.Denominator * value.Denominator)
                };
                if (!CheckSize(value)) return false;
                if (steps is not null || workedSteps is not null)
                {
                    string line = $"{Operand(operand)}{suffix} = {value}";
                    steps?.Add(line);
                    var kind = suffix == '%' ? RationalExpressionStepKind.Percent : RationalExpressionStepKind.Power;
                    workedSteps?.Add(new(_depth, 3, new[] { new RationalExpressionStep(kind, new[] { line }) }));
                }
            }

            return true;
        }

        private bool TryReadMixed(ref Value whole, bool negative, out bool matched)
        {
            matched = false;
            int afterWhole = _position;
            SkipSpaces();
            if (_position == afterWhole || _position == text.Length || !char.IsAsciiDigit(text[_position]))
            {
                _position = afterWhole;
                return true;
            }
            if (!TryReadNumber(out Value numerator)) return false;
            SkipSpaces();
            if (_position == text.Length || text[_position++] is not ('/' or FractionBar)) return false;
            SkipSpaces();
            if (!TryReadNumber(out Value denominator) || !numerator.Denominator.IsOne || !denominator.Denominator.IsOne)
                return false;
            if (denominator.Numerator.IsZero)
            {
                Error = RationalExpressionError.DivisionByZero;
                return false;
            }
            if (numerator.Numerator <= 0 || numerator.Numerator >= denominator.Numerator) return false;

            matched = true;
            BigInteger wholePart = whole.Numerator;
            BigInteger improperNumerator = wholePart * denominator.Numerator + numerator.Numerator;
            whole = new Value(improperNumerator, denominator.Numerator);
            if (!CheckSize(whole)) return false;
            if (workedSteps is not null)
            {
                string sign = negative ? "−" : string.Empty;
                BigInteger signedNumerator = negative ? -improperNumerator : improperNumerator;
                string expanded = FormatStackedFraction($"{wholePart} × {denominator} + {numerator}", denominator.ToString());
                string original = $"{sign}{wholePart} {numerator}/{denominator}";
                string improper = FormatRawFraction(signedNumerator, denominator.Numerator);
                var derivation = new List<RationalExpressionStep>
                {
                    new(RationalExpressionStepKind.ConvertMixed, new[] { $"{original} = {sign}{expanded} = {improper}" })
                };
                AppendReductionSteps(derivation, signedNumerator, denominator.Numerator,
                    negative ? new Value(-whole.Numerator, whole.Denominator) : whole);
                workedSteps.Add(new(_depth, 3, derivation));
            }
            return true;
        }

        private bool TryReadRoot(out Value value)
        {
            value = default;
            char symbol = text[_position++];
            int degree = symbol == '∛' ? 3 : 2;
            SkipSpaces();
            if (symbol == '√' && _position < text.Length && text[_position] == '[')
            {
                if (!TryReadRootArgument('[', ']', out Value index)) return false;
                if (!index.Denominator.IsOne || index.Numerator < 1 || index.Numerator > int.MaxValue)
                {
                    Error = RationalExpressionError.InvalidRootDegree;
                    return false;
                }
                degree = (int)index.Numerator;
            }

            if (!TryReadRootArgument('(', ')', out Value operand)) return false;
            bool negative = operand.Numerator.Sign < 0;
            if (negative && degree % 2 == 0)
            {
                Error = RationalExpressionError.NonRealRoot;
                return false;
            }

            int sign = negative ? -1 : 1;
            BigInteger magnitude = BigInteger.Abs(operand.Numerator);
            if (Roots.TryGetExactIntegerRoot(magnitude, degree, out BigInteger numerator) &&
                Roots.TryGetExactIntegerRoot(operand.Denominator, degree, out BigInteger denominator))
            {
                value = new Value(sign * numerator, denominator);
                string radical = degree switch { 2 => "√", 3 => "∛", _ => $"√[{degree}]" };
                string line = $"{radical}({operand}) = {value}";
                steps?.Add(line);
                workedSteps?.Add(new(_depth, 3, new[] { new RationalExpressionStep(RationalExpressionStepKind.Root, new[] { line }) }));
            }
            else
            {
                IsApproximate = true;
                double logarithm = (BigInteger.Log10(magnitude) - BigInteger.Log10(operand.Denominator)) / degree;
                int exponent = (int)Math.Floor(logarithm);
                long digits = (long)Math.Round(Math.Pow(10, logarithm - exponent) * 100_000_000_000_000d);
                int scale = exponent - 14;
                value = scale >= 0
                    ? new Value(sign * digits * BigInteger.Pow(10, scale), BigInteger.One)
                    : new Value(sign * digits, BigInteger.Pow(10, -scale));
            }
            HasOperation = true;
            return CheckSize(value);
        }

        private bool TryReadRootArgument(char opening, char closing, out Value value)
        {
            value = default;
            SkipSpaces();
            if (_position == text.Length || text[_position] != opening || ++_depth > 20) return false;
            _position++;
            if (!TryReadExpression(out value) || _position == text.Length || text[_position++] != closing) return false;
            _depth--;
            return true;
        }

        private bool TryReadNumber(out Value value)
        {
            value = default;
            int start = _position;
            while (_position < text.Length && char.IsAsciiDigit(text[_position]))
                _position++;
            if (_position == start)
                return false;

            while (_position < text.Length && text[_position] is '.' or ',')
            {
                int separator = _position++;
                int digitsStart = _position;
                while (_position < text.Length && char.IsAsciiDigit(text[_position]))
                    _position++;
                if (_position == digitsStart || separator == start)
                    return false;
            }

            string token = text[start.._position];
            if (token.Length > 60)
                return false;

            int separatorIndex = token.LastIndexOfAny('.', ',');
            if (separatorIndex < 0)
            {
                if (!BigInteger.TryParse(token, NumberStyles.None,
                        CultureInfo.InvariantCulture, out BigInteger integer))
                    return false;
                value = new Value(integer, BigInteger.One);
                if (trackStructure) Structure = $"n({integer.ToString(CultureInfo.InvariantCulture)})";
                return true;
            }

            string[] groups = token.Split(['.', ',']);
            bool groupedInteger = !preferDecimalNotation && groups[0].Length is >= 1 and <= 3 &&
                                  groups.Skip(1).All(group => group.Length == 3);
            if (groupedInteger)
            {
                if (!BigInteger.TryParse(string.Concat(groups), NumberStyles.None,
                        CultureInfo.InvariantCulture, out BigInteger integer))
                    return false;
                value = new Value(integer, BigInteger.One);
                if (trackStructure) Structure = $"n({integer.ToString(CultureInfo.InvariantCulture)})";
                return true;
            }

            if (groups.Length != 2 ||
                !BigInteger.TryParse(string.Concat(groups), NumberStyles.None,
                    CultureInfo.InvariantCulture, out BigInteger decimalDigits))
                return false;

            value = new Value(decimalDigits, BigInteger.Pow(10, groups[1].Length));
            if (trackStructure)
                Structure = $"n({value.Numerator.ToString(CultureInfo.InvariantCulture)}/{value.Denominator.ToString(CultureInfo.InvariantCulture)})";
            return true;
        }

        private void SkipSpaces()
        {
            while (_position < text.Length && char.IsWhiteSpace(text[_position]))
                _position++;
        }
    }
}
