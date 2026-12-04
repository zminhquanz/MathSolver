using MathSolver.Models;
using System.Numerics;

namespace MathSolver.Services.Core;

/// <summary>
/// Engine phân số độc lập với MAUI và có thể tái sử dụng ở mọi tầng gọi.
/// </summary>
public sealed class FractionCalculationEngine
{
    public FractionCalculationResult Calculate(
        BigInteger numerator1,
        BigInteger denominator1,
        BigInteger numerator2,
        BigInteger denominator2,
        FractionOperation operation)
    {
        if (denominator1.IsZero)
        {
            return Error(
                numerator1.IsZero
                    ? "Phân số thứ nhất là 0/0 nên không xác định."
                    : "Mẫu số của phân số thứ nhất phải khác 0.");
        }

        if (denominator2.IsZero)
        {
            return Error(
                numerator2.IsZero
                    ? "Phân số thứ hai là 0/0 nên không xác định."
                    : "Mẫu số của phân số thứ hai phải khác 0.");
        }

        NormalizeSign(
            ref numerator1,
            ref denominator1);

        NormalizeSign(
            ref numerator2,
            ref denominator2);

        return operation switch
        {
            FractionOperation.Add =>
                AddOrSubtract(
                    numerator1,
                    denominator1,
                    numerator2,
                    denominator2,
                    subtract: false),

            FractionOperation.Subtract =>
                AddOrSubtract(
                    numerator1,
                    denominator1,
                    numerator2,
                    denominator2,
                    subtract: true),

            FractionOperation.Multiply =>
                Multiply(
                    numerator1,
                    denominator1,
                    numerator2,
                    denominator2),

            FractionOperation.Divide =>
                Divide(
                    numerator1,
                    denominator1,
                    numerator2,
                    denominator2),

            FractionOperation.CommonDenominator =>
                CommonDenominator(
                    numerator1,
                    denominator1,
                    numerator2,
                    denominator2),

            _ => Error("Phép toán không được hỗ trợ.")
        };
    }

