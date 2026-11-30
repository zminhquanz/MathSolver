using MathSolver.Models;
using MathSolver.Services;
using System.Reflection;

namespace MathSolver.Tests;

internal static partial class PuzzleTests
{
    internal static void CheckQuizContentRenderBuffers()
    {
        var render = typeof(QuizContentCatalog)
            .GetMethod("Render", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<QuizContentText, string, (string Name, string Value)[], string>>();
        var values = new (string Name, string Value)[] { ("a", "{b}"), ("b", "87") };
        var examples = new (string Template, string Expected)[]
        {
            ("{a} plus {b}", "{b} plus 87"),
            ("{{a}} and {a}", "{{a}} and {b}"),
            ("{{{a}}} and {b}", "{{{a}}} and 87"),
            ("{a}} and {{b}", "{a}} and {{b}"),
            ("{a}{b} {a}", "{b}87 {b}"),
            ("{unknown} {b}", "{unknown} 87"),
            ("No interpolation", "No interpolation")
        };
        foreach (var (template, expected) in examples)
        {
            var entry = new QuizContentText("Test", template, ["a", "b"]);
            Require(render(entry, "", values) == expected,
                $"Placeholder replacement changed for '{template}'.");
        }

        var byUnit = new QuizContentText("Unit", "{a}", ["a", "b"],
            new Dictionary<string, string> { ["kg"] = "({a}) {b}" });
        Require(render(byUnit, "kg", values) == "({b}) 87",
            "Unit-specific quiz template changed.");
        Require(render(byUnit, "other", values) == "{b}",
            "Fallback quiz template changed.");

        var special = new QuizContentText("Special", "{v.1-x}", ["v.1-x"]);
        Require(render(special, "", [("v.1-x", "ok")]) == "ok",
            "Placeholder names containing punctuation changed.");

        Parallel.For(0, 1000, index =>
        {
            var entry = new QuizContentText("Parallel", "{a} plus {b}", ["a", "b"]);
            Require(render(entry, "", values) == "{b} plus 87",
                "Concurrent rendering corrupted a quiz string.");
        });

        for (int warmup = 0; warmup < 500; warmup++)
            _ = QuizContentCatalog.Text(AppLanguage.Vietnamese,
                "ElementaryQuizGenerator.Generate.037", ("a", "12"), ("b", "35"));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
            _ = QuizContentCatalog.Text(AppLanguage.Vietnamese,
                "ElementaryQuizGenerator.Generate.037", ("a", "12"), ("b", "35"));
        double allocated = (GC.GetAllocatedBytesForCurrentThread() - before) / 10000.0;
        Require(allocated < 700, $"Render still allocates {allocated:F1} B/call.");
    }

    internal static void CheckWrongTextWithoutScratchCollections()
    {
        var wrongText = typeof(ElementaryQuizGenerator)
            .GetMethod("WrongText", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<ElementaryAnswer, int, bool, string>>();

        static ElementaryAnswer Answer(string value) =>
            new("Result", new ReducedFraction(0, 1), "", "", Text: value);

        foreach (bool vietnamese in new[] { true, false })
        {
            var language = QuizContentCatalog.CompatibilityLanguage(vietnamese);
            foreach (var (firstKey, count) in new[]
            {
                ("ElementaryQuizGenerator.WrongText.073", 4),
                ("ElementaryQuizGenerator.WrongText.077", 4),
                ("ElementaryQuizGenerator.WrongText.081", 3)
            })
            {
                int startingIndex = int.Parse(firstKey[^3..]);
                var choices = Enumerable.Range(startingIndex, count)
                    .Select(number => QuizContentCatalog.Text(language,
                        $"ElementaryQuizGenerator.WrongText.{number:000}")).ToArray();
                foreach (string current in choices)
                {
                    // Coincident/trùng nhau is currently handled by the likelihood fallback.
                    if (startingIndex == 77 && current == choices[^1])
                    {
                        Require(wrongText(Answer(current), 1, vietnamese) ==
                            QuizContentCatalog.Text(language, "ElementaryQuizGenerator.WrongText.081"),
                            "Unknown relation fallback changed.");
                        continue;
                    }
                    var possible = choices.Where(choice =>
                        !string.Equals(choice, current, StringComparison.OrdinalIgnoreCase)).ToArray();
                    for (int delta = 1; delta <= possible.Length; delta++)
                        Require(wrongText(Answer(current), delta, vietnamese) == possible[delta - 1],
                            $"WrongText option order changed for '{firstKey}', delta {delta}.");
                }
            }
        }

        foreach (string comparison in new[] { ">", "<", "=" })
        {
            string[] possible = [">", "<", "="];
            possible = possible.Where(text => text != comparison).ToArray();
            for (int delta = 1; delta <= 6; delta++)
                Require(wrongText(Answer(comparison), delta, true) == possible[(delta - 1) % 2],
                    "Comparison alternative order changed.");
        }

        var samples = new (string Label, ElementaryAnswer Answer, int Delta, double Limit)[]
        {
            ("Comparison", Answer(">"), 2, 100),
            ("Angle", Answer("acute"), 2, 550),
            ("Relation", Answer("parallel"), 2, 550),
            ("Likelihood", Answer("likely"), 2, 480)
        };
        foreach (var (label, answer, delta, limit) in samples)
        {
            for (int warmup = 0; warmup < 500; warmup++)
                _ = wrongText(answer, delta, false);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
                _ = wrongText(answer, delta, false);
            double allocated = (GC.GetAllocatedBytesForCurrentThread() - before) / 10000.0;
            Require(allocated < limit, $"WrongText {label} still allocates {allocated:F1} B/call.");
        }
    }

    internal static void CheckQuizChoiceScratchReuse()
    {
        static string[] GenerateChoices(ElementaryQuizGenerator generator, QuizProblemKind kind,
            ElementaryQuizType type)
        {
            var contract = generator.Generate(ArithmeticQuizMode.Essay, kind, type,
                AppLanguage.Vietnamese, CurriculumTier.ThreeStars).ElementaryProblem!;
            var choices = contract.ChoiceTexts!.ToArray();
            Require(choices.Length is >= 1 and <= 4, "Unexpected choice count.");
            Require(choices.Contains(contract.AnswerText), "Correct answer disappeared from choices.");
            return choices;
        }

        var scenarios = new (QuizProblemKind Kind, ElementaryQuizType Type)[]
        {
            (QuizProblemKind.TwoNumbers, ElementaryQuizType.SumRatio),
            (QuizProblemKind.Decimal, ElementaryQuizType.DecimalAdd),
            (QuizProblemKind.VisualGeometry, ElementaryQuizType.ParallelLines),
            (QuizProblemKind.Probability, ElementaryQuizType.ExperimentalProbability)
        };
        var first = new ElementaryQuizGenerator(new Random(7531));
        var second = new ElementaryQuizGenerator(new Random(7531));
        var retained = new List<(IReadOnlyList<string> Choices, string[] Snapshot)>();
        foreach (var scenario in scenarios)
            for (int iteration = 0; iteration < 125; iteration++)
            {
                var question = first.Generate(ArithmeticQuizMode.Essay, scenario.Kind, scenario.Type,
                    AppLanguage.Vietnamese, CurriculumTier.ThreeStars).ElementaryProblem!;
                var snapshot = question.ChoiceTexts!.ToArray();
                retained.Add((question.ChoiceTexts!, snapshot));
                Require(snapshot.SequenceEqual(GenerateChoices(second, scenario.Kind, scenario.Type)),
                    "Pooling changed seeded choice generation.");
            }

        Parallel.For(0, 16, worker =>
        {
            var generator = new ElementaryQuizGenerator(new Random(10000 + worker));
            for (int iteration = 0; iteration < 100; iteration++)
            {
                var scenario = scenarios[iteration % scenarios.Length];
                GenerateChoices(generator, scenario.Kind, scenario.Type);
            }
        });
        foreach (var (choices, snapshot) in retained)
            Require(choices.SequenceEqual(snapshot), "A previously returned choice array was modified.");

        foreach (bool expanded in new[] { false, true })
        {
            var generator = new ElementaryQuizGenerator(new Random(2107), expandNarratives: expanded);
            var replay = new ElementaryQuizGenerator(new Random(2107), expandNarratives: expanded);
            for (int iteration = 0; iteration < 100; iteration++)
            {
                var actual = generator.Generate(ArithmeticQuizMode.Essay, QuizProblemKind.TwoNumbers,
                    ElementaryQuizType.SumDifference, AppLanguage.Vietnamese, CurriculumTier.ThreeStars).ElementaryProblem!;
                var expected = replay.Generate(ArithmeticQuizMode.Essay, QuizProblemKind.TwoNumbers,
                    ElementaryQuizType.SumDifference, AppLanguage.Vietnamese, CurriculumTier.ThreeStars).ElementaryProblem!;
                Require(actual.ProblemText == expected.ProblemText && actual.ChoiceTexts!.SequenceEqual(expected.ChoiceTexts!),
                    "Two-number context selection changed across identical seeded generators.");
            }
        }
    }

    internal static void CheckAnswerTextPooling()
    {
        var singleAnswer = new ElementaryAnswer("Result", new ReducedFraction(12, 1), "kg", "12");
        var textAnswer = new ElementaryAnswer("Direction", new ReducedFraction(0, 1), "", "", Text: "parallel");
        var displayedAnswer = new ElementaryAnswer("Exact", new ReducedFraction(1, 2), "litres", "1/2",
            DisplayValue: "0.5");
        var answers = new[] { singleAnswer, textAnswer, displayedAnswer };

        ElementaryQuizContract Create(IReadOnlyList<ElementaryAnswer> selected) => new(
            QuizProblemKind.TwoNumbers, ElementaryQuizType.SumRatio, AppLanguage.English,
            "Test question", "Test solution", Array.Empty<string>(), Array.Empty<string>(),
            selected, RequiresSolution: false);

        var empty = Create(Array.Empty<ElementaryAnswer>());
        var single = Create([singleAnswer]);
        var combined = Create(answers);
        string expectedSingle = ElementaryQuizContract.FormatAnswer(singleAnswer);
        string expectedCombined = string.Join("; ", answers.Select(answer =>
            answer.Label + ": " + ElementaryQuizContract.FormatAnswer(answer)));

        Require(empty.AnswerText == "", "Empty answer formatting changed.");
        Require(single.AnswerText == expectedSingle, "Single-answer unit formatting changed.");
        Require(combined.AnswerText == expectedCombined, "Multiple answer labels or values changed.");

        var largeAnswer = new ElementaryAnswer("Long", new ReducedFraction(0, 1), "", "",
            Text: new string('x', 4096));
        Require(Create([largeAnswer]).AnswerText == largeAnswer.Text,
            "Long answer formatting was truncated.");
        Require(combined.AnswerText == expectedCombined,
            "Formatting after a long answer retained stale text.");

        Parallel.For(0, 8000, iteration =>
        {
            string actual = (iteration % 3) switch
            {
                0 => empty.AnswerText,
                1 => single.AnswerText,
                _ => combined.AnswerText
            };
            string expected = (iteration % 3) switch
            {
                0 => "",
                1 => expectedSingle,
                _ => expectedCombined
            };
            Require(actual == expected, "Concurrent answer formatting returned corrupted text.");
        });
    }
}
