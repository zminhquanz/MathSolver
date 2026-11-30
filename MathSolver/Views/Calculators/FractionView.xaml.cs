using MathSolver.Controls;
using MathSolver.Models;
using MathSolver.Services;
using MathSolver.Services.Core;
using MathSolver.Views.Base;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace MathSolver.Views;

public partial class FractionView : LocalizedSolverView
{
    private readonly FractionCalculationEngine _fractionEngine = new();
    private FractionInputMode _inputMode;
    private string _rationalAnswer = string.Empty;
    public bool UseTextbookMath => _inputMode != FractionInputMode.Fraction;
    private bool _isCompact = DeviceInfo.Platform == DevicePlatform.Android;
    private bool _isUpdatingNumberText;

    // Ghi nhớ nội dung đang được khôi phục sau khi nhập sai.
    private readonly Dictionary<Entry, string>
        _pendingRestoredEntryTexts =
            [];

    private const int MaxIntegerInputDigits =
        39;

    private const string Int128InputRangeText =
        "−170,141,183,460,469,231,731,687,303,715,884,105,728 đến 170,141,183,460,469,231,731,687,303,715,884,105,727";

    private static readonly BigInteger MinInt128InputValue =
        (BigInteger)Int128.MinValue;

    private static readonly BigInteger MaxInt128InputValue =
        (BigInteger)Int128.MaxValue;

    private const string IntegerTypingErrorMessage =
        "Tử số và mẫu số chỉ được nhập số nguyên trong phạm vi từ " +
        Int128InputRangeText +
        "; dấu phân cách hàng nghìn được thêm tự động.";

    // Giá trị chính xác của Entry được lưu ở dạng khoa học dùng chữ e.
    // Ví dụ: 1.234567890123456789e18.
    private readonly Dictionary<Entry, string>
        _entryScientificCodeValues =
            [];

    private const int ScientificDisplayDigitThreshold =
        18;

    private const int ScientificDisplaySignificantDigits =
        12;

    private static readonly Regex LargeIntegerRegex =
        new(
            @"(?<!\d)(?<value>[-−]?\d{19,})(?!\d)",
            RegexOptions.Compiled);

    public ObservableCollection<FractionSolutionStep> SolutionSteps { get; } = [];

    private FractionOperation _fractionOperation = FractionOperation.Add;
    private FractionOperation _mixedOperation = FractionOperation.Add;
    private FractionOperation SelectedOperation =>
        _inputMode == FractionInputMode.MixedNumber ? _mixedOperation : _fractionOperation;

    private Entry[] FractionEntries => [FirstNumeratorEntry, FirstDenominatorEntry,
        SecondNumeratorEntry, SecondDenominatorEntry];
    private Entry[] MixedEntries => [FirstWholeEntry, FirstMixedNumeratorEntry, FirstMixedDenominatorEntry,
        SecondWholeEntry, SecondMixedNumeratorEntry, SecondMixedDenominatorEntry];

    public FractionView()
    {
        InitializeComponent();

        InitializeLocalization();

        foreach (Entry entry in FractionEntries.Concat(MixedEntries))
        {
            entry.Focused +=
                OnFractionEntryFocused;

            entry.Unfocused +=
                OnFractionEntryUnfocused;
        }

        UpdateInputMode();
    }

    protected override void RefreshLocalizedContent()
    {
        base.RefreshLocalizedContent();
        RefreshModeSelection();
        RefreshOperationSelection();

        if (ResultBorder.IsVisible)
        {
            CalculateFractions();
        }
    }

    private void SelectOperation(FractionOperation operation)
    {
        if (_inputMode == FractionInputMode.Expression)
            return;
        if (_inputMode == FractionInputMode.MixedNumber)
        {
            if (operation == FractionOperation.CommonDenominator)
                return;
            _mixedOperation = operation;
        }
        else
        {
            _fractionOperation = operation;
        }

        RefreshOperationSelection();
        ResetOutput();
    }

