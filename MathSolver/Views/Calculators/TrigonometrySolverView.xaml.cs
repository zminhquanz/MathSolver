using System.Globalization;
using System.Text.RegularExpressions;
using MathSolver.Controls;
using MathSolver.Models;
using MathSolver.Services;
using MathSolver.Views.Base;

namespace MathSolver.Views;

public partial class TrigonometrySolverView : LocalizedSolverView
{
    private enum Mode { Angle, Ratio, Triangle, Expression }

    private static readonly string[] FunctionNames = ["sin", "cos", "tan", "cot"];
    private static readonly string[] TriangleSymbols = ["α", "a", "b", "c"];
    private readonly Button[] _modeButtons;
    private Mode _mode;
    private bool _refreshing;
    private string? _error;

    public TrigonometrySolverView()
    {
        InitializeComponent();
        _modeButtons = [AngleMode, RatioMode, TriangleMode, ExpressionMode];
        LocalizationService.ExcludeSubtreeFromLegacyTracking(this);
        FunctionPicker.ItemsSource = FunctionNames;
        FunctionPicker.SelectedIndex = 0;
        RefreshLocalizedContent();
    }

    protected override void RefreshLocalizedContent()
    {
        _refreshing = true;
        int first = Math.Max(0, FirstGivenPicker.SelectedIndex);
        int second = SecondGivenPicker.SelectedIndex < 0 ? 3 : SecondGivenPicker.SelectedIndex;
        string[] sides = ["Angle", "Opposite", "Adjacent", "Hypotenuse"];
        string[] names = sides.Select(name => Translate($"Given.{name}")).ToArray();
        FirstGivenPicker.ItemsSource = names;
        SecondGivenPicker.ItemsSource = names;
        FirstGivenPicker.SelectedIndex = first;
        SecondGivenPicker.SelectedIndex = second;
        _refreshing = false;
        RefreshInput();
        if (Results.IsVisible) Calculate(announce: false);
        else if (_error is not null) ErrorLabel.Text = Translate(_error);
    }

    protected override void OnSolverLoaded() => ResultNumberDisplayMode.DisplayModeChanged += OnDisplayModeChanged;

    protected override void OnSolverUnloaded() => ResultNumberDisplayMode.DisplayModeChanged -= OnDisplayModeChanged;

    private void OnDisplayModeChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(() =>
    {
        if (Results.IsVisible) Calculate(announce: false);
    });

    private void RefreshInput()
    {
        SelectionButtonStyler.Select(_modeButtons[(int)_mode], _modeButtons);
        FunctionPickerSection.IsVisible = _mode == Mode.Ratio;
        FunctionKeys.IsVisible = _mode == Mode.Expression;
        FirstGivenPickerSection.IsVisible = SecondInputSection.IsVisible = _mode == Mode.Triangle;
        Grid.SetColumnSpan(FirstInputSection, _mode == Mode.Triangle ? 1 : 2);
        InputHint.Text = Translate($"Hint.{_mode}");
        FirstInputLabel.Text = _mode switch
        {
            Mode.Triangle => TriangleLabel(FirstGivenPicker),
            Mode.Ratio => Translate("RatioValue"),
            Mode.Expression => Translate("Mode.Expression"),
            _ => Translate("Given.Angle")
        };
        SemanticProperties.SetDescription(FirstInput, FirstInputLabel.Text);
        SecondInputLabel.Text = TriangleLabel(SecondGivenPicker);
        SemanticProperties.SetDescription(SecondInput, SecondInputLabel.Text);
        FirstInput.Placeholder = _mode switch
        {
            Mode.Expression => "2sin(30°) + cos(60°)",
            Mode.Ratio => "1/2",
            Mode.Triangle when FirstGivenPicker.SelectedIndex != 0 => "5",
            _ => "30°"
        };
        SecondInput.Placeholder = SecondGivenPicker.SelectedIndex == 0 ? "30°" : "10";
    }

    private static string TriangleLabel(Picker picker) =>
        Translate($"Given.{(TriangleKnown)Math.Max(0, picker.SelectedIndex)}");

    private void OnModeClicked(object? sender, EventArgs e)
    {
        int index = Array.IndexOf(_modeButtons, sender);
        if (index < 0 || (int)_mode == index) return;
        _mode = (Mode)index;
        ResetOutput();
        RefreshInput();
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        if (_refreshing || _modeButtons is null) return;
        ResetOutput();
        RefreshInput();
    }

