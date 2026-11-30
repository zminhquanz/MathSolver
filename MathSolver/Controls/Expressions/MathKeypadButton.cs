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
            Padding = new Thickness(3, 0),
            CornerRadius = 10
        };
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
}
