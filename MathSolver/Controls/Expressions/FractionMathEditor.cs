using MathSolver.Services;
#if ANDROID
using MathSolver.Platforms.Android;
#endif

namespace MathSolver.Controls;

public sealed class FractionMathEditor : ContentView
{
    private sealed class Group(bool isMixedPart = false)
    {
        internal readonly HorizontalStackLayout Row = new() { Spacing = 3, VerticalOptions = LayoutOptions.Center };
        internal readonly List<Part> Parts = [];
        internal bool IsMixedPart { get; } = isMixedPart;
    }

    private abstract record Part;
    private sealed record Field(Group Group, Entry Input, CompactMathEntry Display) : Part;
    private sealed record FractionTemplate(Group? Whole, Group Numerator, Group Denominator) : Part;
    private const string FractionKeyOutline =
        "M4 0 H12 V8 H4 Z M5.5 1.5 V6.5 H10.5 V1.5 Z " +
        "M0 10 H16 V12 H0 Z M4 14 H12 V22 H4 Z M5.5 15.5 V20.5 H10.5 V15.5 Z";
    private const string MixedKeyOutline =
        "M0 7 H8 V15 H0 Z M1.5 8.5 V13.5 H6.5 V8.5 Z " +
        "M14 0 H22 V8 H14 Z M15.5 1.5 V6.5 H20.5 V1.5 Z " +
        "M10 10 H26 V12 H10 Z M14 14 H22 V22 H14 Z M15.5 15.5 V20.5 H20.5 V15.5 Z";

    private readonly Group _root = new();
    private readonly ScrollView _expression;
    private readonly Grid _keypad = new() { ColumnSpacing = 4, RowSpacing = 4 };
    private readonly List<(View Key, int Column, int Row, int Span)> _keyPositions = [];
    private readonly Button _toggleKeys;
    private bool _wideKeypad;
    private Field _active;

    public static readonly BindableProperty UseScientificKeypadProperty = BindableProperty.Create(
        nameof(UseScientificKeypad), typeof(bool), typeof(FractionMathEditor), false,
        propertyChanged: (bindable, _, _) => ((FractionMathEditor)bindable).BuildKeypad());

    public bool UseScientificKeypad
    {
        get => (bool)GetValue(UseScientificKeypadProperty);
        set => SetValue(UseScientificKeypadProperty, value);
    }

    public event EventHandler? ExpressionChanged;
    public event EventHandler? KeypadOpened;
    public event EventHandler? KeypadVisibilityChanged;
    public string Expression => Read(_root);
    internal bool IsKeypadOpen => _keypad.IsVisible;

    internal void RefreshNumberDisplay()
    {
        foreach (var field in Enumerate(_root))
        {
            field.Display.Refresh();
            SizeField(field);
        }
    }

    public FractionMathEditor()
    {
        _active = AddField(_root, 0);
        _expression = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = _root.Row, MinimumHeightRequest = 56 };
        var frame = new Border
        {
            Padding = new Thickness(8, 4),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Content = _expression
        };
        frame.SetDynamicResource(BackgroundColorProperty, "WallpaperSurfaceAltColor");
        frame.SetDynamicResource(Border.StrokeProperty, "WallpaperBorderBrush");

