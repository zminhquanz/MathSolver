using MathSolver.Models;
using MathSolver.Services.Core;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace MathSolver.Services;

public enum EssayAnswerError
{
    None,
    InvalidEquationFormat,
    WrongOperandsOrOperation,
    WrongEquationResult,
    WrongEquationUnit,
    MissingSolution,
    WrongSolutionContent,
    InvalidAnswerFormat,
    WrongAnswer,
    WrongAnswerUnit
}

public sealed record EssayAnswerValidationResult(
    bool SolutionIsCorrect,
    bool EquationIsCorrect,
    bool AnswerIsCorrect,
    EssayAnswerError SolutionError,
    EssayAnswerError EquationError,
    EssayAnswerError AnswerError)
{
    public bool IsCorrect =>
        SolutionIsCorrect &&
        EquationIsCorrect &&
        AnswerIsCorrect;

    public IReadOnlyList<EssayStepValidationResult> Steps { get; init; } = [];
    public IReadOnlyList<string> Details { get; init; } = [];
}

public sealed record EssayStepValidationResult(
    int Number, string Equation, bool IsCorrect, EssayAnswerError Error,
    string? ComputedValue = null, string? WrittenValue = null, string? EnteredUnit = null, string? ExpectedUnit = null);

/// <summary>
/// Chấm phép tính và đáp số của bài tự luận. Câu lời giải chỉ bắt buộc với
/// bài toán có ngữ cảnh lời văn/đại lượng; các phép tính số thuần túy không
/// cần phần này.
/// </summary>
public sealed partial class EssayAnswerValidator
{
    private readonly BasicArithmeticEngine _engine;

    public EssayAnswerValidator(
        BasicArithmeticEngine engine)
    {
        _engine =
            engine ??
            throw new ArgumentNullException(
                nameof(engine));
    }

    public EssayAnswerValidationResult Validate(
        ArithmeticQuizQuestion question,
        string? solutionText,
        string? equationText,
        string? answerText)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (question.ElementaryProblem is not null)
        {
            var elementary = ElementaryEssayValidator.Validate(question, solutionText, equationText, answerText);
            return elementary.EquationIsCorrect && (!PracticalWorkedRules.Validate(question, equationText) || !ValidateRemainderGroupsWork(question, equationText))
                ? elementary with { EquationIsCorrect = false, EquationError = EssayAnswerError.WrongOperandsOrOperation }
                : elementary;
        }

        (bool solutionIsCorrect, EssayAnswerError solutionError) =
            ValidateSolution(
                question,
                solutionText);

        (string calculation, string enteredEquationUnit) =
            SplitEquationResult(question, equationText);

        IReadOnlyList<EssayStepValidationResult> steps = [];
        bool indirect = question.AverageProblem?.Type == AverageQuizType.IndirectData;
        bool geometryWork = question.GeometryProblem?.Reasoning is not null;
        bool unitaryWork = IsUnitaryTotal(question)||IsUnitaryGroups(question)||IsInverseWork(question);
        (bool equationIsCorrect, EssayAnswerError equationError) = unitaryWork
            ? IsInverseWork(question)?ValidateInverseWorkCalculations(question,equationText,out steps)
                :IsUnitaryGroups(question)?ValidateUnitaryGroupsCalculations(question,equationText,out steps)
                :ValidateUnitaryTotalCalculations(question,equationText,out steps) : question.WordProblem?.ConversionStep is not null
            || question.WordProblem?.PracticeDetails?.Steps.Count > 1
            ? ValidateDimensionCalculations(question, equationText, out steps) : indirect
            ? AverageIndirectEssayValidator.Validate(question, equationText, out steps)
            : geometryWork ? GeometryWorkedEssayValidator.Validate(question, equationText, out steps)
            : ValidateCalculatedEquation(question, calculation);

        if (!unitaryWork && !indirect && !geometryWork && equationIsCorrect &&
            !IsExpectedUnit(question, enteredEquationUnit))
        {
            equationIsCorrect = false;
            equationError = EssayAnswerError.WrongEquationUnit;
        }

        (bool answerIsCorrect, EssayAnswerError answerError) =
            question.UsesFractionFormatting
                ? ValidateFractionAnswer(
                    question,
                    question.ExactAnswer,
                    answerText)
                : ValidateAnswer(
                    question,
                    answerText);

        if (equationIsCorrect && !PracticalWorkedRules.Validate(question, equationText))
        { equationIsCorrect = false; equationError = EssayAnswerError.WrongOperandsOrOperation; }