    private void OnInputChanged(object? sender, TextChangedEventArgs e)
    {
        if (Results is not null) ResetOutput();
    }

    private void OnInsertFunction(object? sender, EventArgs e)
    {
        if (sender is not Button { Text: { } function }) return;
        string text = FirstInput.Text ?? "";
        int start = Math.Clamp(FirstInput.CursorPosition, 0, text.Length);
        int selected = Math.Clamp(FirstInput.SelectionLength, 0, text.Length - start);
        if (text.Length + function.Length + 2 > RationalExpressionEngine.MaximumLength) return;
        FirstInput.Text = text.Insert(start + selected, ")").Insert(start, $"{function}(");
        FirstInput.Focus();
        FirstInput.CursorPosition = start + function.Length + 1 + (selected == 0 ? 0 : selected + 1);
        FirstInput.SelectionLength = 0;
    }

    private void OnFirstCompleted(object? sender, EventArgs e)
    {
        if (_mode == Mode.Triangle) SecondInput.Focus();
        else Calculate();
    }

    private void OnCalculateClicked(object? sender, EventArgs e) => Calculate();

    private void OnClearClicked(object? sender, EventArgs e)
    {
        FirstInput.Text = string.Empty;
        SecondInput.Text = string.Empty;
        ResetOutput();
    }

    private void ResetOutput()
    {
        _error = null;
        ErrorLabel.IsVisible = Results.IsVisible = false;
    }

    private void Calculate(bool announce = true)
    {
        ResetOutput();
        if (!ReadInput(FirstInput, out var first)) return;
        AnswerLines.Clear();
        WorkLines.Clear();
        ApproximationNote.IsVisible = false;

        switch (_mode)
        {
            case Mode.Angle:
                if (!Grade9Trigonometry.TryGetRatios(first.Result, first.IsApproximate, out var ratios))
                {
                    SetError(Grade9Trigonometry.IsAcute(first.Result) ? "Error.Range" : "Error.AcuteAngle");
                    return;
                }
                string angleText = FormatAngle(first.Result, first.IsApproximate);
                string[] definitions = ["a/c", "b/c", "a/b", "b/a"];
                AppendSteps(first);
                AddMath(AddStep("Step.Givens"), $"α {(first.IsApproximate ? "≈" : "=")} {angleText}");
                var ratiosStep = AddStep("Step.Ratios", Translate("Formula.Sides"));
                for (int i = 0; i < ratios.Length; i++)
                {
                    AddMath(AnswerLines, $"{FunctionNames[i]}({angleText}) {Format(ratios[i])}", centered: true);
                    AddMath(ratiosStep, $"{FunctionNames[i]} α = {definitions[i]}");
                }
                AddMath(AddStep(!first.IsApproximate && ratios.All(ratio => ratio.Exact is not null)
                    ? "Step.SpecialAngle" : "Step.DegreeMode"),
                    $"{FunctionNames[0]}({angleText}) {Format(ratios[0])}");
                AddMath(AddStep("Step.Complement"), $"β {(first.IsApproximate ? "≈" : "=")} 90° − {angleText} {(first.IsApproximate ? "≈" : "=")} " +
                    FormatAngle(Grade9Trigonometry.Complement(first.Result), first.IsApproximate));
                break;

            case Mode.Ratio:
                int index = Math.Max(0, FunctionPicker.SelectedIndex);
                if (!Grade9Trigonometry.TryFindAngle((TrigFunction)index, first.Result, first.IsApproximate, out var angle))
                {
                    SetError(index < 2 ? "Error.SinCosRatio" : "Error.PositiveRatio");
                    return;
                }
                AddMath(AnswerLines, $"α {Format(angle, "°")}", centered: true);
                AppendSteps(first);
                string value = Display(first);
                string function = FunctionNames[index];
                AddMath(AddStep("Step.Givens"), $"{function} α {(first.IsApproximate ? "≈" : "=")} {value}");
                string inverse = index == 3 ? $"tan⁻¹(1 ÷ ({value}))" : $"{function}⁻¹({value})";
                AddMath(AddStep("Step.Inverse"), $"α {(first.IsApproximate ? "≈" : "=")} {inverse} {Format(angle, "°")}");
                break;

            case Mode.Triangle:
                if (!ReadInput(SecondInput, out var second)) return;
                var firstKind = (TriangleKnown)FirstGivenPicker.SelectedIndex;
                var secondKind = (TriangleKnown)SecondGivenPicker.SelectedIndex;
                if (firstKind == secondKind)
                {
                    SetError("Error.DifferentGivens");
                    return;
                }
                if (!Grade9Trigonometry.TrySolveTriangle(firstKind, first.Result, first.IsApproximate,
                    secondKind, second.Result, second.IsApproximate, out var triangle))
                {
                    SetError("Error.Triangle");
                    return;
                }
                ShowTriangle(triangle!, firstKind, first, secondKind, second);
                break;

            default:
                string relation = first.IsApproximate && first.ExactDisplay is null ? "≈" : "=";
                AddMath(AnswerLines, $"{first.Expression} {relation} {Display(first)}", centered: true);
                AppendSteps(first);
                if (WorkLines.Count == 0) AddMath(AddStep("Step.Evaluate"), first.Expression);
                break;
        }

        ApproximationNote.IsVisible = !ResultNumberDisplayMode.ShowFullNumbers &&
            AnswerLines.Children.OfType<Label>().Any(label => label.Text.Contains('≈'));
        Results.IsVisible = true;
        if (announce)
        {
            FirstInput.Unfocus();
            SecondInput.Unfocus();
            SolverWorkspace.RevealResult(Results);
            SemanticScreenReader.Default.Announce(Translate("Answer"));
        }
    }

