using MathSolver.Models;
using MathSolver.Services;
using System.Numerics;

namespace MathSolver.Tests;

internal static partial class PuzzleTests
{
    private static void CheckCompositeExpressions(RationalExpressionEngine engine)
    {
        const string example = "2 + 4 1/2 × (3/5 − √(1/4))";
        var exact = new (string Text, ReducedFraction Value)[]
        {
            (example, new(49, 20)),
            (".5 + 0,25 + 1/4", new(1, 1)),
            ("(2/3)^(-2) + 0.25", new(5, 2)),
            ("−2^2", new(-4, 1)), ("(−2)^2", new(4, 1)), ("−2²", new(-4, 1)),
            ("2^3^2", new(512, 1)), ("(2^3)^2", new(64, 1)), ("2^(-2)", new(1, 4)),
            ("16^(1/4) + ∛(−8) + √[3](27/64)", new(3, 4)),
            ("(−8)^(-1/3)", new(-1, 2)), ("25^(0.5)", new(5, 1)),
            ("((2)⁄(3))^2", new(4, 9)), ("2/3^2", new(2, 9)), ("2^1/2", new(1, 1)),
            ("(4 1⁄2) ÷ ((3)⁄(4))", new(6, 1)),
            ("1/2 + 2*sqrt(CBRT (64)) + cbrt(-8)", new(5, 2))
        };
        foreach (var (text, value) in exact)
        {
            var result = engine.EvaluateComposite(text);
            Require(result.Result == value && !result.IsApproximate, $"Composite exact result for {text}: {result.Result}");
        }

        var worked = engine.EvaluateComposite(example).WorkedSteps;
        var steps = worked.Select(step => step.Kind).ToList();
        Require(steps.IndexOf(RationalExpressionStepKind.Root) < steps.IndexOf(RationalExpressionStepKind.Subtract) &&
            steps.IndexOf(RationalExpressionStepKind.Subtract) < steps.IndexOf(RationalExpressionStepKind.Multiply) &&
            steps[^1] == RationalExpressionStepKind.Add, "Composite worked steps must respect grouping and precedence.");
        var chain = engine.EvaluateComposite("2^3^2").WorkedSteps;
        Require(chain[0].MathLines[0] == "3 ^ 2 = 9" && chain[1].MathLines[0] == "2 ^ 9 = 512",
            "Evaluate the rightmost power before the outer power.");

        var approximate = engine.EvaluateComposite("√(4) + 2^(1/2) × 3");
        double numeric = (double)approximate.Result.Numerator / (double)approximate.Result.Denominator;
        Require(approximate.IsApproximate && Math.Abs(numeric - (2 + Math.Sqrt(2) * 3)) < 1e-12 &&
            approximate.WorkedSteps.SelectMany(step => step.MathLines).Any(line => line == "√(4) = 2") &&
            approximate.WorkedSteps.SelectMany(step => step.MathLines).Count(line => line.Contains('≈')) == 3,
            "Approximation must appear on the first inexact operation and propagate to its dependent steps.");
        Require(engine.EvaluateComposite("√(2)").WorkedSteps.Single().MathLines[0].Contains('≈'),
            "An irrational square root must be shown as an approximate worked step.");
        foreach (var (typed, radical) in new[] { ("sqrt(2)", "√(2)"), ("cbrt(3)", "∛(3)") })
        {
            var actual = engine.EvaluateComposite(typed);
            var expected = engine.EvaluateComposite(radical);
            Require(actual.Expression == expected.Expression && actual.Result == expected.Result && actual.IsApproximate &&
                actual.WorkedSteps.Single().MathLines.Single() == expected.WorkedSteps.Single().MathLines.Single() &&
                TextbookFractionParser.TryParse(actual.Expression, out var math, generalPowers: true) &&
                math is TextbookFractionParser.Radical,
                $"Render and evaluate {typed} the same as {radical}.");
        }
        Require(TextbookFractionParser.TryParse("2/3^2", out var printed, generalPowers: true) &&
            printed is TextbookFractionParser.Binary { Operator: "/", Right: TextbookFractionParser.Binary { Operator: "^" } } &&
            TextbookFractionParser.TryParse("2^1/2", out printed, generalPowers: true) &&
            printed is TextbookFractionParser.Binary { Operator: "/", Left: TextbookFractionParser.Binary { Operator: "^" } } &&
            TextbookFractionParser.ParseLine("√(2/3)^.5 ≈ 0.9036", generalPowers: true).Single().Math is not null,
            "Composite rendering must preserve powered denominators and combine radicals with decimal exponents.");
        foreach (var (text, error) in new[]
        {
            ("0^0", RationalExpressionError.UndefinedPower),
            ("0^(-2)", RationalExpressionError.DivisionByZero),
            ("(-2)^(1/2)", RationalExpressionError.NonRealRoot),
            ("sqrt(-2)", RationalExpressionError.NonRealRoot),
            ("sqrt[3](8)", RationalExpressionError.InvalidExpression),
            ("2cbrt(3)", RationalExpressionError.InvalidExpression),
            ("√[0](9)", RationalExpressionError.InvalidRootDegree),
            ("2^100000000000", RationalExpressionError.TooLarge),
            ("(-2)^1000000000", RationalExpressionError.TooLarge),
            ("2^", RationalExpressionError.InvalidExpression),
            ("2x+1", RationalExpressionError.InvalidExpression),
            ("sin(1)", RationalExpressionError.InvalidExpression)
        })
        {
            try { engine.EvaluateComposite(text); throw new InvalidOperationException($"Accepted invalid composite input: {text}"); }
            catch (RationalExpressionException e) { Require(e.Error == error, $"Incorrect composite error for {text}: {e.Error}"); }
        }
    }