        return new(
            solutionIsCorrect,
            equationIsCorrect,
            answerIsCorrect,
            solutionError,
            equationError,
            answerError) { Steps = steps };
    }

    /// <summary>
    /// Grades the user's combined editor submission. Direct numeric practice
    /// grades only the result; contextual tasks still validate the worked solution.
    /// Validate remains the independent worked-solution check used by generators.
    /// </summary>
    public EssayAnswerValidationResult ValidateSubmission(ArithmeticQuizQuestion question, string? input) =>
        ValidateSubmission(question, input, out _);

    public EssayAnswerValidationResult ValidateSubmission(ArithmeticQuizQuestion question, string? input,
        out (string Solution, string Equation, string Answer) submission)
    {
        ArgumentNullException.ThrowIfNull(question);
        bool resultOnly = IsResultOnlyPractice(question);
        if (question.ElementaryProblem?.Type == ElementaryQuizType.YearCentury && input is not null && !input.Contains('\n') && !input.Contains('\r'))
            input = TimeFractionAnswerRules.NormalizeCentury(input);
        submission = EssayCombinedInputParser.Parse(input, RequiresSolution(question),
            preserveAllCalculations: question.WordProblem?.ConversionStep is not null
                || IsUnitaryTotal(question)
                || IsUnitaryGroups(question)
                || IsInverseWork(question)
                || question.WordProblem?.PracticeDetails?.Steps.Count > 1
                || question.GeometryProblem?.Reasoning is not null || question.ElementaryProblem is not null
                || question.AverageProblem?.Type == AverageQuizType.IndirectData,
            allowTextAnswer: question.ElementaryProblem?.Answers.Any(answer => answer.IsText) == true,
            allowEquationAnswer: resultOnly,
            expectedAnswerCount: question.ElementaryProblem?.Answers.Count ?? 1,
            preserveDecimalAnswerCommas: question.ElementaryProblem is { } contract
                && EssayAnswerListParser.PreserveDecimalCommas(contract),
            allowClockAnswer: question.ElementaryProblem is { } clock && (clock.Type == ElementaryQuizType.ReadClock || SameDayTimePilot.IsClock(clock.Type)),
            allowDurationAnswer: question.ElementaryProblem is { } duration && ElementaryQuizGenerator.IsMixedTime(duration.Type),
            preserveClockWork: question.ElementaryProblem is { } timed && SameDayTimePilot.IsClock(timed.Type));
        if (!resultOnly)
            return Validate(question, submission.Solution, submission.Equation, submission.Answer);

        (bool correct, EssayAnswerError error) = question.ElementaryProblem is not null
            ? (ElementaryEssayValidator.CheckAnswers(question, submission.Answer),
                string.IsNullOrWhiteSpace(submission.Answer) ? EssayAnswerError.InvalidAnswerFormat : EssayAnswerError.WrongAnswer)
            : question.UsesFractionFormatting
                ? ValidateFractionAnswer(question, question.ExactAnswer, submission.Answer)
                : ValidateAnswer(question, submission.Answer);
        return new(true, true, correct, EssayAnswerError.None, EssayAnswerError.None,
            correct ? EssayAnswerError.None : error);
    }

    public static bool IsResultOnlyPractice(ArithmeticQuizQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return !RequiresSolution(question) && question.WordProblem is null
            && (question.ElementaryProblem is null || question.ElementaryProblem.IsNumericDecimalCalculation
                || ElementaryQuizGenerator.IsTimeFractionExtension(question.ElementaryProblem.Type)
                || question.ElementaryProblem.Type is SameMonthCalendarPilot.Type or SameMonthCalendarPilot.InclusiveType or SameMonthCalendarPilot.AdjacentType or SameMonthCalendarPilot.AdjacentInclusiveType or SameMonthCalendarPilot.FebruaryCommonType or SameMonthCalendarPilot.FebruaryLeapType
                || question.ElementaryProblem.Type==OvernightTimePilot.Type
                || question.ElementaryProblem.Type==SameDayBreakPilot.Type
                || SameDayTimePilot.IsType(question.ElementaryProblem.Type)
                || ElementaryQuizGenerator.IsMixedTime(question.ElementaryProblem.Type)
                || ElementaryQuizGenerator.IsDecimalSpatialSkill(question.ElementaryProblem.Type)
                || question.ElementaryProblem.Type is ElementaryQuizType.DecimalRound or ElementaryQuizType.LetterExpression
                    or ElementaryQuizType.MixedNumber or ElementaryQuizType.MixedLength
                    or ElementaryQuizType.MapScale or ElementaryQuizType.LengthConversion or ElementaryQuizType.MassConversion
                    or ElementaryQuizType.CapacityConversion or ElementaryQuizType.AreaConversion or ElementaryQuizType.VolumeConversion
                    or ElementaryQuizType.ElapsedTime or ElementaryQuizType.TimeAddition or ElementaryQuizType.Calendar
                    or ElementaryQuizType.ReadPictograph or ElementaryQuizType.ReadTable or ElementaryQuizType.ReadPieChart
                    or ElementaryQuizType.RectangleSide);
    }

    public static bool RequiresSolution(ArithmeticQuizQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (question.ElementaryProblem is not null) return question.ElementaryProblem.RequiresSolution;

        return question.WordProblem is not null ||
               question.GeometryProblem is not null ||
               question.ProportionProblem is not null ||
               question.MotionProblem is not null ||
               question.AverageProblem is not null ||
               question.PercentageProblem is not null;
    }

    public static string GetExpectedUnit(ArithmeticQuizQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        return question.WordProblem?.AnswerUnit ??
               question.ElementaryProblem?.Answers.FirstOrDefault()?.Unit ??
               question.GeometryProblem?.AnswerUnit ??
               question.ProportionProblem?.AnswerUnit ??
               question.MotionProblem?.AnswerUnit ??
               question.AverageProblem?.AnswerUnit ??
               question.PercentageProblem?.AnswerUnit ??
               string.Empty;
    }

    internal static (string Calculation, string Unit) SplitEquationResult(
        ArithmeticQuizQuestion question,
        string? equationText,
        bool allowFractionResult = false)
    {
        string text = equationText ?? string.Empty;
        int equalsIndex = text.LastIndexOf('=');
        if (equalsIndex < 0)
            return (text, string.Empty);

        string resultText = text[(equalsIndex + 1)..];
        Match match = question.UsesFractionFormatting || allowFractionResult
            ? FractionEquationResultRegex().Match(resultText)
            : AnswerRegex().Match(resultText);
        if (!match.Success)
            return (text, string.Empty);

        string enteredUnit = !question.UsesFractionFormatting &&
            match.Groups["percent"].Success
            ? "%"
            : match.Groups["unit"].Value;
        return (text[..(equalsIndex + 1)] + match.Groups["value"].Value,
            NormalizeUnit(enteredUnit));
    }

    private static bool IsExpectedUnit(
        ArithmeticQuizQuestion question,
        string enteredUnit)
    {
        if(IsUnitaryGroups(question))
            return question.ProportionProblem?.GroupCountUnits is { } groups&&GroupCountUnitMatches(enteredUnit,groups.Groups);
        if (IsUnitaryTotal(question))
            return UnitaryItemUnitMatches(enteredUnit, GetExpectedUnit(question));
        string expectedUnit = NormalizeUnit(GetExpectedUnit(question));
        return expectedUnit.Length == 0 ||
               enteredUnit.Length > 0 &&
               UnitsMatch(
                   enteredUnit,
                   expectedUnit,
                   question.WordProblem?.ProblemText ??
                   question.ProportionProblem?.ProblemText ??
                   question.MotionProblem?.ProblemText ??
                   question.AverageProblem?.ProblemText ??
                   question.PercentageProblem?.ProblemText);
    }

    internal static bool IsExpectedUnitForFeedback(
        ArithmeticQuizQuestion question,
        string enteredUnit) =>
        IsExpectedUnit(question, NormalizeUnit(enteredUnit));

    internal static (bool IsCorrect, EssayAnswerError Error)
        ValidateSolution(
            ArithmeticQuizQuestion question,
            string? solutionText)
    {
        if (!RequiresSolution(question))
        {
            return (true, EssayAnswerError.None);
        }

        string solution = NormalizeComparisonText(
            NormalizeUnit(Regex.Replace(
                solutionText ?? string.Empty,
                @"(?<=\d)(?=\p{L})",
                " ",
                RegexOptions.CultureInvariant)));

        if (solution.Length == 0)
        {
            return (false, EssayAnswerError.MissingSolution);
        }

        if(question.MotionProblem is { } extended && MotionExtendedPilot.IsProfile(extended.NarrativeId))
            return MotionExtendedHeading(extended,solutionText)
                ?(true,EssayAnswerError.None):(false,EssayAnswerError.WrongSolutionContent);

        if (MentionsSolutionCue(question, solution, solutionText))
        {
            return (true, EssayAnswerError.None);
        }

        if (question.GeometryProblem is GeometryQuizContract geometry)
        {
            bool mentionsGeometryQuantity =
                GetGeometryQuantityPhrases(
                        geometry.Measurement)
                    .Any(phrase =>
                        ContainsNormalizedPhrase(
                            solution,
                            phrase));

            return mentionsGeometryQuantity
                ? (true, EssayAnswerError.None)
                : (false, EssayAnswerError.WrongSolutionContent);
        }

        if (question.MotionProblem is MotionQuizContract motion &&
            (GetMotionQuantityPhrases(motion.QuestionKind)
                .Any(phrase => ContainsNormalizedPhrase(solution, phrase))
             || MotionOpenPilot.IsProfile(motion.NarrativeId) && motion.QuestionKind==MotionQuestionKind.BasicTime
                && new[]{"actual moving duration","actual travel duration"}.Any(phrase=>ContainsNormalizedPhrase(solution,phrase))))
        {
            return (true, EssayAnswerError.None);
        }

        string expectedUnit =
            NormalizeUnit(
                question.WordProblem?.AnswerUnit ??
                question.ProportionProblem?.AnswerUnit ??
                question.MotionProblem?.AnswerUnit ??
                question.AverageProblem?.AnswerUnit ??
                question.PercentageProblem?.AnswerUnit);

        bool mentionsExpectedQuantity =
            expectedUnit == "%" &&
            ((solutionText ?? string.Empty).Contains('%') ||
             ContainsNormalizedPhrase(solution, "phần trăm") ||
             ContainsNormalizedPhrase(solution, "percent") ||
             ContainsNormalizedPhrase(solution, "percentage")) ||
            WordProblemUnitEquivalence.ContainsVietnameseUnit(
                solution,
                expectedUnit,
                question.WordProblem?.ProblemText) ||
            ContainsEnglishUnitPhrase(solution, expectedUnit) ||
            ContainsNormalizedPhrase(solution, expectedUnit) ||
            ContainsNormalizedPhrase(
                solution,
                NormalizeEnglishUnitToSingular(expectedUnit));

        return mentionsExpectedQuantity
            ? (true, EssayAnswerError.None)
            : (false, EssayAnswerError.WrongSolutionContent);
    }

    private static bool MentionsSolutionCue(
        ArithmeticQuizQuestion question,
        string normalizedSolution,
        string? originalSolution)
    {
        // Dimensional facts may use a quantity name rather than a unit symbol in prose.
        // The C# contract supplies the quantity; this does not loosen legacy grading.
        if (question.WordProblem is { Quantity: not WordProblemQuantity.Unspecified } word)
        {
            string[] phrases = word.Quantity switch
            {
                WordProblemQuantity.Money => ["số tiền", "giá tiền", "total cost", "amount", "savings", "price"],
                WordProblemQuantity.Mass => ["khối lượng", "mass", "load", "weight"],
                WordProblemQuantity.Distance => ["quãng đường", "độ dài", "chiều dài", "chiều cao", "chu vi", "distance", "length", "height", "perimeter"],
                WordProblemQuantity.Speed => ["vận tốc", "tốc độ", "speed"],
                WordProblemQuantity.Time => ["thời gian", "tuổi", "duration", "time", "age", "ages"],
                WordProblemQuantity.Capacity => ["dung tích", "lượng nước", "volume", "capacity", "water"],
                WordProblemQuantity.Area => ["diện tích", "area"],
                WordProblemQuantity.Volume => ["thể tích", "volume"],
                _ => []
            };
            if (phrases.Any(p => ContainsNormalizedPhrase(normalizedSolution, p))) return true;
        }
        string expectedUnit = NormalizeUnit(GetExpectedUnit(question));
        if (expectedUnit == "%" &&
            ((originalSolution ?? string.Empty).Contains('%') ||
             ContainsNormalizedPhrase(normalizedSolution, "phần trăm") ||
             ContainsNormalizedPhrase(normalizedSolution, "percentage") ||
             ContainsNormalizedPhrase(normalizedSolution, "tỉ lệ") ||
             ContainsNormalizedPhrase(normalizedSolution, "tỷ lệ") ||
             ContainsNormalizedPhrase(normalizedSolution, "share")))
        {
            return true;
        }

        if (WordProblemUnitEquivalence.ContainsVietnameseUnit(
                normalizedSolution, expectedUnit, question.WordProblem?.ProblemText) ||
            ContainsEnglishUnitPhrase(normalizedSolution, expectedUnit) ||
            ContainsNormalizedPhrase(normalizedSolution, expectedUnit) ||
            ContainsNormalizedPhrase(
                normalizedSolution,
                NormalizeEnglishUnitToSingular(expectedUnit)) ||
            ContainsMetricUnitPhrase(normalizedSolution, expectedUnit))
        {
            return true;
        }

        string[] unitWords = NormalizeComparisonText(expectedUnit).Split(
            ' ', StringSplitOptions.RemoveEmptyEntries);
        if (unitWords.Length > 1 &&
            ((unitWords[0] is "kg" or "gam" or "g" or "tấn" or
                "lít" or "mét" or "km" or "cm" or "mm" &&
              ContainsNormalizedPhrase(normalizedSolution, unitWords[0])) ||
             unitWords[^1] is not ("vuông" or "khối" or "of") &&
             ContainsNormalizedPhrase(normalizedSolution, unitWords[^1])))
        {
            return true;
        }

        string? subject = question.ProportionProblem?.SubjectName ??
                          question.MotionProblem?.SubjectName ??
                          question.AverageProblem?.SubjectName ??
                          question.PercentageProblem?.SubjectName;

        return ContainsNormalizedPhrase(normalizedSolution, subject ?? string.Empty) ||
               question.ProportionProblem is
                   { Scenario: ProportionScenarioKind.PaintArea } &&
               (ContainsNormalizedPhrase(normalizedSolution, "tường") ||
                ContainsNormalizedPhrase(normalizedSolution, "wall")) ||
               question.GeometryProblem is GeometryQuizContract geometry &&
               (ContainsNormalizedPhrase(normalizedSolution, geometry.ObjectName) ||
                ContainsNormalizedPhrase(normalizedSolution, geometry.ShapeName));
    }

    private static IReadOnlyList<string> GetGeometryQuantityPhrases(
        GeometryMeasurement measurement) =>
        measurement switch
        {
            GeometryMeasurement.Perimeter =>
                (string[])["chu vi", "perimeter"],
            GeometryMeasurement.Area =>
                (string[])["diện tích", "area"],
            GeometryMeasurement.TotalArea =>
                (string[])["diện tích toàn phần", "total surface area"],
            GeometryMeasurement.LateralArea =>
                (string[])["diện tích xung quanh", "lateral surface area"],
            GeometryMeasurement.Volume =>
                (string[])["thể tích", "volume"],
            _ => []
        };

    private static IReadOnlyList<string> GetMotionQuantityPhrases(
        MotionQuestionKind kind) => kind switch
        {
            MotionQuestionKind.BasicDistance or
            MotionQuestionKind.BasicRestDistance =>
                (string[])["quãng đường", "distance"],
            MotionQuestionKind.BasicTime or
            MotionQuestionKind.CatchUpTime or
            MotionQuestionKind.MeetingTime =>
                (string[])["thời gian", "time"],
            _ => (string[])["vận tốc", "tốc độ", "speed"]
        };

    private static bool ContainsNormalizedPhrase(
        string normalizedText,
        string phrase)
    {
        string normalizedPhrase =
            NormalizeComparisonText(phrase);

        return normalizedPhrase.Length > 0 &&
               $" {normalizedText} ".Contains(
                   $" {normalizedPhrase} ",
                   StringComparison.Ordinal);
    }

    private static (bool IsCorrect, EssayAnswerError Error)
        ValidateCalculatedEquation(
            ArithmeticQuizQuestion question,
            string? equationText)
    {
        string text = (equationText ?? string.Empty).Trim();
        if (text.Length == 0 || !text.Contains('='))
            return (false, EssayAnswerError.InvalidEquationFormat);

        string[] parts = text.Split('=', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts.Any(string.IsNullOrWhiteSpace))
            return (false, EssayAnswerError.InvalidEquationFormat);

        int firstCalculationPart = 0;
        if (parts.Length > 2 && parts[0].All(character =>
                char.IsLetter(character) || char.IsWhiteSpace(character)))
        {
            firstCalculationPart = 1;
        }

        EssayCalculationEvaluator.Value? equationValue = null;
        bool containsOperation = false;
        for (int index = firstCalculationPart; index < parts.Length; index++)
        {
            if (!EssayCalculationEvaluator.TryEvaluate(
                    parts[index], out EssayCalculationEvaluator.Value value,
                    out bool partHasOperation, allowMathTemplates: question.UsesFractionFormatting))
            {
                return (false, EssayAnswerError.InvalidEquationFormat);
            }

            containsOperation |= partHasOperation;
            if (equationValue is not null && equationValue.Value != value)
                return (false, EssayAnswerError.WrongEquationResult);
            equationValue = value;
        }

        if (!containsOperation || equationValue is null)
            return (false, EssayAnswerError.InvalidEquationFormat);

        if(question.MotionProblem is { } openMotion&&MotionOpenPilot.IsProfile(openMotion.NarrativeId)
            &&!MotionOpenOperands(openMotion,parts[firstCalculationPart]))
            return (false,EssayAnswerError.WrongOperandsOrOperation);
        if(question.MotionProblem is { } extendedMotion&&MotionExtendedPilot.IsProfile(extendedMotion.NarrativeId)
            &&!MotionExtendedOperands(extendedMotion,parts[firstCalculationPart]))
            return (false,EssayAnswerError.WrongOperandsOrOperation);

        if (question.ExpressionProblem is ExpressionQuizContract expressionProblem)
        {
            string entered = NormalizeNumericExpression(parts[firstCalculationPart]);
            string given = NormalizeNumericExpression(expressionProblem.ExpressionText);
            if (entered != given && !(question.WordProblem is not null && expressionProblem.EquivalentExpressions
                .Any(alternative => entered == NormalizeNumericExpression(alternative))))
                return (false, EssayAnswerError.WrongOperandsOrOperation);
        }
        else if (question.WordProblem is not null && question.FractionProblem is { } fractionProblem)
        {
            // A correct total alone does not establish that the story's quantities were used.
            // Check the first line; subsequent equivalent fractions remain valid work steps.
            var operands = ValidateFractionEquation(fractionProblem,
                Regex.Replace(parts[firstCalculationPart], @"\(\s*(\d+(?:\s*/\s*\d+)?)\s*\)", "$1") + "=" + fractionProblem.CorrectAnswer);
            if (!operands.IsCorrect) return operands;
        }

        EssayCalculationEvaluator.Value expected =
            EssayCalculationEvaluator.Value.Create(question.ExactAnswer.Numerator,
                question.ExactAnswer.Denominator);

        return equationValue.Value == expected
            ? (true, EssayAnswerError.None)
            : (false, EssayAnswerError.WrongEquationResult);
    }

    private static string NormalizeNumericExpression(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)).Select(character => character switch
        {
            '−' => '-', '×' or 'x' or 'X' or '·' => '*', '÷' or ':' => '/',
            '[' or '{' => '(', ']' or '}' => ')', _ => character
        }));

    private static (bool IsCorrect, EssayAnswerError Error)
        ValidateFractionEquation(
            FractionQuizContract contract,
            string? equationText)
    {
        string compact = (equationText ?? string.Empty)
            .Trim()
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace('−', '-')
            .Replace('x', '×')
            .Replace('X', '×')
            .Replace('*', '×')
            .Replace(':', '÷');

        char symbol = contract.Operation switch
        {
            FractionOperation.Add => '+',
            FractionOperation.Subtract => '-',
            FractionOperation.Multiply => '×',
            FractionOperation.Divide => '÷',
            _ => '\0'
        };

        int operationIndex = compact.IndexOf(symbol);
        int equalsIndex = compact.IndexOf('=');
        if (operationIndex <= 0 ||
            equalsIndex <= operationIndex + 1 ||
            compact.LastIndexOf('=') != equalsIndex ||
            !ReducedFraction.TryParse(
                compact[..operationIndex],
                out ReducedFraction enteredLeft) ||
            !ReducedFraction.TryParse(
                compact[(operationIndex + 1)..equalsIndex],
                out ReducedFraction enteredRight) ||
            !ReducedFraction.TryParse(
                compact[(equalsIndex + 1)..],
                out ReducedFraction enteredAnswer))
        {
            return (false, EssayAnswerError.InvalidEquationFormat);
        }

        bool commutative =
            contract.Operation is FractionOperation.Add or FractionOperation.Multiply;
        bool operandsMatch =
            enteredLeft == contract.LeftOperand &&
            enteredRight == contract.RightOperand ||
            commutative &&
            enteredLeft == contract.RightOperand &&
            enteredRight == contract.LeftOperand;

        if (!operandsMatch)
        {
            return (false, EssayAnswerError.WrongOperandsOrOperation);
        }

        return enteredAnswer == contract.CorrectAnswer
            ? (true, EssayAnswerError.None)
            : (false, EssayAnswerError.WrongEquationResult);
    }

    private static (bool IsCorrect, EssayAnswerError Error)
        ValidateFractionAnswer(
            ArithmeticQuizQuestion question,
            ReducedFraction expectedAnswer,
            string? answerText)
    {
        Match match = FractionEquationResultRegex().Match(answerText ?? string.Empty);
        if (!match.Success || !TryParseFractionResult(match, out var entered))
        {
            return (false, EssayAnswerError.InvalidAnswerFormat);
        }

        if (entered != expectedAnswer)
        {
            return (false, EssayAnswerError.WrongAnswer);
        }

        string enteredUnit = NormalizeUnit(match.Groups["unit"].Value);
        if (!IsExpectedUnit(question, enteredUnit))
        {
            return (false, EssayAnswerError.WrongAnswerUnit);
        }

        return (true, EssayAnswerError.None);
    }

    private static bool TryParseFractionResult(Match match, out ReducedFraction fraction)
    {
        string text = match.Groups["value"].Value;
        return match.Groups["mixed"].Success
            ? RationalExpressionEngine.Shared.TryEvaluate(text, out fraction, out _, allowMathTemplates: true)
            : ReducedFraction.TryParse(text, out fraction);
    }

    private static (bool IsCorrect, EssayAnswerError Error)
        ValidateGeometryEquation(
            GeometryQuizContract contract,
            string? equationText)
    {
        string entered = NormalizeGeometryEquation(equationText);

        if (entered.Length == 0 ||
            !entered.Contains('='))
        {
            return (false, EssayAnswerError.InvalidEquationFormat);
        }

        HashSet<string> accepted =
            BuildAcceptedGeometryEquations(contract)
                .Select(NormalizeGeometryEquation)
                .ToHashSet(StringComparer.Ordinal);

        return accepted.Contains(entered)
            ? (true, EssayAnswerError.None)
            : (false, EssayAnswerError.WrongOperandsOrOperation);
    }

    private static IEnumerable<string> BuildAcceptedGeometryEquations(
        GeometryQuizContract contract)
    {
        yield return contract.EquationText;

        IReadOnlyDictionary<string, BigInteger> value = contract.Dimensions;
        string answer = contract.CorrectAnswer.ToString(
            CultureInfo.InvariantCulture);

        if (contract.ShapeId == "rectangle")
        {
            string a = value["a"].ToString(CultureInfo.InvariantCulture);
            string b = value["b"].ToString(CultureInfo.InvariantCulture);

            if (contract.Measurement == GeometryMeasurement.Perimeter)
            {
                yield return $"2 × ({a} + {b}) = {answer}";
                yield return $"({b} + {a}) × 2 = {answer}";
            }
            else if (contract.Measurement == GeometryMeasurement.Area)
            {
                yield return $"{b} × {a} = {answer}";
            }
        }
    }

    private static (bool IsCorrect, EssayAnswerError Error)
        ValidateProportionEquation(
            ProportionQuizContract contract,
            string? equationText)
    {
        string entered = NormalizeProportionEquation(equationText);
        if (entered.Length == 0 || !entered.Contains('='))
        {
            return (false, EssayAnswerError.InvalidEquationFormat);
        }

        string answer = contract.CorrectAnswer.ToString(CultureInfo.InvariantCulture);
        var accepted = new HashSet<string>(StringComparer.Ordinal);

        if (contract.IsDirect)
        {
            accepted.Add(NormalizeProportionEquation($"{contract.B} ÷ {contract.A} × {contract.C} = {answer}"));
            accepted.Add(NormalizeProportionEquation($"{contract.B} × {contract.C} ÷ {contract.A} = {answer}"));
            if (contract.B % contract.A == 0)
            {
                int unitRate = contract.B / contract.A;
                accepted.Add(NormalizeProportionEquation($"{unitRate} × {contract.C} = {answer}"));
                accepted.Add(NormalizeProportionEquation($"{contract.C} × {unitRate} = {answer}"));
            }
        }
        else if (contract.AsksForAdditionalPeople)
        {
            int total = contract.A * contract.B;
            int newPeople = total / contract.C;
            accepted.Add(NormalizeProportionEquation($"{contract.A} × {contract.B} ÷ {contract.C} − {contract.A} = {answer}"));
            accepted.Add(NormalizeProportionEquation($"{contract.B} × {contract.A} ÷ {contract.C} − {contract.A} = {answer}"));
            accepted.Add(NormalizeProportionEquation($"{newPeople} − {contract.A} = {answer}"));
        }
        else
        {
            int total = contract.A * contract.B;
            accepted.Add(NormalizeProportionEquation($"{contract.A} × {contract.B} ÷ {contract.C} = {answer}"));
            accepted.Add(NormalizeProportionEquation($"{contract.B} × {contract.A} ÷ {contract.C} = {answer}"));
            accepted.Add(NormalizeProportionEquation($"{total} ÷ {contract.C} = {answer}"));
        }

        return accepted.Contains(entered)
            ? (true, EssayAnswerError.None)
            : (false, EssayAnswerError.WrongOperandsOrOperation);
    }

    private static (bool IsCorrect, EssayAnswerError Error)
        ValidateMotionEquation(
            MotionQuizContract contract,
            string? equationText)
    {
        string entered = NormalizeMotionEquation(equationText);
        if (entered.Length == 0 || !entered.Contains('='))
        {
            return (false, EssayAnswerError.InvalidEquationFormat);
        }

        var accepted = new HashSet<string>(StringComparer.Ordinal)
        {
            NormalizeMotionEquation(contract.EquationText)
        };

        string symbol = contract.RepresentativeOperation switch
        {
            ArithmeticOperation.Add => "+",
            ArithmeticOperation.Subtract => "-",
            ArithmeticOperation.Multiply => "×",
            ArithmeticOperation.Divide => "÷",
            _ => string.Empty
        };

        accepted.Add(
            NormalizeMotionEquation(
                $"{contract.RepresentativeLeft} {symbol} {contract.RepresentativeRight} = {contract.CorrectAnswer}"));

        return accepted.Contains(entered)
            ? (true, EssayAnswerError.None)
            : (false, EssayAnswerError.WrongOperandsOrOperation);
    }

    private static (bool IsCorrect, EssayAnswerError Error)
        ValidateContractEquation(
            string equationText,
            BigInteger representativeLeft,
            ArithmeticOperation representativeOperation,
            BigInteger representativeRight,
            BigInteger correctAnswer,
            string? enteredEquation)
    {
        string entered = NormalizeProportionEquation(enteredEquation);
        if (entered.Length == 0 || !entered.Contains('='))
        {
            return (false, EssayAnswerError.InvalidEquationFormat);
        }

        string symbol = representativeOperation switch
        {
            ArithmeticOperation.Add => "+",
            ArithmeticOperation.Subtract => "-",
            ArithmeticOperation.Multiply => "×",
            ArithmeticOperation.Divide => "÷",
            _ => string.Empty
        };

        var accepted = new HashSet<string>(StringComparer.Ordinal)
        {
            NormalizeProportionEquation(equationText),
            NormalizeProportionEquation(
                $"{representativeLeft} {symbol} {representativeRight} = {correctAnswer}")
        };

        return accepted.Contains(entered)
            ? (true, EssayAnswerError.None)
            : (false, EssayAnswerError.WrongOperandsOrOperation);
    }

    private static string NormalizeMotionEquation(string? equationText) =>
        (equationText ?? string.Empty)
            .Trim()
            .Replace('x', '×')
            .Replace('X', '×')
            .Replace('*', '×')
            .Replace(':', '÷')
            .Replace('/', '÷')
            .Replace('−', '-')
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("\t", string.Empty, StringComparison.Ordinal)
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal)
            .Replace(",", string.Empty, StringComparison.Ordinal);

    private static string NormalizeProportionEquation(string? equationText) =>
        (equationText ?? string.Empty)
            .Trim()
            .Replace('x', '×')
            .Replace('X', '×')
            .Replace('*', '×')
            .Replace(':', '÷')
            .Replace('/', '÷')
            .Replace('−', '-')
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("\t", string.Empty, StringComparison.Ordinal)
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal)
            .Replace(",", string.Empty, StringComparison.Ordinal)
            .Replace("(", string.Empty, StringComparison.Ordinal)
            .Replace(")", string.Empty, StringComparison.Ordinal);

    private static string NormalizeGeometryEquation(
        string? equationText)
    {
        string normalized = (equationText ?? string.Empty)
            .Trim()
            .Replace('x', '×')
            .Replace('X', '×')
            .Replace('*', '×')
            .Replace('−', '-')
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("\t", string.Empty, StringComparison.Ordinal)
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal)
            .Replace(",", string.Empty, StringComparison.Ordinal)
            .Replace(".", string.Empty, StringComparison.Ordinal)
            .Replace("\u00A0", string.Empty, StringComparison.Ordinal)
            .Replace("\u202F", string.Empty, StringComparison.Ordinal);

        int firstEquals = normalized.IndexOf('=');
        int lastEquals = normalized.LastIndexOf('=');

        if (firstEquals > 0 &&
            firstEquals != lastEquals &&
            normalized[..firstEquals].All(char.IsLetter))
        {
            normalized = normalized[(firstEquals + 1)..];
        }

        return normalized;
    }

    private (bool IsCorrect, EssayAnswerError Error) ValidateEquation(
        ArithmeticQuizQuestion question,
        string? equationText)
    {
        Match match =
            EquationRegex().Match(
                equationText ?? string.Empty);

        if (!match.Success ||
            !TryParseInteger(
                match.Groups["left"].Value,
                out BigInteger enteredLeft) ||
            !TryParseInteger(
                match.Groups["right"].Value,
                out BigInteger enteredRight) ||
            !TryParseInteger(
                match.Groups["result"].Value,
                out BigInteger enteredResult) ||
            !TryParseOperation(
                match.Groups["operation"].Value[0],
                out ArithmeticOperation enteredOperation))
        {
            return (false, EssayAnswerError.InvalidEquationFormat);
        }

        IntegerArithmeticExpression expected =
            question.Expression;

        bool operandsMatch =
            enteredOperation == expected.Operation &&
            (enteredLeft == expected.LeftOperand &&
             enteredRight == expected.RightOperand ||
             IsCommutative(enteredOperation) &&
             enteredLeft == expected.RightOperand &&
             enteredRight == expected.LeftOperand);

        if (!operandsMatch)
        {
            return (false, EssayAnswerError.WrongOperandsOrOperation);
        }

        var enteredExpression =
            new IntegerArithmeticExpression(
                enteredLeft,
                enteredOperation,
                enteredRight);

        bool equationBalances;

        try
        {
            equationBalances =
                _engine.IsEquationCorrect(
                    enteredExpression,
                    enteredResult);
        }
        catch (DivideByZeroException)
        {
            equationBalances = false;
        }

        if (!equationBalances ||
            enteredResult != question.CorrectAnswer)
        {
            return (false, EssayAnswerError.WrongEquationResult);
        }

        return (true, EssayAnswerError.None);
    }

    private static (bool IsCorrect, EssayAnswerError Error) ValidateAnswer(
        ArithmeticQuizQuestion question,
        string? answerText)
    {
        Match match =
            AnswerRegex().Match(
                answerText ?? string.Empty);

        if (!match.Success ||
            !TryParseInteger(
                match.Groups["value"].Value,
                out BigInteger enteredAnswer))
        {
            return (false, EssayAnswerError.InvalidAnswerFormat);
        }

        if (enteredAnswer != question.CorrectAnswer)
        {
            return (false, EssayAnswerError.WrongAnswer);
        }

        string enteredUnit =
            NormalizeUnit(
                match.Groups["percent"].Success
                    ? "%"
                    : match.Groups["unit"].Value);

        if (!IsExpectedUnit(question, enteredUnit))
        {
            return (false, EssayAnswerError.WrongAnswerUnit);
        }

        return (true, EssayAnswerError.None);
    }

    private static bool TryParseInteger(
        string token,
        out BigInteger value)
    {
        value = BigInteger.Zero;

        string trimmed = token.Trim();

        if (!GroupedIntegerRegex().IsMatch(trimmed))
        {
            return false;
        }

        var normalized = new StringBuilder(trimmed.Length);

        foreach (char character in trimmed)
        {
            if (char.IsDigit(character) ||
                character == '+')
            {
                normalized.Append(character);
            }
        }

        return BigInteger.TryParse(
            normalized.ToString(),
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out value);
    }

    private static bool TryParseOperation(
        char symbol,
        out ArithmeticOperation operation)
    {
        operation = symbol switch
        {
            '+' => ArithmeticOperation.Add,
            '-' or '−' => ArithmeticOperation.Subtract,
            '*' or '×' or 'x' or 'X' => ArithmeticOperation.Multiply,
            '/' or '÷' or ':' => ArithmeticOperation.Divide,
            _ => default
        };

        return symbol is '+' or '-' or '−' or
            '*' or '×' or 'x' or 'X' or
            '/' or '÷' or ':';
    }

    private static bool IsCommutative(
        ArithmeticOperation operation) =>
        operation is ArithmeticOperation.Add or
            ArithmeticOperation.Multiply;

    private static string NormalizeUnit(
        string? unit)
    {
        if (string.IsNullOrWhiteSpace(unit))
        {
            return string.Empty;
        }

        string normalized =
            unit.Trim()
                .TrimEnd('.', '!', '?', ':', ';')
                .ToLowerInvariant();

        if (CelsiusUnitRegex().IsMatch(normalized)) return "°c";
        if (AngleDegreeUnitRegex().IsMatch(normalized)) return "°";

        normalized = Regex.Replace(
            normalized,
            @"\b(km|dm|cm|mm|m)\s*(?:\^\s*)?2\b",
            "$1²",
            RegexOptions.CultureInvariant);

        normalized = Regex.Replace(
            normalized,
            @"\b(km|dm|cm|mm|m)\s*(?:\^\s*)?3\b",
            "$1³",
            RegexOptions.CultureInvariant);

        return string.Join(
            ' ',
            normalized.Split(
                [' ', '\t', '\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries));
    }

    [GeneratedRegex(@"\A(?:°\s*c|℃|(?:độ|do)\s*c|degrees?\s*(?:c|celsius)|celsius)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CelsiusUnitRegex();

    [GeneratedRegex(@"\A(?:°|độ|do|degrees?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AngleDegreeUnitRegex();

    private static bool UnitsMatch(
        string enteredUnit,
        string expectedUnit,
        string? problemText)
    {
        if (string.Equals(
                enteredUnit,
                expectedUnit,
                StringComparison.Ordinal))
        {
            return true;
        }

        // Angle and temperature units must match as complete units. Suffix
        // matching would accept unrelated compounds such as "kg °C".
        if (enteredUnit is "°c" or "°" || expectedUnit is "°c" or "°") return false;

        // Scale words change the amount of money. The object-unit suffix
        // heuristic must not turn "nghìn đồng" into the same unit as "đồng".
        var enteredMoney=CurrencyUnit(enteredUnit);var expectedMoney=CurrencyUnit(expectedUnit);
        if(enteredMoney is {Scale:>1} || expectedMoney is {Scale:>1})
            return enteredMoney is { } entered && expectedMoney is { } expected && entered==expected;

        if (MetricUnitsMatch(enteredUnit, expectedUnit))
        {
            return true;
        }

        // Từ chỉ loại tiếng Việt không làm thay đổi danh từ được đếm.
        // Ví dụ: cây bút = cái bút = chiếc bút; quy tắc vẫn giữ nguyên
        // phần tên cụ thể như bút chì, bút bi hoặc sổ tay.
        if (WordProblemUnitEquivalence
            .AreVietnameseUnitsEquivalent(
                enteredUnit,
                expectedUnit,
                problemText))
        {
            return true;
        }

        string singularEntered =
            NormalizeEnglishUnitToSingular(
                enteredUnit);

        string singularExpected =
            NormalizeEnglishUnitToSingular(
                expectedUnit);

        string unclassifiedEntered =
            RemoveVietnameseClassifier(
                singularEntered);

        string unclassifiedExpected =
            RemoveVietnameseClassifier(
                singularExpected);

        return string.Equals(
                   singularEntered,
                   singularExpected,
                   StringComparison.Ordinal) ||
               string.Equals(
                   unclassifiedEntered,
                   unclassifiedExpected,
                   StringComparison.Ordinal) ||
               expectedUnit.EndsWith(
                   $" {enteredUnit}",
                   StringComparison.Ordinal) ||
               enteredUnit.EndsWith(
                   $" {expectedUnit}",
                   StringComparison.Ordinal) ||
               IsContextualUnitExpansion(
                   singularEntered,
                   singularExpected,
                   problemText);
    }

    private static bool MetricUnitsMatch(
        string enteredUnit,
        string expectedUnit)
    {
        string? enteredSymbol = GetMetricUnitSymbol(
            enteredUnit, allowDescriptiveSuffix: false);
        return enteredSymbol is not null &&
               enteredSymbol == GetMetricUnitSymbol(
                   expectedUnit, allowDescriptiveSuffix: true);
    }

    private static (string Currency,int Scale)? CurrencyUnit(string unit)
    {
        var match=CurrencyUnitRegex().Match(unit);
        if(!match.Success)return null;
        string currency=match.Groups["currency"].Value is "dollar" or "dollars" or "usd" or "$"?"usd":"vnd";
        int scale=match.Groups["scale"].Value switch {
            "nghìn" or "ngàn" or "nghin" or "ngan" or "thousand"=>1000,
            "triệu" or "trieu" or "million"=>1000000,"tỷ" or "ty" or "billion"=>1000000000,_=>1};
        return (currency,scale);
    }

    [GeneratedRegex(@"\A(?:(?<scale>nghìn|ngàn|nghin|ngan|triệu|trieu|tỷ|ty|thousand|million|billion)\s+)?(?<currency>đồng|dong|vnd|đ|dollars?|usd|\$)\z",RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyUnitRegex();

    private static bool ContainsMetricUnitPhrase(string solution, string expectedUnit)
    {
        string? expectedSymbol = GetMetricUnitSymbol(expectedUnit, allowDescriptiveSuffix: true);
        if (expectedSymbol is null) return false;

        // Use the same aliases in a solution sentence as in its calculation
        // and final answer, e.g. l = lít = lit. Match complete Unicode words
        // so a fragment of a Vietnamese word cannot become a unit symbol.
        return Regex.Matches(solution, @"[\p{L}\p{N}]+", RegexOptions.CultureInvariant)
            .Any(word => GetMetricUnitSymbol(word.Value, allowDescriptiveSuffix: false) == expectedSymbol);
    }

    private static string? GetMetricUnitSymbol(
        string unit,
        bool allowDescriptiveSuffix)
    {
        int spaceIndex = unit.IndexOf(' ');
        string unitName = spaceIndex < 0 ? unit : unit[..spaceIndex];
        string? symbol = unitName switch
        {
            "m" or "mét" or "met" or "meter" or "meters" or
                "metre" or "metres" => "m",
            "km" or "kilomet" or "kilômét" or "ki-lô-mét" or
                "kilometer" or "kilometers" or "kilometre" or
                "kilometres" => "km",
            "g" or "gam" or "gram" or "grams" or
                "gramme" or "grammes" => "g",
            "kg" or "kilogam" or "kilôgam" or "ki-lô-gam" or
                "kilogram" or "kilograms" or "kilogramme" or
                "kilogrammes" => "kg",
            "l" or "lít" or "lit" or "liter" or "liters" or
                "litre" or "litres" => "l",
            _ => null
        };

        if (spaceIndex < 0)
        {
            return symbol;
        }

        if (!allowDescriptiveSuffix || symbol is null)
        {
            return null;
        }

        string suffix = unit[(spaceIndex + 1)..];
        return suffix.StartsWith("vuông", StringComparison.Ordinal) ||
               suffix.StartsWith("khối", StringComparison.Ordinal) ||
               suffix.StartsWith("mỗi ", StringComparison.Ordinal) ||
               suffix.StartsWith("trên ", StringComparison.Ordinal) ||
               suffix.StartsWith("square ", StringComparison.Ordinal) ||
               suffix.StartsWith("cubic ", StringComparison.Ordinal) ||
               suffix.StartsWith("per ", StringComparison.Ordinal)
            ? null
            : symbol;
    }

    /// <summary>
    /// Cho phép cụm đơn vị trong đáp số cụ thể hơn hoặc khái quát hơn đơn vị
    /// chuẩn khi chính cụm đầy đủ có xuất hiện trong đề bài. Ví dụ đề có
    /// "cây rau", đơn vị chuẩn là "cây" thì cả "cây" và "cây rau" đều đúng;
    /// "cây bút" vẫn sai vì không xuất hiện trong đề.
    /// </summary>
    private static bool IsContextualUnitExpansion(
        string enteredUnit,
        string expectedUnit,
        string? problemText)
    {
        if (string.IsNullOrWhiteSpace(problemText))
        {
            return false;
        }

        string expandedUnit;

        if (enteredUnit.StartsWith(
                $"{expectedUnit} ",
                StringComparison.Ordinal))
        {
            expandedUnit = enteredUnit;
        }
        else if (expectedUnit.StartsWith(
                     $"{enteredUnit} ",
                     StringComparison.Ordinal))
        {
            expandedUnit = expectedUnit;
        }
        else
        {
            return false;
        }

        string normalizedProblem =
            NormalizeComparisonText(problemText);

        return $" {normalizedProblem} ".Contains(
            $" {expandedUnit} ",
            StringComparison.Ordinal);
    }

    private static string NormalizeComparisonText(
        string value)
    {
        var normalized = new StringBuilder(value.Length);

        foreach (char character in value.ToLowerInvariant())
        {
            normalized.Append(
                char.IsLetterOrDigit(character) ||
                char.IsNumber(character) ||
                char.IsWhiteSpace(character)
                    ? character
                    : ' ');
        }

        return string.Join(
            ' ',
            normalized.ToString().Split(
                [' ', '\t', '\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Chuẩn hóa đơn vị tiếng Anh về số ít. Với cụm "... of ...", danh từ
    /// đếm được nằm ở đầu (sheets of paper); các cụm còn lại đổi từ cuối.
    /// Danh sách bất quy tắc chỉ bao phủ catalog toán đố để tránh suy diễn
    /// ngôn ngữ quá rộng trong validator.
    /// </summary>
    private static string NormalizeEnglishUnitToSingular(
        string value)
    {
        int ofIndex = value.IndexOf(
            " of ",
            StringComparison.Ordinal);

        if (ofIndex > 0)
        {
            // Authored count units can pluralize both nouns, for example
            // "small dishes of steamed rice cakes" versus
            // "small dish of steamed rice cake".
            string container = NormalizeEnglishUnitToSingular(value[..ofIndex]);
            string contents = NormalizeEnglishUnitToSingular(value[(ofIndex + 4)..]);
            return string.Concat(container, " of ", contents);
        }

        int lastSpace = value.LastIndexOf(' ');

        if (lastSpace < 0)
        {
            return SingularizeEnglishWord(value);
        }

        return string.Concat(
            value[..(lastSpace + 1)],
            SingularizeEnglishWord(value[(lastSpace + 1)..]));
    }

    private static bool ContainsEnglishUnitPhrase(string solution, string expectedUnit)
    {
        // A lead describes "the number of trees" even when the answer happens
        // to be "1 tree". Compare whole unit phrases in both number forms.
        // Match hyphenated authored nouns as the same word tokens used below.
        expectedUnit = expectedUnit.Replace('-', ' ');
        // English catalogues also contain loanwords such as "crème caramel".
        if (!Regex.IsMatch(expectedUnit, @"\A\p{L}+(?: \p{L}+)*\z", RegexOptions.CultureInvariant)) return false;
        string singular = NormalizeEnglishUnitToSingular(expectedUnit);
        int length = expectedUnit.Split(' ').Length;
        string[] words = Regex.Matches(solution, @"[\p{L}\p{N}]+", RegexOptions.CultureInvariant).Select(m => m.Value).ToArray();
        for (int i = 0; i + length <= words.Length; i++)
            if (NormalizeEnglishUnitToSingular(string.Join(" ", words.Skip(i).Take(length))) == singular) return true;
        return false;
    }

    private static string SingularizeEnglishWord(
        string word)
    {
        string irregular =
            word switch
            {
                "cacti" => "cactus",
                "mice" => "mouse",
                "geese" => "goose",
                "cookies" => "cookie",
                "brownies" => "brownie",
                "budgies" => "budgie",
                "pies" => "pie",
                "loaves" => "loaf",
                "shelves" => "shelf",
                _ => string.Empty
            };

        if (irregular.Length > 0)
        {
            return irregular;
        }

        if (word.Length > 3 &&
            word.EndsWith(
                "ies",
                StringComparison.Ordinal))
        {
            return string.Concat(
                word[..^3],
                "y");
        }

        if (word.Length > 3 &&
            (word.EndsWith(
                 "sses",
                 StringComparison.Ordinal) ||
             word.EndsWith(
                 "xes",
                 StringComparison.Ordinal) ||
             word.EndsWith(
                 "zes",
                 StringComparison.Ordinal) ||
             word.EndsWith(
                 "ches",
                 StringComparison.Ordinal) ||
             word.EndsWith(
                 "shes",
                 StringComparison.Ordinal) ||
             word.EndsWith(
                 "oes",
                 StringComparison.Ordinal)))
        {
            return word[..^2];
        }

        return word.Length > 2 &&
               word.EndsWith('s') &&
               !word.EndsWith(
                   "ss",
                   StringComparison.Ordinal)
            ? word[..^1]
            : word;
    }

    private static string RemoveVietnameseClassifier(
        string value)
    {
        string[] classifiers =
        [
            "cái", "chiếc", "cây", "quyển", "cuốn", "quả", "trái",
            "con", "chú", "tờ", "viên", "bông", "hộp", "chai",
            "cục", "lọ", "hũ", "chậu", "tập", "bộ", "khối",
            "sợi", "thanh", "miếng", "tấm", "đoàn"
        ];

        foreach (string classifier in classifiers)
        {
            string prefix = $"{classifier} ";

            if (value.StartsWith(
                    prefix,
                    StringComparison.Ordinal))
            {
                return value[prefix.Length..];
            }
        }

        return value;
    }

    [GeneratedRegex(
        @"^\s*(?<left>\+?\d(?:[\d.,\u00A0\u202F ]*\d)?)\s*(?<operation>[+\-−×xX*÷/:])\s*(?<right>\+?\d(?:[\d.,\u00A0\u202F ]*\d)?)\s*=\s*(?<result>\+?\d(?:[\d.,\u00A0\u202F ]*\d)?)\s*$",
        RegexOptions.CultureInvariant)]
    private static partial Regex EquationRegex();

    [GeneratedRegex(
        @"^\+?(?:\d+|\d{1,3}(?:[.,\u00A0\u202F ]\d{3})+)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex GroupedIntegerRegex();

    [GeneratedRegex(
        @"^\s*(?:(?:đáp\s*số|answer)\s*:?)?\s*(?<value>\+?\d(?:[\d.,\u00A0\u202F ]*\d)?)(?:(?<percent>%)|\s*(?<unit>[^\d\s].*?))?\s*[.!]?\s*$",
        RegexOptions.CultureInvariant |
        RegexOptions.IgnoreCase)]
    private static partial Regex AnswerRegex();

    [GeneratedRegex(
        @"^\s*(?<value>[+-]?\d+(?:\s+(?<mixed>\d+\s*/\s*\d+)|\s*/\s*[+-]?\d+)?)\s*(?<unit>.*?)\s*$",
        RegexOptions.CultureInvariant)]
    private static partial Regex FractionEquationResultRegex();
}
