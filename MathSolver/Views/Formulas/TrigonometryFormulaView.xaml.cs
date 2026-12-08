using MathSolver.Controls;
using MathSolver.MarkupExtensions;
using MathSolver.Services;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;

namespace MathSolver.Views;

public partial class TrigonometryFormulaView : ContentView
{
    public TrigonometryFormulaView()
    {
        InitializeComponent();
        LocalizationService.ExcludeSubtreeFromLegacyTracking(this);
        var legend = Localized("Sides");
        legend.VerticalOptions = LayoutOptions.Center;
        FormulaCards.Add(Card("Ratios", Inset(Columns(216, Diagram(), legend)),
            Columns(100, Fraction("a", "c", "sin α ="), Fraction("b", "c", "cos α ="),
                Fraction("a", "b", "tan α ="), Fraction("b", "a", "cot α ="))), 0, 0);
        FormulaCards.Add(Card("SpecialAngles", AngleTable()), 0, 1);
        FormulaCards.Add(RelationshipCard("Complement", "α + β = 90°",
            Columns(112, MathLine("sin α = cos β", centered: true), MathLine("cos α = sin β", centered: true),
                MathLine("tan α = cot β", centered: true), MathLine("cot α = tan β", centered: true)),
            Fraction("√3", "2", "sin 60° = cos 30° =", centered: true)), 0, 2);
        FormulaCards.Add(RelationshipCard("Identities", "sin² α + cos² α = 1",
            Columns(112, Fraction("sin α", "cos α", "tan α =", centered: true),
                Fraction("cos α", "sin α", "cot α =", centered: true)),
            MathLine("tan α × cot α = 1", centered: true)), 0, 3);

        FormulaContent.Add(RightTriangleCard());
    }

    private static Border RelationshipCard(string titleKey, string identity, Grid formulas, View footer)
    {
        formulas.MaximumWidthRequest = 360;
        formulas.VerticalOptions = LayoutOptions.Center;
        var panel = Inset(formulas);
        panel.MinimumHeightRequest = 76;
        footer.MinimumHeightRequest = 44;
        return Card(titleKey, MathLine(identity, centered: true, bold: true), panel, Divider(), footer);
    }

    private static Border RightTriangleCard()
    {
        var rules = Stack(Subheading("ChooseRule"),
            Rule("GivenHypotenuse", MathLine("a = c × sin α"), MathLine("b = c × cos α")),
            Rule("GivenLeg", MathLine("a = b × tan α"), MathLine("b = a × cot α")),
            Rule("GivenTwoSides", MathLine("c² = a² + b²")));
        var example = Inset(Stack(Subheading("WorkedExample"), Localized("TriangleExample"), Divider(),
            Localized("FindLegs"), MathLine("a = 10 × sin 30° = 5"), MathLine("b = 10 × cos 30° = 5√3"),
            Divider(), Localized("FindComplement"), MathLine("β = 90° − 30° = 60°")));
        var sections = Columns(300, rules, example);
        sections.ColumnSpacing = 24;
        sections.RowSpacing = 16;
        return Card("RightTriangle", sections);
    }

    private static VerticalStackLayout Rule(string givenKey, params View[] formulas)
    {
        var rule = Stack(Divider(), Localized(givenKey), Columns(116, formulas));
        rule.Spacing = 4;
        return rule;
    }

    private static Label Subheading(string key)
    {
        var label = Localized(key, "SolverSectionTitleStyle");
        label.FontSize = 15;
        SemanticProperties.SetHeadingLevel(label, SemanticHeadingLevel.Level3);
        return label;
    }

    private static BoxView Divider()
    {
        var line = new BoxView { HeightRequest = 1, InputTransparent = true };
        line.SetDynamicResource(BoxView.ColorProperty, "WallpaperBorderColor");
        return line;
    }

    private static Border Card(string titleKey, params View[] rows)
    {
        var title = Localized(titleKey, "SolverSectionTitleStyle");
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        var card = new Border { Content = Stack([title, .. rows]) };
        card.SetDynamicResource(StyleProperty, "SolverCardStyle");
        return card;
    }

    private static VerticalStackLayout Stack(params View[] rows)
    {
        var stack = new VerticalStackLayout { Spacing = 8 };
        foreach (View row in rows)
            stack.Add(row);
        return stack;
    }