    private static void CheckRequiredFractionOperand(RationalExpressionEngine engine)
    {
        foreach (var (input, expected) in new (string, ReducedFraction)[]
        {
            ("1/2", new(1, 2)),
            ("2 + (1 / 2)", new(5, 2)),
            ("1/2 − 1/2", new(0, 1)),
            ("((1+1)⁄(4))", new(1, 2)),
            ("4 1/2 × 2", new(9, 1)),
            ("(4 1⁄2) × 2", new(9, 1))
        })
        {
            Require(engine.EvaluateFractionExpression(input).Result == expected,
                $"Fraction expression rejected or miscomputed a fraction or mixed number: {input}");
        }

        foreach (var (input, expected) in new (string, RationalExpressionError)[]
        {
            ("7", RationalExpressionError.MissingFractionOperand),
            ("2 + 3 × 4", RationalExpressionError.MissingFractionOperand),
            ("8 ÷ 3", RationalExpressionError.MissingFractionOperand),
            ("8 : 3", RationalExpressionError.MissingFractionOperand),
            ("0.5 + 0.25", RationalExpressionError.MissingFractionOperand),
            ("", RationalExpressionError.Empty),
            ("1/2 +", RationalExpressionError.InvalidExpression),
            ("1/0", RationalExpressionError.DivisionByZero)
        })
        {
            try
            {
                engine.EvaluateFractionExpression(input);
                throw new InvalidOperationException($"Accepted invalid fraction expression: {input}");
            }
            catch (RationalExpressionException error)
            {
                Require(error.Error == expected, $"Wrong fraction-expression error for {input}: {error.Error}");
            }
        }

        Require(engine.EvaluateComposite("8 ÷ 3").Result == new ReducedFraction(8, 3) &&
            engine.Evaluate("2 + 3").Result == new ReducedFraction(5, 1),
            "The fraction operand requirement must stay within the fraction expression mode.");
    }

