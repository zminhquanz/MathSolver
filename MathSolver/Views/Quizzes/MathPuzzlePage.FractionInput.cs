using MathSolver.Controls;
using MathSolver.Services;
using Microsoft.Maui.Layouts;

namespace MathSolver.Views;

public partial class MathPuzzlePage
{
    private const string QuizFractionText = "Quiz.FractionInput.";
    private QuizFractionKeys _quizFractionKeys;
    private QuizFractionDraft? _quizFractionDraft;

    private sealed record QuizFractionDraft(Entry? Whole, Entry Numerator, Entry Denominator,
        (string Text, int Start, int Length) Target)
    {
        public bool IsFocused => Whole?.IsFocused == true || Numerator.IsFocused || Denominator.IsFocused;
    }

    private void UpdateQuizFractionKeys()
    {
        var keys = EssayAnswerLayout.IsVisible ? QuizFractionInput.GetKeys(_currentQuestion) : QuizFractionKeys.None;
        if (keys == _quizFractionKeys)
            return;

        _quizFractionKeys = keys;
        ResetQuizFractionDraft();
        QuizFractionKeysHost.Children.Clear();
        QuizFractionInputPanel.IsVisible = keys != QuizFractionKeys.None;
        if (!QuizFractionInputPanel.IsVisible)
            return;

        if (keys == QuizFractionKeys.Comparison)
        {
            foreach (var (sign, label) in new[] { ("<", "Less"), ("=", "Equal"), (">", "Greater") })
                QuizFractionKeysHost.Children.Add(CreateQuizFractionKey(sign, QuizFractionText + label, () =>
                {
                    var selection = GetEssaySelection();
                    string value = selection.Text.Length == 0 ? sign : $" {sign} ";
                    InsertQuizFraction(selection, value, focusEditor: true);
                }));
            return;
        }

        Button FractionKey() => CreateQuizFractionKey(null, MathKeypadButton.LocalizationPrefix + "Fraction",
            () => OpenQuizFractionDraft(mixed: false));
        Button MixedKey() => CreateQuizFractionKey(null, MathKeypadButton.LocalizationPrefix + "Mixed",
            () => OpenQuizFractionDraft(mixed: true));
        if (keys == QuizFractionKeys.MixedAndFraction)
            QuizFractionKeysHost.Children.Add(MixedKey());
        QuizFractionKeysHost.Children.Add(FractionKey());
        if (keys == QuizFractionKeys.FractionAndMixed)
            QuizFractionKeysHost.Children.Add(MixedKey());
    }

    private static Button CreateQuizFractionKey(string? text, string key, Action action)
    {
        var button = MathKeypadButton.Create(text, key, action);
        button.FontSize = text is null ? 14 : 18;
        button.Padding = new Thickness(10, 0);
        button.Margin = new Thickness(0, 0, 6, 4);
        button.MinimumWidthRequest = 44;
        return button;
    }

