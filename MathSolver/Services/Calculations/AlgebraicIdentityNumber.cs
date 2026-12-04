using System.Globalization;
using System.Numerics;
using MathSolver.Numerics;
using MathSolver.Services.Core;

namespace MathSolver.Services;

internal static class AlgebraicIdentityNumber
{
    internal static bool CanEditCoefficient(ReadOnlySpan<char> input) =>
        TryReadCoefficient(input, out _, out _, out _, allowIncomplete: true);

    internal static bool TryFormatCoefficientEdit(string previous, string incoming, out string formatted, out int caret)
    {
        formatted = previous;
        caret = 0;
        incoming = incoming.Trim();
        var before = previous.AsSpan();
        var after = incoming.AsSpan();
        int start = before.CommonPrefixLength(after);
        int end = after.Length;
        int oldEnd = before.Length;
        while (end > start && oldEnd > start && after[end - 1] == before[oldEnd - 1])
        {
            end--;
            oldEnd--;
        }

        string raw;
        int logicalPosition;
        if (HasCoefficientGrouping(after))
        {
            raw = incoming.Replace(",", "", StringComparison.Ordinal);
            logicalPosition = IntegerInputFormatter.CountLogicalCharacters(incoming, end);
        }
        else
        {
            // Commas carried over from the previous display may be out of position after an edit.
            // Keep newly typed separators so a decimal comma still works.
            string prefix = incoming[..start].Replace(",", "", StringComparison.Ordinal);
            string inserted = incoming[start..end];
            string suffix = incoming[end..].Replace(",", "", StringComparison.Ordinal);
            raw = (prefix + inserted + suffix).Replace(',', '.');
            logicalPosition = prefix.Length + inserted.Length;
        }

        if (!CanEditCoefficient(raw))
            return false;

        bool positive = raw.StartsWith('+');
        string unsignedEdit = positive ? raw[1..] : raw;
        formatted = (positive ? "+" : "") + IntegerInputFormatter.FormatWhileTyping(unsignedEdit, allowDecimal: true);
        // The shared formatter adds a zero when entering an initial decimal point.
        if (unsignedEdit.StartsWith('.') || unsignedEdit.StartsWith("-.") || unsignedEdit.StartsWith("−."))
            logicalPosition++;
        caret = IntegerInputFormatter.FindCursorPosition(formatted, logicalPosition);
        return true;
    }

    internal static bool TryReadCoefficient(ReadOnlySpan<char> input,
        out BigInteger unscaled, out int scale, out bool isDecimal, bool allowIncomplete = false)
    {
        input = input.Trim();
        bool negative = !input.IsEmpty && input[0] is '-' or '−';
        if (!input.IsEmpty && input[0] is '+' or '-' or '−')
            input = input[1..];

        if (allowIncomplete && (input.IsEmpty || (input.Length == 1 && input[0] is '.' or ',')))
        {
            unscaled = default;
            scale = 0;
            isDecimal = !input.IsEmpty;
            return true;
        }
        return HasCoefficientGrouping(input)
            ? TryReadLiteral(input.ToString().Replace(",", "", StringComparison.Ordinal), negative,
                out unscaled, out scale, out isDecimal)
            : TryReadLiteral(input, negative, out unscaled, out scale, out isDecimal);
    }

    private static bool HasCoefficientGrouping(ReadOnlySpan<char> input)
    {
        if (input is ['+' or '-' or '−', ..])
            input = input[1..];
        int dot = input.IndexOf('.');
        if (dot >= 0 && input[(dot + 1)..].IndexOfAnyExceptInRange('0', '9') >= 0)
            return false;
        var whole = dot < 0 ? input : input[..dot];
        int head = whole.IndexOf(',');
        if (head is < 1 or > 3 || whole[0] == '0' || whole[..head].IndexOfAnyExceptInRange('0', '9') >= 0)
            return false;

        var remaining = whole[head..];
        while (remaining.Length >= 4 && remaining[0] == ',' && remaining[1..4].IndexOfAnyExceptInRange('0', '9') < 0)
            remaining = remaining[4..];
        return remaining.IsEmpty;
    }