        _toggleKeys = MathKeypadButton.CreateToggle(() => IsKeypadOpen, FocusInput, CloseKeys);
        _keypad.IsVisible = false;
        _keypad.SizeChanged += (_, _) =>
        {
            if (!UseScientificKeypad) FitKeypad(_keypad.Width);
        };
        BuildKeypad();
        Content = new VerticalStackLayout { Spacing = 8, Children = { frame, _toggleKeys, _keypad } };
    }

    private void BuildKeypad()
    {
        RefreshNumberDisplay();
        _keypad.Children.Clear();
        _keyPositions.Clear();
        _wideKeypad = false;
        bool scientific = UseScientificKeypad;
        _keypad.HorizontalOptions = scientific ? LayoutOptions.Start : LayoutOptions.Fill;
        _keypad.ClearValue(WidthRequestProperty);
        SetKeypadGrid(scientific ? 5 : 4, 7);

        foreach (Field field in _root.Parts.OfType<Field>())
        {
            if (scientific)
                BindFieldDescription(field.Input, "CompositeExpression.Input");
            else
                field.Input.RemoveBinding(SemanticProperties.DescriptionProperty);
        }

        if (scientific) BuildScientificKeypad();
        else BuildFractionKeypad();

        foreach (View key in _keypad.Children.OfType<View>())
            _keyPositions.Add((key, Grid.GetColumn(key), Grid.GetRow(key), Grid.GetColumnSpan(key)));
        FitKeypad(scientific ? Width : _keypad.Width);
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (UseScientificKeypad) FitKeypad(width);
    }

    private void FitKeypad(double width)
    {
        if (!double.IsFinite(width) || width <= 0) return;
        double scale = ResponsiveLayoutPolicy.TextScale;
        bool scientific = UseScientificKeypad;
        bool wide = scientific
            ? ResponsiveLayoutPolicy.UseWideScientificKeypad(width, scale)
            : ResponsiveLayoutPolicy.UseWideFractionKeypad(width, scale);
        if (wide != _wideKeypad)
        {
            _wideKeypad = wide;
            int columns = scientific ? 5 : 4;
            SetKeypadGrid(wide ? columns + 4 : columns, wide ? 4 : 7);
            foreach (var (key, column, row, span) in _keyPositions)
            {
                // Keep the four-column number pad intact and group the other keys beside it.
                var position = !wide ? (column, row, span) : row switch
                {
                    0 or 1 => (4 + column, row, span),
                    6 when scientific => (4 + column, 2, span),
                    6 when column < 2 => (4 + 2 * column, 2, 2),
                    6 => (4, 3, 4),
                    _ when column < 4 => (column, row - 2, span),
                    _ => (row + 2, 3, span)
                };
                Grid.SetColumn(key, position.Item1);
                Grid.SetRow(key, position.Item2);
                Grid.SetColumnSpan(key, position.Item3);
            }
        }
        if (scientific)
            _keypad.WidthRequest = Math.Min(width, (wide ? 680 : 440) * scale);
    }

    private void SetKeypadGrid(int columns, int rows)
    {
        _keypad.ColumnDefinitions.Clear();
        _keypad.RowDefinitions.Clear();
        for (int i = 0; i < columns; i++) _keypad.ColumnDefinitions.Add(new(GridLength.Star));
        for (int i = 0; i < rows; i++) _keypad.RowDefinitions.Add(new(GridLength.Auto));
    }

    private void BuildFractionKeypad()
    {
        AddKey(0, 0, "[", null, () => InsertText("["));
        AddKey(1, 0, "]", null, () => InsertText("]"));
        AddKey(2, 0, "{", null, () => InsertText("{"));
        AddKey(3, 0, "}", null, () => InsertText("}"));
        AddTemplateKey(0, 1, "Fraction", FractionKeyOutline, 16, () => InsertFraction(mixed: false));
        AddTemplateKey(1, 1, "Mixed", MixedKeyOutline, 26, InsertMixedNumber);
        AddKey(2, 1, "←", Key("Previous"), () => Move(-1));
        AddKey(3, 1, "→", Key("Next"), () => Move(1));
        AddNumberKeys();
        AddKey(0, 6, "⌫", Key("Backspace"), Backspace);
        AddKey(1, 6, "␣", Key("Space"), () => InsertText(" "));
        var done = AddKey(2, 6, null, Key("Done"), CloseKeys);
        Grid.SetColumnSpan(done, 2);
    }

    private void BuildScientificKeypad()
    {
        AddKey(0, 0, "√", Key("SquareRoot"), () => InsertText("√("));
        AddKey(1, 0, "∛", Key("CubeRoot"), () => InsertText("∛("));
        AddKey(2, 0, "ⁿ√", Key("NthRoot"), () => InsertText("√["));
        AddKey(3, 0, "^", Key("Power"), () => InsertText("^"));
        AddKey(4, 0, "⌫", Key("Backspace"), Backspace);
        AddKey(0, 1, "[", null, () => InsertText("["));
        AddKey(1, 1, "]", null, () => InsertText("]"));
        AddKey(2, 1, "{", null, () => InsertText("{"));
        AddKey(3, 1, "}", null, () => InsertText("}"));
        AddKey(4, 1, "␣", Key("Space"), () => InsertText(" "));
        AddNumberKeys();
        AddKey(4, 2, "←", "Android.MathKeypad.CursorLeft", () => MoveCaret(-1));
        AddKey(4, 3, "→", "Android.MathKeypad.CursorRight", () => MoveCaret(1));
        AddKey(4, 4, "²", Key("Square"), () => InsertText("²"));
        AddKey(4, 5, "³", Key("Cube"), () => InsertText("³"));
        AddKey(0, 6, ".", Key("DecimalPoint"), () => InsertText("."));
        AddKey(1, 6, ",", Key("DecimalComma"), () => InsertText(","));
        AddKey(2, 6, "/", Key("Slash"), () => InsertText("/"));
        AddTemplateKey(3, 6, "Fraction", FractionKeyOutline, 16, () => InsertFraction(mixed: false));
        AddTemplateKey(4, 6, "Mixed", MixedKeyOutline, 26, InsertMixedNumber);
    }

    private void AddNumberKeys()
    {
        string[] keys = ["7", "8", "9", "÷", "4", "5", "6", "×", "1", "2", "3", "−", "0", "(", ")", "+"];
        for (int i = 0; i < keys.Length; i++)
        {
            string key = keys[i];
            AddKey(i % 4, 2 + i / 4, key, null, () => InsertText(key == "×" ? " × " : key));
        }
    }

    public void FocusInput()
    {
        OpenKeys();
        string text = _active.Input.Text ?? string.Empty;
        Focus(_active, UseScientificKeypad ? Selection(_active.Input, text).Start : text.Length);
    }

    public void InsertMixedNumber()
    {
        OpenKeys();
        InsertFraction(mixed: true);
    }

    private void OpenKeys()
    {
        if (IsKeypadOpen) return;
        _keypad.IsVisible = true;
        MathKeypadButton.UpdateToggle(_toggleKeys, true);
        KeypadVisibilityChanged?.Invoke(this, EventArgs.Empty);
        KeypadOpened?.Invoke(this, EventArgs.Empty);
    }

    public void CloseKeys()
    {
        _active.Input.Unfocus();
        if (!IsKeypadOpen) return;
        _keypad.IsVisible = false;
        MathKeypadButton.UpdateToggle(_toggleKeys, false);
        if (!UseScientificKeypad && _expression.Handler is not null)
            _ = _expression.ScrollToAsync(0, 0, animated: false);
        KeypadVisibilityChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        _root.Row.Children.Clear();
        _root.Parts.Clear();
        _active = AddField(_root, 0);
        NotifyExpressionChanged();
    }

    private static string Key(string name) => MathKeypadButton.LocalizationPrefix + name;

    private void AddTemplateKey(int column, int row, string name, string outline, double width, Action insert)
    {
        AddKey(column, row, string.Empty, Key(name), insert);
        var symbol = new ThemedSvgPathIcon
        {
            Data = outline,
            FollowWallpaperContrast = true,
            WidthRequest = width,
            HeightRequest = 22,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };
        AutomationProperties.SetIsInAccessibleTree(symbol, false);
        _keypad.Add(symbol, column, row);
    }

    private Button AddKey(int column, int row, string? text, string? localizationKey, Action pressed)
    {
        var button = MathKeypadButton.Create(text, localizationKey, pressed);
        _keypad.Add(button, column, row);
        return button;
    }

    private Field AddField(Group group, int index, string text = "", string? role = null)
    {
        bool isFractionSlot = group != _root;
        var entry = new Entry
        {
            Text = text,
            BackgroundColor = Colors.Transparent,
            FontSize = 18,
            MinimumWidthRequest = 0,
            HorizontalTextAlignment = isFractionSlot ? TextAlignment.Center : TextAlignment.Start,
            VerticalOptions = LayoutOptions.Center,
            IsSpellCheckEnabled = false,
            IsTextPredictionEnabled = false,
            MaxLength = 4096
        };
        if (isFractionSlot)
            entry.MinimumHeightRequest = 24;
        entry.SetDynamicResource(Entry.TextColorProperty, "WallpaperTextPrimaryColor");
        if (role is not null)
        {
            entry.Placeholder = "□";
            BindFieldDescription(entry, Key(role));
        }
        else if (!isFractionSlot && UseScientificKeypad)
            BindFieldDescription(entry, "CompositeExpression.Input");
        entry.SetDynamicResource(Entry.PlaceholderColorProperty, "WallpaperTextSecondaryColor");
        var display = new CompactMathEntry(entry, value => MathNumberDisplay.FormatInput(value, ".",
            UseScientificKeypad || ResultNumberDisplayMode.ShowFullNumbers), horizontalPadding: 3)
        {
            VerticalOptions = LayoutOptions.Center
        };
        // Changing the native WinUI TextBox background during wallpaper resource
        // propagation can fail. Apply the tint to the field's layout instead.
        display.SetDynamicResource(BackgroundColorProperty, "WallpaperInputBackgroundColor");
        var field = new Field(group, entry, display);
        group.Parts.Insert(index, field);
        SizeField(field);
        entry.TextChanged += (_, _) => { SizeField(field); NotifyExpressionChanged(); };
        entry.Focused += (_, _) =>
        {
            _active = field;
            SizeField(field);
#if WINDOWS
            if (!UseScientificKeypad || DisplayDensityManager.EffectiveMode == DisplayDensityMode.Touch)
#endif
                OpenKeys();
        };
        entry.Unfocused += (_, _) => SizeField(field);
        entry.Completed += (_, _) => Move(1);
        display.SizeChanged += (_, _) =>
        {
            if (!UseScientificKeypad && entry.IsFocused && entry.CursorPosition == entry.Text?.Length &&
                display.Width > _expression.Width && _expression.Handler is not null)
                _ = _expression.ScrollToAsync(display, ScrollToPosition.End, animated: false);
        };
#if ANDROID
        AndroidMathInput.Attach(entry);
        entry.HandlerChanged += (_, _) =>
        {
            if (entry.Handler?.PlatformView is not Android.Widget.EditText native) return;
            native.SetMinWidth(0);
            native.SetMinimumWidth(0);
            native.SetPaddingRelative(1, isFractionSlot ? 0 : native.PaddingTop,
                1, isFractionSlot ? 0 : native.PaddingBottom);
            if (!isFractionSlot) return;

            // Keep stacked fields at their measured text height instead of the standard input height.
            native.SetMinHeight(0);
            native.SetIncludeFontPadding(false);
        };
#elif WINDOWS
        void OnPreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
        {
            if (MovePhysicalCaret(field, args.Key))
                args.Handled = true;
        }
        entry.HandlerChanging += (_, args) =>
        {
            if (args.OldHandler?.PlatformView is Microsoft.UI.Xaml.Controls.TextBox native)
                native.PreviewKeyDown -= OnPreviewKeyDown;
        };
        entry.HandlerChanged += (_, _) =>
        {
            if (entry.Handler?.PlatformView is not Microsoft.UI.Xaml.Controls.TextBox native) return;
            native.PreviewKeyDown += OnPreviewKeyDown;
            native.MinWidth = 0;
            var padding = native.Padding;
            native.Padding = new Microsoft.UI.Xaml.Thickness(1, isFractionSlot ? 0 : padding.Top,
                1, isFractionSlot ? 0 : padding.Bottom);
            if (isFractionSlot)
                native.MinHeight = entry.MinimumHeightRequest;
        };
#endif
        // Adding a field to a live visual tree can connect its native handler synchronously.
        group.Row.Children.Insert(index, display);
        return field;
    }

    private static void BindFieldDescription(Entry entry, string key)
    {
        var localized = new MathSolver.MarkupExtensions.TranslateExtension { Key = key };
        entry.SetBinding(SemanticProperties.DescriptionProperty, (BindingBase)localized.ProvideValue(null!));
    }

    private void SizeField(Field field)
    {
        Entry input = field.Input;
        int length = input.Text?.Length ?? 0;
        // Retain a small caret target between templates without reserving a full text box.
        int minimum = input.Placeholder is not null || field.Group.Parts.Count == 1 ? 44 : 8;
        field.Display.SetSizeToText(!UseScientificKeypad);
        if (!UseScientificKeypad && length > 0)
        {
            field.Display.WidthRequest = -1;
            field.Display.MinimumWidthRequest = input.Placeholder is null ? 24 : 44;
            return;
        }

        field.Display.MinimumWidthRequest = -1;
        field.Display.WidthRequest = length == 0 ? minimum :
            Math.Clamp(12 + length * 11, input.Placeholder is null ? 24 : 44, 336);
    }

    private void InsertFraction(bool mixed)
    {
        var field = _active;
        var group = field.Group;
        if (group.IsMixedPart) return;
        string text = field.Input.Text ?? string.Empty;
        var (start, length) = Selection(field.Input, text);
        string selected = text.Substring(start, length);
        if (mixed && !IsIntegerSlot(selected, allowSign: true))
        {
            length = 0;
            selected = string.Empty;
        }
        int index = group.Parts.IndexOf(field) + 1;
        var numerator = new Group(mixed);
        var denominator = new Group(mixed);
        Field first = AddField(numerator, 0, mixed ? string.Empty : selected, "Numerator");
        AddField(denominator, 0, role: "Denominator");
        View layout = ExpressionTemplateLayout.Fraction(numerator.Row, denominator.Row);
        Group? whole = null;
        if (mixed)
        {
            whole = new Group(isMixedPart: true);
            first = AddField(whole, 0, selected, "Whole");
            layout = new HorizontalStackLayout
            {
                Spacing = 2,
                VerticalOptions = LayoutOptions.Center,
                Children = { whole.Row, layout }
            };
        }
        field.Input.Placeholder = null;
        field.Input.Text = text[..start];
        group.Parts.Insert(index, new FractionTemplate(whole, numerator, denominator));
        group.Row.Children.Insert(index, layout);
        AddField(group, index + 1, text[(start + length)..]);
        SizeField(field);
        Focus(first, selected.Length);
        NotifyExpressionChanged();
    }

    private void InsertText(string inserted)
    {
        var input = _active.Input;
        string text = input.Text ?? string.Empty;
        var (start, length) = Selection(input, text);
        if (text.Length - length + inserted.Length > input.MaxLength) return;
        input.Text = text.Remove(start, length).Insert(start, inserted);
        Focus(_active, start + inserted.Length);
    }

    private void Backspace()
    {
        Field field = _active;
        string text = field.Input.Text ?? string.Empty;
        var (start, length) = Selection(field.Input, text);
        if (length == 0 && start > 0) { start--; length = 1; }
        if (length > 0)
        {
            field.Input.Text = text.Remove(start, length);
            Focus(field, start);
            return;
        }

        Group group = field.Group;
        int index = group.Parts.IndexOf(field);
        if (index < 2) { Move(-1); return; }
        var previous = (Field)group.Parts[index - 2];
        int caret = previous.Input.Text?.Length ?? 0;
        group.Parts.RemoveRange(index - 1, 2);
        group.Row.Children.RemoveAt(index);
        group.Row.Children.RemoveAt(index - 1);
        if (group != _root && group.Parts.Count == 1) previous.Input.Placeholder = "□";
        previous.Input.Text += text;
        SizeField(previous);
        Focus(previous, caret);
        NotifyExpressionChanged();
    }

    private (int Start, int Length) Selection(Entry input, string text)
    {
#if ANDROID
        if (UseScientificKeypad && input.Handler?.PlatformView is Android.Widget.EditText native &&
            native.SelectionStart >= 0 && native.SelectionEnd >= 0)
        {
            int anchor = Math.Clamp(native.SelectionStart, 0, text.Length);
            int active = Math.Clamp(native.SelectionEnd, 0, text.Length);
            return (Math.Min(anchor, active), Math.Abs(active - anchor));
        }
#endif
        int start = Math.Clamp(input.CursorPosition, 0, text.Length);
        return (start, Math.Clamp(input.SelectionLength, 0, text.Length - start));
    }

    private void MoveCaret(int direction)
    {
        var field = _active;
        string text = field.Input.Text ?? string.Empty;
        var (start, length) = Selection(field.Input, text);
        int target = length > 0 ? (direction < 0 ? start : start + length) : start + direction;
        if (target >= 0 && target <= text.Length)
            Focus(field, target);
        else
            Move(direction);
    }

    private bool Move(int direction)
    {
        var fields = Enumerate(_root).ToList();
        int next = fields.IndexOf(_active) + direction;
        if ((uint)next >= (uint)fields.Count) return false;
        Field target = fields[next];
        Focus(target, direction < 0 ? target.Input.Text?.Length ?? 0 : 0);
        return true;
    }

