using MathSolver.Models;
using MathSolver.Services.Notebooks;

namespace MathSolver.Tests;

internal static partial class PuzzleTests
{
    public static void CheckCalculationNotebook() => CheckNotebookAsync().GetAwaiter().GetResult();

    private static async Task CheckNotebookAsync()
    {
        var result = NotebookMath.Calculate("1/2 + 3/4");
        Require(result.Answer == "5/4" && !result.IsApproximate && result.Steps.Length > 0,
            "Notebook must retain the exact result and worked steps.");
        Require(NotebookMath.Calculate("sqrt(2)").IsApproximate, "Approximation must stay marked.");
        try
        {
            _ = NotebookMath.Calculate("1 / 0");
            throw new InvalidOperationException("Zero divisor was accepted.");
        }
        catch (RationalExpressionException e) when (e.Error == RationalExpressionError.DivisionByZero) { }

        Require(NotebookMath.TryPlot("x^2 - 4", "-5", "5", out var plot, out _), "Valid parabola was rejected.");
        double[] values = plot!.Values;
        Require(values[0] == 21 && values[^1] == 21 && values[100] == -4 && values[60] == 0 && values[140] == 0,
            "Parabola must have its vertex at (0, -4) and roots at ±2.");
        Require(NotebookMath.TryPlot("y = 0,5x", "-2,5", "2,5", out plot, out _) && plot!.Values[0] == -1.25,
            "Decimal commas and the optional y = prefix must be accepted.");
        Require(!NotebookMath.TryPlot("x + a", "-5", "5", out _, out _) &&
                !NotebookMath.TryPlot("x", "5", "5", out _, out _) &&
                !NotebookMath.TryPlot("x", "-Infinity", "5", out _, out _), "Invalid graph input was accepted.");

        string folder = Path.Combine(Path.GetTempPath(), $"mathsolver-notebook-test-{Guid.NewGuid():N}");
        try
        {
            var store = new NotebookStore(folder);
            var note = NotebookBlock.Create(NotebookBlockKind.Note) with { Text = "Bài toán số 1\nDữ kiện" };
            var expression = NotebookBlock.Create(NotebookBlockKind.Expression) with { Text = "1/2 + 3/4", Result = result };
            var graph = NotebookBlock.Create(NotebookBlockKind.Graph) with { Text = "x^2 - 4", IsPlotted = true };
            var document = new NotebookDocument(Guid.NewGuid(), "Parabol", DateTimeOffset.UtcNow, [note, expression, graph]);
            var saved = await store.SaveAsync(document);
            var restored = await new NotebookStore(folder).LoadAsync(saved.Id);
            Require(restored.Blocks.Select(block => block.Id).SequenceEqual(document.Blocks.Select(block => block.Id)) &&
                restored.Blocks[0].Text == note.Text && restored.Blocks[1].Result?.Answer == "5/4" && restored.Blocks[2].IsPlotted,
                "The library must preserve ordered content, result snapshots and plot definitions.");
            saved = await store.SaveAsync(restored with { Title = "Parabol đã sửa" });
            try
            {
                await store.SaveAsync(saved with { Version = 999 });
                throw new InvalidOperationException("Unsupported format overwrote a notebook.");
            }
            catch (InvalidDataException) { }
            await File.WriteAllTextAsync(Path.Combine(folder, $"{Guid.NewGuid():N}.json"), "{invalid");
            var notebooks = await store.ListAsync();
            Require(notebooks.Count == 1 && notebooks[0].Title == "Parabol đã sửa", "Library must keep healthy notebooks visible.");
            await store.DeleteAsync(saved.Id);
            await store.DeleteAsync(saved.Id);
            Require((await store.ListAsync()).Count == 0, "Deletion must remove only the chosen notebook and support retry.");
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
