using MathSolver.Controls;
using MathSolver.Services;
using EditText = Android.Widget.EditText;

namespace MathSolver.Platforms.Android;

internal sealed class AndroidMathKeypad : VerticalStackLayout
{
    private readonly Editor _input;
    private readonly ScrollView _scrollView;
    private readonly Func<string, string> _formatWhileTyping;
    private readonly Grid _keys = new() { ColumnSpacing = 4, RowSpacing = 4, IsVisible = false, HorizontalOptions = LayoutOptions.Start };
    private readonly Button _toggle;
    private readonly Button? _decimalKey;

    internal AndroidMathKeypad(Editor input, ScrollView scrollView, Func<string, string> formatWhileTyping,
        bool numberList = false)
    {
        _input = input;
        _scrollView = scrollView;
        _formatWhileTyping = formatWhileTyping;
        Spacing = 8;
        _toggle = MathKeypadButton.CreateToggle(() => _keys.IsVisible, FocusInput, Close);
        Children.Add(_toggle);
        Children.Add(_keys);

        string[] layout = numberList
            ? ["7", "8", "9", "⌫", "4", "5", "6", "−", "1", "2", "3", ";", "0", ".", "←", "→"]
            : ["[", "]", "{", "}", "7", "8", "9", "÷", "4", "5", "6", "×", "1", "2", "3", "−", "0", "(", ")", "+", "⌫", "←", "→"];
        for (int i = 0; i < 4; i++) _keys.ColumnDefinitions.Add(new(GridLength.Star));
        for (int i = 0; i <= layout.Length / 4; i++) _keys.RowDefinitions.Add(new(GridLength.Auto));
        for (int i = 0; i < layout.Length; i++)
        {
            string key = layout[i];
            string? keyLabel = key switch
            {
                "⌫" => MathKeypadButton.LocalizationPrefix + "Backspace",
                "←" => "Android.MathKeypad.CursorLeft",
                "→" => "Android.MathKeypad.CursorRight",
                ";" => "Android.MathKeypad.Separator",
                _ => null
            };
            Button button = MathKeypadButton.Create(key, keyLabel, () => PressKey(key));
            if (key == ".") _decimalKey = button;
            _keys.Add(button, i % 4, i / 4);
        }
        Button done = MathKeypadButton.Create(null, MathKeypadButton.LocalizationPrefix + "Done", Close);
        _keys.Add(done, layout.Length % 4, layout.Length / 4);
        Grid.SetColumnSpan(done, 4 - layout.Length % 4);
        AndroidMathInput.Attach(input);
        input.Focused += (_, _) => Open();
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (double.IsFinite(width) && width > 0)
            _keys.WidthRequest = Math.Min(width, 400 * ResponsiveLayoutPolicy.TextScale);
    }

    internal void SetDecimalsEnabled(bool enabled)
    {
        if (_decimalKey is not null) _decimalKey.IsEnabled = enabled;
    }

    internal void FocusInput()
    {
        AndroidMathInput.Focus(_input);
        Open();
    }

    internal void Close()
    {
        if (_input.IsFocused) _input.Unfocus();
        if (!_keys.IsVisible) return;
        _keys.IsVisible = false;
        MathKeypadButton.UpdateToggle(_toggle, false);
    }

    private void Open()
    {
        if (_keys.IsVisible) return;
        _keys.IsVisible = true;
        MathKeypadButton.UpdateToggle(_toggle, true);
        Dispatcher.Dispatch(() =>
        {
            if (_keys.IsVisible && _input.IsFocused && _scrollView.Handler is not null)
                _ = _scrollView.ScrollToAsync(_input, ScrollToPosition.Start, animated: true);
        });
    }

    private void PressKey(string key)
    {
        AndroidMathInput.Focus(_input);
        if (_input.Handler?.PlatformView is not EditText native) return;
        string text = _input.Text ?? string.Empty;
        int anchor = Math.Clamp(native.SelectionStart, 0, text.Length);
        int active = Math.Clamp(native.SelectionEnd, 0, text.Length);
        int start = Math.Min(anchor, active);
        int end = Math.Max(anchor, active);
        if (key is "←" or "→")
        {
            int position = key == "←" ? start : end;
            if (start == end) position += key == "←" ? -1 : 1;
            native.SetSelection(Math.Clamp(position, 0, text.Length));
            return;
        }

        string inserted = key switch
        {
            "⌫" => string.Empty,
            ";" => "; ",
            "−" => "-",
            _ => key
        };
        if (key == "⌫" && start == end)
        {
            if (start == 0) return;
            start--;
            if (start > 0 && text[start] == ',' && char.IsAsciiDigit(text[start - 1]))
                start--;
        }

        int maxLength = _input.MaxLength;
        if (text.Length - (end - start) + inserted.Length > maxLength) return;
        string edited = text.Remove(start, end - start).Insert(start, inserted);
        // Format before assignment so TextChanged does not replace the native text during the edit.
        string formatted = _formatWhileTyping(edited);
        int logicalCaret = IntegerInputFormatter.CountLogicalCharacters(edited, start + inserted.Length);
        int caret = IntegerInputFormatter.FindCursorPosition(formatted, logicalCaret);
        _input.Text = formatted;
        native.SetSelection(Math.Min(caret, native.Text?.Length ?? 0));
    }
}