    private void ShowTriangle(RightTriangleResult triangle, TriangleKnown firstKind, RationalExpressionResult first,
        TriangleKnown secondKind, RationalExpressionResult second)
    {
        AddMath(AnswerLines, $"α {Format(triangle.Angle, "°")}", centered: true);
        AddMath(AnswerLines, $"β {Format(triangle.Complement, "°")}", centered: true);
        AddMath(AnswerLines, $"a {Format(triangle.Opposite)}", centered: true);
        AddMath(AnswerLines, $"b {Format(triangle.Adjacent)}", centered: true);
        AddMath(AnswerLines, $"c {Format(triangle.Hypotenuse)}", centered: true);
        AppendSteps(first);
        AppendSteps(second);
        var givens = AddStep("Step.Givens");
        AddMath(givens, FormatGiven(firstKind, first));
        AddMath(givens, FormatGiven(secondKind, second));
        var quantities = new Dictionary<string, TrigValue>
        {
            ["α"] = triangle.Angle, ["β"] = triangle.Complement,
            ["a"] = triangle.Opposite, ["b"] = triangle.Adjacent, ["c"] = triangle.Hypotenuse
        };
        foreach (string formula in triangle.Formulas)
        {
            string[] parts = formula.Split(" = ", 2, StringSplitOptions.None);
            var step = AddStep(parts[0] == "β" ? "Step.Complement" : "Step.Substitute");
            AddMath(step, formula);
            bool approximate = false;
            string substitution = Regex.Replace(parts[1], @"(?<![a-z])[abcαβ](?![a-z])", match =>
            {
                TrigValue value = quantities[match.Value];
                approximate |= value.Exact is null;
                string text = ValueText(value, match.Value is "α" or "β" ? "°" : "");
                return match.Value is "a" or "b" or "c" && text.Contains('/') ? $"({text})" : text;
            });
            if (quantities.TryGetValue(parts[0], out var answer))
            {
                string suffix = parts[0] is "α" or "β" ? "°" : "";
                AddMath(step, $"{parts[0]} {(approximate ? "≈" : "=")} {substitution} {Format(answer, suffix)}");
            }
            else
            {
                AddMath(step, $"{parts[0]} {(approximate ? "≈" : "=")} {substitution}");
                AddMath(step, $"α {(approximate ? "≈" : "=")} {parts[0][..3]}⁻¹({substitution}) {Format(triangle.Angle, "°")}");
            }
        }
    }

    private static string FormatGiven(TriangleKnown kind, RationalExpressionResult value)
    {
        string text = kind == TriangleKnown.Angle ? FormatAngle(value.Result, value.IsApproximate) : Display(value);
        return $"{TriangleSymbols[(int)kind]} {(value.IsApproximate && value.ExactDisplay is null ? "≈" : "=")} {text}";
    }