    private static FractionCalculationResult AddOrSubtract(
        BigInteger numerator1,
        BigInteger denominator1,
        BigInteger numerator2,
        BigInteger denominator2,
        bool subtract)
    {
        string operationSymbol = subtract ? "−" : "+";
        string operationName = subtract ? "phép trừ" : "phép cộng";
        string verb = subtract ? "trừ" : "cộng";

        BigInteger commonDenominator =
            LeastCommonMultiple(
                denominator1,
                denominator2);

        BigInteger multiplier1 =
            commonDenominator /
            denominator1;

        BigInteger multiplier2 =
            commonDenominator /
            denominator2;

        BigInteger convertedNumerator1 =
            numerator1 * multiplier1;

        BigInteger convertedNumerator2 =
            numerator2 * multiplier2;

        BigInteger resultNumerator =
            subtract
                ? convertedNumerator1 - convertedNumerator2
                : convertedNumerator1 + convertedNumerator2;

        string simplifiedResult =
            FormatSimplified(
                resultNumerator,
                commonDenominator);

        var result =
            Success(
                resultExpression:
                    simplifiedResult,

                fullExpression:
                    $"{numerator1}/{denominator1} " +
                    $"{operationSymbol} " +
                    $"{numerator2}/{denominator2} " +
                    $"= {simplifiedResult}");

        // Bước 1: Hiển thị phép tính ban đầu.
        result.Steps.Add(
            CreateMathStep(
                title: "Phép tính ban đầu",

                description:
                    $"Ta thực hiện {operationName} hai phân số.",

                mathLines:
                (string[])[
                    $"{numerator1}/{denominator1} " +
                    $"{operationSymbol} " +
                    $"{numerator2}/{denominator2}"
                ]));

        bool alreadyHaveSameDenominator =
            denominator1 == denominator2;

        if (alreadyHaveSameDenominator)
        {
            // Hai phân số đã cùng mẫu số nên không cần quy đồng.
            result.Steps.Add(
                CreateTextStep(
                    title: "Kiểm tra mẫu số",

                    description:
                        $"Hai phân số đã có cùng mẫu số {denominator1}, " +
                        "nên không cần quy đồng."));
        }
        else
        {
            // Bước 2: Tìm mẫu số chung nhỏ nhất.
            result.Steps.Add(
                CreateMathStep(
                    title: "Tìm mẫu số chung nhỏ nhất",

                    description:
                        "Mẫu số chung nhỏ nhất là bội chung nhỏ nhất " +
                        "của hai mẫu số.",

                    mathLines:
                    (string[])[
                        $"BCNN({denominator1}, {denominator2}) " +
                        $"= {commonDenominator}"
                    ]));

            // Bước 3: Quy đồng phân số thứ nhất.
            result.Steps.Add(
                CreateMathStep(
                    title: "Quy đồng phân số thứ nhất",

                    description:
                        $"Để đổi mẫu số {denominator1} thành " +
                        $"{commonDenominator}, ta nhân cả tử và mẫu " +
                        $"với {multiplier1}.",

                    mathLines:
                    (string[])[
                        $"{commonDenominator} ÷ {denominator1} " +
                        $"= {multiplier1}",

                        $"{numerator1} × {multiplier1} " +
                        $"= {convertedNumerator1}",

                        $"{denominator1} × {multiplier1} " +
                        $"= {commonDenominator}",

                        $"{numerator1}/{denominator1} " +
                        $"= {convertedNumerator1}/{commonDenominator}"
                    ]));

            // Bước 4: Quy đồng phân số thứ hai.
            result.Steps.Add(
                CreateMathStep(
                    title: "Quy đồng phân số thứ hai",

                    description:
                        $"Để đổi mẫu số {denominator2} thành " +
                        $"{commonDenominator}, ta nhân cả tử và mẫu " +
                        $"với {multiplier2}.",

                    mathLines:
                    (string[])[
                        $"{commonDenominator} ÷ {denominator2} " +
                        $"= {multiplier2}",

                        $"{numerator2} × {multiplier2} " +
                        $"= {convertedNumerator2}",

                        $"{denominator2} × {multiplier2} " +
                        $"= {commonDenominator}",

                        $"{numerator2}/{denominator2} " +
                        $"= {convertedNumerator2}/{commonDenominator}"
                    ]));

            // Bước 5: Hiển thị hai phân số sau khi quy đồng.
            result.Steps.Add(
                CreateMathStep(
                    title: "Kết quả sau khi quy đồng",

                    description:
                        "Hai phân số lúc này đã có cùng mẫu số.",

                    mathLines:
                    (string[])[
                        $"{convertedNumerator1}/{commonDenominator} " +
                        $"và {convertedNumerator2}/{commonDenominator}"
                    ]));
        }

        // Bước tiếp theo: Giữ nguyên mẫu số và cộng hoặc trừ hai tử số.
        result.Steps.Add(
            CreateMathStep(
                title:
                    subtract
                        ? "Trừ hai phân số"
                        : "Cộng hai phân số",

                description:
                    $"Hai phân số đã có cùng mẫu số " +
                    $"{commonDenominator}. Ta giữ nguyên mẫu số và " +
                    $"{verb} hai tử số.",

                mathLines:
                (string[])[
                    $"{convertedNumerator1}/{commonDenominator} " +
                    $"{operationSymbol} " +
                    $"{convertedNumerator2}/{commonDenominator}"
                ]));

        // Tính riêng tử số để học sinh thấy rõ phép cộng hoặc phép trừ.
        result.Steps.Add(
            CreateMathStep(
                title:
                    subtract
                        ? "Trừ hai tử số"
                        : "Cộng hai tử số",

                description:
                    $"Giữ nguyên mẫu số {commonDenominator}.",

                mathLines:
                (string[])[
                    $"{convertedNumerator1} {operationSymbol} " +
                    $"{convertedNumerator2} = {resultNumerator}",

                    $"= {resultNumerator}/{commonDenominator}"
                ]));

        // Bước cuối: rút gọn phân số nếu có thể.
        AddSimplificationStep(
            result,
            resultNumerator,
            commonDenominator);

        return result;
    }

