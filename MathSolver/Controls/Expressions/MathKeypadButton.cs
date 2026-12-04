using MathSolver.MarkupExtensions;

namespace MathSolver.Controls;

internal static class MathKeypadButton
{
    internal const string LocalizationPrefix = "Fraction.Expression.Keypad.";

    internal static Button Create(string? text, string? localizationKey, Action pressed)
    {
        var button = new Button
        {
            Text = text,
            FontSize = 17,
            MinimumHeightRequest = 44,
            Padding = new Thickness(4, 0),
            CornerRadius = 10
        };
        button.SetDynamicResource(VisualElement.MinimumHeightRequestProperty, "Density.ControlHeight");
        button.SetDynamicResource(VisualElement.BackgroundColorProperty, "WallpaperSurfaceAltColor");
        button.SetDynamicResource(Button.TextColorProperty, "WallpaperTextPrimaryColor");
        if (localizationKey is not null)
        {
            var localized = new TranslateExtension { Key = localizationKey };
            button.SetBinding(text is null ? Button.TextProperty : SemanticProperties.DescriptionProperty,
                (BindingBase)localized.ProvideValue(null!));
        }
        button.Clicked += (_, _) => pressed();
        return button;
    }

    internal static Button CreateToggle(Func<bool> isOpen, Action open, Action close)
    {
        var button = Create(null, null, () =>
        {
            if (isOpen()) close();
            else open();
        });
        button.HorizontalOptions = LayoutOptions.Start;
        button.FontSize = 14;
        button.Padding = new Thickness(12, 0);
        UpdateToggle(button, false);
        return button;
    }

    internal static void UpdateToggle(Button button, bool isOpen)
    {
        var label = new TranslateExtension { Key = LocalizationPrefix + (isOpen ? "Hide" : "Open") };
        button.SetBinding(Button.TextProperty, (BindingBase)label.ProvideValue(null!));
    }
}
