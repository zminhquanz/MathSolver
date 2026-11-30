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
    private sealed record Field(Group Group, Entry Input) : Part;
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
    private readonly Grid _keypad = new() { ColumnSpacing = 6, RowSpacing = 6 };
    private readonly Button _showKeys;
    private Field _active;

    public event EventHandler? ExpressionChanged;
    public event EventHandler? KeypadOpened;
    public string Expression => Read(_root);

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

        for (int i = 0; i < 4; i++) _keypad.ColumnDefinitions.Add(new(GridLength.Star));
        for (int i = 0; i < 7; i++) _keypad.RowDefinitions.Add(new(GridLength.Auto));
        AddKey(0, 0, "[", null, () => InsertText("["));
        AddKey(1, 0, "]", null, () => InsertText("]"));
        AddKey(2, 0, "{", null, () => InsertText("{"));
        AddKey(3, 0, "}", null, () => InsertText("}"));
        AddTemplateKey(0, "Fraction", FractionKeyOutline, 16, () => InsertFraction(mixed: false));
        AddTemplateKey(1, "Mixed", MixedKeyOutline, 26, InsertMixedNumber);
        AddKey(2, 1, "←", "Previous", () => Move(-1));
        AddKey(3, 1, "→", "Next", () => Move(1));
        string[] keys = ["7", "8", "9", "÷", "4", "5", "6", "×", "1", "2", "3", "−", "0", "(", ")", "+"];
        for (int i = 0; i < keys.Length; i++)
        {
            string key = keys[i];
            AddKey(i % 4, 2 + i / 4, key, null, () => InsertText(key == "×" ? " × " : key));
        }
        AddKey(0, 6, "⌫", "Backspace", Backspace);
        AddKey(1, 6, "␣", "Space", () => InsertText(" "));
        var done = AddKey(2, 6, null, "Done", CloseKeys);
        Grid.SetColumnSpan(done, 2);

        _showKeys = MathKeypadButton.Create(null, Key("Open"), FocusInput);
        _showKeys.HorizontalOptions = LayoutOptions.Start;
        _keypad.IsVisible = false;
        Content = new VerticalStackLayout { Spacing = 8, Children = { frame, _showKeys, _keypad } };
    }

    public void FocusInput()
    {
        OpenKeys();
        Focus(_active, _active.Input.Text?.Length ?? 0);
    }

    public void InsertMixedNumber()
    {
        OpenKeys();
        InsertFraction(mixed: true);
    }

    private void OpenKeys()
    {
        if (_keypad.IsVisible) return;
        _keypad.IsVisible = true;
        _showKeys.IsVisible = false;
        KeypadOpened?.Invoke(this, EventArgs.Empty);
    }

    public void CloseKeys()
    {
        _active.Input.Unfocus();
        _keypad.IsVisible = false;
        _showKeys.IsVisible = true;
    }

    public void Clear()
    {
        _root.Row.Children.Clear();
        _root.Parts.Clear();
        _active = AddField(_root, 0);
        NotifyExpressionChanged();
    }

    private static string Key(string name) => MathKeypadButton.LocalizationPrefix + name;

    private void AddTemplateKey(int column, string name, string outline, double width, Action insert)
    {
        AddKey(column, 1, string.Empty, name, insert);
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
        _keypad.Add(symbol, column, 1);
    }

    private Button AddKey(int column, int row, string? text, string? name, Action pressed)
    {
        var button = MathKeypadButton.Create(text, name is null ? null : Key(name), pressed);
        _keypad.Add(button, column, row);
        return button;
    }

    private Field AddField(Group group, int index, string text = "", string? role = null)
    {
        bool isFractionSlot = group != _root;
        var entry = new Entry
        {
            Text = text,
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
        entry.SetDynamicResource(BackgroundColorProperty, "WallpaperInputBackgroundColor");
        if (role is not null)
        {
            entry.Placeholder = "□";
            var localized = new MathSolver.MarkupExtensions.TranslateExtension { Key = Key(role) };
            entry.SetBinding(SemanticProperties.DescriptionProperty, (BindingBase)localized.ProvideValue(null!));
        }
        entry.SetDynamicResource(Entry.PlaceholderColorProperty, "WallpaperTextSecondaryColor");
        var field = new Field(group, entry);
        group.Parts.Insert(index, field);
        SizeField(field);
        entry.TextChanged += (_, _) => { SizeField(field); NotifyExpressionChanged(); };
        entry.Focused += (_, _) =>
        {
            _active = field;
            OpenKeys();
        };
        entry.Completed += (_, _) => Move(1);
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
        group.Row.Children.Insert(index, entry);
        return field;
    }

    private static void SizeField(Field field)
    {
        Entry input = field.Input;
        int length = input.Text?.Length ?? 0;
        // Retain a small caret target between templates without reserving a full text box.
        if (length == 0 && input.Placeholder is null)
            input.WidthRequest = field.Group.Parts.Count == 1 ? 44 : 8;
        else
            input.WidthRequest = Math.Clamp(12 + length * 11, input.Placeholder is null ? 24 : 44, 336);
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
        View layout = Fraction(numerator.Row, denominator.Row);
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

    private static View Fraction(View numerator, View denominator)
    {
        var grid = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(2), new(GridLength.Auto) },
            RowSpacing = 1,
            VerticalOptions = LayoutOptions.Center
        };
        var bar = new BoxView();
        bar.SetDynamicResource(BackgroundColorProperty, "WallpaperTextPrimaryColor");
        numerator.HorizontalOptions = denominator.HorizontalOptions = LayoutOptions.Center;
        grid.Add(numerator, 0, 0);
        grid.Add(bar, 0, 1);
        grid.Add(denominator, 0, 2);
        return grid;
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

    private static (int Start, int Length) Selection(Entry input, string text)
    {
        int start = Math.Clamp(input.CursorPosition, 0, text.Length);
        return (start, Math.Clamp(input.SelectionLength, 0, text.Length - start));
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
        if (_expression.Handler is not null)
            _ = _expression.ScrollToAsync(field.Input, ScrollToPosition.MakeVisible, false);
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
