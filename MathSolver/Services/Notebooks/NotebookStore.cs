using System.Text.Json;

namespace MathSolver.Services.Notebooks;

internal sealed record NotebookListing(Guid Id, string Title, DateTimeOffset UpdatedAt);

internal sealed class NotebookStore(string directory)
{
    private const int MaxFileLength = 32 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal async Task<NotebookDocument> SaveAsync(NotebookDocument document)
    {
        var saved = document with { Title = document.Title.Trim(), UpdatedAt = DateTimeOffset.UtcNow };
        Validate(saved, saved.Id);
        Directory.CreateDirectory(directory);
        string destination = FilePath(saved.Id);
        string temporary = Path.Combine(directory, $"{saved.Id:N}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, saved, Json).ConfigureAwait(false);
                if (stream.Length > MaxFileLength) throw new InvalidDataException("Notebook exceeds the storage limit.");
                await stream.FlushAsync().ConfigureAwait(false);
            }
            File.Move(temporary, destination, overwrite: true);
            return saved;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal async Task<NotebookDocument> LoadAsync(Guid id)
    {
        await using var stream = new FileStream(FilePath(id), FileMode.Open, FileAccess.Read,
            FileShare.Read | FileShare.Delete, 4096, useAsync: true);
        if (stream.Length is <= 0 or > MaxFileLength) throw new InvalidDataException("Invalid notebook size.");
        var document = await JsonSerializer.DeserializeAsync<NotebookDocument>(stream, Json).ConfigureAwait(false);
        if (document is null) throw new InvalidDataException("Missing notebook document.");
        Validate(document, id);
        return document;
    }

    internal async Task<IReadOnlyList<NotebookListing>> ListAsync()
    {
        if (!Directory.Exists(directory)) return [];
        var notebooks = new List<NotebookListing>();
        foreach (string path in Directory.EnumerateFiles(directory, "*.json"))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out Guid id)) continue;
            try
            {
                var document = await LoadAsync(id).ConfigureAwait(false);
                notebooks.Add(new(document.Id, document.Title, document.UpdatedAt));
            }
            catch (Exception e) when (IsStorageError(e)) { }
        }
        return notebooks.OrderByDescending(notebook => notebook.UpdatedAt).ThenBy(notebook => notebook.Id).ToArray();
    }

    internal static bool IsStorageError(Exception error) => error is IOException or UnauthorizedAccessException
        or JsonException or InvalidDataException;

    internal Task DeleteAsync(Guid id) => Task.Run(() => File.Delete(FilePath(id)));

    private string FilePath(Guid id) => Path.Combine(directory, $"{id:N}.json");

    private static void Validate(NotebookDocument document, Guid id)
    {
        if (document.Version != NotebookDocument.CurrentVersion || id == Guid.Empty || document.Id != id ||
            !Fits(document.Title, NotebookDocument.MaxTitleLength) || string.IsNullOrWhiteSpace(document.Title) ||
            document.Blocks is null || document.Blocks.Length > NotebookDocument.MaxBlocks)
            throw new InvalidDataException("Invalid notebook title, version or blocks.");

        var ids = new HashSet<Guid>();
        foreach (var block in document.Blocks)
        {
            if (block is null || block.Id == Guid.Empty || !ids.Add(block.Id) || !IsValid(block))
                throw new InvalidDataException("Invalid notebook block.");
        }
    }

    private static bool IsValid(NotebookBlock block) => block.Kind switch
    {
        NotebookBlockKind.Note => Fits(block.Text, NotebookBlock.MaxNoteLength) && HasNoPlot(block) && block.Result is null,
        NotebookBlockKind.Expression => Fits(block.Text, RationalExpressionEngine.MaximumLength) && HasNoPlot(block)
            && (block.Result is null || (!string.IsNullOrWhiteSpace(block.Text) && IsValid(block.Result))),
        NotebookBlockKind.Graph => Fits(block.Text, AlgebraicIdentityExpressionParser.MaximumLength) && block.Result is null
            && Fits(block.XMin, NotebookMath.MaxRangeLength) && Fits(block.XMax, NotebookMath.MaxRangeLength)
            && (!block.IsPlotted || !string.IsNullOrWhiteSpace(block.Text)),
        _ => false
    };

    private static bool IsValid(NotebookResult result) => Fits(result.Answer, NotebookMath.MaxAnswerLength)
        && !string.IsNullOrWhiteSpace(result.Answer) && result.Steps is { Length: <= NotebookMath.MaxWorkedLines }
        && result.Steps.All(line => Fits(line, NotebookMath.MaxWorkedLineLength));

    private static bool HasNoPlot(NotebookBlock block) => block.XMin is null && block.XMax is null && !block.IsPlotted;

    private static bool Fits(string? text, int length) => text is not null && text.Length <= length;
}