    private void OpenQuizFractionDraft(bool mixed)
    {
        var previous = _quizFractionDraft;
        if (previous is not null && (previous.Whole is not null) == mixed)
        {
            (previous.Whole ?? previous.Numerator).Focus();
            return;
        }

        var target = previous?.Target ?? GetEssaySelection();
        var whole = mixed ? CreateQuizFractionSlot("Whole") : null;
        var numerator = CreateQuizFractionSlot("Numerator", previous?.Numerator.Text);
        var denominator = CreateQuizFractionSlot("Denominator", previous?.Denominator.Text);
        _quizFractionDraft = new(whole, numerator, denominator, target);
        if (whole is not null)
        {
            whole.ReturnType = ReturnType.Next;
            whole.Completed += (_, _) => numerator.Focus();
        }
        numerator.ReturnType = ReturnType.Next;
        numerator.Completed += (_, _) => denominator.Focus();
        denominator.Completed += (_, _) => TryFinishQuizFractionDraft(focusEditor: true);

        var template = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Start };
        if (whole is not null) template.Add(whole);
        template.Add(ExpressionTemplateLayout.Fraction(numerator, denominator));
        var actions = new FlexLayout { Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center };
        actions.Children.Add(CreateQuizFractionKey(null, QuizFractionText + "Insert", () => TryFinishQuizFractionDraft(focusEditor: true)));
        actions.Children.Add(CreateQuizFractionKey(null, QuizFractionText + "Cancel", () =>
        {
            ResetQuizFractionDraft();
            FocusEssaySelection(target.Start, target.Length);
        }));
        QuizFractionDraftHost.Content = new VerticalStackLayout { Spacing = 8, Children = { template, actions } };
        QuizFractionDraftHost.IsVisible = true;
        ClearQuizFractionError();
        UpdatePracticeActionState();
        (whole ?? numerator).Focus();
    }

    private Entry CreateQuizFractionSlot(string role, string? text = null)
    {
        var entry = new Entry
        {
            Placeholder = "□",
            Text = text,
            WidthRequest = 84,
            MinimumHeightRequest = 40,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalOptions = LayoutOptions.Center,
            Keyboard = Keyboard.Numeric,
            IsSpellCheckEnabled = false,
            IsTextPredictionEnabled = false
        };
        entry.SetDynamicResource(Entry.TextColorProperty, "WallpaperTextPrimaryColor");
        entry.SetDynamicResource(Entry.PlaceholderColorProperty, "WallpaperTextSecondaryColor");
        var translation = new MathSolver.MarkupExtensions.TranslateExtension { Key = MathKeypadButton.LocalizationPrefix + role };
        entry.SetBinding(SemanticProperties.DescriptionProperty, (BindingBase)translation.ProvideValue(null!));
        entry.TextChanged += (_, _) => ClearQuizFractionError();
        entry.Focused += async (_, _) => await ScrollToPracticeElementAsync(entry, ScrollToPosition.MakeVisible);
        return entry;
    }

    private (string Text, int Start, int Length) GetEssaySelection()
    {
        string text = EssayWorkEditor.Text ?? string.Empty;
#if ANDROID
        if (EssayWorkEditor.Handler?.PlatformView is Android.Widget.EditText native &&
            native.SelectionStart >= 0 && native.SelectionEnd >= 0)
            return (text, Math.Min(native.SelectionStart, native.SelectionEnd), Math.Abs(native.SelectionEnd - native.SelectionStart));
#elif WINDOWS
        if (EssayWorkEditor.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.TextBox native)
            return (text, native.SelectionStart, native.SelectionLength);
#endif
        return (text, EssayWorkEditor.CursorPosition, EssayWorkEditor.SelectionLength);
    }

    private void InsertQuizFraction((string Text, int Start, int Length) target, string value, bool focusEditor)
    {
        if (target.Text != (EssayWorkEditor.Text ?? string.Empty))
            target = GetEssaySelection();
        var insertion = QuizFractionInput.Insert(target.Text, target.Start, target.Length, value);
        EssayWorkEditor.Text = insertion.Text;
        if (focusEditor) FocusEssaySelection(insertion.Caret);
    }

    private void FocusEssaySelection(int start, int length = 0)
    {
        EssayWorkEditor.Focus();
        string text = EssayWorkEditor.Text ?? string.Empty;
        start = Math.Clamp(start, 0, text.Length);
        length = Math.Clamp(length, 0, text.Length - start);
        EssayWorkEditor.CursorPosition = start;
        EssayWorkEditor.SelectionLength = length;
    }

    private bool TryFinishQuizFractionDraft(bool focusEditor)
    {
        if (_quizFractionDraft is not { } draft)
            return true;
        if (!QuizFractionInput.TryFormat(draft.Whole is null ? null : draft.Whole.Text ?? string.Empty,
            draft.Numerator.Text, draft.Denominator.Text, out string text, out var error))
        {
            View target = error switch
            {
                QuizFractionError.Whole => draft.Whole!,
                QuizFractionError.Numerator => draft.Numerator,
                _ => draft.Denominator
            };
            ShowQuizFractionError(error, target);
            return false;
        }

        ResetQuizFractionDraft();
        InsertQuizFraction(draft.Target, text, focusEditor);
        return true;
    }

    private bool TryPrepareQuizEssay(out string text)
    {
        text = string.Empty;
        if (!TryFinishQuizFractionDraft(focusEditor: false))
            return false;
        text = EssayWorkEditor.Text ?? string.Empty;
        var error = _quizFractionKeys == QuizFractionKeys.None ? QuizFractionError.None : QuizFractionInput.FindIncompleteFraction(text);
        if (error == QuizFractionError.None)
            return true;

        ShowQuizFractionError(error, EssayWorkEditor);
        return false;
    }

    private void ShowQuizFractionError(QuizFractionError error, View target)
    {
        QuizFractionErrorLabel.Text = TranslateQuiz(QuizFractionText + error);
        QuizFractionErrorLabel.IsVisible = true;
        target.Focus();
        SemanticScreenReader.Default.Announce(QuizFractionErrorLabel.Text);
        _ = ScrollToPracticeElementAsync(QuizFractionErrorLabel, ScrollToPosition.MakeVisible);
    }

    private void ClearQuizFractionError()
    {
        if (QuizFractionErrorLabel is not null)
            QuizFractionErrorLabel.IsVisible = false;
    }

    private void ResetQuizFractionDraft()
    {
        _quizFractionDraft = null;
        QuizFractionDraftHost.IsVisible = false;
        QuizFractionDraftHost.Content = null;
        ClearQuizFractionError();
        UpdatePracticeActionState();
    }
}