    private void RefreshOperationSelection()
    {
        (Button button, string symbol) = SelectedOperation switch
        {
            FractionOperation.Subtract => (SubtractButton, "−"),
            FractionOperation.Multiply => (MultiplyButton, "×"),
            FractionOperation.Divide => (DivideButton, "÷"),
            FractionOperation.CommonDenominator => (CommonDenominatorButton, LocalizationService.TranslateKey("Fraction.Mode.And")),
            _ => (AddButton, "+")
        };
        SelectionButtonStyler.Select(button, AddButton, SubtractButton, MultiplyButton, DivideButton, CommonDenominatorButton);
        if (_inputMode == FractionInputMode.MixedNumber)
            MixedOperatorLabel.Text = symbol;
        else
            OperatorLabel.Text = symbol;
    }

    private void OnAddClicked(
    object? sender,
    EventArgs e)
    {
        SelectOperation(
            FractionOperation.Add);
    }

    private void OnSubtractClicked(
        object? sender,
        EventArgs e)
    {
        SelectOperation(
            FractionOperation.Subtract);
    }

    private void OnMultiplyClicked(
        object? sender,
        EventArgs e)
    {
        SelectOperation(
            FractionOperation.Multiply);
    }

    private void OnDivideClicked(
        object? sender,
        EventArgs e)
    {
        SelectOperation(
            FractionOperation.Divide);
    }

    private void OnCommonDenominatorClicked(
        object? sender,
        EventArgs e)
    {
        SelectOperation(
            FractionOperation.CommonDenominator);
    }

    private void OnCalculateClicked(
        object? sender,
        EventArgs e)
    {
        CalculateFractions();
        if (ResultBorder.IsVisible)
        {
            SolverWorkspace.RevealResult(ResultBorder, followFooterLayout: true);
        }
    }

    private void CalculateFractions()
    {
        ResetOutput();

        if (_inputMode == FractionInputMode.Expression)
        {
            CalculateFractionExpression();
            return;
        }
        if (_inputMode == FractionInputMode.MixedNumber)
        {
            CalculateMixedNumbers();
            return;
        }

        if (!TryReadInteger(
                GetEntryInputText(
                    FirstNumeratorEntry),
                "Tử số của phân số thứ nhất",
                out Int128 numerator1Input) ||
            !TryReadInteger(
                GetEntryInputText(
                    FirstDenominatorEntry),
                "Mẫu số của phân số thứ nhất",
                out Int128 denominator1Input) ||
            !TryReadInteger(
                GetEntryInputText(
                    SecondNumeratorEntry),
                "Tử số của phân số thứ hai",
                out Int128 numerator2Input) ||
            !TryReadInteger(
                GetEntryInputText(
                    SecondDenominatorEntry),
                "Mẫu số của phân số thứ hai",
                out Int128 denominator2Input))
        {
            return;
        }

        ApplyEntryDisplayValue(
            FirstNumeratorEntry,
            numerator1Input);

        ApplyEntryDisplayValue(
            FirstDenominatorEntry,
            denominator1Input);

        ApplyEntryDisplayValue(
            SecondNumeratorEntry,
            numerator2Input);

        ApplyEntryDisplayValue(
            SecondDenominatorEntry,
            denominator2Input);

        // Đầu vào được giới hạn bằng Int128; chuyển sang BigInteger
        // trước khi nhân chéo để kết quả không bị overflow.
        BigInteger numerator1 =
            (BigInteger)numerator1Input;

        BigInteger denominator1 =
            (BigInteger)denominator1Input;

        BigInteger numerator2 =
            (BigInteger)numerator2Input;

        BigInteger denominator2 =
            (BigInteger)denominator2Input;

        FractionCalculationResult result =
            _fractionEngine.Calculate(
                numerator1,
                denominator1,
                numerator2,
                denominator2,
                SelectedOperation);

        if (!result.IsSuccess)
        {
            ShowError(
                result.ErrorMessage);

            return;
        }

        FullExpressionMathView.Expression =
            LocalizationService.Translate(
                FormatLargeIntegersForDisplay(
                    result.FullExpression));

        AnswerMathView.Expression =
            LocalizationService.Translate(
                FormatLargeIntegersForDisplay(
                    result.ResultExpression));

        foreach (FractionSolutionStep step
                 in result.Steps)
        {
            SolutionSteps.Add(
                CreateDisplayStep(
                    step));
        }

        ResultBorder.IsVisible =
            true;
    }

