namespace MathSolver.Services;

internal static class PlayerSession
{
    internal static PlayerProgressStore Store { get; } =
        new(Path.Combine(FileSystem.AppDataDirectory, "PlayerProgress", "progress.db3"));

    internal static PlayerUsageTracker Usage { get; } = new(Store);

    private static Player? _active;
    internal static Player? Active
    {
        get => _active;
        set
        {
            _active = value;
            Usage.Select(value?.Id);
        }
    }

    internal static bool IsStorageError(Exception error) =>
        error is SQLite.SQLiteException or IOException or UnauthorizedAccessException;
}
