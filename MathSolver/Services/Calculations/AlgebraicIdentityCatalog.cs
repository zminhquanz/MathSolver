namespace MathSolver.Services;

internal sealed record AlgebraicIdentityDefinition(string Name, string Formula)
{
    internal string TitleKey => "Formula.AlgebraicIdentities." + Name;
}

internal static class AlgebraicIdentityCatalog
{
    internal static readonly AlgebraicIdentityDefinition SquareOfSum =
        new("SquareOfSum", "(a + b)² = a² + 2ab + b²");
    internal static readonly AlgebraicIdentityDefinition SquareOfDifference =
        new("SquareOfDifference", "(a − b)² = a² − 2ab + b²");
    internal static readonly AlgebraicIdentityDefinition DifferenceOfSquares =
        new("DifferenceOfSquares", "a² − b² = (a − b)(a + b)");
    internal static readonly AlgebraicIdentityDefinition CubeOfSum =
        new("CubeOfSum", "(a + b)³ = a³ + 3a²b + 3ab² + b³");
    internal static readonly AlgebraicIdentityDefinition CubeOfDifference =
        new("CubeOfDifference", "(a − b)³ = a³ − 3a²b + 3ab² − b³");
    internal static readonly AlgebraicIdentityDefinition SumOfCubes =
        new("SumOfCubes", "a³ + b³ = (a + b)(a² − ab + b²)");
    internal static readonly AlgebraicIdentityDefinition DifferenceOfCubes =
        new("DifferenceOfCubes", "a³ − b³ = (a − b)(a² + ab + b²)");
}
