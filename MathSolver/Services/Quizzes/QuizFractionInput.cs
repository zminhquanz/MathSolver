using System.Text.RegularExpressions;
using MathSolver.Models;

namespace MathSolver.Services;

internal enum QuizFractionKeys { None, Fraction, MixedAndFraction, FractionAndMixed, Comparison }
internal enum QuizFractionError { None, Whole, Numerator, Denominator, ZeroDenominator }

internal static partial class QuizFractionInput
{
    internal static QuizFractionKeys GetKeys(ArithmeticQuizQuestion? question)
    {
        if (question is not { Mode: ArithmeticQuizMode.Essay, UsesFractionFormatting: true })
            return QuizFractionKeys.None;

        return question.ElementaryProblem?.Type switch
        {
            ElementaryQuizType.CompareFractions => QuizFractionKeys.Comparison,
            ElementaryQuizType.MixedNumber => QuizFractionKeys.MixedAndFraction,
            ElementaryQuizType.ReduceFraction or ElementaryQuizType.CommonDenominator or ElementaryQuizType.DecimalToFraction
                => QuizFractionKeys.Fraction,
            ElementaryQuizType.FractionTerms or ElementaryQuizType.FractionToDecimal or ElementaryQuizType.TimeAddition
                => QuizFractionKeys.None,
            _ => QuizFractionKeys.FractionAndMixed
        };
    }

    internal static bool TryFormat(string? whole, string? numerator, string? denominator, out string text,
        out QuizFractionError error)
    {
        whole = whole?.Trim().Replace('−', '-');
        numerator = numerator?.Trim().Replace('−', '-');
        denominator = denominator?.Trim();
        text = string.Empty;
        error = whole is not null && !IsInteger(whole, signed: true) ? QuizFractionError.Whole
            : !IsInteger(numerator, signed: whole is null) ? QuizFractionError.Numerator
            : !IsInteger(denominator) ? QuizFractionError.Denominator
            : denominator.AsSpan().IndexOfAnyExcept('0') < 0 ? QuizFractionError.ZeroDenominator
            : QuizFractionError.None;
        if (error != QuizFractionError.None)
            return false;

        denominator = denominator!.TrimStart('0');
        text = whole is null ? $"{numerator}/{denominator}" : $"{whole} {numerator}/{denominator}";
        return true;
    }

    internal static QuizFractionError FindIncompleteFraction(string text)
    {
        var match = IncompleteFraction().Match(text);
        if (!match.Success)
            return QuizFractionError.None;
        return match.Groups["zero"].Success ? QuizFractionError.ZeroDenominator : QuizFractionError.Denominator;
    }

    internal static (string Text, int Caret) Insert(string text, int start, int length, string value)
    {
        start = Math.Clamp(start, 0, text.Length);
        int end = start + Math.Clamp(length, 0, text.Length - start);
        string leading = start > 0 && char.IsLetterOrDigit(text[start - 1]) && char.IsLetterOrDigit(value[0]) ? " " : "";
        string trailing = end < text.Length && char.IsLetterOrDigit(text[end]) && char.IsLetterOrDigit(value[^1]) ? " " : "";
        return (text[..start] + leading + value + trailing + text[end..], start + leading.Length + value.Length + trailing.Length);
    }

    private static bool IsInteger(string? text, bool signed = false)
    {
        ReadOnlySpan<char> digits = text.AsSpan();
        if (signed && digits is ['+' or '-', ..]) digits = digits[1..];
        return !digits.IsEmpty && digits.IndexOfAnyExceptInRange('0', '9') < 0;
    }

    [GeneratedRegex(@"(?<![\p{L}\p{N}_])[+-]?[0-9]+[ \t]*[/⁄][ \t]*(?:(?<zero>[+\-−]?0+)(?![0-9]|[.,][0-9])|(?=$|[\r\n)\]}=;]))")]
    private static partial Regex IncompleteFraction();
}