    public void RefreshNumberDisplay()
    {
        if (ResultBorder.IsVisible)
        {
            CalculateFractions();
        }
    }

    private async void OnFractionCopyResultClicked(
        object? sender,
        EventArgs e)
    {
        await ResultClipboardService.CopyAsync(
            FractionCopyResultButton,
            UseTextbookMath ? _rationalAnswer : AnswerMathView.Expression);
    }

    private void OnClearClicked(
        object? sender,
        EventArgs e)
    {
        if (_inputMode == FractionInputMode.Expression)
        {
            FractionExpressionEditor.Clear();
            ResetOutput();
            FractionExpressionEditor.FocusInput();
            return;
        }
        Entry[] entries = _inputMode == FractionInputMode.MixedNumber ? MixedEntries : FractionEntries;
        foreach (Entry entry in entries)
        {
            _entryScientificCodeValues.Remove(entry);
            _pendingRestoredEntryTexts.Remove(entry);
            entry.Text = string.Empty;
        }

        ResetOutput();
        entries[0].Focus();
    }

    private bool TryReadInteger(
        string? text,
        string fieldName,
        out Int128 value)
    {
        string normalized =
            NormalizeIntegerInput(
                text);

        if (normalized.Length == 0)
        {
            value =
                Int128.Zero;

            ShowError(
                $"Vui lòng nhập {fieldName}.");

            return false;
        }

        if (!TryParseInt128Input(
                normalized,
                out value))
        {
            ShowError(
                $"{fieldName} phải là số nguyên hợp lệ trong phạm vi " +
                $"từ {Int128InputRangeText}.");

            return false;
        }

        return true;
    }

    private void ResetOutput()
    {
        _rationalAnswer = string.Empty;
        ErrorBorder.IsVisible = false;
        ErrorLabel.Text = string.Empty;

        ResultBorder.IsVisible = false;

        FullExpressionMathView.Expression =
            string.Empty;

        AnswerMathView.Expression =
            string.Empty;

        SolutionSteps.Clear();
    }

    private void ShowError(
    string message)
    {
        ErrorLabel.Text = message;
        ErrorBorder.IsVisible = true;

        ResultBorder.IsVisible = false;

        FullExpressionMathView.Expression =
            string.Empty;

        AnswerMathView.Expression =
            string.Empty;

        SolutionSteps.Clear();
    }

    private string? GetEntryInputText(
    Entry entry)
    {
        return _entryScientificCodeValues.TryGetValue(
                entry,
                out string? scientificCode)
            ? scientificCode
            : entry.Text;
    }

