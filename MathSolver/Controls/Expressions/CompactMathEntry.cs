namespace MathSolver.Controls;

// The overlay abbreviates the unfocused text. The native Entry keeps the exact text and caret.
internal sealed class CompactMathEntry : Grid
{
    private const string TextColorResource = "WallpaperTextPrimaryColor";
    private readonly Entry _entry;
    private readonly Func<string, string> _format;
    private readonly Label _summary;
    private bool _isCompact, _sizeToText;

    internal CompactMathEntry(Entry entry, Func<string, string> format, double horizontalPadding)
    {
        _entry = entry;
        _format = format;
        _summary = new Label
        {
            InputTransparent = true,
            IsVisible = false,
            VerticalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.TailTruncation,
            MaxLines = 1,
            Padding = new Thickness(horizontalPadding, 0)
        };
        _summary.SetBinding(Label.FontFamilyProperty, new Binding(nameof(Entry.FontFamily), source: entry));
        _summary.SetBinding(Label.FontSizeProperty, new Binding(nameof(Entry.FontSize), source: entry));
        _summary.SetBinding(Label.FontAttributesProperty, new Binding(nameof(Entry.FontAttributes), source: entry));
        _summary.SetBinding(Label.CharacterSpacingProperty, new Binding(nameof(Entry.CharacterSpacing), source: entry));
        _summary.SetBinding(Label.FontAutoScalingEnabledProperty, new Binding(nameof(Entry.FontAutoScalingEnabled), source: entry));
        _summary.SetBinding(Label.HorizontalTextAlignmentProperty, new Binding(nameof(Entry.HorizontalTextAlignment), source: entry));
        _summary.SetBinding(FlowDirectionProperty, new Binding(nameof(Entry.FlowDirection), source: entry));
        _summary.SetDynamicResource(Label.TextColorProperty, TextColorResource);
        AutomationProperties.SetIsInAccessibleTree(_summary, false);
        Children.Add(entry);
        Children.Add(_summary);

        entry.TextChanged += (_, _) => Refresh();
        entry.Focused += (_, _) => Refresh();
        entry.Unfocused += (_, _) => Refresh();
        Refresh();
    }

    internal void SetSizeToText(bool enabled)
    {
        if (_sizeToText == enabled)
            return;
        _sizeToText = enabled;
        _summary.LineBreakMode = enabled ? LineBreakMode.NoWrap : LineBreakMode.TailTruncation;
        Refresh();
    }

    internal void Refresh()
    {
        string text = _entry.Text ?? string.Empty;
        string display = _entry.IsFocused || text.Length == 0 ? text : _format(text);
        bool compact = display != text;
        // The transparent label measures the same font while the native field is being edited.
        if (compact || _sizeToText)
            _summary.Text = display;
        _summary.IsVisible = compact || (_sizeToText && display.Length > 0);
        _summary.Opacity = compact ? 1 : 0;
        if (_isCompact == compact)
            return;

        _isCompact = compact;
        if (compact)
            _entry.TextColor = Colors.Transparent;
        else
            _entry.SetDynamicResource(Entry.TextColorProperty, TextColorResource);
    }
}
