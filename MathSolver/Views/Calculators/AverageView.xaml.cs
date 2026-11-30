using MathSolver.Controls;
using MathSolver.Numerics;
using MathSolver.Services;
using MathSolver.Services.Core;
using MathSolver.Views.Base;
#if ANDROID
using MathSolver.Platforms.Android;
#endif
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace MathSolver.Views;

public partial class AverageView : LocalizedSolverView
{
    private readonly ArithmeticMeanEngine _averageEngine = new();
    private const int ResultSignificantDigits =
        OctoDouble.SignificantDigits;

    private const int AverageResultMaxDecimalPlaces =
        10;

    private static readonly BigInteger MinInt128Value =
        (BigInteger)Int128.MinValue;

    private static readonly BigInteger MaxInt128Value =
        (BigInteger)Int128.MaxValue;

    private AverageNumberType _numberType =
        AverageNumberType.Integer;

    private AverageSolutionState? _solutionState;
    private bool _isUpdatingValuesText;
    private bool _isShowingCompactValues;
    private string _editableValuesText = string.Empty;
#if ANDROID
    private readonly AndroidMathKeypad _averageKeypad;
#endif

    public AverageView()
    {
        InitializeComponent();

        // Toàn bộ chuỗi tĩnh dùng stable localization key. Không để bộ dịch
        // legacy ghi đè các binding hoặc phần lời giải được dựng bằng code.
        InitializeLocalization();

        ValuesEditor.Focused +=
            OnValuesEditorFocused;

        ValuesEditor.Unfocused +=
            OnValuesEditorUnfocused;

#if ANDROID
        _averageKeypad = new AndroidMathKeypad(ValuesEditor, AverageInputScrollView,
            FormatValuesWhileTyping, numberList: true);
        AverageKeypadHost.Content = _averageKeypad;
#endif
        SelectNumberType(
            AverageNumberType.Integer,
            clearInput: false);
    }

    protected override void RefreshLocalizedContent()
    {
        base.RefreshLocalizedContent();
        RefreshLocalizedSolution();
    }

    private void OnIntegerTypeClicked(
        object? sender,
        EventArgs e)
    {
        SelectNumberType(
            AverageNumberType.Integer,
            clearInput: true);
    }

    private void OnDecimalTypeClicked(
        object? sender,
        EventArgs e)
    {
        SelectNumberType(
            AverageNumberType.Decimal,
            clearInput: true);
    }

    private void SelectNumberType(
        AverageNumberType numberType,
        bool clearInput)
    {
        _numberType =
            numberType;
#if ANDROID
        _averageKeypad.SetDecimalsEnabled(numberType == AverageNumberType.Decimal);
#endif

        Button selectedButton =
            numberType == AverageNumberType.Integer
                ? IntegerTypeButton
                : DecimalTypeButton;

        SelectionButtonStyler.Select(
            selectedButton,
            IntegerTypeButton,
            DecimalTypeButton);

        if (clearInput)
        {
            ClearAll();
        }
    }

    private void OnValuesTextChanged(
        object? sender,
        TextChangedEventArgs e)
    {
        if (_isUpdatingValuesText)
        {
            return;
        }

        HideError();
        HideResult();

        string newText =
            e.NewTextValue ??
            string.Empty;

        string formattedText =
            FormatValuesWhileTyping(
                newText);

        _editableValuesText =
            formattedText;

        _isShowingCompactValues =
            false;

        if (formattedText == newText)
        {
            return;
        }

        int oldCursorPosition =
            Math.Clamp(
                ValuesEditor.CursorPosition,
                0,
                newText.Length);

        int logicalPosition =
            CountLogicalCharacters(
                newText,
                oldCursorPosition);

        SetValuesEditorText(
            formattedText,
            FindCursorPosition(
                formattedText,
                logicalPosition));
    }

    private void OnValuesEditorFocused(
        object? sender,
        FocusEventArgs e)
    {
        if (!_isShowingCompactValues)
        {
            return;
        }

        _isShowingCompactValues =
            false;

        SetValuesEditorText(
            _editableValuesText,
            _editableValuesText.Length);
    }

    private void OnValuesEditorUnfocused(
        object? sender,
        FocusEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(
                _editableValuesText))
        {
            return;
        }

        string displayText =
            FormatValuesForDisplay(
                _editableValuesText);