    private void OnNumberEntryTextChanged(
    object? sender,
    TextChangedEventArgs e)
    {
        if (sender is not Entry entry)
        {
            return;
        }

        string newText =
            e.NewTextValue ?? string.Empty;

        // SetEntryText khôi phục OldTextValue sẽ phát sinh thêm TextChanged.
        // Bỏ qua sự kiện đó để nó không xóa thông báo lỗi vừa hiển thị.
        if (_pendingRestoredEntryTexts.TryGetValue(
                entry,
                out string? restoredText))
        {
            _pendingRestoredEntryTexts.Remove(entry);

            if (string.Equals(
                    newText,
                    restoredText,
                    StringComparison.Ordinal))
            {
                return;
            }
        }

        if (_isUpdatingNumberText)
        {
            return;
        }

        if (IsValidInputWhileTyping(newText))
        {
            _entryScientificCodeValues.Remove(
                entry);

            string formattedText =
                IntegerInputFormatter.FormatWhileTyping(
                    newText);

            if (!string.Equals(
                    formattedText,
                    newText,
                    StringComparison.Ordinal))
            {
                int logicalPosition =
                    IntegerInputFormatter.CountLogicalCharacters(
                        newText,
                        entry.CursorPosition);

                SetEntryText(
                    entry,
                    formattedText,
                    IntegerInputFormatter.FindCursorPosition(
                        formattedText,
                        logicalPosition));
            }

            // Chỉ xóa lỗi khi người dùng thực sự nhập lại nội dung hợp lệ,
            // không phải khi chương trình đang khôi phục nội dung cũ.
            if (ErrorBorder.IsVisible &&
                string.Equals(
                    ErrorLabel.Text,
                    IntegerTypingErrorMessage,
                    StringComparison.Ordinal))
            {
                ErrorBorder.IsVisible = false;
                ErrorLabel.Text = string.Empty;
            }

            return;
        }

        string oldText =
            e.OldTextValue ?? string.Empty;

        // Hiển thị thông báo trước.
        ShowError(IntegerTypingErrorMessage);

        // Đánh dấu nội dung sắp được khôi phục để bỏ qua
        // TextChanged phát sinh từ việc gán Entry.Text.
        _pendingRestoredEntryTexts[entry] =
            oldText;

        SetEntryText(
            entry,
            oldText);
    }

    private static bool IsValidInputWhileTyping(
        string text)
    {
        if (text.Length == 0 ||
            text is "-" or "−")
        {
            return true;
        }

        string normalizedText =
            text.Replace(
                ",",
                string.Empty,
                StringComparison.Ordinal)
            .Replace(
                '−',
                '-');

        int firstDigitIndex =
            normalizedText[0] == '-'
                ? 1
                : 0;

        if (firstDigitIndex ==
            normalizedText.Length)
        {
            return true;
        }

        int digitCount =
            0;

        for (int index = firstDigitIndex;
             index < normalizedText.Length;
             index++)
        {
            char character =
                normalizedText[index];

            if (character < '0' ||
                character > '9')
            {
                return false;
            }

            digitCount++;

            if (digitCount >
                MaxIntegerInputDigits)
            {
                return false;
            }
        }

        if (!BigInteger.TryParse(
                normalizedText,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out BigInteger integerValue))
        {
            return false;
        }

        return integerValue >=
                   MinInt128InputValue &&
               integerValue <=
                   MaxInt128InputValue;
    }

    private void OnFractionEntryFocused(
        object? sender,
        FocusEventArgs e)
    {
        if (sender is not Entry entry)
        {
            return;
        }

        string sourceText =
            _entryScientificCodeValues.TryGetValue(
                entry,
                out string? scientificCode)
                ? scientificCode
                : entry.Text ??
                  string.Empty;

        string normalized =
            NormalizeIntegerInput(
                sourceText);

        if (!TryParseInt128Input(
                normalized,
                out Int128 value))
        {
            return;
        }

        _entryScientificCodeValues.Remove(
            entry);

        SetEntryText(
            entry,
            FormatIntegerForEditing(
                (BigInteger)value));
    }

    private void OnFractionEntryUnfocused(
        object? sender,
        FocusEventArgs e)
    {
        if (sender is not Entry entry)
        {
            return;
        }

        string normalized =
            NormalizeIntegerInput(
                entry.Text);

        if (!TryParseInt128Input(
                normalized,
                out Int128 value))
        {
            return;
        }

        ApplyEntryDisplayValue(
            entry,
            value);
    }

