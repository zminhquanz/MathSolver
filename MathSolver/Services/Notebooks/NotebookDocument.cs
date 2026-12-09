namespace MathSolver.Services.Notebooks;

internal enum NotebookBlockKind { Note, Expression, Graph }

internal sealed record NotebookResult(string Answer, bool IsApproximate, string[] Steps, bool HasMoreSteps);

internal sealed record NotebookBlock(Guid Id, NotebookBlockKind Kind, string Text,
    NotebookResult? Result = null, string? XMin = null, string? XMax = null, bool IsPlotted = false)
{
    internal const int MaxNoteLength = 4000;

    internal static NotebookBlock Create(NotebookBlockKind kind) => kind == NotebookBlockKind.Graph
        ? new(Guid.NewGuid(), kind, string.Empty, XMin: "-5", XMax: "5")
        : new(Guid.NewGuid(), kind, string.Empty);
}

internal sealed record NotebookDocument(Guid Id, string Title, DateTimeOffset UpdatedAt, NotebookBlock[] Blocks,
    int Version = NotebookDocument.CurrentVersion)
{
    internal const int CurrentVersion = 1;
    internal const int MaxTitleLength = 100;
    internal const int MaxBlocks = 64;

    internal static NotebookDocument Create(string title) => new(Guid.NewGuid(), title, default,
        [NotebookBlock.Create(NotebookBlockKind.Note), NotebookBlock.Create(NotebookBlockKind.Expression),
            NotebookBlock.Create(NotebookBlockKind.Graph)]);
}