    private static FractionSolutionStep CreateMathStep(string title, string description, IEnumerable<string> mathLines, bool important = false)
    {
        var step =
        new FractionSolutionStep
        {
            Title = title,
            Description = description,
            IsImportant = important
        };

        foreach (string line in mathLines)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                step.MathLines.Add(line);
            }
        }

        return step;
    }

    private static FractionSolutionStep CreateTextStep(string title, string description, bool important = false)
    {
        return new FractionSolutionStep
        {
            Title = title,
            Description = description,
            IsImportant = important
        };
    }

    private static FractionCalculationResult Multiply(
        BigInteger n1,
        BigInteger d1,
        BigInteger n2,
        BigInteger d2)
    {
        BigInteger numerator = n1 * n2;
        BigInteger denominator = d1 * d2;

        string simplifiedResult =
        FormatSimplified(
            numerator,
            denominator);

        var result =
            Success(
                resultExpression:
                    simplifiedResult,

                fullExpression:
                    $"{n1}/{d1} × {n2}/{d2} " +
                    $"= {simplifiedResult}");

        result.Steps.Add(
            CreateMathStep(
                title: "Phép tính",
                description: "",
                mathLines:
                (string[])[
                    $"{n1}/{d1} × {n2}/{d2}"
                ]));

        result.Steps.Add(
            CreateMathStep(
                title: "Thực hiện phép nhân",
                description: "Nhân tử với tử, mẫu với mẫu",
                mathLines:
                (string[])[
                    $"{n1}/{d1} × {n2}/{d2}",
                    "= " + RationalExpressionEngine.FormatStackedFraction($"{n1} × {n2}", $"{d1} × {d2}"),
                    $"= {numerator}/{denominator}"
                ]));

        result.Steps.Add(
            CreateMathStep(
                title: "Kết quả phép nhân",
                description: "",
                mathLines:
                (string[])[
                    $"{n1}/{d1} × {n2}/{d2}",
                    $"= {numerator}/{denominator}"
                ]));

        AddSimplificationStep(
            result,
            numerator,
            denominator);

        return result;
    }

    private static FractionCalculationResult Divide(
        BigInteger n1,
        BigInteger d1,
        BigInteger n2,
        BigInteger d2)
    {
        if (n2.IsZero)
        {
            return Error(
                $"Không thể chia cho {n2}/{d2}, vì phân số này bằng 0.");
        }

        BigInteger numerator = n1 * d2;
        BigInteger denominator = d1 * n2;

        NormalizeSign(
            ref numerator,
            ref denominator);

        string simplifiedResult =
        FormatSimplified(
            numerator,
            denominator);

        var result =
            Success(
                resultExpression:
                    simplifiedResult,

                fullExpression:
                    $"{n1}/{d1} ÷ {n2}/{d2} " +
                    $"= {simplifiedResult}");

        result.Steps.Add(
            CreateMathStep(
                title: "Phép tính",
                description: "",
                mathLines:
                (string[])[
                    $"{n1}/{d1} ÷ {n2}/{d2}"
                ]));

        result.Steps.Add(
            CreateMathStep(
                title: "Đảo phân số chia",
                description: "",
                mathLines:
                (string[])[
                    $"{n1}/{d1} ÷ {n2}/{d2}\n" +
                    $"= {n1}/{d1} × {d2}/{n2}"
                ]));

        result.Steps.Add(
            CreateMathStep(
                title: "Thực hiện phép nhân",
                description: "",
                mathLines:
                (string[])[
                    $"= ({n1} × {d2}) ÷ ({d1} × {n2})\n" +
                    $"= {numerator}/{denominator}"
                ]));
        result.Steps.Add(
            CreateMathStep(
                title: "Kết quả phép chia",

                description:
                    "Đổi phép chia thành phép nhân với phân số nghịch đảo:",

                mathLines:
                (string[])[
                    $"{n1}/{d1} ÷ {n2}/{d2}",
                    $"= {n1}/{d1} × {d2}/{n2}",
                    $"= {numerator}/{denominator}"
                ]));

        AddSimplificationStep(
            result,
            numerator,
            denominator);

        return result;
    }

    private static FractionCalculationResult CommonDenominator(
        BigInteger n1,
        BigInteger d1,
        BigInteger n2,
        BigInteger d2)
    {
        BigInteger lcm = LeastCommonMultiple(d1, d2);
        BigInteger factor1 = lcm / d1;
        BigInteger factor2 = lcm / d2;
        BigInteger converted1 = n1 * factor1;
        BigInteger converted2 = n2 * factor2;

        string answer =
            $"{converted1}/{lcm} và {converted2}/{lcm}";

        string resultExpression = $"{converted1}/{lcm} và " + $"{converted2}/{lcm}";

        var result =
            Success(
                resultExpression:
                    resultExpression,

                fullExpression:
                    $"{n1}/{d1} và {n2}/{d2}");

        result.Steps.Add(
            CreateMathStep(
                title: "Hai phân số ban đầu",
                description: "",
                mathLines:
                (string[])[
                    $"{n1}/{d1} và {n2}/{d2}"
                ]));

        result.Steps.Add(
            CreateTextStep(
            "Tìm mẫu số chung nhỏ nhất",
            $"BCNN({d1}, {d2}) = {lcm}"));

        result.Steps.Add(
            CreateMathStep(
                title: "Quy đồng mẫu số",
                description: "",
                mathLines:
                (string[])[
                    $"{n1}/{d1} = ({n1} × {factor1}) ÷ " +
                    $"({d1} × {factor1}) = {converted1}/{lcm}\n" +
                    $"{n2}/{d2} = ({n2} × {factor2}) ÷ " +
                    $"({d2} × {factor2}) = {converted2}/{lcm}"
                ]));

        result.Steps.Add(
            CreateMathStep(
            title: "Kết quả quy đồng",

            description:
                "Hai phân số sau khi quy đồng là:",

            mathLines:
            (string[])[
                $"{converted1}/{lcm} và {converted2}/{lcm}"
            ],

            important: true));

        return result;
    }

    private static void AddSimplificationStep(
    FractionCalculationResult result,
    BigInteger numerator,
    BigInteger denominator)
    {
        if (numerator.IsZero)
        {
            result.Steps.Add(
                CreateMathStep(
                    title: "Kết quả",

                    description:
                        "Phân số có tử số bằng 0 nên kết quả bằng 0.",

                    mathLines:
                    (string[])[
                        $"{numerator}/{denominator} = 0"
                    ],

                    important: true));

            return;
        }

        BigInteger gcd =
            BigInteger.GreatestCommonDivisor(
                BigInteger.Abs(numerator),
                BigInteger.Abs(denominator));

        BigInteger simplifiedNumerator =
            numerator / gcd;

        BigInteger simplifiedDenominator =
            denominator / gcd;

        NormalizeSign(
            ref simplifiedNumerator,
            ref simplifiedDenominator);

        if (gcd > BigInteger.One)
        {
            result.Steps.Add(
                CreateMathStep(
                    title: "Rút gọn phân số",

                    description:
                        $"ƯCLN({numerator}, {denominator}) = {gcd}. " +
                        $"Chia cả tử và mẫu cho {gcd}.",

                    mathLines:
                    (string[])[
                        $"{numerator}/{denominator} = " +
                    $"{simplifiedNumerator}/{simplifiedDenominator}"
                    ],

                    important: true));
        }
        else
        {
            result.Steps.Add(
                CreateMathStep(
                    title: "Kết quả",

                    description:
                        "Phân số đã ở dạng tối giản.",

                    mathLines:
                    (string[])[
                        $"{numerator}/{denominator}"
                    ],

                    important: true));
        }
    }

    private static string FormatSimplified(
        BigInteger numerator,
        BigInteger denominator)
    {
        if (numerator.IsZero)
        {
            return "0";
        }

        BigInteger gcd =
            BigInteger.GreatestCommonDivisor(
                BigInteger.Abs(numerator),
                BigInteger.Abs(denominator));

        numerator /= gcd;
        denominator /= gcd;

        NormalizeSign(
            ref numerator,
            ref denominator);

        return FormatFraction(
            numerator,
            denominator);
    }

    private static string FormatFraction(
        BigInteger numerator,
        BigInteger denominator)
    {
        return denominator == BigInteger.One
            ? numerator.ToString()
            : $"{numerator}/{denominator}";
    }

    internal static BigInteger LeastCommonMultiple(
        BigInteger first,
        BigInteger second)
    {
        first = BigInteger.Abs(first);
        second = BigInteger.Abs(second);

        return first /
               BigInteger.GreatestCommonDivisor(first, second) *
               second;
    }

    private static void NormalizeSign(
        ref BigInteger numerator,
        ref BigInteger denominator)
    {
        if (denominator.Sign >= 0)
        {
            return;
        }

        numerator =
            BigInteger.Negate(numerator);

        denominator =
            BigInteger.Abs(denominator);
    }

    private static FractionCalculationResult Success(
    string resultExpression,
    string fullExpression)
    {
        return new FractionCalculationResult
        {
            IsSuccess = true,
            ResultExpression = resultExpression,
            FullExpression = fullExpression
        };
    }

    private static FractionCalculationResult Error(
        string message)
    {
        return new FractionCalculationResult
        {
            IsSuccess = false,
            ErrorMessage = message
        };
    }

    private static FractionSolutionStep Step(
        string title,
        string description,
        bool important = false)
    {
        return new FractionSolutionStep
        {
            Title = title,
            Description = description,
            IsImportant = important
        };
    }
}
