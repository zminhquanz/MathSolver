using MathSolver.Services;

namespace MathSolver.Views;

public partial class AlgebraicIdentitySolverView
{
    private static View CreateExpansionResult(AlgebraicIdentitySolution solution)
    {
        var result = CreateResultStack("Density.Spacing");
        string input = solution.Substitution.Split(" = ", 2)[0];
        if (!string.Equals(input, solution.Answer, StringComparison.Ordinal))
        {
            var equation = CreateEquation($"{input} = {solution.Answer}", TextAlignment.Center, fontSize: 21);
            equation.FontAttributes = FontAttributes.Bold;
            equation.SetDynamicResource(Label.TextColorProperty, "ContentAccentTextColor");
            result.Add(equation);
        }
        result.Add(CreateAnswer(solution.Answer));

        var methods = CreateResultStack("Density.Spacing");
        foreach (var method in solution.Methods)
        {
            var steps = CreateResultStack("Density.SmallSpacing");
            steps.Add(CreateHeading(TranslateStep(method.TitleKey), SemanticHeadingLevel.Level4));
            for (int index = 0; index < method.Steps.Count; index++)
            {
                var step = method.Steps[index];
                steps.Add(CreateStepCard($"{index + 1}. {TranslateStep(step.TitleKey)}",
                    SemanticHeadingLevel.Level5, step.MathLines));
            }
            methods.Add(steps);
        }
        result.Add(CreateSolutionSection(methods));
        return result;
    }

    private static View CreateCoefficientResults(IEnumerable<AlgebraicIdentitySolution> solutions)
    {
        var identities = CreateResultStack("Density.Spacing");
        foreach (var solution in solutions)
        {
            var lines = new List<string> { solution.Formula, solution.Substitution };
            if (!string.Equals(solution.Simplification, solution.Answer, StringComparison.Ordinal))
                lines.Add($"= {solution.Simplification}");

            string title = LocalizationService.TranslateKey(solution.TitleKey);
            identities.Add(CreateStepCard(title, SemanticHeadingLevel.Level4, lines, solution.Answer));
        }
        return CreateSolutionSection(identities);
    }

    private static Border CreateSolutionSection(View content)
    {
        var body = CreateResultStack("Density.Spacing");
        var heading = CreateHeading(LocalizationService.TranslateKey("AlgebraicIdentitySolver.Solution"),
            SemanticHeadingLevel.Level3);
        heading.SetDynamicResource(Label.TextColorProperty, "ContentAccentTextColor");
        body.Add(heading);
        body.Add(content);
        var section = CreateCard(body);
        section.SetDynamicResource(BackgroundColorProperty, "WallpaperPrimarySoftColor");
        section.SetDynamicResource(Border.StrokeProperty, "PrimarySoftBrush");
        return section;
    }

    private static Border CreateStepCard(string title, SemanticHeadingLevel level, IEnumerable<string> mathLines,
        string? answer = null)
    {
        var body = CreateResultStack("Density.SmallSpacing");
        var heading = CreateHeading(title, level);
        heading.SetDynamicResource(Label.TextColorProperty, "ContentAccentTextColor");
        body.Add(heading);
        foreach (string equation in mathLines)
            body.Add(CreateEquation(equation));
        if (answer is not null)
            body.Add(CreateAnswer(answer));
        return CreateCard(body);
    }

    private static View CreateAnswer(string answer)
    {
        var body = CreateResultStack("Density.SmallSpacing");
        var divider = new BoxView { HeightRequest = 1 };
        divider.SetDynamicResource(BackgroundColorProperty, "WallpaperDividerColor");
        var caption = new Label
        {
            Text = LocalizationService.TranslateKey("AlgebraicIdentitySolver.Answer"),
            HorizontalTextAlignment = TextAlignment.Center
        };
        caption.SetDynamicResource(StyleProperty, "SolverSupportingTextStyle");
        var value = CreateEquation(answer, TextAlignment.Center, fontSize: 28);
        value.FontAttributes = FontAttributes.Bold;
        body.Add(divider);
        body.Add(caption);
        body.Add(value);
        return body;
    }

    private static string TranslateStep(string key) =>
        LocalizationService.TranslateKey("AlgebraicIdentitySolver.Expansion.Worked." + key);

    private static VerticalStackLayout CreateResultStack(string spacing)
    {
        var stack = new VerticalStackLayout();
        stack.SetDynamicResource(StackBase.SpacingProperty, spacing);
        return stack;
    }

    private static Label CreateHeading(string text, SemanticHeadingLevel level)
    {
        var label = new Label { Text = text, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(StyleProperty, "SolverSectionTitleStyle");
        SemanticProperties.SetHeadingLevel(label, level);
        return label;
    }

    private static Border CreateCard(View content)
    {
        var card = new Border { Content = content, VerticalOptions = LayoutOptions.Start };
        card.SetDynamicResource(StyleProperty, "SolverCardStyle");
        return card;
    }

    private static Label CreateEquation(string equation, TextAlignment alignment = TextAlignment.Start, double fontSize = 17)
    {
        var culture = ActiveCulture;
        var line = new Label
        {
            Text = MathNumberDisplay.Format(equation, culture.NumberFormat.NumberDecimalSeparator,
                ResultNumberDisplayMode.ShowFullNumbers),
            FlowDirection = FlowDirection.LeftToRight,
            FontSize = fontSize,
            LineBreakMode = LineBreakMode.CharacterWrap,
            HorizontalTextAlignment = alignment
        };
        line.SetDynamicResource(Label.TextColorProperty, "WallpaperTextPrimaryColor");
        var language = culture.TwoLetterISOLanguageName == "vi" ? AppLanguage.Vietnamese : AppLanguage.English;
        SemanticProperties.SetDescription(line, AccessibleMathText.Format(equation, language));
        return line;
    }
}
