using System.Globalization;
using MathSolver.Controls;
using MathSolver.Models;
using MathSolver.Services;
using MathSolver.Views.Base;

namespace MathSolver.Views;

public partial class CompositeExpressionView : LocalizedSolverView
{
    private RationalExpressionResult? _result;
    private RationalExpressionError? _error;

    public CompositeExpressionView()
    {
        InitializeComponent();
        LocalizationService.ExcludeSubtreeFromLegacyTracking(StepList);
        LocalizationService.ExcludeSubtreeFromLegacyTracking(ErrorLabel);
        InitializeLocalization();
    }

    protected override void RefreshLocalizedContent()
    {
        base.RefreshLocalizedContent();
        UpdateOutput();
    }

    protected override void OnSolverUnloaded() => ExpressionEditor.CloseKeys();

    private void OnExpressionChanged(object? sender, EventArgs e)
    {
        if (_result is not null || _error is not null)
        {
            _result = null;
            _error = null;
            UpdateOutput();
        }

        UpdatePreview();
    }

    private void OnKeypadVisibilityChanged(object? sender, EventArgs e)
    {
        InputGuide.IsVisible = !ExpressionEditor.IsKeypadOpen;
        if (!ExpressionEditor.IsKeypadOpen) return;

        Dispatcher.Dispatch(() =>
        {
            if (ExpressionEditor.IsKeypadOpen && WorkspaceScroll.IsLoaded && WorkspaceScroll.Handler is not null)
                _ = WorkspaceScroll.ScrollToAsync(0, 0, false);
        });
    }

    private void OnCalculateClicked(object? sender, EventArgs e)
    {
        try
        {
            _result = RationalExpressionEngine.Shared.EvaluateComposite(ExpressionEditor.Expression);
            _error = null;
        }
        catch (RationalExpressionException error)
        {
            _result = null;
            _error = error.Error;
            UpdateOutput();
            Dispatcher.Dispatch(() =>
            {
                if (ErrorLabel.IsVisible && WorkspaceScroll.Handler is not null)
                    _ = WorkspaceScroll.ScrollToAsync(ErrorLabel, ScrollToPosition.MakeVisible, false);
            });
            return;
        }

        ExpressionEditor.CloseKeys();
        ExpressionPreview.IsVisible = false;
        UpdateOutput();
        SolverWorkspace.RevealResult(AnswerCard);
    }

    private void OnClearClicked(object? sender, EventArgs e)
    {
        ExpressionEditor.CloseKeys();
        ExpressionEditor.Clear();
        if (WorkspaceScroll.Handler is not null)
            _ = WorkspaceScroll.ScrollToAsync(0, 0, false);
    }

    private void UpdatePreview()
    {
        string input = ExpressionEditor.Expression;
        string preview = string.Empty;
        if (input.Length <= RationalExpressionEngine.MaximumLength && !input.Contains('□'))
        {
            input = RationalExpressionEngine.NormalizeRootAliases(input);
            if (input.IndexOfAny(['/', '⁄', '√', '∛', '^', '²', '³']) >= 0)
                preview = RationalExpressionEngine.FormatForDisplay(input);
        }

        bool show = preview.Length > 0 && TextbookFractionParser.TryParse(preview, out _, generalPowers: true);
        ExpressionPreview.IsVisible = show;
        ExpressionPreview.Expression = show ? preview : string.Empty;
    }

    private void UpdateOutput()
    {
        ErrorLabel.IsVisible = _error is not null;
        ErrorLabel.Text = _error is { } error ? DescribeError(error) : string.Empty;
        AnswerCard.IsVisible = _result is not null;
        StepsCard.IsVisible = _result?.WorkedSteps.Count > 0;
        if (_result is not { } result)
        {
            AnswerMath.Expression = string.Empty;
            ApproximationNote.IsVisible = false;
            BindableLayout.SetItemsSource(StepList, null);
            return;
        }

        string answer = result.IsApproximate
            ? RationalExpressionEngine.FormatApproximation(result.Result)
            : result.Result.ToString();
        string relation = result.IsApproximate ? "≈" : "=";
        AnswerMath.Expression = $"{result.Expression} {relation} {answer}";
        ApproximationNote.IsVisible = result.IsApproximate;
        BindableLayout.SetItemsSource(StepList, result.WorkedSteps.Select(CreateStep).ToArray());
    }

    private static string DescribeError(RationalExpressionError error)
    {
        string prefix = error is RationalExpressionError.Empty or RationalExpressionError.TooLong
            or RationalExpressionError.InvalidExpression or RationalExpressionError.NonRealRoot
            ? "CompositeExpression.Error."
            : "Fraction.Expression.Error.";
        return LocalizationService.TranslateKey(prefix + error);
    }

    private static FractionSolutionStep CreateStep(RationalExpressionStep detail, int index)
    {
        bool isApproximate = detail.MathLines.Any(line => line.Contains('≈'));
        string titleKey = isApproximate && detail.Kind == RationalExpressionStepKind.Divide
            ? "CompositeExpression.Worked.Divide"
            : $"Fraction.Expression.Worked.{detail.Kind}";
        string description = isApproximate || detail.Kind is RationalExpressionStepKind.Root or RationalExpressionStepKind.Power
            or RationalExpressionStepKind.Percent
            ? string.Empty
            : string.Format(CultureInfo.CurrentCulture,
                LocalizationService.TranslateKey($"Fraction.Expression.Worked.{detail.Kind}.Description"),
                detail.DescriptionArguments);
        var step = new FractionSolutionStep
        {
            Title = string.Format(CultureInfo.CurrentCulture,
                LocalizationService.TranslateKey("Fraction.Expression.WorkedStep"), index + 1,
                LocalizationService.TranslateKey(titleKey)),
            Description = description
        };
        foreach (string line in detail.MathLines)
            step.MathLines.Add(line);
        return step;
    }
}