    internal static bool TryReadLiteral(ReadOnlySpan<char> magnitude, bool negative,
        out BigInteger unscaled, out int scale, out bool isDecimal)
    {
        unscaled = default;
        scale = 0;
        int separator = magnitude.IndexOfAny('.', ',');
        isDecimal = separator >= 0;
        if (!isDecimal)
        {
            UInt128 limit = (UInt128)Int128.MaxValue + (negative ? UInt128.One : UInt128.Zero);
            if (magnitude.IndexOfAnyExceptInRange('0', '9') >= 0 ||
                !UInt128.TryParse(magnitude, NumberStyles.None, CultureInfo.InvariantCulture, out var integer) ||
                integer > limit)
                return false;

            unscaled = negative ? -(BigInteger)integer : (BigInteger)integer;
            return true;
        }

        var whole = magnitude[..separator];
        var fraction = magnitude[(separator + 1)..];
        if (magnitude.Length == 1 || whole.IndexOfAnyExceptInRange('0', '9') >= 0 ||
            fraction.IndexOfAnyExceptInRange('0', '9') >= 0)
            return false;

        whole = whole.TrimStart('0');
        fraction = fraction.TrimEnd('0');
        Span<char> digits = stackalloc char[29];
        int length = whole.Length + fraction.Length;
        if (fraction.Length > 28 || length > digits.Length)
            return false;

        UInt128 coefficient = UInt128.Zero;
        if (length > 0)
        {
            whole.CopyTo(digits);
            fraction.CopyTo(digits[whole.Length..]);
            if (!UInt128.TryParse(digits[..length], NumberStyles.None, CultureInfo.InvariantCulture, out coefficient) ||
                coefficient > (UInt128)decimal.MaxValue)
                return false;
        }

        decimal value = new(unchecked((int)coefficient), unchecked((int)(coefficient >> 32)),
            unchecked((int)(coefficient >> 64)), negative, (byte)fraction.Length);
        ArithmeticMeanEngine.GetDecimalParts(value, out unscaled, out scale);
        return true;
    }

    internal sealed class ResultOutOfRangeException : Exception;

    internal static AlgebraicIdentityResultTerm CreateResult(
        string variables, BigInteger numerator, BigInteger denominator, bool real)
    {
        if (!real)
            return new(variables, numerator, null);

        // Normalize large integer parts before division. Either part can exceed
        // the OctoDouble range even when their ratio is representable.
        const int retainedBits = 448;
        BigInteger magnitude = BigInteger.Abs(numerator);
        int numeratorShift = Math.Max(0, (int)magnitude.GetBitLength() - retainedBits);
        int denominatorShift = Math.Max(0, (int)denominator.GetBitLength() - retainedBits);
        OctoDouble value = OctoDouble.FromRational(magnitude >> numeratorShift, denominator >> denominatorShift);
        int exponent = numeratorShift - denominatorShift;
        int firstScale = Math.Clamp(exponent, -1022, 1023);
        if (firstScale != 0)
            value *= Math.ScaleB(1d, firstScale);
        if (firstScale != exponent)
            value *= Math.ScaleB(1d, exponent - firstScale);

        if (!value.IsFinite || (value.IsZero && !numerator.IsZero))
            throw new ResultOutOfRangeException();
        return new(variables, null, numerator.Sign < 0 ? -value : value);
    }
}

internal sealed record AlgebraicIdentityResultTerm(string Variables, BigInteger? Integer, OctoDouble? Real)
{
    internal int Sign => Integer?.Sign ?? Real.GetValueOrDefault().Sign;

    // Keep the exact terminating decimal in the worked result, without printing binary rounding noise.
    internal string FormatMagnitude(BigInteger numerator, BigInteger denominator, string decimalSeparator) =>
        Integer is { } integer
            ? BigInteger.Abs(integer).ToString(CultureInfo.InvariantCulture)
            : RationalDecimalFormatter.Format(BigInteger.Abs(numerator), denominator, 0)
                .Replace(".", decimalSeparator, StringComparison.Ordinal);
}