    private void ApplyEntryDisplayValue(
        Entry entry,
        Int128 value)
    {
        BigInteger bigValue =
            (BigInteger)value;

        if (CountIntegerDigits(
                bigValue) <=
            ScientificDisplayDigitThreshold)
        {
            _entryScientificCodeValues.Remove(
                entry);

            SetEntryText(
                entry,
                FormatIntegerForEditing(
                    bigValue));

            return;
        }

        _entryScientificCodeValues[entry] =
            FormatScientificForCode(
                bigValue);

        SetEntryText(
            entry,
            FormatBigIntegerForDisplay(
                bigValue));
    }

    private void SetEntryText(
        Entry entry,
        string text,
        int? cursorPosition = null)
    {
        _isUpdatingNumberText = true;

        try
        {
            entry.Text = text;
            entry.CursorPosition =
                Math.Clamp(
                    cursorPosition ??
                    text.Length,
                    0,
                    text.Length);
            entry.SelectionLength = 0;
        }
        finally
        {
            _isUpdatingNumberText = false;
        }
    }

    private static string NormalizeIntegerInput(
        string? text)
    {
        return
            (text ?? string.Empty)
            .Trim()
            .Replace(
                ",",
                string.Empty)
            .Replace(
                '−',
                '-')
            .Replace(
                "E",
                "e",
                StringComparison.Ordinal);
    }

    private static bool TryParseInt128Input(
        string text,
        out Int128 value)
    {
        value =
            Int128.Zero;

        // Nội dung người dùng nhập trực tiếp được parse bằng Int128.
        if (!text.Contains(
                'e'))
        {
            if (!Int128.TryParse(
                    text,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out value))
            {
                return false;
            }

            return CountInt128Digits(
                       value) <=
                   MaxIntegerInputDigits;
        }

        // BigInteger chỉ được dùng tạm để khôi phục chuỗi khoa học
        // do ứng dụng tự lưu khi Entry hiển thị rút gọn trên 18 chữ số.
        if (!TryParseBigIntegerInput(
                text,
                out BigInteger bigValue) ||
            bigValue <
                (BigInteger)Int128.MinValue ||
            bigValue >
                (BigInteger)Int128.MaxValue)
        {
            return false;
        }

        value =
            (Int128)bigValue;

        return CountInt128Digits(
                   value) <=
               MaxIntegerInputDigits;
    }

    private static int CountInt128Digits(
        Int128 value)
    {
        return BigInteger.Abs(
                (BigInteger)value)
            .ToString(
                CultureInfo.InvariantCulture)
            .Length;
    }

    private static bool TryParseBigIntegerInput(
        string text,
        out BigInteger value)
    {
        value =
            BigInteger.Zero;

        int exponentIndex =
            text.IndexOf('e');

        if (exponentIndex < 0)
        {
            return BigInteger.TryParse(
                text,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value);
        }

        if (exponentIndex == 0 ||
            exponentIndex !=
            text.LastIndexOf('e') ||
            exponentIndex ==
            text.Length - 1)
        {
            return false;
        }

        string mantissaText =
            text[..exponentIndex];

        string exponentText =
            text[(exponentIndex + 1)..];

        if (!int.TryParse(
                exponentText,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out int exponent))
        {
            return false;
        }

        bool isNegative =
            mantissaText.StartsWith(
                "-",
                StringComparison.Ordinal);

        if (isNegative)
        {
            mantissaText =
                mantissaText[1..];
        }

        int decimalPointIndex =
            mantissaText.IndexOf('.');

        if (decimalPointIndex !=
            mantissaText.LastIndexOf('.'))
        {
            return false;
        }

        int decimalPlaces =
            decimalPointIndex >= 0
                ? mantissaText.Length -
                  decimalPointIndex -
                  1
                : 0;

        string coefficientText =
            mantissaText.Replace(
                ".",
                string.Empty);

        if (coefficientText.Length == 0 ||
            !coefficientText.All(
                char.IsDigit) ||
            !BigInteger.TryParse(
                coefficientText,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out BigInteger coefficient))
        {
            return false;
        }

        int power =
            exponent -
            decimalPlaces;

        if (power >= 0)
        {
            value =
                coefficient *
                BigInteger.Pow(
                    10,
                    power);
        }
        else
        {
            BigInteger divisor =
                BigInteger.Pow(
                    10,
                    -power);

            value =
                BigInteger.DivRem(
                    coefficient,
                    divisor,
                    out BigInteger remainder);

            if (!remainder.IsZero)
            {
                value =
                    BigInteger.Zero;

                return false;
            }
        }

        if (isNegative)
        {
            value =
                BigInteger.Negate(
                    value);
        }

        return true;
    }

