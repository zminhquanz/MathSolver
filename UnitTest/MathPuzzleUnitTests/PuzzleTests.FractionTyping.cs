using MathSolver.Services;
using System.Runtime.ExceptionServices;

namespace MathSolver.Tests;

internal static partial class PuzzleTests
{
    internal static void CheckFractionLivePreview()
    {
        string[] expressions =
        [
            "(1/2 + 1/3) × 3/4",
            "{[3/4 − (1/2 + 1/8)]} ÷ 1/4",
            "-3/4 + (2/5)",
            "(4×6)/(5×7)",
            "2 1/3 × 2/5",
            "1/2 ÷ 3/4 = 2/3",
            "((1)⁄(5))×4",
            "{[((1)⁄(5))] × 4}",
            "((([1+2]))⁄(5))²",
            "(4 1⁄2) + ((1)⁄(2))",
            "[(−4 1⁄2)]",
            "√(1/4) + 4 1/2 = 5",
            "√[4](81/16) + ∛(-8/27)"
        ];
        var exceptions = new List<string>();
        EventHandler<FirstChanceExceptionEventArgs> onException = (_, e) =>
        {
            if (e.Exception is FormatException &&
                e.Exception.StackTrace?.Contains(nameof(TextbookFractionParser), StringComparison.Ordinal) == true)
                exceptions.Add(e.Exception.StackTrace);
        };
        AppDomain.CurrentDomain.FirstChanceException += onException;
        try
        {
            foreach (string expression in expressions)
            for (int length = 0; length <= expression.Length; length++)
            {
                // All insertion/deletion prefixes can reach the preview on TextChanged.
                string input = expression[..length];
                bool valid = TextbookFractionParser.TryParse(input, out var node);
                Require(valid || node is null, "A failed parse retained a partial display tree.");
                var fragments = TextbookFractionParser.ParseLine(input);
                Require(string.Concat(fragments.Select(fragment => fragment.Text)) == input,
                    "Live preview lost characters while the user was typing.");
            }
            foreach (string invalid in new[] { "", "(", "1/", "1//2", "(1/2 +)", "[1/2 + 1/3)",
                new string('(', 40) + "1/2" + new string(')', 40), new string('-', 40) + "1/2", new string('1', 4100) })
                Require(!TextbookFractionParser.TryParse(invalid, out var node) && node is null,
                    "Malformed or excessive preview input was accepted.");
            Require(exceptions.Count == 0,
                $"Typing ordinary/incomplete fractions threw {exceptions.Count} first-chance FormatException(s).");
            foreach (string expression in expressions)
            {
                Require(TextbookFractionParser.TryParse(expression, out _), "Valid expression could not be rendered: " + expression);
                Require(TextbookFractionParser.ParseLine(expression).Any(fragment => fragment.Math is not null),
                    "A complete expression lost textbook fraction formatting: " + expression);
            }
            Require(TextbookFractionParser.ParseLine("√(9) = 3").Single().Math is
                TextbookFractionParser.Binary { Left: TextbookFractionParser.Radical },
                "A complete radical without a slash should retain textbook formatting.");
            Require(TextbookFractionParser.ParseLine("((1)⁄(5)) × 4").Single().Math is
                TextbookFractionParser.Binary { Operator: "×", Left: TextbookFractionParser.Binary
                    { Operator: "/", Left: TextbookFractionParser.Number { Text: "1" }, Right: TextbookFractionParser.Number { Text: "5" } } },
                "The generated grouping must disappear from a stacked fraction.");
            Require(TextbookFractionParser.ParseLine("{[((1)⁄(5))] × 4}").Single().Math is
                TextbookFractionParser.Group { Opening: '{', Content: TextbookFractionParser.Binary
                    { Left: TextbookFractionParser.Group { Opening: '[', Content: TextbookFractionParser.Binary { Operator: "/" } } } },
                "User-entered bracket types must survive around the fraction.");
            Require(TextbookFractionParser.TryParse("((([1+2]))⁄(5))", out var grouped) && grouped is
                TextbookFractionParser.Binary { Operator: "/", Left: TextbookFractionParser.Group
                    { Opening: '(', Content: TextbookFractionParser.Group { Opening: '[' } } },
                "Only the internal delimiter is removed from a grouped numerator.");
            Require(TextbookFractionParser.ParseLine("(4 1⁄2) + ((1)⁄(2))").Single().Math is
                TextbookFractionParser.Binary { Left: TextbookFractionParser.Mixed
                    { Whole.Text: "4", Numerator.Text: "1", Denominator.Text: "2" } },
                "The mixed-number template must lay out as three cells without internal parentheses.");
            Require(TextbookFractionParser.ParseLine("[(−4 1⁄2)]").Single().Math is
                TextbookFractionParser.Group { Opening: '[', Content: TextbookFractionParser.Unary
                    { Operator: "−", Content: TextbookFractionParser.Mixed } },
                "A signed mixed number must retain brackets entered by the user.");
        }
        finally { AppDomain.CurrentDomain.FirstChanceException -= onException; }
        Console.WriteLine("  Typed/deleted fraction prefixes and invalid input produced no first-chance formatting exceptions.");
    }
}
