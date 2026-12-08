using System.Globalization;
using MathSolver.Models;
using MathSolver.Services;

namespace MathSolver.Views;

public partial class MathPuzzlePage
{
    private readonly List<(Guid PlayerId, PlayerQuizAttempt Attempt)> _unsavedPlayerAttempts = [];
    private Guid? _quizPlayerId;
    private Guid _playerQuestionId;
    private int _playerQuestionStars;
    private bool _retryingPlayerProgress;
    private bool _openingPlayerProgress;

    private void RefreshQuizPlayer()
    {
        Guid? activePlayerId = PlayerSession.Active?.Id;
        if (_quizPlayerId == activePlayerId) return;
        _quizPlayerId = activePlayerId;
        ResetQuizSessionState();
        ClearAchievementNotice();
    }

    private async void OnPlayerProgressClicked(object? sender, EventArgs e)
    {
        if (_openingPlayerProgress || Shell.Current?.CurrentPage != this) return;
        _openingPlayerProgress = true;
        try
        {
            await Shell.Current.GoToAsync(nameof(QuizAchievementsPage));
        }
        finally
        {
            _openingPlayerProgress = false;
        }
    }

    private void RecordPlayerAnswer(ArithmeticQuizQuestion question, bool correct)
    {
        if (_quizPlayerId is not { } playerId || _playerQuestionId == Guid.Empty) return;

        var elementary = question.ElementaryProblem;
        QuizProblemKind? kind = elementary?.Kind ?? _activeProblemRequest?.Kind;
        string? subtype = elementary?.Type.ToString() ?? question.FractionProblem?.Operation.ToString()
            ?? question.ExpressionProblem?.Type.ToString() ?? _activeProblemRequest?.ArithmeticOperation?.ToString();

        var attempt = new PlayerQuizAttempt(_playerQuestionId, kind?.ToString() ?? "", subtype ?? "",
            question.Mode.ToString(), _playerQuestionStars,
            question.WordProblem is not null || elementary?.StoryContextId is not null,
            kind is QuizProblemKind.Fraction or QuizProblemKind.FractionSkills || question.ExpressionProblem?.UsesFractions == true,
            elementary?.Type == ElementaryQuizType.MixedNumber, correct, DateTimeOffset.UtcNow);
        _ = SavePlayerAnswerAsync(playerId, attempt);
    }

    private async Task SavePlayerAnswerAsync(Guid playerId, PlayerQuizAttempt attempt)
    {
        var entry = (playerId, attempt);
        try
        {
            var badges = await PlayerSession.Store.RecordAsync(playerId, attempt);
            _unsavedPlayerAttempts.Remove(entry);
            if (_unsavedPlayerAttempts.Count > 0) return;

            bool clearingSaveError = RetryPlayerProgressButton.IsVisible;
            RetryPlayerProgressButton.IsVisible = false;
            if (badges.Count == 0 || playerId != _quizPlayerId)
            {
                if (clearingSaveError) PlayerProgressNotice.IsVisible = false;
                return;
            }

            string names = string.Join(", ", badges.Select(key =>
                LocalizationService.TranslateKey($"PlayerProgress.Badge.{key}.Title")));
            PlayerProgressNotice.Text = string.Format(CultureInfo.CurrentCulture,
                LocalizationService.TranslateKey("PlayerProgress.Earned"), names);
            PlayerProgressNotice.IsVisible = true;
            if (_practicePageVisible)
                SemanticScreenReader.Default.Announce(PlayerProgressNotice.Text);
        }
        catch (Exception error) when (PlayerSession.IsStorageError(error))
        {
            System.Diagnostics.Debug.WriteLine(error);
            if (!_unsavedPlayerAttempts.Contains(entry)) _unsavedPlayerAttempts.Add(entry);
            ClearAchievementNotice();
        }
    }

    private void ClearAchievementNotice()
    {
        bool hasPending = _unsavedPlayerAttempts.Count > 0;
        if (hasPending)
            PlayerProgressNotice.Text = LocalizationService.TranslateKey("PlayerProgress.SaveAttemptError");
        PlayerProgressNotice.IsVisible = RetryPlayerProgressButton.IsVisible = hasPending;
    }

    private async void OnRetryPlayerProgressClicked(object? sender, EventArgs e)
    {
        if (_retryingPlayerProgress) return;
        _retryingPlayerProgress = true;
        RetryPlayerProgressButton.IsEnabled = false;
        try
        {
            foreach (var (playerId, attempt) in _unsavedPlayerAttempts.ToArray())
                await SavePlayerAnswerAsync(playerId, attempt);
        }
        finally
        {
            _retryingPlayerProgress = false;
            RetryPlayerProgressButton.IsEnabled = true;
        }
    }
}
