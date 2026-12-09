using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MathSolver.Services.Notebooks;

internal enum NotebookPlotError { Formula, Range, Values }

internal sealed record NotebookPlot(double XMin, double XMax, double YMin, double YMax, double[] Values);

internal static class NotebookMath
{
    internal const int MaxWorkedLines = 24;
    internal const int MaxWorkedLineLength = 2048;
    internal const int MaxAnswerLength = 10_000;
    internal const int MaxRangeLength = 24;
    private const int SampleCount = 201;
    private const double MaxX = 1_000_000;
    private const double MaxY = 1e150;

    internal static NotebookResult Calculate(string text)
    {
        var result = RationalExpressionEngine.Shared.EvaluateComposite(text);
        string answer = result.IsApproximate
            ? RationalExpressionEngine.FormatApproximation(result.Result, CultureInfo.InvariantCulture)
            : result.Result.ToString();

        var steps = new List<string>();
        foreach (string line in result.WorkedSteps.SelectMany(step => step.MathLines))
        {
            if (steps.Count == MaxWorkedLines || line.Length > MaxWorkedLineLength)
                return new(answer, result.IsApproximate, [.. steps], HasMoreSteps: true);
            steps.Add(line);
        }
        return new(answer, result.IsApproximate, [.. steps], HasMoreSteps: false);
    }

    internal static bool TryPlot(string source, string? xMin, string? xMax,
        [NotNullWhen(true)] out NotebookPlot? plot, out NotebookPlotError error)
    {
        plot = null;
        error = NotebookPlotError.Range;
        if (!TryReadBound(xMin, out double min) || !TryReadBound(xMax, out double max) || max - min < 0.000001)
            return false;

        error = NotebookPlotError.Formula;
        string formula = source.Trim();
        int equals = formula.IndexOf('=');
        if (equals >= 0)
        {
            if (!formula.AsSpan(0, equals).Trim().Equals("y", StringComparison.OrdinalIgnoreCase)) return false;
            formula = formula[(equals + 1)..];
        }
        if (!AlgebraicIdentityExpressionParser.TryParse(formula, out var expression) || !HasOnlyX(expression))
            return false;

        error = NotebookPlotError.Values;
        double[] values = new double[SampleCount];
        double bottom = double.PositiveInfinity, top = double.NegativeInfinity;
        for (int i = 0; i < values.Length; i++)
        {
            double x = min + (max - min) * i / (values.Length - 1);
            double y = Evaluate(expression, x);
            if (!double.IsFinite(y) || Math.Abs(y) > MaxY) return false;
            values[i] = y;
            bottom = Math.Min(bottom, y);
            top = Math.Max(top, y);
        }

        double padding = Math.Max((top - bottom) * 0.08, Math.Max(Math.Abs(top), Math.Abs(bottom)) * 1e-12);
        if (bottom == top) padding = Math.Max(1, Math.Abs(top) * 0.08);
        plot = new(min, max, bottom - padding, top + padding, values);
        return true;
    }

    private static bool TryReadBound(string? text, out double value) =>
        double.TryParse(text?.Replace(',', '.').Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && double.IsFinite(value) && Math.Abs(value) <= MaxX;

    private static bool HasOnlyX(IdentityExpression expression) => expression switch
    {
        IdentityExpression.Variable v => v.Name is 'x' or 'X',
        IdentityExpression.Negated n => HasOnlyX(n.Operand),
        IdentityExpression.Power p => HasOnlyX(p.Base),
        IdentityExpression.Binary b => HasOnlyX(b.Left) && HasOnlyX(b.Right),
        IdentityExpression.Constant => true,
        _ => false
    };

    private static double Evaluate(IdentityExpression expression, double x) => expression switch
    {
        IdentityExpression.Variable => x,
        IdentityExpression.Constant c => (double)c.Value.Numerator / (double)c.Value.Denominator,
        IdentityExpression.Negated n => -Evaluate(n.Operand, x),
        IdentityExpression.Power p => Math.Pow(Evaluate(p.Base, x), p.Exponent),
        IdentityExpression.Binary { Operator: '+' } b => Evaluate(b.Left, x) + Evaluate(b.Right, x),
        IdentityExpression.Binary { Operator: '-' } b => Evaluate(b.Left, x) - Evaluate(b.Right, x),
        IdentityExpression.Binary { Operator: '*' } b => Evaluate(b.Left, x) * Evaluate(b.Right, x),
        _ => double.NaN
    };
}