    internal static void CheckRationalExpressions()
    {
        var engine = RationalExpressionEngine.Shared;
        CheckRequiredFractionOperand(engine);
        var cases = new (string Input, ReducedFraction Expected)[]
        {
            ("1/2 + 1/3 × 3/4", new(3, 4)),
            ("(1/2 + 1/3) × 3/4", new(5, 8)),
            ("1/2 ÷ 3/4", new(2, 3)),
            ("1/2 : 3/4", new(2, 3)),
            ("1/2 x 3/4", new(3, 8)),
            ("24/4/2", new(3, 1)),
            ("{[3/4 − (1/2 + 1/8)]} ÷ 1/4", new(1, 2)),
            ("-1/2 × (-3/4) + 1/8", new(1, 2)),
            ("1/-2 + 3/4", new(1, 4)),
            ("2/4", new(1, 2)),
            ("1/2 - 1/2", new(0, 1)),
            ("50% + (1/2)²", new(3, 4)),
            ("123456789012345678901234567890/7 × 7", new(BigInteger.Parse("123456789012345678901234567890"), 1))
        };
        foreach (var (input, expected) in cases)
        {
            var result = engine.Evaluate(input);
            Require(result.Result == expected, $"Incorrect exact fraction: {input}");
            Require(EssayCalculationEvaluator.TryEvaluate(input, out var quiz, out _) &&
                quiz.Numerator == result.Result.Numerator && quiz.Denominator == result.Result.Denominator,
                $"Calculator and quiz evaluation diverged: {input}");
        }
        var traced = engine.Evaluate("1/2 + 1/3 × 3/4");
        Require(traced.Steps.SequenceEqual(new[] { "1/3 × 3/4 = 1/4", "1/2 + 1/4 = 3/4" }),
            "Worked steps did not follow precedence or preserve fractional operands.");
        var detailedSum = engine.Evaluate("((1)⁄(2)) + ((4)⁄(5))", allowMathTemplates: true, includeWorkedSteps: true);
        Require(detailedSum.Result == new ReducedFraction(13, 10) &&
            detailedSum.WorkedSteps.Select(step => step.Kind).SequenceEqual(new[]
            {
                RationalExpressionStepKind.CommonDenominator, RationalExpressionStepKind.Add
            }) &&
            detailedSum.WorkedSteps[0].DescriptionArguments.SequenceEqual(new[] { "2", "5", "10" }) &&
            detailedSum.WorkedSteps[0].MathLines.SequenceEqual(new[]
            {
                "10 ÷ 2 = 5", "1/2 = ((1 × 5)⁄(2 × 5)) = 5/10",
                "10 ÷ 5 = 2", "4/5 = ((4 × 2)⁄(5 × 2)) = 8/10"
            }) &&
            detailedSum.WorkedSteps[1].MathLines[^1] == "5/10 + 8/10 = ((5 + 8)⁄(10)) = 13/10",
            "Show the least common denominator, each scaling factor, and the sum of the resulting numerators.");
        var detailedProduct = engine.Evaluate("1/2 + (3/4 − 1/4) × 2/3", includeWorkedSteps: true);
        Require(detailedProduct.Result == new ReducedFraction(5, 6) &&
            detailedProduct.WorkedSteps.Select(step => step.Kind).SequenceEqual(new[]
            {
                RationalExpressionStepKind.Subtract, RationalExpressionStepKind.Simplify,
                RationalExpressionStepKind.Multiply, RationalExpressionStepKind.Simplify,
                RationalExpressionStepKind.CommonDenominator, RationalExpressionStepKind.Add
            }), "Detailed steps must keep bracket and multiplication precedence.");
        var ungrouped = engine.Evaluate("1/2 + 1/2 + 3/4 × 2/3", includeWorkedSteps: true);
        Require(ungrouped.WorkedSteps[0].Kind == RationalExpressionStepKind.Multiply,
            "Show multiplication before independent additions at the same bracket depth.");
        var detailedDivision = engine.Evaluate("1/2 ÷ 3/4", includeWorkedSteps: true);
        Require(detailedDivision.Result == new ReducedFraction(2, 3) &&
            detailedDivision.WorkedSteps.Select(step => step.Kind).SequenceEqual(new[]
            {
                RationalExpressionStepKind.Divide, RationalExpressionStepKind.Multiply, RationalExpressionStepKind.Simplify
            }) &&
            detailedDivision.WorkedSteps[0].MathLines[0] == "1/2 ÷ 3/4 = 1/2 × 4/3" &&
            detailedDivision.WorkedSteps[1].MathLines[0] == "1/2 × 4/3 = ((1 × 4)⁄(2 × 3)) = 4/6" &&
            detailedDivision.WorkedSteps[2].DescriptionArguments.SequenceEqual(new[] { "2" }) &&
            detailedDivision.WorkedSteps[2].MathLines[0] == "4/6 = ((4 ÷ 2)⁄(6 ÷ 2)) = 2/3",
            "Division must show the reciprocal, the product and the factor used to reduce it.");
        var unreduced = engine.Evaluate("((2)⁄(4)) + 1/2", allowMathTemplates: true, includeWorkedSteps: true);
        Require(unreduced.WorkedSteps[0].Kind == RationalExpressionStepKind.Simplify &&
            unreduced.WorkedSteps[0].MathLines[0] == "2/4 = ((2 ÷ 2)⁄(4 ÷ 2)) = 1/2" &&
            unreduced.WorkedSteps[^1].MathLines[0] == "2/2 = ((2 ÷ 2)⁄(2 ÷ 2)) = 1",
            "Show real simplification steps for both the operands and result.");
        var displayedProduct = engine.Evaluate("((1)⁄(5))*4", allowMathTemplates: true, includeWorkedSteps: true);
        Require(displayedProduct.Result == new ReducedFraction(4, 5) &&
            displayedProduct.Expression == "((1)⁄(5)) × 4" &&
            displayedProduct.WorkedSteps[0].MathLines[0].Contains("((1 × 4)⁄(5 × 1))", StringComparison.Ordinal),
            "The result and worked steps must preserve the internal fraction marker for rendering.");
        Require(engine.Evaluate("3×4").Expression == "3 × 4", "Integer multiplication must display spaced operands.");
        var mixedTemplate = engine.Evaluate("(4 1⁄2) + ((1)⁄(2))", allowMathTemplates: true, includeWorkedSteps: true);
        Require(mixedTemplate.Result == new ReducedFraction(5, 1) &&
            mixedTemplate.WorkedSteps[0].MathLines[0] == "4 1/2 = ((4 × 2 + 1)⁄(2)) = 9/2",
            "The mixed-number keypad template must become an improper fraction before arithmetic.");
        var negativeMixed = engine.Evaluate("−4 2/4 + 1/2", allowMathTemplates: true, includeWorkedSteps: true);
        Require(negativeMixed.Result == new ReducedFraction(-4, 1) &&
            negativeMixed.WorkedSteps[0].MathLines[0] == "−4 2/4 = −((4 × 4 + 2)⁄(4)) = -18/4" &&
            negativeMixed.WorkedSteps[1].Kind == RationalExpressionStepKind.Simplify &&
            negativeMixed.WorkedSteps[1].MathLines[0] == "-18/4 = ((-18 ÷ 2)⁄(4 ÷ 2)) = -9/2",
            "Keep the sign of a mixed number across its conversion and reduction.");
        var complex = engine.Evaluate("((1/3 + 1/6)⁄(1/8 + 1/8)) − 1/4", allowMathTemplates: true, includeWorkedSteps: true);
        Require(complex.Result == new ReducedFraction(7, 4) &&
            complex.WorkedSteps.Select(step => step.Kind).SequenceEqual(new[]
            {
                RationalExpressionStepKind.CommonDenominator, RationalExpressionStepKind.Add, RationalExpressionStepKind.Simplify,
                RationalExpressionStepKind.Add, RationalExpressionStepKind.Simplify,
                RationalExpressionStepKind.ComplexFraction, RationalExpressionStepKind.Divide, RationalExpressionStepKind.Multiply,
                RationalExpressionStepKind.Simplify, RationalExpressionStepKind.CommonDenominator, RationalExpressionStepKind.Subtract
            }), "Evaluate the numerator and denominator of a complex fraction before dividing and using the quotient.");
        Require(engine.Evaluate("(−4 1⁄2) × 2", allowMathTemplates: true).Result == new ReducedFraction(-9, 1),
            "The sign of the whole part must apply to the complete mixed number.");
        foreach (var (template, expected) in new[] {
            ("(4 5⁄2)", RationalExpressionError.InvalidExpression),
            ("(4 1⁄0)", RationalExpressionError.DivisionByZero) })
        {
            try { engine.Evaluate(template, allowMathTemplates: true); throw new InvalidOperationException($"Accepted invalid mixed template: {template}"); }
            catch (RationalExpressionException e) { Require(e.Error == expected, $"Incorrect error for {template}"); }
        }
        Require(!engine.TryEvaluate("(4 1⁄2)", out _, out _), "The keypad template must stay specific to the calculator.");
        foreach (var (operation, expected, display) in new[]
        {
            (FractionOperation.Add, new ReducedFraction(3, 1), "3"),
            (FractionOperation.Subtract, new ReducedFraction(-1, 2), "-1/2"),
            (FractionOperation.Multiply, new ReducedFraction(35, 16), "2 3/16"),
            (FractionOperation.Divide, new ReducedFraction(5, 7), "5/7")
        })
        {
            var mixedOperation = engine.EvaluateMixedNumbers((1, 1, 4), (1, 3, 4), operation);
            Require(mixedOperation.Result == expected &&
                RationalExpressionEngine.FormatMixedResult(mixedOperation.Result) == display &&
                mixedOperation.WorkedSteps.Count(step => step.Kind == RationalExpressionStepKind.ConvertMixed) == 2,
                $"Incorrect result or worked solution for the dedicated mixed-number operation: {operation}.");
        }
        Require(RationalExpressionEngine.FormatMixedResult(new ReducedFraction(-35, 16)) == "-2 3/16",
            "Formatting an improper fraction as a negative mixed number lost its sign.");
        Require(engine.Evaluate("2+((1)⁄(2))+(4 1⁄2)", allowMathTemplates: true).Result == new ReducedFraction(7, 1),
            "Expression mode must allow an integer, a fraction and a mixed number in one expression.");
        Require(engine.Evaluate("0.125 + 1/8", preferDecimalNotation: true).Result == new ReducedFraction(1, 4),
            "Decimal input must remain exact.");
        foreach (var (input, expected) in new (string, ReducedFraction)[]
        {
            ("4 1/2 + 1/2", new(5, 1)),
            ("-4 1/2", new(-9, 2)),
            ("√(((1)/(4))) + (4 1/2)", new(5, 1)),
            ("∛(-8/27)", new(-2, 3)),
            ("√[4](81/16)", new(3, 2)),
            ("√[1+2](∛(512))", new(2, 1)),
            ("((1+2))/(2+4)", new(1, 2))
        })
        {
            var result = engine.Evaluate(input, preferDecimalNotation: true, allowMathTemplates: true);
            Require(result.Result == expected && !result.IsApproximate, $"Incorrect exact template result: {input}");
        }
        var irrational = engine.Evaluate("√(2) + 1", allowMathTemplates: true);
        Require(irrational.IsApproximate &&
            Math.Abs((double)irrational.Result.Numerator / (double)irrational.Result.Denominator - (Math.Sqrt(2) + 1)) < 1e-12,
            "Irrational roots should remain marked as approximate in later operations.");
        CheckCompositeExpressions(engine);
        foreach (var (input, expected) in new[]
        {
            ("√[0](4)", RationalExpressionError.InvalidRootDegree),
            ("√[-2](4)", RationalExpressionError.InvalidRootDegree),
            ("√[1/2](4)", RationalExpressionError.InvalidRootDegree),
            ("√(-4)", RationalExpressionError.NonRealRoot),
            ("2 3/2", RationalExpressionError.InvalidExpression),
            ("2 1/0", RationalExpressionError.DivisionByZero),
            ("√()", RationalExpressionError.InvalidExpression),
            ("4((1)/(2))", RationalExpressionError.InvalidExpression),
            ("4(2 1/2)", RationalExpressionError.InvalidExpression)
        })
        {
            try { engine.Evaluate(input, allowMathTemplates: true); throw new InvalidOperationException($"Accepted invalid template: {input}"); }
            catch (RationalExpressionException e) { Require(e.Error == expected, $"Incorrect template error for {input}"); }
        }
        Require(!engine.TryEvaluate("4 1/2", out _, out _) && !engine.TryEvaluate("√(4)", out _, out _),
            "Calculator-only templates must not silently change the quiz grammar.");
        var arithmetic = new MathSolver.Services.Core.BasicArithmeticEngine();
        Require(arithmetic.EvaluateWholeNumberExpression("(24 ÷ 4) ÷ 2").ResultNumerator == 3,
            "Integer-only mode lost ordinary division.");
        Require(arithmetic.EvaluateWholeNumberExpression("1,234 + 1").ResultNumerator == 1235,
            "Correct integer thousands separators must still work.");
        foreach (string input in new[] { "1/2", "1 ÷ 2", "1:2" })
        {
            var result = arithmetic.EvaluateWholeNumberExpression(input);
            Require(result.ResultNumerator == 1 && result.ResultDenominator == 2 &&
                result.NormalizedExpression.Replace(" ", "", StringComparison.Ordinal) == "1÷2" &&
                result.Steps.SequenceEqual(new[] { "1 ÷ 2 = 0.5" }),
                $"Integer operands must allow an exact non-integer quotient and display division: {input}");
        }
        Require(arithmetic.EvaluateWholeNumberExpression("1/2 × 4").ResultNumerator == 2 &&
            arithmetic.EvaluateWholeNumberExpression("1 ÷ 2/4").ResultDenominator == 8,
            "Slash must use the same precedence and left associativity as ordinary division.");
        try { arithmetic.EvaluateWholeNumberExpression("1/0"); throw new InvalidOperationException("Accepted division by zero."); }
        catch (ArithmeticExpressionException exception)
        { Require(exception.Error == ArithmeticExpressionError.DivisionByZero, "Slash division should report division by zero."); }
        foreach (string input in new[] { "2.5 + 1", "2,5 + 1", "4 1/2", "√(4)", "∛(8)" })
        {
            try { arithmetic.EvaluateWholeNumberExpression(input); throw new InvalidOperationException($"Accepted non-integer expression: {input}"); }
            catch (ArithmeticExpressionException) { }
        }
        foreach (var (input, error) in new[]
        {
            ("", RationalExpressionError.Empty),
            (new string('1', RationalExpressionEngine.MaximumLength + 1), RationalExpressionError.TooLong),
            ("1/(2-2)", RationalExpressionError.DivisionByZero),
            ("1/0", RationalExpressionError.DivisionByZero),
            ("1/2 +", RationalExpressionError.InvalidExpression),
            ("[1/2 + 3/4)", RationalExpressionError.InvalidExpression),
            ("1/2 3/4", RationalExpressionError.InvalidExpression),
            ("1+abc", RationalExpressionError.InvalidExpression)
        })
        {
            try { engine.Evaluate(input); throw new InvalidOperationException($"Accepted invalid expression: {input}"); }
            catch (RationalExpressionException exception)
            { Require(exception.Error == error, $"Incorrect error for '{input}': {exception.Error}"); }
            Require(!engine.TryEvaluate(input, out _, out _), "Invalid input escaped the non-throwing quiz API.");
        }
        string tooLarge = "9";
        for (int i = 0; i < 12; i++) tooLarge = "(" + tooLarge + ")³";
        try { engine.Evaluate(tooLarge); throw new InvalidOperationException("Unbounded intermediate growth was accepted."); }
        catch (RationalExpressionException exception)
        { Require(exception.Error == RationalExpressionError.TooLarge, "Intermediate-size limit reported the wrong error."); }
        Parallel.For(0, 100, i =>
        {
            Require(engine.Evaluate($"{i}/3 + 1/3").Result == new ReducedFraction(i + 1, 3),
                "Shared evaluator leaked state between concurrent calculator/quiz calls.");
        });
    }
}