    private void AppendSteps(RationalExpressionResult result)
    {
        foreach (var step in result.WorkedSteps)
        {
            var card = AddStep("Step.Evaluate", title: LocalizationService.TranslateKey($"Fraction.Expression.Worked.{step.Kind}"));
            foreach (string line in step.MathLines)
                AddMath(card, RationalExpressionEngine.FormatForDisplay(line));
        }
    }

    private VerticalStackLayout AddStep(string key, string? explanation = null, string? title = null)
    {
        string fallback = Translate(key);
        var heading = new Label
        {
            Text = string.Format(CultureInfo.CurrentCulture, LocalizationService.TranslateKey("Fraction.Expression.WorkedStep"), WorkLines.Count + 1,
                string.IsNullOrEmpty(title) || title.StartsWith("Fraction.Expression.Worked.", StringComparison.Ordinal) ? fallback : title),
            FontAttributes = FontAttributes.Bold, FontSize = 15
        };
        heading.SetDynamicResource(Label.TextColorProperty, "ContentAccentTextColor");
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level3);
        var content = new VerticalStackLayout { Spacing = 5 };
        content.Add(heading);
        if (explanation is not null)
        {
            var note = new Label { Text = explanation };
            note.SetDynamicResource(StyleProperty, "SolverSupportingTextStyle");
            content.Add(note);
        }
        var panel = new Border { Content = content, Padding = new Thickness(12),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(8) } };
        panel.SetDynamicResource(BackgroundColorProperty, "WallpaperSurfaceColor");
        panel.SetDynamicResource(Border.StrokeProperty, "WallpaperBorderBrush");
        WorkLines.Add(panel);
        return content;
    }

    private bool ReadInput(Entry input, out RationalExpressionResult result)
    {
        if (RationalExpressionEngine.Shared.TryEvaluateTrigonometry(input.Text, out var parsed, out var error))
        {
            result = parsed!;
            return true;
        }

        SetError(error switch
        {
            RationalExpressionError.Empty => "Error.Empty",
            RationalExpressionError.AcuteAngleRequired => "Error.AcuteAngle",
            RationalExpressionError.DivisionByZero => "Error.DivisionByZero",
            RationalExpressionError.TooLarge or RationalExpressionError.TooLong => "Error.Range",
            _ => "Error.Expression"
        });
        result = null!;
        return false;
    }

    private void SetError(string key)
    {
        _error = key;
        ErrorLabel.Text = Translate(key);
        ErrorLabel.IsVisible = true;
    }

    private static void AddMath(VerticalStackLayout host, string text, bool centered = false)
    {
        var label = new Label
        {
            Text = text, LineBreakMode = LineBreakMode.CharacterWrap, FlowDirection = FlowDirection.LeftToRight,
            FontSize = centered ? 22 : 17,
            FontAttributes = centered ? FontAttributes.Bold : FontAttributes.None,
            HorizontalTextAlignment = centered ? TextAlignment.Center : TextAlignment.Start
        };
        label.SetDynamicResource(Label.TextColorProperty, centered ? "ContentAccentTextColor" : "WallpaperTextPrimaryColor");
        host.Add(label);
    }

    private static string Display(RationalExpressionResult value) =>
        value.ExactDisplay ?? (value.IsApproximate
            ? TrigonometryDecimalMath.FormatApproximation(value.Result, ApproximationFormat)
            : value.Result.ToString());

    private static string Format(TrigValue value, string suffix = "") =>
        $"{(value.Exact is null ? "≈" : "=")} {ValueText(value, suffix)}";

    private static string ValueText(TrigValue value, string suffix) =>
        WithSuffix(value.Exact ?? value.Number.ToString(ApproximationFormat, CultureInfo.CurrentCulture), suffix);

    private static string ApproximationFormat => ResultNumberDisplayMode.ShowFullNumbers ? "G27" : "G12";

    private static string FormatAngle(ReducedFraction degrees, bool approximate) =>
        WithSuffix(approximate ? TrigonometryDecimalMath.FormatApproximation(degrees, ApproximationFormat) : degrees.ToString(), "°");

    private static string WithSuffix(string value, string suffix) =>
        suffix.Length > 0 && value.Contains('/') ? $"({value}){suffix}" : value + suffix;

    private static string Translate(string key) => LocalizationService.TranslateKey("Trigonometry." + key);
}
