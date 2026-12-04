using System.Globalization;
using System.Text.RegularExpressions;

namespace MathSolver.Services;

internal static partial class MathNumberDisplay
{
    private const int DigitThreshold = 18;
    private const int SignificantDigits = 12;
    private const string SuperscriptDigits = "⁰¹²³⁴⁵⁶⁷⁸⁹";

    [GeneratedRegex(@"[0-9]+(?:[.,][0-9]+)?|[.,][0-9]+")]
    private static partial Regex NumberPattern();

    internal static string Format(string equation, string decimalSeparator, bool showFullNumbers) =>
        Format(equation, decimalSeparator, showFullNumbers, input: false);

    internal static string FormatInput(string input, string decimalSeparator, bool showFullNumbers) =>
        Format(input, decimalSeparator, showFullNumbers, input: true);

    private static string Format(string equation, string decimalSeparator, bool showFullNumbers, bool input)
    {
        if (showFullNumbers)
            return equation;

        bool isApproximate = false;
        string display = NumberPattern().Replace(equation, match =>
        {
            int separator = match.ValueSpan.IndexOfAny('.', ',');
            int digitCount = match.Length - (separator >= 0 ? 1 : 0);
            if (digitCount <= DigitThreshold)
                return match.Value;

            string digits = separator >= 0 ? match.Value.Remove(separator, 1) : match.Value;
            var significant = digits.AsSpan().TrimStart('0');
            if (significant.IsEmpty)
                return "0";

            int wholePlaces = separator >= 0 ? separator : digitCount;
            int exponent = wholePlaces - (digits.Length - significant.Length) - 1;
            int kept = Math.Min(SignificantDigits, significant.Length);
            isApproximate |= significant[kept..].IndexOfAnyExcept('0') >= 0;

            var fraction = significant[1..kept].TrimEnd('0');
            string mantissa = fraction.IsEmpty
                ? significant[0].ToString()
                : string.Concat(significant[..1], decimalSeparator, fraction);
            if (exponent == 0)
                return mantissa;

            string power = "10" + ToSuperscript(exponent);
            string number = mantissa == "1" ? power : $"{mantissa} × {power}";
            int end = match.Index + match.Length;
            // Keep a scientific-notation coefficient or power base together in the expression.
            if ((end < equation.Length && (char.IsAsciiLetter(equation[end]) ||
                 equation[end] == '^' || SuperscriptDigits.Contains(equation[end]))) ||
                (input && (equation.AsSpan(0, match.Index).TrimEnd() is [.., '/' or '⁄'] ||
                           equation.AsSpan(end).TrimStart() is ['/' or '⁄', ..])))
                return $"({number})";

            return number;
        });

        if (!isApproximate || display.Contains('≈'))
            return display;

        return display.Contains('=') ? display.Replace('=', '≈') : $"≈ {display}";
    }

    private static string ToSuperscript(int exponent)
    {
        string text = exponent.ToString(CultureInfo.InvariantCulture);
        return string.Create(text.Length, text, static (destination, source) =>
        {
            for (int index = 0; index < source.Length; index++)
                destination[index] = source[index] == '-' ? '⁻' : SuperscriptDigits[source[index] - '0'];
        });
    }
}