    private static FractionSolutionStep CreateDisplayStep(
        FractionSolutionStep source)
    {
        var displayStep =
            new FractionSolutionStep
            {
                Title =
                    LocalizationService.Translate(
                        source.Title),

                Description =
                    LocalizationService.Translate(
                        FormatLargeIntegersForDisplay(
                            source.Description)),

                IsImportant =
                    source.IsImportant
            };

        foreach (string mathLine
                 in source.MathLines)
        {
            displayStep.MathLines.Add(
                LocalizationService.Translate(
                    FormatLargeIntegersForDisplay(
                        mathLine)));
        }

        return displayStep;
    }

    private static string FormatLargeIntegersForDisplay(
        string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return LargeIntegerRegex.Replace(
            text,
            match =>
            {
                string normalized =
                    match.Groups["value"]
                    .Value
                    .Replace(
                        '−',
                        '-');

                return BigInteger.TryParse(
                        normalized,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out BigInteger value)
                    ? FormatBigIntegerForDisplay(
                        value)
                    : match.Value;
            });
    }

    private static string FormatIntegerForEditing(
        BigInteger value)
    {
        return value.ToString(
            "#,##0",
            CultureInfo.InvariantCulture);
    }

    private static string FormatBigIntegerForDisplay(
        BigInteger value)
    {
        if (ResultNumberDisplayMode.ShowFullNumbers ||
            CountIntegerDigits(value) <=
            ScientificDisplayDigitThreshold)
        {
            return FormatIntegerForEditing(
                value);
        }

        bool isNegative =
            value.Sign < 0;

        string digits =
            BigInteger.Abs(value)
            .ToString(
                CultureInfo.InvariantCulture);

        int exponent =
            digits.Length -
            1;

        int keptDigitCount =
            Math.Min(
                ScientificDisplaySignificantDigits,
                digits.Length);

        string keptDigits =
            digits[..keptDigitCount];

        bool wasShortened =
            digits.Length >
            keptDigitCount &&
            digits[keptDigitCount..]
            .Any(
                character =>
                    character != '0');

        string mantissa =
            BuildMantissaText(
                keptDigits);

        string sign =
            isNegative
                ? "−"
                : string.Empty;

        string approximation =
            wasShortened
                ? "≈"
                : string.Empty;

        if (mantissa == "1")
        {
            return
                $"{approximation}{sign}10" +
                ToSuperscript(
                    exponent);
        }

        return
            $"{approximation}{sign}{mantissa}×10" +
            ToSuperscript(
                exponent);
    }

    private static string FormatScientificForCode(
        BigInteger value)
    {
        if (value.IsZero)
        {
            return "0e0";
        }

        string sign =
            value.Sign < 0
                ? "-"
                : string.Empty;

        string digits =
            BigInteger.Abs(value)
            .ToString(
                CultureInfo.InvariantCulture);

        int exponent =
            digits.Length -
            1;

        string mantissa =
            digits.Length == 1
                ? digits
                : $"{digits[0]}.{digits[1..]}"
                    .TrimEnd('0')
                    .TrimEnd('.');

        return
            $"{sign}{mantissa}e{exponent}";
    }