    private static Grid Columns(double minimumWidth, params View[] items)
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (int i = 0; i < items.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Add(items[i], 0, i);
        }
        AdaptiveColumns.SetMinimumColumnWidth(grid, minimumWidth);
        return grid;
    }

    private static Border Inset(View content)
    {
        var panel = new Border
        {
            Padding = new Thickness(12),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(8) },
            Content = content
        };
        panel.SetDynamicResource(BackgroundColorProperty, "WallpaperSurfaceAltColor");
        return panel;
    }

    private static Border AngleTable()
    {
        var table = new Grid { FlowDirection = FlowDirection.LeftToRight };
        for (int i = 0; i < 4; i++) table.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (int i = 0; i < 5; i++) table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        table.Add(AngleCell("α", header: true), 0, 0);
        string[] names = ["sin", "cos", "tan", "cot"];
        for (int i = 0; i < names.Length; i++)
            table.Add(AngleCell(names[i], header: true), 0, i + 1);
        int column = 1;
        foreach (int angle in new[] { 30, 45, 60 })
        {
            table.Add(AngleCell($"{angle}°", header: true), column, 0);
            Grade9Trigonometry.TryGetRatios(new(angle, 1), false, out var ratios);
            for (int i = 0; i < ratios.Length; i++)
                table.Add(AngleCell(ratios[i].Exact!), column, i + 1);
            column++;
        }

        for (int i = 1; i < table.ColumnDefinitions.Count; i++)
        {
            var line = new BoxView { WidthRequest = 1, HorizontalOptions = LayoutOptions.Start, InputTransparent = true };
            line.SetDynamicResource(BoxView.ColorProperty, "WallpaperBorderColor");
            table.AddWithSpan(line, column: i, rowSpan: table.RowDefinitions.Count);
        }
        for (int i = 1; i < table.RowDefinitions.Count; i++)
        {
            var line = new BoxView { HeightRequest = 1, VerticalOptions = LayoutOptions.Start, InputTransparent = true };
            line.SetDynamicResource(BoxView.ColorProperty, "WallpaperBorderColor");
            table.AddWithSpan(line, row: i, columnSpan: table.ColumnDefinitions.Count);
        }

        var frame = new Border { Content = table, StrokeThickness = 1 };
        frame.SetDynamicResource(Border.StrokeProperty, "WallpaperBorderBrush");
        return frame;
    }

    private static Border AngleCell(string text, bool header = false)
    {
        int bar = text.IndexOf('/');
        View value = bar >= 0 ? Fraction(text[..bar], text[(bar + 1)..]) : MathLine(text, centered: true, bold: header);
        value.VerticalOptions = LayoutOptions.Center;
        var cell = new Border { Content = value, StrokeThickness = 0, MinimumHeightRequest = 48, Padding = new Thickness(4) };
        if (header)
            cell.SetDynamicResource(BackgroundColorProperty, "WallpaperSurfaceAltColor");
        return cell;
    }

    private static View Fraction(string numerator, string denominator, string? prefix = null, bool centered = false)
    {
        var bar = new BoxView { HeightRequest = 1, MinimumWidthRequest = 18, InputTransparent = true };
        bar.SetDynamicResource(BoxView.ColorProperty, "WallpaperTextPrimaryColor");
        var fraction = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        var top = MathLine(numerator, centered: true);
        var bottom = MathLine(denominator, centered: true);
        top.FontSize = bottom.FontSize = 15;
        fraction.Add(top);
        fraction.Add(bar);
        fraction.Add(bottom);

        Layout line = fraction;
        string expression = $"{numerator}/{denominator}";
        if (prefix is not null)
        {
            var equation = new FlexLayout
            {
                Wrap = FlexWrap.Wrap,
                AlignItems = FlexAlignItems.Center,
                JustifyContent = centered ? FlexJustify.Center : FlexJustify.Start
            };
            var label = MathLine(prefix);
            label.Margin = new Thickness(0, 0, 6, 0);
            equation.Add(label);
            equation.Add(fraction);
            line = equation;
            expression = $"{prefix} {expression}";
        }

        line.FlowDirection = FlowDirection.LeftToRight;
        SemanticProperties.SetDescription(line, AccessibleMathText.Format(expression, AppLanguageManager.CurrentLanguage));
        AutomationProperties.SetIsInAccessibleTree(line, true);
        foreach (View child in line.Children.Cast<View>())
            AutomationProperties.SetExcludedWithChildren(child, true);
        return line;
    }

    private static AbsoluteLayout Diagram()
    {
        var diagram = new AbsoluteLayout { WidthRequest = 200, HeightRequest = 100, HorizontalOptions = LayoutOptions.Center };
        var shape = new ThemedSvgPathIcon
        {
            Data = "M1,74L164,0V74Z M14,71H161V5Z M144,72V58H163V61H147V72Z " +
                   "M33,72A26,26 0 0 0 30,62L33,61A29,29 0 0 1 36,72Z",
            FollowWallpaperContrast = true
        };
        diagram.Add(shape);
        AbsoluteLayout.SetLayoutBounds(shape, new Rect(12, 4, 160, 74));
        foreach (var (label, x, y) in new[] { ("a", 172, 36), ("b", 80, 76), ("c", 68, 18), ("α", 51, 52) })
        {
            var text = MathLine(label, centered: true, bold: true);
            text.FontSize = 15;
            text.FontAutoScalingEnabled = false;
            diagram.Add(text);
            AbsoluteLayout.SetLayoutBounds(text, new Rect(x, y, 24, 24));
        }
        AutomationProperties.SetExcludedWithChildren(diagram, true);
        return diagram;
    }

    private static Label MathLine(string text, bool centered = false, bool bold = false)
    {
        var label = new Label
        {
            Text = text, FontSize = 17, LineBreakMode = LineBreakMode.WordWrap, FlowDirection = FlowDirection.LeftToRight,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalTextAlignment = centered ? TextAlignment.Center : TextAlignment.Start
        };
        label.SetDynamicResource(Label.TextColorProperty, "WallpaperTextPrimaryColor");
        return label;
    }

    private static Label Localized(string key, string style = "SolverSupportingTextStyle")
    {
        var label = new Label { LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(StyleProperty, style);
        label.SetBinding(Label.TextProperty, (BindingBase)new TranslateExtension { Key = "Trigonometry.Formula." + key }.ProvideValue(null!));
        return label;
    }
}