        if (displayText ==
            _editableValuesText)
        {
            _isShowingCompactValues =
                false;

            return;
        }

        _isShowingCompactValues =
            true;

        SetValuesEditorText(
            displayText);
    }

    private void OnCalculateClicked(
        object? sender,
        EventArgs e)
    {
        CalculateAverage();
        if (ResultBorder.IsVisible)
        {
#if ANDROID
            _averageKeypad.Close();
#endif
            SolverWorkspace.RevealResult(ResultBorder, followFooterLayout: true);
        }
    }

    public void RefreshNumberDisplay()
    {
        if (ResultBorder.IsVisible)
        {
            CalculateAverage();
        }
    }

    private void CalculateAverage()
    {
        HideError();
        HideResult();

        string input =
            _isShowingCompactValues
                ? _editableValuesText
                : ValuesEditor.Text ??
                  string.Empty;

        if (string.IsNullOrWhiteSpace(
                input))
        {
            ShowError(
                Translate(
                    "Average.Required"));

            FocusValuesEntry();
            return;
        }

        string[] tokens =
            SeparatorRegex()
                .Split(
                    input.Trim())
                .Where(
                    token =>
                        !string.IsNullOrWhiteSpace(
                            token))
                .ToArray();

        if (tokens.Length == 0)
        {
            ShowError(
                Translate(
                    "Average.Required"));

            FocusValuesEntry();
            return;
        }

        if (_numberType ==
            AverageNumberType.Integer)
        {
            CalculateIntegerAverage(
                tokens);
        }
        else
        {
            CalculateDecimalAverage(
                tokens);
        }
    }

    private void CalculateIntegerAverage(
        IReadOnlyList<string> tokens)
    {
        var values =
            new List<Int128>(
                tokens.Count);

        for (int index = 0;
             index < tokens.Count;
             index++)
        {
            IntegerParseError error =
                TryParseInteger(
                    tokens[index],
                    out Int128 value);

            if (error !=
                IntegerParseError.None)
            {
                ShowValueError(
                    index,
                    tokens[index],
                    error == IntegerParseError.OutOfRange
                        ? "Average.Int128Range"
                        : "Average.InvalidInteger",
                    Int128.MinValue.ToString(
                        CultureInfo.InvariantCulture),
                    Int128.MaxValue.ToString(
                        CultureInfo.InvariantCulture));

                return;
            }

            values.Add(
                value);
        }

        var valueTexts =
            new List<string>(
                values.Count);

        foreach (Int128 value
                 in values)
        {
            BigInteger bigValue =
                (BigInteger)value;

            valueTexts.Add(
                FormatRational(
                    bigValue,
                    BigInteger.One));
        }

        ArithmeticMeanResult result =
            _averageEngine.CalculateInteger(values);

        ShowSolution(
            valueTexts,
            result);
    }

    private void CalculateDecimalAverage(
        IReadOnlyList<string> tokens)
    {
        var values =
            new List<decimal>(
                tokens.Count);

        for (int index = 0;
             index < tokens.Count;
             index++)
        {
            DecimalParseError error =
                TryParseDecimal(
                    tokens[index],
                    out decimal value);

            if (error !=
                DecimalParseError.None)
            {
                ShowValueError(
                    index,
                    tokens[index],
                    error == DecimalParseError.OutOfRange
                        ? "Average.DecimalRange"
                        : "Average.InvalidDecimal",
                    decimal.MinValue.ToString(
                        CultureInfo.InvariantCulture),
                    decimal.MaxValue.ToString(
                        CultureInfo.InvariantCulture));

                return;
            }

            values.Add(
                value);
        }

        var valueTexts =
            new List<string>(
                values.Count);

        foreach (decimal value
                 in values)
        {
            ArithmeticMeanEngine.GetDecimalParts(
                value,
                out BigInteger unscaledValue,
                out int scale);

            valueTexts.Add(
                FormatRational(
                    unscaledValue,
                    BigInteger.Pow(
                        10,
                        scale)));
        }

        ArithmeticMeanResult result =
            _averageEngine.CalculateDecimal(values);

        ShowSolution(
            valueTexts,
            result);
    }

    private void ShowSolution(
        IReadOnlyList<string> valueTexts,
        ArithmeticMeanResult calculation)
    {
        if (!calculation.IsFinite)
        {
            ShowError(
                Translate(
                    "Average.NotFinite"));

            return;
        }

        string valuesText =
            string.Join(
                "; ",
                valueTexts);

        string expressionText =
            string.Join(
                " + ",
                valueTexts.Select(
                    ParenthesizeNegative));

        string sumText =
            FormatRational(
                calculation.SumNumerator,
                calculation.SumDenominator);

        string resultText =
            FormatAverageResult(
                calculation.SumNumerator,
                calculation.AverageDenominator);

        _solutionState =
            new AverageSolutionState(
                valuesText,
                expressionText,
                calculation.Count,
                sumText,
                resultText,
                calculation.Average);

        RefreshLocalizedSolution();

        ResultBorder.IsVisible =
            true;
    }

    private void RefreshLocalizedSolution()
    {
        if (_solutionState is not
            AverageSolutionState state)
        {
            return;
        }

        // Gán mới cả FormattedString thay vì chỉ thay Span.Text. Trên MAUI
        // Windows, việc sửa một Span đã khai báo trong XAML đôi khi không làm
        // Label invalidate nên vùng kết quả vẫn trắng dù dữ liệu đã có.
        Span expressionSpan =
            new()
            {
                Text = "X̄ = ",
                FontSize = 32,
                FontAttributes = FontAttributes.Bold
            };

        expressionSpan.SetDynamicResource(
            Span.TextColorProperty,
            "PrimaryColor");

        Span valueSpan =
            new()
            {
                Text = state.ResultText,
                FontSize = 32,
                FontAttributes = FontAttributes.Bold
            };

        valueSpan.SetDynamicResource(
            Span.TextColorProperty,
            "PrimaryColor");

        AverageResultLabel.FormattedText =
            new FormattedString
            {
                Spans =
                {
                    expressionSpan,
                    valueSpan
                }
            };

        CountValueLabel.Text =
            state.Count.ToString(
                "#,##0",
                CultureInfo.InvariantCulture);

        SumValueLabel.Text =
            state.SumText;

        NumbersStepLabel.Text =
            FormatTranslation(
                "Average.StepNumbers",
                state.ValuesText);

        CountStepLabel.Text =
            FormatTranslation(
                "Average.StepCount",
                state.Count);

        SumStepLabel.Text =
            FormatTranslation(
                "Average.StepSum",
                state.ExpressionText,
                state.SumText);

        AverageStepLabel.Text =
            FormatTranslation(
                "Average.StepAverage",
                state.SumText,
                state.Count,
                state.ResultText);
    }

    private void ShowValueError(
        int zeroBasedIndex,
        string token,
        string messageKey,
        string minimum,
        string maximum)
    {
        string detail =
            FormatTranslation(
                messageKey,
                minimum,
                maximum);

        ShowError(
            FormatTranslation(
                "Average.ValueError",
                zeroBasedIndex + 1,
                token,
                detail));

        FocusValuesEntry();
    }

    private static IntegerParseError TryParseInteger(
        string token,
        out Int128 value)
    {
        value =
            default;

        if (!IntegerTokenRegex().IsMatch(
                token))
        {
            return IntegerParseError.InvalidFormat;
        }

        string normalized =
            token.Replace(
                ",",
                string.Empty,
                StringComparison.Ordinal);

        if (!BigInteger.TryParse(
                normalized,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out BigInteger bigValue))
        {
            return IntegerParseError.InvalidFormat;
        }

        if (bigValue < MinInt128Value ||
            bigValue > MaxInt128Value)
        {
            return IntegerParseError.OutOfRange;
        }

        value =
            (Int128)bigValue;

        return IntegerParseError.None;
    }

    private static DecimalParseError TryParseDecimal(
        string token,
        out decimal value)
    {
        value =
            default;

        if (!DecimalTokenRegex().IsMatch(
                token))
        {
            return DecimalParseError.InvalidFormat;
        }

        if (!decimal.TryParse(
                token,
                NumberStyles.AllowLeadingSign |
                NumberStyles.AllowDecimalPoint |
                NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out value))
        {
            return DecimalParseError.OutOfRange;
        }

        return DecimalParseError.None;
    }

    /// <summary>
    /// Kết quả trung bình cộng dùng tối đa 10 chữ số sau dấu thập phân khi
    /// phép chia tạo số thập phân vô hạn tuần hoàn. Các kết quả hữu hạn
    /// (ví dụ 1.5, 0.125) vẫn được giữ chính xác, không thêm số 0 thừa.
    /// Đây là formatter dùng chung cho Windows và Android.
    /// </summary>
    private static string FormatAverageResult(
        BigInteger numerator,
        BigInteger denominator)
    {
        if (denominator.IsZero ||
            numerator.IsZero)
        {
            return FormatRational(
                numerator,
                denominator);
        }

        BigInteger gcd =
            BigInteger.GreatestCommonDivisor(
                BigInteger.Abs(numerator),
                BigInteger.Abs(denominator));

        BigInteger reducedDenominator =
            BigInteger.Abs(denominator) / gcd;

        // Một phân số tối giản chỉ có thừa số 2 và 5 ở mẫu thì có biểu
        // diễn thập phân hữu hạn. Những trường hợp đó giữ formatter chính
        // xác hiện tại; chỉ số tuần hoàn mới cần giới hạn 10 chữ số.
        while ((reducedDenominator & 1) == 0)
        {
            reducedDenominator >>= 1;
        }

        while (reducedDenominator % 5 == 0)
        {
            reducedDenominator /= 5;
        }

        if (reducedDenominator.IsOne)
        {
            return FormatRational(
                numerator,
                denominator);
        }

        return FormatRationalWithMaxDecimalPlaces(
            numerator,
            denominator,
            AverageResultMaxDecimalPlaces);
    }

    /// <summary>
    /// Làm tròn chính xác bằng BigInteger, không đi qua double/decimal nên
    /// không phát sinh sai số nhị phân. Chữ số 11 dùng để quyết định làm
    /// tròn; phần hiển thị sau đó được cắt số 0 tận cùng.
    /// </summary>
    private static string FormatRationalWithMaxDecimalPlaces(
        BigInteger numerator,
        BigInteger denominator,
        int maxDecimalPlaces)
    {
        if (denominator.IsZero ||
            numerator.IsZero ||
            maxDecimalPlaces <= 0)
        {
            return FormatRational(
                numerator,
                denominator);
        }

        bool negative =
            numerator.Sign !=
            denominator.Sign;

        BigInteger absoluteNumerator =
            BigInteger.Abs(numerator);

        BigInteger absoluteDenominator =
            BigInteger.Abs(denominator);

        BigInteger scale =
            BigInteger.Pow(
                10,
                maxDecimalPlaces);

        BigInteger scaledValue =
            BigInteger.DivRem(
                absoluteNumerator * scale,
                absoluteDenominator,
                out BigInteger remainder);

        // Round half-up ở chữ số thập phân tiếp theo. Vì đang làm việc với
        // trị tuyệt đối, dấu âm chỉ được gắn lại sau khi làm tròn.
        if ((remainder << 1) >=
            absoluteDenominator)
        {
            scaledValue++;
        }

        BigInteger integerPart =
            BigInteger.DivRem(
                scaledValue,
                scale,
                out BigInteger fractionalPart);

        string sign =
            negative && !scaledValue.IsZero
                ? "−"
                : string.Empty;

        string integerText =
            integerPart.ToString(
                CultureInfo.InvariantCulture);

        if (fractionalPart.IsZero)
        {
            return
                IntegerInputFormatter
                    .AddThousandsSeparatorsToPlainNumber(
                        sign + integerText);
        }

        string fractionalText =
            fractionalPart
                .ToString(
                    CultureInfo.InvariantCulture)
                .PadLeft(
                    maxDecimalPlaces,
                    '0')
                .TrimEnd('0');

        return
            IntegerInputFormatter
                .AddThousandsSeparatorsToPlainNumber(
                    $"{sign}{integerText}.{fractionalText}");
    }

    /// <summary>
    /// Định dạng trực tiếp từ phân số chính xác của dữ liệu nhập. Giá trị
    /// OctoDouble vẫn là kết quả dùng trong tính toán; formatter này tránh
    /// hiển thị nhiễu nhị phân ở cuối các số thập phân hữu hạn như 1.5.
    /// </summary>
    private static string FormatRational(
        BigInteger numerator,
        BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            return numerator.Sign < 0
                ? "-Infinity"
                : numerator.IsZero
                    ? "NaN"
                    : "Infinity";
        }

        if (numerator.IsZero)
        {
            return "0";
        }

        bool negative =
            numerator.Sign !=
            denominator.Sign;

        BigInteger absoluteNumerator =
            BigInteger.Abs(
                numerator);

        BigInteger absoluteDenominator =
            BigInteger.Abs(
                denominator);

        int exponent =
            EstimateDecimalExponent(
                absoluteNumerator,
                absoluteDenominator);

        BigInteger normalizedNumerator;
        BigInteger normalizedDenominator;

        if (exponent >= 0)
        {
            normalizedNumerator =
                absoluteNumerator;

            normalizedDenominator =
                absoluteDenominator *
                BigInteger.Pow(
                    10,
                    exponent);
        }
        else
        {
            normalizedNumerator =
                absoluteNumerator *
                BigInteger.Pow(
                    10,
                    -exponent);

            normalizedDenominator =
                absoluteDenominator;
        }

        char[] digits =
            new char[
                ResultSignificantDigits +
                1];

        BigInteger remainder =
            normalizedNumerator;

        for (int index = 0;
             index < digits.Length;
             index++)
        {
            BigInteger digit =
                BigInteger.DivRem(
                    remainder,
                    normalizedDenominator,
                    out BigInteger nextRemainder);

            digits[index] =
                (char)('0' + (int)digit);

            remainder =
                nextRemainder *
                10;
        }

        int keptLength =
            ResultSignificantDigits;

        if (digits[
                ResultSignificantDigits] >=
            '5')
        {
            int carryIndex =
                keptLength -
                1;

            while (carryIndex >= 0 &&
                   digits[carryIndex] == '9')
            {
                digits[carryIndex] =
                    '0';

                carryIndex--;
            }

            if (carryIndex >= 0)
            {
                digits[carryIndex]++;
            }
            else
            {
                digits[0] =
                    '1';

                for (int index = 1;
                     index < keptLength;
                     index++)
                {
                    digits[index] =
                        '0';
                }

                exponent++;
            }
        }

        while (keptLength > 1 &&
               digits[keptLength - 1] == '0')
        {
            keptLength--;
        }

        string digitText =
            new(
                digits,
                0,
                keptLength);

        string sign =
            negative
                ? "−"
                : string.Empty;

        if (!ResultNumberDisplayMode.ShowFullNumbers &&
            (exponent >= 18 ||
             exponent <= -10))
        {
            string mantissa =
                digitText.Length == 1
                    ? digitText
                    : digitText.Insert(
                        1,
                        ".");

            return $"{sign}{mantissa} × 10{ToSuperscript(exponent)}";
        }

        int decimalPointIndex =
            exponent +
            1;

        var builder =
            new StringBuilder();

        builder.Append(
            sign);

        if (decimalPointIndex <= 0)
        {
            builder.Append(
                "0.");

            builder.Append(
                '0',
                -decimalPointIndex);

            builder.Append(
                digitText);
        }
        else if (decimalPointIndex >=
                 digitText.Length)
        {
            builder.Append(
                digitText);

            builder.Append(
                '0',
                decimalPointIndex -
                digitText.Length);
        }
        else
        {
            builder.Append(
                digitText.AsSpan(
                    0,
                    decimalPointIndex));

            builder.Append(
                '.');

            builder.Append(
                digitText.AsSpan(
                    decimalPointIndex));
        }

        return
            IntegerInputFormatter
                .AddThousandsSeparatorsToPlainNumber(
                    builder.ToString());
    }

    private string FormatValuesWhileTyping(
        string text)
    {
        if (string.IsNullOrEmpty(
                text))
        {
            return string.Empty;
        }

        return ValueTokenRegex()
            .Replace(
                text,
                match =>
                    FormatValueTokenWhileTyping(
                        match.Value));
    }

    private string FormatValueTokenWhileTyping(
        string token)
    {
        string normalized =
            token.Replace(
                ",",
                string.Empty,
                StringComparison.Ordinal);

        if (normalized is "" or "-" or "." or "-.")
        {
            return token;
        }

        bool isNegative =
            normalized.StartsWith(
                '-');

        string unsignedText =
            isNegative
                ? normalized[1..]
                : normalized;

        if (_numberType ==
            AverageNumberType.Integer)
        {
            if (unsignedText.Length == 0 ||
                !unsignedText.All(
                    char.IsDigit))
            {
                return token;
            }

            return BuildGroupedTypingText(
                unsignedText,
                isNegative,
                hasDecimalPoint: false,
                string.Empty);
        }

        int decimalPointIndex =
            unsignedText.IndexOf(
                '.');

        if (decimalPointIndex !=
                unsignedText.LastIndexOf(
                    '.') ||
            unsignedText.Any(
                character =>
                    character != '.' &&
                    !char.IsDigit(
                        character)))
        {
            return token;
        }

        bool hasDecimalPoint =
            decimalPointIndex >= 0;

        string integerPart =
            hasDecimalPoint
                ? unsignedText[..decimalPointIndex]
                : unsignedText;

        string decimalPart =
            hasDecimalPoint
                ? unsignedText[(decimalPointIndex + 1)..]
                : string.Empty;

        return BuildGroupedTypingText(
            integerPart,
            isNegative,
            hasDecimalPoint,
            decimalPart);
    }

    private static string BuildGroupedTypingText(
        string integerPart,
        bool isNegative,
        bool hasDecimalPoint,
        string decimalPart)
    {
        integerPart =
            integerPart.TrimStart(
                '0');

        if (integerPart.Length == 0)
        {
            integerPart =
                "0";
        }

        string sign =
            isNegative
                ? "-"
                : string.Empty;

        string groupedIntegerPart =
            AddThousandsSeparators(
                integerPart);

        return hasDecimalPoint
            ? $"{sign}{groupedIntegerPart}.{decimalPart}"
            : $"{sign}{groupedIntegerPart}";
    }

    private static string FormatValuesForDisplay(
        string text)
    {
        return ValueTokenRegex()
            .Replace(
                text,
                match =>
                    FormatValueTokenForDisplay(
                        match.Value));
    }

    private static string FormatValueTokenForDisplay(
        string token)
    {
        string normalized =
            token.Replace(
                ",",
                string.Empty,
                StringComparison.Ordinal);

        string unsignedText =
            normalized.TrimStart(
                '-');

        int decimalPointIndex =
            unsignedText.IndexOf(
                '.');

        string integerPart =
            decimalPointIndex >= 0
                ? unsignedText[..decimalPointIndex]
                : unsignedText;

        int integerDigitCount =
            integerPart.TrimStart(
                    '0')
                .Length;

        if (integerDigitCount <= 18)
        {
            return token;
        }

        if (IntegerTokenRegex().IsMatch(
                token) &&
            BigInteger.TryParse(
                normalized,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out BigInteger integerValue))
        {
            return FormatRational(
                integerValue,
                BigInteger.One);
        }

        if (DecimalTokenRegex().IsMatch(
                token) &&
            decimal.TryParse(
                token,
                NumberStyles.AllowLeadingSign |
                NumberStyles.AllowDecimalPoint |
                NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out decimal decimalValue))
        {
            ArithmeticMeanEngine.GetDecimalParts(
                decimalValue,
                out BigInteger unscaledValue,
                out int scale);

            return FormatRational(
                unscaledValue,
                BigInteger.Pow(
                    10,
                    scale));
        }

        return token;
    }

    private static string AddThousandsSeparators(
        string digits)
    {
        if (digits.Length <= 3)
        {
            return digits;
        }

        int firstGroupLength =
            digits.Length % 3;

        if (firstGroupLength == 0)
        {
            firstGroupLength =
                3;
        }

        var builder =
            new StringBuilder(
                digits.Length +
                digits.Length / 3);

        builder.Append(
            digits.AsSpan(
                0,
                firstGroupLength));

        for (int index = firstGroupLength;
             index < digits.Length;
             index += 3)
        {
            builder.Append(',');
            builder.Append(
                digits.AsSpan(
                    index,
                    3));
        }

        return builder.ToString();
    }

    private void SetValuesEditorText(
        string text,
        int? cursorPosition = null)
    {
        _isUpdatingValuesText =
            true;

        ValuesEditor.Text =
            text;

        if (cursorPosition.HasValue)
        {
            ValuesEditor.CursorPosition =
                Math.Clamp(
                    cursorPosition.Value,
                    0,
                    text.Length);
        }

        _isUpdatingValuesText =
            false;
    }

    private static int CountLogicalCharacters(
        string text,
        int endIndex)
    {
        int count =
            0;

        for (int index = 0;
             index < endIndex;
             index++)
        {
            if (text[index] != ',')
            {
                count++;
            }
        }

        return count;
    }

    private static int FindCursorPosition(
        string text,
        int logicalPosition)
    {
        if (logicalPosition <= 0)
        {
            return 0;
        }

        int logicalCount =
            0;

        for (int index = 0;
             index < text.Length;
             index++)
        {
            if (text[index] != ',')
            {
                logicalCount++;
            }

            if (logicalCount >=
                logicalPosition)
            {
                return index + 1;
            }
        }

        return text.Length;
    }

    private static int EstimateDecimalExponent(
        BigInteger numerator,
        BigInteger denominator)
    {
        int exponent =
            numerator.ToString(
                    CultureInfo.InvariantCulture)
                .Length -
            denominator.ToString(
                    CultureInfo.InvariantCulture)
                .Length;

        if (exponent >= 0)
        {
            if (numerator <
                denominator *
                BigInteger.Pow(
                    10,
                    exponent))
            {
                exponent--;
            }
        }
        else if (numerator *
                 BigInteger.Pow(
                     10,
                     -exponent) <
                 denominator)
        {
            exponent--;
        }

        return exponent;
    }

    private static string ParenthesizeNegative(
        string value)
    {
        return value.StartsWith(
                '−')
            ? $"({value})"
            : value;
    }

    private static string ToSuperscript(
        int value)
    {
        const string superscriptDigits =
            "⁰¹²³⁴⁵⁶⁷⁸⁹";

        string text =
            Math.Abs(
                    value)
                .ToString(
                    CultureInfo.InvariantCulture);

        var builder =
            new StringBuilder();

        if (value < 0)
        {
            builder.Append(
                '⁻');
        }

        foreach (char character
                 in text)
        {
            builder.Append(
                superscriptDigits[
                    character -
                    '0']);
        }

        return builder.ToString();
    }

    private static string Translate(
        string key)
    {
        return LocalizationService.TranslateKey(
            key);
    }

    private static string FormatTranslation(
        string key,
        params object[] values)
    {
        return string.Format(
            CultureInfo.CurrentCulture,
            Translate(
                key),
            values);
    }

    private async void OnAverageCopyResultClicked(
        object? sender,
        EventArgs e)
    {
        await ResultClipboardService.CopyAsync(
            AverageCopyResultButton,
            _solutionState?.ResultText);
    }

    private void OnClearClicked(
        object? sender,
        EventArgs e)
    {
        ClearAll();
        FocusValuesEntry();
    }

    private void FocusValuesEntry()
    {
#if ANDROID
        _averageKeypad.FocusInput();
#else
        ValuesEditor.Focus();
#endif
    }

    private void ClearAll()
    {
        _editableValuesText =
            string.Empty;

        _isShowingCompactValues =
            false;

        SetValuesEditorText(
            string.Empty);

        HideError();
        HideResult();
    }

    private void ShowError(
        string message)
    {
        ErrorLabel.Text =
            message;

        ErrorBorder.IsVisible =
            true;
    }

    private void HideError()
    {
        ErrorBorder.IsVisible =
            false;

        ErrorLabel.Text =
            string.Empty;
    }

    private void HideResult()
    {
        ResultBorder.IsVisible =
            false;

        _solutionState =
            null;
    }

    [GeneratedRegex(
        @"[+\s;|]+",
        RegexOptions.CultureInvariant)]
    private static partial Regex SeparatorRegex();

    [GeneratedRegex(
        @"[^+\s;|]+",
        RegexOptions.CultureInvariant)]
    private static partial Regex ValueTokenRegex();

    [GeneratedRegex(
        @"^-?(?:\d{1,3}(?:,\d{3})+|\d+)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex IntegerTokenRegex();

    [GeneratedRegex(
        @"^-?(?:(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?|\.\d+)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex DecimalTokenRegex();

    private sealed record AverageSolutionState(
        string ValuesText,
        string ExpressionText,
        int Count,
        string SumText,
        string ResultText,
        OctoDouble Average);

    private enum AverageNumberType
    {
        Integer,
        Decimal
    }

    private enum IntegerParseError
    {
        None,
        InvalidFormat,
        OutOfRange
    }

    private enum DecimalParseError
    {
        None,
        InvalidFormat,
        OutOfRange
    }
}