    private static int CountIntegerDigits(
        BigInteger value)
    {
        return BigInteger.Abs(value)
            .ToString(
                CultureInfo.InvariantCulture)
            .Length;
    }

    private static string BuildMantissaText(
        string digits)
    {
        if (digits.Length == 1)
        {
            return digits;
        }

        return
            $"{digits[0]}.{digits[1..]}"
            .TrimEnd('0')
            .TrimEnd('.');
    }

    private static string ToSuperscript(
        int exponent)
    {
        string exponentText =
            exponent.ToString(
                CultureInfo.InvariantCulture);

        var builder =
            new StringBuilder(
                exponentText.Length);

        foreach (char character
                 in exponentText)
        {
            builder.Append(
                character switch
                {
                    '-' => '⁻',
                    '0' => '⁰',
                    '1' => '¹',
                    '2' => '²',
                    '3' => '³',
                    '4' => '⁴',
                    '5' => '⁵',
                    '6' => '⁶',
                    '7' => '⁷',
                    '8' => '⁸',
                    '9' => '⁹',
                    _ => character
                });
        }

        return builder.ToString();
    }

    protected override void OnSizeAllocated(
        double width,
        double height)
    {
        base.OnSizeAllocated(
            width,
            height);

        UpdateInputLayout(OperationButtonsGrid.Width > 0 ? OperationButtonsGrid.Width : width);
    }

    private void OnFractionInputsSizeChanged(object? sender, EventArgs e) =>
        UpdateInputLayout(OperationButtonsGrid.Width);

    private void UpdateInputLayout(double width)
    {
        if (width <= 0)
            return;

        bool shouldBeCompact = ResponsiveLayoutPolicy.UseStackedLayout(width, 700d);
        if (_isCompact == shouldBeCompact)
            return;

        _isCompact = shouldBeCompact;
        ConfigureOperationLayout();
        ConfigureOperandLayout(FractionInputGrid, OperatorLabel, SecondFractionCard);
        ConfigureOperandLayout(MixedInputGrid, MixedOperatorLabel, SecondMixedCard);
    }

    private void ConfigureOperationLayout()
    {
        bool showCommon = _inputMode == FractionInputMode.Fraction;
        bool stackCommon = showCommon && _isCompact;
        OperationButtonsGrid.ColumnDefinitions = new ColumnDefinitionCollection
        {
            new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)
        };
        if (showCommon && !stackCommon)
            OperationButtonsGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1.35, GridUnitType.Star)));

        OperationButtonsGrid.RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto) };
        if (stackCommon)
            OperationButtonsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        Grid.SetRow(CommonDenominatorButton, stackCommon ? 1 : 0);
        Grid.SetColumn(CommonDenominatorButton, showCommon && !stackCommon ? 4 : 0);
        Grid.SetColumnSpan(CommonDenominatorButton, stackCommon ? 4 : 1);
        OperationButtonsGrid.ColumnSpacing = _isCompact ? 6 : 8;
    }

    private void ConfigureOperandLayout(Grid grid, Label operation, View secondOperand)
    {
        grid.RowDefinitions = _isCompact
            ? new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) }
            : new RowDefinitionCollection { new(GridLength.Auto) };
        grid.ColumnDefinitions = _isCompact
            ? new ColumnDefinitionCollection { new(GridLength.Star) }
            : new ColumnDefinitionCollection { new(GridLength.Star), new(new GridLength(64)), new(GridLength.Star) };

        Grid.SetRow(operation, _isCompact ? 1 : 0);
        Grid.SetColumn(operation, _isCompact ? 0 : 1);
        Grid.SetRow(secondOperand, _isCompact ? 2 : 0);
        Grid.SetColumn(secondOperand, _isCompact ? 0 : 2);
        operation.HeightRequest = _isCompact ? 36 : -1;
        grid.RowSpacing = _isCompact ? 10 : 0;
        grid.ColumnSpacing = _isCompact ? 0 : 12;
    }
}
