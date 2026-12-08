using System.Diagnostics;

namespace MathSolver.Services;

/// <summary>Measures elapsed foreground time with the UI thread as the owner of session state.</summary>
internal sealed class PlayerUsageTracker(PlayerProgressStore store)
{
    internal Guid RunId { get; } = Guid.NewGuid();

    private readonly HashSet<Window> _activeWindows = [];
    private readonly Dictionary<Guid, TimeSpan> _elapsed = [];
    private readonly Dictionary<Guid, long> _savedMilliseconds = [];
    private Guid? _playerId;
    private long? _started;

    internal void Attach(Window window)
    {
        var timer = window.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(30);
        timer.Tick += (_, _) => _ = SaveAsync();
        window.Activated += (_, _) =>
        {
            if (_activeWindows.Add(window) && _activeWindows.Count == 1) Start();
            timer.Start();
        };
        window.Deactivated += (_, _) => Pause();
        window.Stopped += (_, _) => Pause();
        window.Destroying += (_, _) => Pause();

        void Pause()
        {
            timer.Stop();
            if (!_activeWindows.Remove(window) || _activeWindows.Count != 0) return;
            Stop();
            _ = SaveAsync();
        }
    }

    internal void Select(Guid? playerId)
    {
        if (_playerId == playerId) return;
        Stop();
        _playerId = playerId;
        Start();
        _ = SaveAsync();
    }

    internal TimeSpan Elapsed(Guid playerId)
    {
        var previous = _elapsed.GetValueOrDefault(playerId);
        return _playerId == playerId && _started is { } start
            ? previous + Stopwatch.GetElapsedTime(start)
            : previous;
    }

    private void Start()
    {
        if (_activeWindows.Count > 0 && _playerId is not null)
            _started = Stopwatch.GetTimestamp();
    }

    private void Stop()
    {
        if (_playerId is { } id && _started is not null)
            _elapsed[id] = Elapsed(id);
        _started = null;
    }

    private async Task SaveAsync()
    {
        var players = _elapsed.Keys.ToHashSet();
        if (_playerId is { } current) players.Add(current);
        foreach (Guid player in players)
        {
            long milliseconds = (long)Elapsed(player).TotalMilliseconds;
            if (milliseconds <= _savedMilliseconds.GetValueOrDefault(player)) continue;
            try
            {
                await store.SaveUsageAsync(player, RunId, milliseconds);
                _savedMilliseconds[player] = Math.Max(milliseconds, _savedMilliseconds.GetValueOrDefault(player));
            }
            catch (Exception error) when (PlayerSession.IsStorageError(error))
            {
                Debug.WriteLine(error);
            }
        }
    }
}
