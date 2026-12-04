using MathSolver.Models;
using MathSolver.Services;
using System.Globalization;
using System.Numerics;

namespace MathSolver.Views;

public partial class FractionView
{
    private enum FractionInputMode
    {
        Fraction,
        MixedNumber,
        Expression
    }

    private static string ExpressionText(string key) => LocalizationService.TranslateKey("Fraction.Expression." + key);
    private static string MixedText(string key) => LocalizationService.TranslateKey("Fraction.Mixed." + key);

    private void UpdateInputMode()
    {
        bool isFraction = _inputMode == FractionInputMode.Fraction;
        bool isMixed = _inputMode == FractionInputMode.MixedNumber;
        bool isExpression = _inputMode == FractionInputMode.Expression;
        FractionInputGrid.IsVisible = FractionInputTitleLabel.IsVisible = isFraction;
        MixedInputGrid.IsVisible = MixedInputTitleLabel.IsVisible = isMixed;
        FractionExpressionInputPanel.IsVisible = FractionExpressionInputTitleLabel.IsVisible = isExpression;
        OperationCard.IsVisible = !isExpression;
        CommonDenominatorButton.IsVisible = isFraction;
        if (!isExpression)
            FractionExpressionEditor.CloseKeys();

        RefreshModeSelection();
        RefreshOperationSelection();
        ConfigureOperationLayout();
        ResetOutput();
    }

    private void RefreshModeSelection()
    {
        Button selectedButton = _inputMode switch
        {
            FractionInputMode.MixedNumber => MixedNumberModeButton,
            FractionInputMode.Expression => FractionExpressionButton,
            _ => FractionModeButton
        };
        SelectionButtonStyler.Select(selectedButton, FractionModeButton, MixedNumberModeButton, FractionExpressionButton);
    }

    private void SelectInputMode(FractionInputMode mode)
    {
        if (mode == _inputMode)
            return;
        _inputMode = mode;
        UpdateInputMode();
    }

    private void OnFractionModeClicked(object? sender, EventArgs e) => SelectInputMode(FractionInputMode.Fraction);

    private void OnMixedNumberModeClicked(object? sender, EventArgs e) => SelectInputMode(FractionInputMode.MixedNumber);

    private void OnFractionExpressionClicked(object? sender, EventArgs e)
    {
        SelectInputMode(FractionInputMode.Expression);
        FractionExpressionEditor.FocusInput();
    }

    private void OnFractionExpressionChanged(object? sender, EventArgs e)
    {
        string text = FractionExpressionEditor.Expression;
        string preview = text.Length <= RationalExpressionEngine.MaximumLength && !text.Contains('□')
            ? RationalExpressionEngine.FormatForDisplay(text)
            : string.Empty;
        FractionExpressionPreview.IsVisible = preview.Length > 0 &&
            (!preview.Contains(RationalExpressionEngine.FractionBar) || TextbookFractionParser.TryParse(preview, out _));
        FractionExpressionPreview.Expression = FractionExpressionPreview.IsVisible ? preview : string.Empty;
        if (_inputMode == FractionInputMode.Expression) ResetOutput();
    }

    private void OnFractionKeypadOpened(object? sender, EventArgs e)
    {
        Dispatcher.Dispatch(() =>
        {
            if (_inputMode == FractionInputMode.Expression && FractionExpressionEditor.IsKeypadOpen &&
                FractionScrollView.Handler is not null)
                _ = FractionScrollView.ScrollToAsync(FractionExpressionEditor, ScrollToPosition.Start, animated: true);
        });
    }

    private void CalculateFractionExpression()
    {
        string expression = FractionExpressionEditor.Expression;
        if (string.IsNullOrWhiteSpace(expression))
        {
            ShowFractionExpressionError(RationalExpressionError.Empty);
            return;
        }

        try
        {
            var result = RationalExpressionEngine.Shared.EvaluateFractionExpression(expression);
            PublishRationalResult(result, result.IsApproximate
                ? RationalExpressionEngine.FormatApproximation(result.Result)
                : result.Result.ToString());
            FractionExpressionEditor.CloseKeys();
        }
        catch (RationalExpressionException error)
        {
            ShowFractionExpressionError(error.Error);
        }
    }

    private void ShowFractionExpressionError(RationalExpressionError error)
    {
        ShowError(ExpressionText("Error." + error));
        FractionExpressionEditor.FocusInput();
        Dispatcher.Dispatch(() =>
        {
            if (ErrorBorder.IsVisible && FractionScrollView.IsLoaded && FractionScrollView.Handler is not null)
                _ = FractionScrollView.ScrollToAsync(ErrorBorder, ScrollToPosition.MakeVisible, animated: false);
        });
    }

