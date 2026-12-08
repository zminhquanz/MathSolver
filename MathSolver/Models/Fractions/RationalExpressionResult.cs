namespace MathSolver.Models;

public enum RationalExpressionError
{
    Empty,
    TooLong,
    InvalidExpression,
    DivisionByZero,
    TooLarge,
    InvalidRootDegree,
    NonRealRoot,
    InvalidExponent,
    UndefinedPower,
    MissingFractionOperand,
    AcuteAngleRequired
}

public sealed class RationalExpressionException(RationalExpressionError error) : FormatException(error.ToString())
{
    public RationalExpressionError Error { get; } = error;
}

public enum RationalExpressionStepKind
{
    Add, Subtract, Multiply, Divide, Simplify, Root, Power, Percent, ConvertMixed,
    CommonDenominator, NormalizeDenominator, ComplexFraction, Negate, Trigonometry
}

public sealed record RationalExpressionStep(RationalExpressionStepKind Kind, IReadOnlyList<string> MathLines)
{
    internal string[] DescriptionArguments { get; init; } = [];
}

public sealed record RationalExpressionResult(
    string Expression,
    ReducedFraction Result,
    bool HasOperation,
    IReadOnlyList<string> Steps)
{
    public bool IsApproximate { get; init; }
    internal string? ExactDisplay { get; init; }
    public IReadOnlyList<RationalExpressionStep> WorkedSteps { get; init; } = [];
}
