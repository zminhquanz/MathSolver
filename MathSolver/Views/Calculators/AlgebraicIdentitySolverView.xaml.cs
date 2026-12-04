using System.Globalization;
using MathSolver.Controls;
using MathSolver.Services;
using MathSolver.Services.Localization;
using MathSolver.Views.Base;

namespace MathSolver.Views;

public partial class AlgebraicIdentitySolverView : LocalizedSolverView
{
    private string? _errorKey;
    private bool _isExpansionMode;
    private (Entry Field, string Text)? _pendingInputRestore;
    private int _inputEditVersion;
    private readonly CompactMathEntry[] _compactInputs;

    public AlgebraicIdentitySolverView()
    {
        InitializeComponent();
        _compactInputs = [WrapInput(ValueAEntry, coefficient: true), WrapInput(ValueBEntry, coefficient: true), WrapInput(ExpressionEntry)];
        LocalizationService.ExcludeSubtreeFromLegacyTracking(this);
        InitializeLocalization();
        RefreshModeSelection();
    }

    private static CultureInfo ActiveCulture => CultureInfo.GetCultureInfo(LocalizationManager.Instance.CurrentCulture);

    private Entry ActiveInput => _isExpansionMode ? ExpressionEntry :
        ValueAEntry.IsFocused ? ValueAEntry : ValueBEntry;

    protected override void RefreshLocalizedContent()
    {
        base.RefreshLocalizedContent();
        RefreshModeSelection();

        RefreshNumberDisplay();
        if (!ResultsSection.IsVisible)
            UpdateError();
    }

    internal void RefreshNumberDisplay()
    {
        foreach (var input in _compactInputs)
            input.Refresh();
        if (ResultsSection.IsVisible)
            CalculateResults();
    }

    private static CompactMathEntry WrapInput(Entry entry, bool coefficient = false)
    {
        var border = (Border)entry.Parent;
        border.Content = null;
        var display = new CompactMathEntry(entry, value =>
        {
            string source = coefficient ? value.Replace(",", "", StringComparison.Ordinal) : value;
            string compact = MathNumberDisplay.FormatInput(source,
                coefficient ? "." : ActiveCulture.NumberFormat.NumberDecimalSeparator, ResultNumberDisplayMode.ShowFullNumbers);
            return compact == source ? value : compact;
        }, horizontalPadding: 8);
        border.Content = display;
        return display;
    }

    private void RefreshModeSelection() => SelectionButtonStyler.Select(
        _isExpansionMode ? ExpansionModeButton : CoefficientModeButton, CoefficientModeButton, ExpansionModeButton);

    private async void OnModeClicked(object? sender, EventArgs e)
    {
        bool isExpansionMode = sender == ExpansionModeButton;
        if (_isExpansionMode == isExpansionMode)
            return;

        var finishEditing = FinishEditingAsync(ActiveInput);
        _isExpansionMode = isExpansionMode;
        ResetOutput();
        CoefficientInputPanel.IsVisible = !isExpansionMode;
        ExpansionInputPanel.IsVisible = isExpansionMode;
        RefreshModeSelection();
        await finishEditing;
    }

    private void OnFirstCompleted(object? sender, EventArgs e) => ValueBEntry.Focus();

    private void OnInputChanged(object? sender, TextChangedEventArgs e)
    {
        if (ResultsSection is null || sender is not Entry entry)
            return;

        string text = e.NewTextValue ?? string.Empty;
        if (_pendingInputRestore is { } restore && restore.Field == entry)
        {
            _pendingInputRestore = null;
            if (restore.Text == text)
                return;
        }
        int version = ++_inputEditVersion;
        string previous = e.OldTextValue ?? string.Empty;
        bool isExpression = entry == ExpressionEntry;
        string formatted = text;
        int caret = 0;
        bool canEdit = isExpression
            ? AlgebraicIdentityExpressionParser.CanEdit(text)
            : AlgebraicIdentityNumber.TryFormatCoefficientEdit(previous, text, out formatted, out caret);
        if (!canEdit)
        {
            string error = isExpression
                ? "AlgebraicIdentitySolver.Expansion.Error.NumberOutOfRange"
                : entry == ValueAEntry ? "AlgebraicIdentitySolver.Error.InvalidA" : "AlgebraicIdentitySolver.Error.InvalidB";
            RestoreRejectedInput(entry, previous, text, error, version);
            return;
        }

        if (formatted != text)
            RewriteInput(entry, formatted, caret, version);

        if (ResultsSection.IsVisible || _errorKey is not null)
            ResetOutput();
    }

    private void RestoreRejectedInput(Entry entry, string previous, string rejected, string error, int version)
    {
        int caret = previous.AsSpan().CommonPrefixLength(rejected);
        RewriteInput(entry, previous, caret, version);
        bool announceError = _errorKey != error;
        ResetOutput();
        _errorKey = error;
        UpdateError();
        if (announceError && CanScroll)
            SemanticScreenReader.Default.Announce(ErrorLabel.Text);
    }

