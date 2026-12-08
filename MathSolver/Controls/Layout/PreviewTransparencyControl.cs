using MathSolver.Services;

namespace MathSolver.Controls;

/// <summary>Adjusts the backdrop behind a preview without fading its content.</summary>
internal sealed class PreviewTransparencyControl : ContentView
{
    private const string PreferenceKey = "Preview.BackgroundTransparency";
    private const int DefaultPercentage = 15;
    private readonly Label _caption, _value;
    private int _percentage;
    private int _savedPercentage;

    internal BoxView Backdrop { get; } = new() { InputTransparent = true };

    internal PreviewTransparencyControl()
    {
        AutomationProperties.SetIsInAccessibleTree(Backdrop, false);
        Backdrop.SetDynamicResource(BoxView.ColorProperty, "PageBackgroundColor");
        _savedPercentage = Math.Clamp(Preferences.Default.Get(PreferenceKey, DefaultPercentage), 0, 100);

        string caption = LocalizationService.TranslateKey("Preview.Transparency");
        _caption = CreateLabel(caption);
        _caption.LineBreakMode = LineBreakMode.NoWrap;
        _value = CreateLabel(string.Empty);
        _value.MinimumWidthRequest = 36;
        _value.HorizontalTextAlignment = TextAlignment.End;
        var slider = new Slider
        {
            Minimum = 0, Maximum = 100, Value = _savedPercentage,
            MinimumHeightRequest = 44, MinimumWidthRequest = 64, VerticalOptions = LayoutOptions.Center,
            AutomationId = "PreviewTransparencySlider"
        };
        SemanticProperties.SetDescription(slider, caption);
        ToolTipProperties.SetText(slider, caption);
        slider.ValueChanged += (_, args) => UpdateBackdrop((int)Math.Round(args.NewValue));
        var layout = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 8, VerticalOptions = LayoutOptions.Center
        };
        layout.Add(_caption);
        layout.Add(slider, 1);
        layout.Add(_value, 2);
        WidthRequest = 304;
        Content = layout;
        UpdateBackdrop(_savedPercentage);
    }

    internal void SetCompact(bool compact) => _caption.IsVisible = !compact;

    private static Label CreateLabel(string text)
    {
        var label = new Label { Text = text, FontSize = 14, VerticalOptions = LayoutOptions.Center };
        label.SetDynamicResource(Label.TextColorProperty, "TextPrimaryColor");
        return label;
    }

    private void UpdateBackdrop(int percentage)
    {
        _percentage = percentage;
        Backdrop.Opacity = 1 - percentage / 100d;
        _value.Text = $"{percentage}%";
    }

    internal void Save()
    {
        if (_percentage == _savedPercentage) return;
        try
        {
            Preferences.Default.Set(PreferenceKey, _percentage);
            _savedPercentage = _percentage;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(error);
        }
    }
}