    private void CalculateMixedNumbers()
    {
        if (!TryReadMixedOperand(FirstWholeEntry, FirstMixedNumeratorEntry, FirstMixedDenominatorEntry, "First", out var left) ||
            !TryReadMixedOperand(SecondWholeEntry, SecondMixedNumeratorEntry, SecondMixedDenominatorEntry, "Second", out var right))
            return;

        try
        {
            var result = RationalExpressionEngine.Shared.EvaluateMixedNumbers(left, right, SelectedOperation);
            PublishRationalResult(result, RationalExpressionEngine.FormatMixedResult(result.Result));
        }
        catch (RationalExpressionException error)
        {
            ShowError(ExpressionText("Error." + error.Error));
        }
    }

    private bool TryReadMixedOperand(Entry whole, Entry numerator, Entry denominator, string operand,
        out (Int128 Whole, Int128 Numerator, Int128 Denominator) value)
    {
        value = default;
        if (!TryReadMixedField(whole, operand, "Whole", out value.Whole) ||
            !TryReadMixedField(numerator, operand, "Numerator", out value.Numerator) ||
            !TryReadMixedField(denominator, operand, "Denominator", out value.Denominator))
            return false;

        if (value.Numerator <= 0 || value.Numerator >= value.Denominator)
        {
            ShowError(string.Format(CultureInfo.CurrentCulture, MixedText("ProperFractionRequired"), MixedText(operand)));
            numerator.Focus();
            return false;
        }

        return true;
    }

    private bool TryReadMixedField(Entry entry, string operand, string field, out Int128 value)
    {
        if (TryParseInt128Input(NormalizeIntegerInput(GetEntryInputText(entry)), out value))
        {
            ApplyEntryDisplayValue(entry, value);
            return true;
        }

        ShowError(string.Format(CultureInfo.CurrentCulture, MixedText("InvalidField"), MixedText(operand),
            ExpressionText("Keypad." + field)));
        entry.Focus();
        return false;
    }

    private void PublishRationalResult(RationalExpressionResult result, string answer)
    {
        _rationalAnswer = result.IsApproximate ? "≈ " + answer : answer;
        FullExpressionMathView.Expression = result.Expression + (result.IsApproximate ? " ≈ " : " = ") + answer;
        AnswerMathView.Expression = _rationalAnswer;
        if (result.IsApproximate || result.WorkedSteps.Count == 0)
        {
            var step = new FractionSolutionStep
            {
                Title = ExpressionText(result.IsApproximate ? "Approximate" : "WorkedValue"),
                IsImportant = true
            };
            step.MathLines.Add(FullExpressionMathView.Expression);
            SolutionSteps.Add(step);
        }
        else
        {
            string fractionAnswer = result.Result.ToString();
            string mixedAnswer = result.WorkedSteps.Any(step => step.Kind == RationalExpressionStepKind.ConvertMixed)
                ? RationalExpressionEngine.FormatMixedResult(result.Result)
                : fractionAnswer;
            bool showMixedEquivalent = mixedAnswer != fractionAnswer;
            for (int i = 0; i < result.WorkedSteps.Count; i++)
            {
                RationalExpressionStep detail = result.WorkedSteps[i];
                string title = ExpressionText($"Worked.{detail.Kind}");
                var step = new FractionSolutionStep
                {
                    Title = string.Format(CultureInfo.CurrentCulture, ExpressionText("WorkedStep"), i + 1, title),
                    Description = DescribeWorkedStep(detail),
                    IsImportant = i == result.WorkedSteps.Count - 1 && !showMixedEquivalent
                };
                foreach (string line in detail.MathLines)
                    step.MathLines.Add(line);
                SolutionSteps.Add(CreateDisplayStep(step));
            }
            if (showMixedEquivalent)
            {
                BigInteger magnitude = BigInteger.Abs(result.Result.Numerator);
                BigInteger denominator = result.Result.Denominator;
                BigInteger whole = BigInteger.DivRem(magnitude, denominator, out BigInteger remainder);
                var step = new FractionSolutionStep
                {
                    Title = string.Format(CultureInfo.CurrentCulture, ExpressionText("WorkedStep"),
                        result.WorkedSteps.Count + 1, MixedText("ResultConversion")),
                    Description = MixedText("ResultConversion.Description"),
                    IsImportant = true
                };
                step.MathLines.Add($"{magnitude} = {denominator} × {whole} + {remainder}");
                step.MathLines.Add($"{fractionAnswer} = {mixedAnswer}");
                SolutionSteps.Add(CreateDisplayStep(step));
            }
        }
        ResultBorder.IsVisible = true;
    }

    private static string DescribeWorkedStep(RationalExpressionStep step)
    {
        if (step.Kind is RationalExpressionStepKind.Root or RationalExpressionStepKind.Power or RationalExpressionStepKind.Percent)
            return string.Empty;

        return string.Format(CultureInfo.CurrentCulture, ExpressionText($"Worked.{step.Kind}.Description"), step.DescriptionArguments);
    }
}