    private void RewriteInput(Entry entry, string text, int caret, int version)
    {
        _pendingInputRestore = (entry, text);
        entry.Text = text;
        entry.SelectionLength = 0;
        entry.CursorPosition = caret;

        // Native text mapping can reset the caret after TextChanged. Only restore
        // it if this field and edit are still current when mapping settles.
        Dispatcher.Dispatch(() =>
        {
            if (version != _inputEditVersion || !entry.IsFocused || !entry.IsLoaded || entry.Text != text)
                return;
            entry.SelectionLength = 0;
            entry.CursorPosition = caret;
        });
    }

    private void OnInputHandlerChanged(object? sender, EventArgs e)
    {
#if ANDROID
        if (sender is Entry { Handler.PlatformView: Android.Widget.EditText native })
        {
            // Request a signed decimal keypad while keeping both separators and unmodified paste.
            native.KeyListener = Android.Text.Method.TextKeyListener.Instance;
            native.SetRawInputType(Android.Text.InputTypes.ClassNumber |
                Android.Text.InputTypes.NumberFlagSigned | Android.Text.InputTypes.NumberFlagDecimal);
        }
#elif IOS || MACCATALYST
        if (sender is Entry { Handler.PlatformView: UIKit.UITextField native })
            native.KeyboardType = UIKit.UIKeyboardType.NumbersAndPunctuation;
#endif
    }

    private async void OnCalculateClicked(object? sender, EventArgs e)
    {
        var (invalidEntry, resultTitle) = CalculateResults();
        if (invalidEntry is not null)
        {
            invalidEntry.Focus();
            SemanticScreenReader.Default.Announce(ErrorLabel.Text);
#if ANDROID
            if (sender is Entry)
            {
                string? errorKey = _errorKey;
                // Let the native Done action finish before restoring the keyboard for the invalid field.
                await Task.Yield();
                if (_errorKey == errorKey && invalidEntry.IsFocused && invalidEntry.Handler is not null)
                    await invalidEntry.ShowSoftInputAsync(CancellationToken.None);
            }
#endif
            return;
        }

        if (CanScroll && resultTitle is not null)
            SemanticScreenReader.Default.Announce(resultTitle);

        await FinishEditingAsync(ActiveInput);

        if (ResultsSection.IsVisible && CanScroll)
            SolverWorkspace.RevealResult(ResultsSection, followFooterLayout: true);
    }

    private async void OnClearClicked(object? sender, EventArgs e)
    {
        ResetOutput();
        if (_isExpansionMode)
        {
            ExpressionEntry.Text = string.Empty;
        }
        else
        {
            ValueAEntry.Text = string.Empty;
            ValueBEntry.Text = string.Empty;
        }
        await FinishEditingAsync(ActiveInput);
        if (CanScroll && !ResultsSection.IsVisible)
            await WorkspaceScroll.ScrollToAsync(0, 0, animated: false);
    }

    private static async Task FinishEditingAsync(Entry entry)
    {
        if (entry.Handler is not null && entry.IsSoftInputShowing())
        {
            var hideKeyboard = entry.HideSoftInputAsync(CancellationToken.None);
            entry.Unfocus();
            await hideKeyboard;
        }
        else
        {
            entry.Unfocus();
        }
    }

    private (Entry? InvalidEntry, string? ResultTitle) CalculateResults()
    {
        ResetOutput();
        if (_isExpansionMode)
        {
            if (AlgebraicIdentityExpansionSolver.TryExpand(ExpressionEntry.Text, ActiveCulture, out var solution, out var error))
            {
                string title = LocalizationService.TranslateKey(solution.TitleKey);
                PublishResult(title, CreateExpansionResult(solution));
                return (null, title);
            }

            _errorKey = $"AlgebraicIdentitySolver.Expansion.Error.{error}";
            UpdateError();
            return (ExpressionEntry, null);
        }

        if (AlgebraicIdentitySolver.TrySolve(ValueAEntry.Text, ValueBEntry.Text, ActiveCulture, out var solutions, out var numericError))
        {
            string title = LocalizationService.TranslateKey("AlgebraicIdentitySolver.Results");
            PublishResult(title, CreateCoefficientResults(solutions));
            return (null, title);
        }

        _errorKey = $"AlgebraicIdentitySolver.Error.{numericError}";
        UpdateError();
        Entry invalidEntry = numericError is AlgebraicIdentityInputError.MissingA or AlgebraicIdentityInputError.InvalidA
            ? ValueAEntry : ValueBEntry;
        return (invalidEntry, null);
    }

    private void ResetOutput()
    {
        _errorKey = null;
        UpdateError();
        ResultsSection.IsVisible = false;
        ResultBody.Content = null;
    }

    private void UpdateError()
    {
        ErrorLabel.Text = _errorKey is { } key
            ? LocalizationService.TranslateKey(key)
            : string.Empty;
        ErrorLabel.IsVisible = _errorKey is not null;
    }

    private void PublishResult(string title, View content)
    {
        ResultsHeading.Text = title;
        ResultBody.Content = content;
        ResultsSection.IsVisible = true;
    }

    private bool CanScroll => IsLoaded && WorkspaceScroll.Handler is not null;
}
