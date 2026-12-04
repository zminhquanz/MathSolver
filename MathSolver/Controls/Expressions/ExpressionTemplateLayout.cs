namespace MathSolver.Controls;

internal static class ExpressionTemplateLayout
{
    internal static Grid Fraction(View numerator, View denominator)
    {
        var grid = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(2), new(GridLength.Auto) },
            RowSpacing = 1,
            VerticalOptions = LayoutOptions.Center
        };
        var bar = new BoxView();
        bar.SetDynamicResource(VisualElement.BackgroundColorProperty, "WallpaperTextPrimaryColor");
        numerator.HorizontalOptions = denominator.HorizontalOptions = LayoutOptions.Center;
        grid.Add(numerator, 0, 0);
        grid.Add(bar, 0, 1);
        grid.Add(denominator, 0, 2);
        return grid;
    }

    internal static Grid Radical(View radicand, View? degree, Color? color = null)
    {
        var grid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(new GridLength(18)), new(GridLength.Auto) },
            MinimumHeightRequest = 34,
            VerticalOptions = LayoutOptions.Center
        };
        var stroke = new TextbookRadicalStrokeView();
        if (color is null) stroke.SetDynamicResource(TextbookRadicalStrokeView.LineColorProperty, "WallpaperTextPrimaryColor");
        else stroke.LineColor = color;
        grid.Add(stroke, 1);
        Grid.SetColumnSpan(stroke, 2);
        radicand.Margin = new Thickness(0, 7, 4, 3);
        grid.Add(radicand, 2);
        if (degree is not null)
        {
            degree.VerticalOptions = LayoutOptions.Start;
            grid.Add(degree);
        }
        return grid;
    }
}
