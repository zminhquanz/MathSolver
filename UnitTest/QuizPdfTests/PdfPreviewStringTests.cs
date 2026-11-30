using MathSolver.Models;
using MathSolver.Services;
using MathSolver.Services.Printing;

internal static class PdfPreviewStringTests
{
    private sealed record PreviewRow(int Number, QuizPrintItem Item);

    internal static void Run()
    {
        // WinUI CollectionView calls ToString on its item for automation properties.
        // Most elementary exercises have fewer than two comparison operands.
        var contract = new ElementaryQuizContract(
            QuizProblemKind.NumberSense, ElementaryQuizType.Counting, AppLanguage.English,
            "Count the apples.", "There are seven apples.", ["7"], [],
            [new ElementaryAnswer("Count", new ReducedFraction(7, 1), "", "7")],
            RequiresSolution: false);
        var question = new ArithmeticQuizQuestion(
            new IntegerArithmeticExpression(3, ArithmeticOperation.Add, 4),
            ArithmeticQuizMode.Essay, 7, null, null, [], ElementaryProblem: contract);
        var item = new QuizPrintItem(question, contract.ProblemText, [], "7",
            contract.SolutionText, null, null, null, "preview-1");

        string preview = new PreviewRow(1, item).ToString();
        if (!preview.Contains("Count the apples.", StringComparison.Ordinal))
            throw new Exception("PDF preview lost its question's accessible text.");

        // A diagnostic string must also be safe for non-comparison contracts.
        _ = contract.ToString();
        Console.WriteLine("PASS PDF preview record ToString on a non-comparison exercise.");
    }
}
