using MathSolver.Services;
using Microsoft.Maui.Controls.Shapes;

namespace MathSolver.Controls;

internal sealed class PreviewToolbar : ScrollView
{
    internal PreviewToolbar(Button minus, Button reset, Button plus, PreviewTransparencyControl transparency)
    {
        minus.MinimumWidthRequest = plus.MinimumWidthRequest = 40;
        reset.MinimumWidthRequest = 64;
        var zoom = new HorizontalStackLayout
        {
            Spacing = 4, VerticalOptions = LayoutOptions.Center, Children = { minus, reset, plus }
        };
        transparency.VerticalOptions = LayoutOptions.Center;
        var row = new HorizontalStackLayout
        {
            Spacing = 12, Padding = new Thickness(0, 0, 0, 4),
            Children = { zoom, transparency }
        };
        Orientation = ScrollOrientation.Horizontal;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Default;
        VerticalScrollBarVisibility = ScrollBarVisibility.Never;
        Content = row;

        void UpdateFit(object? sender, EventArgs args)
        {
            if (Width <= 0 || zoom.Width <= 0) return;
            double scale = Math.Max(1, ResponsiveLayoutPolicy.TextScale);
            bool compact = Width < 400 * scale;
            minus.MinimumWidthRequest = plus.MinimumWidthRequest = compact && !OperatingSystem.IsAndroid() ? 36 : 40;
            reset.MinimumWidthRequest = compact ? 56 : 64;
            row.Spacing = compact ? 8 : 12;
            double available = Width - zoom.Width - row.Spacing;
            double minimum = (compact ? 116 : 232) * scale;
            transparency.SetCompact(compact);
            row.Padding = new Thickness(0, 0, 0, available < minimum ? 12 : 4);
            double width = Math.Clamp(available, minimum, 360 * scale);
            if (Math.Abs(transparency.WidthRequest - width) > .5)
                transparency.WidthRequest = width;
        }

        SizeChanged += UpdateFit;
        zoom.SizeChanged += UpdateFit;
    }

    internal static Border Surface(View content, Thickness padding)
    {
        var border = new Border
        {
            Content = content, Padding = padding, StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 }
        };
        border.SetDynamicResource(BackgroundColorProperty, "SurfaceColor");
        border.SetDynamicResource(Border.StrokeProperty, "BorderBrush");
        return border;
    }
}