#if WINDOWS
    private bool MovePhysicalCaret(Field field, global::Windows.System.VirtualKey key)
    {
        if (field.Input.SelectionLength != 0) return false;
        string text = field.Input.Text ?? string.Empty;
        int position = field.Input.CursorPosition;
        return key switch
        {
            global::Windows.System.VirtualKey.Left when position == 0 => Move(-1),
            global::Windows.System.VirtualKey.Right when position >= text.Length => Move(1),
            _ => false
        };
    }
#endif

    private static IEnumerable<Field> Enumerate(Group group)
    {
        foreach (var part in group.Parts)
        {
            if (part is Field field) yield return field;
            else if (part is FractionTemplate fraction)
            {
                if (fraction.Whole is not null)
                    foreach (Field whole in Enumerate(fraction.Whole)) yield return whole;
                foreach (Field numerator in Enumerate(fraction.Numerator)) yield return numerator;
                foreach (Field denominator in Enumerate(fraction.Denominator)) yield return denominator;
            }
        }
    }

    private void Focus(Field field, int position)
    {
        _active = field;
#if ANDROID
        AndroidMathInput.Focus(field.Input);
#else
        field.Input.Focus();
#endif
        field.Input.SelectionLength = 0;
        field.Input.CursorPosition = position;
#if ANDROID
        if (UseScientificKeypad && field.Input.Handler?.PlatformView is Android.Widget.EditText native)
            native.SetSelection(Math.Clamp(position, 0, native.Text?.Length ?? 0));
#endif
        if (_expression.Handler is not null)
        {
            bool showEnd = !UseScientificKeypad && field.Display.Width > _expression.Width &&
                position == field.Input.Text?.Length;
            _ = _expression.ScrollToAsync(field.Display,
                showEnd ? ScrollToPosition.End : ScrollToPosition.MakeVisible, animated: false);
        }
    }

    private static string Read(Group group) => string.Concat(group.Parts.Select(part => part switch
    {
        Field field => field.Input.Text,
        FractionTemplate fraction => Serialize(fraction),
        _ => ""
    }));

    private static string Serialize(FractionTemplate fraction)
    {
        string numerator = Read(fraction.Numerator);
        string denominator = Read(fraction.Denominator);
        if (string.IsNullOrWhiteSpace(numerator) || string.IsNullOrWhiteSpace(denominator)) return "□";
        if (fraction.Whole is null)
            return RationalExpressionEngine.FormatStackedFraction(numerator, denominator);

        string whole = Read(fraction.Whole).Trim();
        numerator = numerator.Trim();
        denominator = denominator.Trim();
        return IsIntegerSlot(whole, allowSign: true) && IsIntegerSlot(numerator) && IsIntegerSlot(denominator)
            ? RationalExpressionEngine.FormatStackedMixedNumber(whole, numerator, denominator)
            : "□";
    }

    private static bool IsIntegerSlot(string text, bool allowSign = false)
    {
        if (allowSign && text.Length > 0 && text[0] is '+' or '-' or '−') text = text[1..];
        return text.Length > 0 && text.All(char.IsAsciiDigit);
    }

    private void NotifyExpressionChanged() => ExpressionChanged?.Invoke(this, EventArgs.Empty);
}
