using MathSolver.MarkupExtensions;
using MathSolver.Services;

namespace MathSolver.Views;

public partial class AlgebraicIdentitiesView : ContentView
{
    private const string KeyPrefix = "Formula.AlgebraicIdentities.";

    private sealed record Identity(AlgebraicIdentityDefinition Definition, string Example, string Result, bool Factor = false);

    private static readonly Identity[] Identities =
    [
        new(AlgebraicIdentityCatalog.SquareOfSum,
            "(x + 3)² = x² + 2 · x · 3 + 3²", "= x² + 6x + 9"),
        new(AlgebraicIdentityCatalog.SquareOfDifference,
            "(x − 4)² = x² − 2 · x · 4 + 4²", "= x² − 8x + 16"),
        new(AlgebraicIdentityCatalog.DifferenceOfSquares,
            "x² − 25 = x² − 5²", "= (x − 5)(x + 5)", Factor: true),
        new(AlgebraicIdentityCatalog.CubeOfSum,
            "(x + 2)³ = x³ + 3 · x² · 2 + 3 · x · 2² + 2³", "= x³ + 6x² + 12x + 8"),
        new(AlgebraicIdentityCatalog.CubeOfDifference,
            "(x − 2)³ = x³ − 3 · x² · 2 + 3 · x · 2² − 2³", "= x³ − 6x² + 12x − 8"),
        new(AlgebraicIdentityCatalog.SumOfCubes,
            "x³ + 8 = x³ + 2³", "= (x + 2)(x² − 2x + 4)", Factor: true),
        new(AlgebraicIdentityCatalog.DifferenceOfCubes,
            "x³ − 27 = x³ − 3³", "= (x − 3)(x² + 3x + 9)", Factor: true)
    ];

    public AlgebraicIdentitiesView()
    {
        InitializeComponent();
        LocalizationService.ExcludeSubtreeFromLegacyTracking(this);

        for (int row = 0; row < Identities.Length; row++)
            IdentityCards.Add(CreateCard(Identities[row]), 0, row);
    }

    private static Border CreateCard(Identity identity)
    {
        var title = CreateLocalizedLabel(identity.Definition.TitleKey, "SolverSectionTitleStyle");
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        var exampleHeading = CreateLocalizedLabel(KeyPrefix + (identity.Factor ? "FactorExample" : "ExpandExample"),
            "SolverSupportingTextStyle");
        var example = new VerticalStackLayout
        {
            Spacing = 4,
            Children = { exampleHeading, CreateMathLine(identity.Example), CreateMathLine(identity.Result) }
        };
        var card = new Border
        {
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children = { title, CreateMathLine(identity.Definition.Formula, mainFormula: true), example }
            }
        };
        card.SetDynamicResource(StyleProperty, "SolverCardStyle");
        return card;
    }

    private static Label CreateLocalizedLabel(string key, string style)
    {
        var label = new Label { LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(StyleProperty, style);
        var translation = new TranslateExtension { Key = key };
        label.SetBinding(Label.TextProperty, (BindingBase)translation.ProvideValue(null!));
        return label;
    }

    private static Label CreateMathLine(string text, bool mainFormula = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = mainFormula ? 20 : 17,
            FontAttributes = mainFormula ? FontAttributes.Bold : FontAttributes.None,
            LineBreakMode = LineBreakMode.WordWrap,
            FlowDirection = FlowDirection.LeftToRight
        };
        label.SetDynamicResource(Label.TextColorProperty,
            mainFormula ? "ContentAccentTextColor" : "WallpaperTextPrimaryColor");
        return label;
    }
}
