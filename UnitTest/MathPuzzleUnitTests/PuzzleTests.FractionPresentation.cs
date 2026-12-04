using MathSolver.Models;
using MathSolver.Services;
using MathSolver.Services.Core;
using System.Numerics;
using static MathSolver.Services.TextbookFractionParser;

namespace MathSolver.Tests;

internal static partial class PuzzleTests
{
    internal static void CheckFractionPresentation()
    {
        ReducedFraction Evaluate(Node node) => node switch
        {
            Number number => new(BigInteger.Parse(number.Text.Replace(",", "")), 1),
            Group group => Evaluate(group.Content),
            Unary unary => new((unary.Operator == "+" ? 1 : -1) * Evaluate(unary.Content).Numerator, Evaluate(unary.Content).Denominator),
            Mixed mixed => new(BigInteger.Parse(mixed.Whole.Text) * BigInteger.Parse(mixed.Denominator.Text) + BigInteger.Parse(mixed.Numerator.Text), BigInteger.Parse(mixed.Denominator.Text)),
            Binary binary => Apply(binary.Operator, Evaluate(binary.Left), Evaluate(binary.Right)),
            _ => throw new InvalidOperationException()
        };
        ReducedFraction Apply(string op, ReducedFraction a, ReducedFraction b) => op switch
        {
            "+" => new(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator),
            "-" or "−" => new(a.Numerator * b.Denominator - b.Numerator * a.Denominator, a.Denominator * b.Denominator),
            "*" or "×" => new(a.Numerator * b.Numerator, a.Denominator * b.Denominator),
            "/" or "÷" => new(a.Numerator * b.Denominator, a.Denominator * b.Numerator),
            _ => throw new InvalidOperationException()
        };
        foreach (var (text, expected) in new (string, ReducedFraction)[]
        {
            ("(1/2+1/3)", new(5, 6)), ("(40+2)/(45-3)", new(1, 1)),
            ("[1/2+1/3]", new(5, 6)), ("{[3/4−(1/2+1/8)]} ÷ (1/4)", new(1, 2)),
            ("80*(1-1/4)*7/8", new(105, 2)), ("80/((1-1/4)*7/8)", new(2560, 21)),
            ("(17/8+1/9-1/10)", new(769, 360)), ("6/8", new(3, 4)),
            ("2 1/3", new(7, 3)), ("-2 1/3", new(-7, 3)), ("1 / 2 + 1 / 3", new(5, 6)),
            ("-3/4", new(-3, 4)), ("(4×6)/(5×7)", new(24, 35))
        })
        {
            Require(TryParse(text, out var parsed) && ContainsFraction(parsed!) && Evaluate(parsed!) == expected,
                "Textbook fraction layout changed the expression: " + text);
            var fragments = ParseLine("A. “" + text + "”.");
            Require(fragments.Count(fragment => fragment.Math is not null) == 1 &&
                string.Concat(fragments.Select(fragment => fragment.Text)) == "A. “" + text + "”.",
                "Display segmentation lost punctuation or a compact/grouped fraction.");
        }
        Require(TryParse("6/8", out var unreduced) && unreduced is Binary { Left: Number { Text: "6" }, Right: Number { Text: "8" } },
            "Display must preserve unreduced operands rather than silently solve the exercise.");
        var largeMixed = RationalExpressionEngine.Shared.EvaluateMixedNumbers(
            (5, 3000000000000000000, 5000000000000000000),
            (9, 7000000000000000000, 9000000000000000000), FractionOperation.Add);
        string reduction = largeMixed.WorkedSteps.SelectMany(step => step.MathLines)
            .First(line => line.Contains("88000000000000000000") && line.Contains('÷'));
        Require(ParseLine(reduction).Single().Math is Binary { Left: Binary { Left: Binary
            { Operator: "/", Left: Number { Text: "88000000000000000000" }, Right: Number { Text: "9000000000000000000" } } } },
            "The large mixed-number reduction must keep its original numerator and denominator in the layout tree.");
        Require(MathNumberDisplay.FormatInput("88000000000000000000", ".", false) == "8.8 × 10¹⁹" &&
            MathNumberDisplay.FormatInput("9000000000000000000", ".", false) == "9 × 10¹⁸",
            "Large operands must be formatted individually once the fraction structure has been parsed.");
        const string draft = "5 3000000000000000000/5000000000000000000 +";
        Require(MathNumberDisplay.FormatInput(draft, ".", false) == "5 (3 × 10¹⁸)/(5 × 10¹⁸) +" &&
            MathNumberDisplay.FormatInput(draft, ".", true) == draft,
            "Mixed-number input drafts must keep the original form in the full display mode.");
        var productSteps = new FractionCalculationEngine().Calculate(3, 4, 2, 5, FractionOperation.Multiply).Steps;
        Require(productSteps.SelectMany(step => step.MathLines).SelectMany(line => ParseLine(line))
            .Any(part => part.Math is Binary { Operator: "/", Left: Binary { Operator: "×" }, Right: Binary { Operator: "×" } }),
            "Fraction multiplication must keep both products inside the bar when the same textbook renderer renders its steps.");
        foreach (string text in new[] { "3/4 × 2/5", "3/4*2/5", "3 / 4 × 2 / 5 = ?", "2/3 × 2/3 = 4/9" })
        {
            var node = ParseLine(text).Single(part => part.Math is not null).Math!;
            var product = node is Binary { Operator: "=" } equation ? equation.Left : node;
            Require(product is Binary { Operator: "×" or "*",
                Left: Binary { Operator: "/", Left: Number, Right: Number },
                Right: Binary { Operator: "/", Left: Number, Right: Number } },
                "Multiplication must display two separate simple fractions: " + text);
        }
        foreach (var (text, expected) in new (string, ReducedFraction)[]
        {
            ("3/4 × 2/5", new(3, 10)), ("3/4 ÷ 2/5", new(15, 8)),
            ("2 1/3 × 2/5", new(14, 15)), ("2 1/3 ÷ 2/5", new(35, 6)),
            ("-3/4 × 2/5", new(-3, 10)), ("(1/2+1/3) ÷ 7/9", new(15, 14)),
            ("(4×6)/(5×7)", new(24, 35)), ("3/4 × 2/5 + 1/2", new(4, 5))
        })
        {
            var fragments = ParseLine(text);
            Require(fragments.Count(part => part.Math is not null) == 1 && Evaluate(fragments.Single(part => part.Math is not null).Math!) == expected,
                "Textbook operand binding changed the displayed value: " + text);
            Require(string.Concat(fragments.Select(part => part.Text)) == text, "Display binding lost original wording.");
        }
        Require(TryParse("3/4 ÷ 2/5", out var rawDivision) && Evaluate(rawDivision!) == new ReducedFraction(3, 40),
            "Display-only fraction binding must not change ordinary left-associative expression parsing.");
        Require(TryParse("1/2 ? (1/3+1/4)", out var comparison) && comparison is Binary { Operator: "?" },
            "Unanswered fraction comparisons must retain their placeholder.");
        Require(ParseLine("Ngày 03/10/2026, vận tốc 10 m/s.").All(fragment => fragment.Math is null),
            "Dates and unit slashes must remain plain text.");
        foreach (string fractionList in new[] { "Sắp xếp: 3/11, 8/11, 9/11.",
            "Sắp xếp: 3/11 -> 8/11 -> 9/11.", "Sắp xếp: 3/11->8/11->9/11." })
        {
            var listParts = ParseLine(fractionList);
            Require(listParts.Count(part => part.Math is not null) == 3 &&
                string.Concat(listParts.Select(part => part.Text)) == fractionList,
                "Fraction lists must retain textbook formatting and their original separators.");
        }
        foreach (string paragraph in new[] { "Giá trị (phân số 1/2+1/3).", "Đáp số “Phân số”: em ghi 2/3; đúng là 3/4.",
            "Phép tính: (1/2+1/3)=7/6; kết quả chưa đúng." })
        {
            var parts = ParseLine(paragraph);
            Require(parts.Any(part => part.Math is not null) && string.Concat(parts.Select(part => part.Text)) == paragraph,
                "Parenthetical prose or grading feedback lost its fractions/punctuation.");
        }
        Require(!TryParse("(1/2+)", out _) && !TryParse("1//2", out _) &&
            !TryParse(new string('(', 40) + "1/2" + new string(')', 40), out _),
            "Incomplete or excessive input must fail gracefully.");
        int count = 0;
        foreach (var language in new[] { AppLanguage.Vietnamese, AppLanguage.English })
        foreach (var tier in Enum.GetValues<CurriculumTier>())
        foreach (var type in ElementaryQuizGenerator.Types(QuizProblemKind.FractionSkills))
        for (int seed = 0; seed < 12; seed++)
        {
            var contract = new ElementaryQuizGenerator(new Random(seed)).Generate(ArithmeticQuizMode.Essay,
                QuizProblemKind.FractionSkills, type, language, tier).ElementaryProblem!;
            Require(contract.UsesFractionFormatting, $"{type}: fraction skills must use textbook formatting in the UI.");
            foreach (var step in contract.Reasoning!.Steps)
            {
                Require(TryParse(step.Expression, out var node) && Evaluate(node!) == step.Value,
                    $"{type}/{tier}: rendered numerator/denominator changes the calculation.");
                if (step.Expression.Contains('/'))
                    Require(ParseLine(step.Expression + " = " + step.DisplayValue).Any(fragment => fragment.Math is not null),
                        "A sample equation fell back to slash notation: " + step.Expression);
            }
            foreach (string text in new[] { contract.ProblemText, contract.SolutionText, contract.AnswerText,
                contract.PresentedText ?? "", contract.IsComparison ? contract.FormatComparison("?") : "" }.Concat(contract.ChoiceTexts!))
            foreach (string line in text.Split('\n'))
            {
                var fragments = ParseLine(line);
                Require(string.Concat(fragments.Select(fragment => fragment.Text)) == line,
                    "Fraction display lost story wording, answer labels or units.");
                foreach (var fragment in fragments.Where(fragment => fragment.Math is null))
                    Require(!System.Text.RegularExpressions.Regex.IsMatch(fragment.Text, @"\d\s*/\s*\d"),
                        $"{type}/{tier}: fraction not recognized in display: {line}");
            }
            count++;
        }
        Console.WriteLine($"  Checked {count} bilingual fraction-skill presentations, exact display trees, compact/grouped fractions, mixed numbers, choices, feedback syntax and punctuation.");
    }
}
